// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

using System.Buffers;
using System.Diagnostics;
using System.Threading.Channels;
using SharpCSO.Input;
using static SharpCSO.Constants;

/// <summary>
/// Contains utilities to compress an Iso input data.
/// </summary>
public static class IsoCompressor
{
    private static readonly byte[] ZeroPadding = new byte[256];
    private static readonly TimeSpan ReportInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Compresses an stream using the supplied options.
    /// </summary>
    /// <param name="input">The stream to compress.</param>
    /// <param name="output">The stream to write the compressed output.</param>
    /// <param name="options">The compression options.</param>
    /// <param name="progress">The optional object used to report progress.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// 
    /// <returns>A task that represents the asynchronous compress operation.</returns>
    /// <exception cref="ArgumentException">Invalid input, output or options.</exception>
    public static async Task<CompressionSummary> CompressAsync(
       IInput input,
       Stream output,
       CompressorOptions? options = null,
       IProgress<CompressionProgress>? progress = null,
       CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);

        if (input.Info.UncompressedLength % 2048 != 0)
        {
            throw new ArgumentException("Input not aligned to sector size");
        }

        if (!output.CanWrite)
        {
            throw new ArgumentException(
                "Output stream must be writable.",
                nameof(output));
        }

        if (options?.BlockSize is { } size)
        {
            if (size < 2048)
            {
                throw new ArgumentException("Block size too small, must be at least 2048");
            }
            else if (size > 0x40000)
            {
                throw new ArgumentException("Block size too large");
            }
            else if ((size & (size - 1)) != 0)
            {
                throw new ArgumentException("Block size must be a power of two");
            }
        }

        CompressorOptions optionsToCopy = options ?? CompressorOptions.Default;
        CompressorOptions optionsToUse = optionsToCopy with
        {
            BlockSize = optionsToCopy.BlockSize ?? (input.Info.UncompressedLength >= 2147483648 ? 16384u : 2048u),
        };

        int totalBlocks = checked((int)((input.Info.UncompressedLength + optionsToUse.BlockSize - 1) / optionsToUse.BlockSize));
        var inputOptions = new InputOptions { BlockSize = (int)optionsToUse.BlockSize.Value, RequestedCapacity = optionsToUse.WorkerCount * 4, WorkerCount = optionsToUse.WorkerCount };
        var blocksChannel = await input.GetChannelReaderAsync(inputOptions, cancellationToken).ConfigureAwait(false);
        return await CompressCore(output, input.Info.UncompressedLength, progress, optionsToUse, totalBlocks, blocksChannel, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes the header to the ouput stream.
    /// </summary>
    /// <param name="stream">The output stream to write to.</param>
    /// <param name="header">The header to write.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that represents the asynchronous compress operation.</returns>
    internal static async Task WriteHeaderAsync(
                Stream stream,
                CsoHeader header,
                CancellationToken cancellationToken)
    {
        using var memoryBuffer = MemoryPool<byte>.Shared.Rent(24);
        var buffer = memoryBuffer.Memory.Span;
        WriteUInt32(buffer, 0, header.Magic);
        WriteUInt32(buffer, 4, header.HeaderSize);
        WriteUInt64(buffer, 8, header.TotalBytes);
        WriteUInt32(buffer, 16, header.BlockSize);

        buffer[20] = header.Version;
        buffer[21] = header.Align;

        WriteUInt16(buffer, 22, header.Reserved);

        await stream
            .WriteAsync(memoryBuffer.Memory.Slice(0, 24), cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<CompressionSummary> CompressCore(
        Stream output,
        long isoLength,
        IProgress<CompressionProgress>? progress,
        CompressorOptions optionsToUse,
        int totalBlocks,
        ChannelReader<StreamedInputData> blocksChannel,
        CancellationToken cancellationToken)
    {
        bool usingTempFile = !output.CanSeek || optionsToUse.ForceTemporaryFile;
        FinalOutputProgress tempfileProgress = new(0, isoLength, TimeSpan.Zero);
        ITempFile? tempFile = usingTempFile ? await optionsToUse.TempFileProvider.GetTempFileAsync().ConfigureAwait(false) : null;
        var elapsed = Stopwatch.StartNew();
        var lastReport = TimeSpan.Zero;

        await using var _ = ((IAsyncDisposable?)tempFile ?? Stream.Null).ConfigureAwait(false);

        Stream? tempStream = tempFile is null
                                ? null
                                : await tempFile.CreateStreamAsync(optionsToUse).ConfigureAwait(false);

        Stream? backupOutput = null;
        if (tempStream is not null)
        {
            backupOutput = output;
            output = tempStream;
        }

        byte align = CalculateWorstCaseAlignment(isoLength);

        long headerPosition = output.Position;

        var header = new CsoHeader
        {
            Magic = optionsToUse.Format switch
            {
                IsoCompressionFormat.CSO => CisoMagic,
                IsoCompressionFormat.ZSO => ZisoMagic,
                _ => throw new InvalidOperationException(),
            },
            HeaderSize = 24,
            TotalBytes = (ulong)isoLength,
            BlockSize = optionsToUse.BlockSize!.Value,
            Version = 1,
            Align = align,
            Reserved = 0,
        };

        await WriteHeaderAsync(output, header, cancellationToken).ConfigureAwait(false);

        long indexPosition = output.Position;

        output.Position += (totalBlocks + 1L) * sizeof(uint);

        long dataStartPosition = output.Position;
        int compressedThreshold = Convert.ToInt32(optionsToUse.StoredUncompressedThresholdPercent * optionsToUse.BlockSize / 100);
        uint[] indexTable = new uint[totalBlocks + 1];
        var compressedStage = ChannelUtilities.OrderedStage(blocksChannel, (i, ct) => CompressBlockStage(i, optionsToUse, ct), workers: optionsToUse.WorkerCount, capacity: optionsToUse.WorkerCount * 4, ct: cancellationToken);

        int index = 0;
        long bytesProcessed = 0;
        int blocksStoredRaw = 0;
        int blockSize = Convert.ToInt32(optionsToUse.BlockSize);

        await foreach (var block in compressedStage.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            bytesProcessed += blockSize;
            var blockDataMemory = block.Data.Memory;

            int compressedLength = blockDataMemory.Length;

            long relativeOffset = output.Position >> align;

            if (relativeOffset > OffsetMask)
            {
                throw new InvalidOperationException("Compressed data region exceeds CSO limits.");
            }

            indexTable[index] = (uint)relativeOffset;

            if (align != 0)
            {
                int mask = (1 << align) - 1;
                int padding = -compressedLength & mask;
                compressedLength += padding;
            }

            bool storeRaw = compressedLength + compressedThreshold >= blockSize;

            if (storeRaw)
            {
                indexTable[index] |= NotCompressedFlag;
                blocksStoredRaw++;

                await output.WriteAsync(block.Input.SectorData.Memory[..blockSize], cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await output.WriteAsync(blockDataMemory, cancellationToken).ConfigureAwait(false);
                await PadAlignmentAsync(output, align, cancellationToken).ConfigureAwait(false);
            }

            block.Dispose();

            if (progress is not null && elapsed.Elapsed - lastReport >= ReportInterval)
            {
                lastReport = elapsed.Elapsed;
                if (usingTempFile)
                {
                    progress?.Report(
                    new CompressionProgress(
                        output.Position - ((indexTable.Length - (index + 2)) * 4),
                        bytesProcessed,
                        isoLength,
                        index + 1,
                        totalBlocks,
                        blocksStoredRaw,
                        elapsed.Elapsed,
                        tempfileProgress));
                }
                else
                {
                    progress?.Report(
                    new CompressionProgress(
                        output.Position - ((indexTable.Length - (index + 2)) * 4),
                        bytesProcessed,
                        isoLength,
                        index + 1,
                        totalBlocks,
                        blocksStoredRaw,
                        elapsed.Elapsed,
                        new FinalOutputProgress(bytesProcessed, isoLength, elapsed.Elapsed)));
                }
            }

            index++;
        }

        long finalOffset = output.Position >> align;

        if (finalOffset > OffsetMask)
        {
            throw new InvalidOperationException("Compressed data region exceeds CSO limits.");
        }

        indexTable[totalBlocks] = (uint)finalOffset;

        long endPosition = output.Position;

        output.Position = indexPosition;

        byte[] indexBytes =
            new byte[indexTable.Length * sizeof(uint)];

#pragma warning disable CC009 // Loop should check for cancellation
        for (int i = 0; i < indexTable.Length; i++)
        {
            uint value = indexTable[i];

            int p = i * 4;

            indexBytes[p + 0] = (byte)value;
            indexBytes[p + 1] = (byte)(value >> 8);
            indexBytes[p + 2] = (byte)(value >> 16);
            indexBytes[p + 3] = (byte)(value >> 24);
        }
#pragma warning restore CC009 // Loop should check for cancellation

        await output.WriteAsync(
            indexBytes,
            cancellationToken).ConfigureAwait(false);

        output.Position = endPosition;

        await output.FlushAsync(cancellationToken).ConfigureAwait(false);
        var totalCompressionTime = elapsed.Elapsed;
        CompressionProgress? lastProgress = null;
        if (usingTempFile)
        {
            lastProgress = new CompressionProgress(
                    output.Position,
                    isoLength,
                    isoLength,
                    totalBlocks,
                    totalBlocks,
                    blocksStoredRaw,
                    elapsed.Elapsed,
                    tempfileProgress);
            progress?.Report(lastProgress);
        }
        else
        {
            progress?.Report(new CompressionProgress(
                    output.Position,
                    isoLength,
                    isoLength,
                    totalBlocks,
                    totalBlocks,
                    blocksStoredRaw,
                    elapsed.Elapsed,
                    new FinalOutputProgress(isoLength, isoLength, elapsed.Elapsed)));
        }

        if (usingTempFile && backupOutput != null)
        {
            output.Seek(0, SeekOrigin.Begin);
            await CopyTempFileAsync(output, backupOutput, progress, lastProgress, 1024 * 512, cancellationToken).ConfigureAwait(false);
        }

        return new CompressionSummary
        {
            InputLength = isoLength,
            DecompressedLength = isoLength,
            OutputLength = output.Length,
            OutputAlignment = align,
            OutputBlockCount = totalBlocks,
            OutputUncompressedBlockCount = blocksStoredRaw,
            TotalCompressionDuration = totalCompressionTime,
            TotalOperationDuration = elapsed.Elapsed,
            UsedTemporaryFile = usingTempFile,
            BlockSize = optionsToUse.BlockSize.Value,
        };
    }

    private static async Task CopyTempFileAsync(
        Stream source,
        Stream destination,
        IProgress<CompressionProgress>? progress,
        CompressionProgress? compressionProgress,
        int bufferSize = 1024 * 512,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bufferSize);

        long total = source.Length;
        long copied = 0;
        var elapsed = Stopwatch.StartNew();
        var lastReport = TimeSpan.Zero;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(bufferSize);

        try
        {
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken)
                    .ConfigureAwait(false);
                copied += read;

                // Throttled so that reporting doesn't slow down the copy.
                if (progress is not null && elapsed.Elapsed - lastReport >= ReportInterval)
                {
                    lastReport = elapsed.Elapsed;
                    progress.Report(compressionProgress! with
                    {
                        FinalOutputProgress = new FinalOutputProgress(copied, total, lastReport),
                    });
                }
            }

            // Always send the final state.
            progress?.Report(compressionProgress! with
            {
                FinalOutputProgress = new FinalOutputProgress(copied, total, lastReport),
            });
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CC009:Loop should check for cancellation", Justification = "Small loop")]
    private static async Task<int> ReadExactlyUpToAsync(
        Stream stream,
        byte[] buffer,
        int count,
        CancellationToken cancellationToken)
    {
        int totalRead = 0;

        while (totalRead < count)
        {
            int read =
                await stream.ReadAsync(
                    buffer.AsMemory(
                        totalRead,
                        count - totalRead),
                    cancellationToken).ConfigureAwait(false);

            if (read == 0)
            {
                break;
            }

            totalRead += read;
        }

        return totalRead;
    }

    private static void WriteUInt16(
        Span<byte> buffer,
        int offset,
        ushort value)
    {
        buffer[offset] = (byte)value;
        buffer[offset + 1] = (byte)(value >> 8);
    }

    private static void WriteUInt32(
        Span<byte> buffer,
        int offset,
        uint value)
    {
        buffer[offset] = (byte)value;
        buffer[offset + 1] = (byte)(value >> 8);
        buffer[offset + 2] = (byte)(value >> 16);
        buffer[offset + 3] = (byte)(value >> 24);
    }

    private static void WriteUInt64(
        Span<byte> buffer,
        int offset,
        ulong value)
    {
        WriteUInt32(buffer, offset, (uint)value);
        WriteUInt32(buffer, offset + 4, (uint)(value >> 32));
    }

    private static byte CalculateWorstCaseAlignment(long isoLength)
    {
        for (byte align = 0; align < 31; align++)
        {
            long maxRepresentable = (long)OffsetMask << align;

            if (isoLength <= maxRepresentable)
            {
                return align;
            }
        }

        throw new InvalidOperationException();
    }

    private static ValueTask PadAlignmentAsync(Stream stream, byte align, CancellationToken cancellationToken)
    {
        if (align >= 31)
        {
            throw new ArgumentOutOfRangeException(nameof(align));
        }

        int mask = (1 << align) - 1;
        int padding = (int)(-stream.Position & mask);   // 0 if already aligned

        if (padding == 0)
        {
            return ValueTask.CompletedTask;
        }

        // Common case: a single write, no loop and no state machine.
        if (padding <= ZeroPadding.Length)
        {
            return stream.WriteAsync(ZeroPadding.AsMemory(0, padding), cancellationToken);
        }

        return PadLargeAsync(stream, padding, cancellationToken);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CC009:Loop should check for cancellation", Justification = "Small loop.")]
    private static async ValueTask PadLargeAsync(Stream stream, int padding, CancellationToken ct)
    {
        while (padding > 0)
        {
            int chunk = Math.Min(padding, ZeroPadding.Length);
            await stream.WriteAsync(ZeroPadding.AsMemory(0, chunk), ct).ConfigureAwait(false);
            padding -= chunk;
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CC009:Loop should check for cancellation", Justification = "Small loop.")]
    private static async ValueTask<StreamedCompressedBlock> CompressBlockStage(StreamedInputData inputBlock, CompressorOptions options, CancellationToken cancellationToken)
    {
        var compressors = options.Compressors;
        var tasks = new Task<byte[]>[compressors.Length];

        var best = await compressors[0].Compress(inputBlock, options, cancellationToken).ConfigureAwait(false);
        for (int i = 1; i < compressors.Length; i++)
        {
            var next = await compressors[i].Compress(inputBlock, options, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
            if (next.Memory.Length < best.Memory.Length)
            {
                best.Dispose();
                best = next;
            }
            else
            {
                next.Dispose();
            }
        }

        return new(best, inputBlock);
    }
}
