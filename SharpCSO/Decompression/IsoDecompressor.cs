// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Decompression;

using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using ManagedCompressions.Lz4;
using static SharpCSO.Constants;

/// <summary>
/// Decompresses CSO (deflate) and ZSO (LZ4) compressed ISO images back into raw ISO data.
/// </summary>
/// <remarks>
/// Blocks are read sequentially from the input, decompressed in parallel, and written to the
/// output in their original order. Memory use is bounded by an internal channel (worker count * 2 pending
/// blocks) and the worker count configured in <see cref="DecompressionOptions"/>.
/// </remarks>
public static class IsoDecompressor
{
    private static readonly TimeSpan ReportInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Reads the CSO/ZSO from <paramref name="input"/> and writes the
    /// decompressed ISO image to <paramref name="output"/>.
    /// </summary>
    /// <param name="input">
    /// A readable, forward only, stream positioned at the start of a CSO or ZSO file. It is read forward only
    /// and is not disposed or rewound by this method.
    /// </param>
    /// <param name="inputLength">
    /// Total length in bytes of the input stream.
    /// </param>
    /// <param name="output">A writable stream that receives the decompressed data. It is not disposed.</param>
    /// <param name="options">
    /// Decompression settings. <see cref="DecompressionOptions.WorkerCount"/> controls the number
    /// of parallel decompression workers; when <see langword="null"/>,
    /// <see cref="Environment.ProcessorCount"/> is used.
    /// </param>
    /// <param name="progress">
    /// Optional progress sink, reported once per block written. May be <see langword="null"/>.
    /// </param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task that completes when all blocks have been written to <paramref name="output"/>.</returns>
    /// <exception cref="ArgumentException">The header magic is neither CISO nor ZISO.</exception>
    /// <exception cref="InvalidDataException">
    /// The block size is zero, the alignment shift is greater than 31, or the index does not fit
    /// in the file or in memory.
    /// </exception>
    /// <exception cref="EndOfStreamException">The stream ends before the header or index is fully read.</exception>
    /// <exception cref="InvalidOperationException">
    /// A block has a negative length or the stream ends before a block is fully read.
    /// </exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    public static async Task<DecompressionSummary> DecompressAsync(Stream input, long inputLength, Stream output, DecompressionOptions? options = null, IProgress<DecompressionProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (options == null)
        {
            options = new DecompressionOptions();
        }

        if (options.WorkerCount <= 0)
        {
            throw new InvalidDataException($"Worker count {options.WorkerCount} must be higher than 0");
        }

        Stopwatch sw = Stopwatch.StartNew();
        var header = await ReadHeaderAsync(input, cancellationToken).ConfigureAwait(false);

        return await DecompressCoreAsync(input, inputLength, output, header, options, progress, sw, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Decompresses a CSO/ZSO stream whose header has already been read.
    /// </summary>
    /// <remarks>
    /// The pipeline has three stages:
    /// <list type="number">
    /// <item><description>A producer task reads each block sequentially from <paramref name="input"/> into a pooled buffer and writes it to a bounded channel (capacity worker count * 2).</description></item>
    /// <item><description>An ordered stage decompresses blocks in parallel (deflate for CISO, LZ4 for ZISO) while preserving block order.</description></item>
    /// <item><description>The calling task writes each decompressed block to <paramref name="output"/> and reports progress.</description></item>
    /// </list>
    /// The input stream must be positioned at the start of the block index, that is, immediately after the 24-byte header.
    /// Pooled buffers are returned to <see cref="ArrayPool{T}.Shared"/> once each block has been consumed.
    /// </remarks>
    /// <param name="input">Readable stream positioned at the start of the block index.</param>
    /// <param name="inputLength">Total length of the compressed stream in bytes, used to validate the index size.</param>
    /// <param name="output">Writable stream that receives the decompressed data.</param>
    /// <param name="header">The header previously parsed by <see cref="ReadHeaderAsync"/>.</param>
    /// <param name="options">Decompression settings; <c>WorkerCount</c> defaults to <see cref="Environment.ProcessorCount"/>.</param>
    /// <param name="progress">Optional progress sink, reported every 100ms.</param>
    /// <param name="stopwatch">Used to measure total decompression time.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task that completes when all blocks have been written to <paramref name="output"/>.</returns>
    /// <exception cref="ArgumentException">The header magic is neither CISO nor ZISO.</exception>
    /// <exception cref="InvalidDataException">The block size is zero, the alignment shift exceeds 31, or the index is invalid.</exception>
    /// <exception cref="InvalidOperationException">A block has a negative length or cannot be fully read from the input.</exception>
    internal static async Task<DecompressionSummary> DecompressCoreAsync(Stream input, long inputLength, Stream output, CsoHeader header, DecompressionOptions options, IProgress<DecompressionProgress>? progress, Stopwatch stopwatch, CancellationToken cancellationToken)
    {
        if (header.Magic != CisoMagic && header.Magic != ZisoMagic)
        {
            throw new ArgumentException("Input stream header does not correspont to CSO or ZSO");
        }

        if (header.BlockSize == 0)
        {
            throw new InvalidDataException("Block size is zero.");
        }

        if (header.Align > 31)
        {
            throw new InvalidDataException($"Index shift {header.Align} is out of range (0-31).");
        }

        var workerCount = options.WorkerCount ?? Environment.ProcessorCount;
        var lastReport = TimeSpan.Zero;

        uint[] index = await ReadIndexAsync(input, header, inputLength, cancellationToken).ConfigureAwait(false);

        var sectorsChannel = Channel.CreateBounded<CompressedBlock>(new BoundedChannelOptions(workerCount * 2)
        {
            SingleReader = true,
        });
        var shift = header.Align;
        var blockSize = Convert.ToInt32(header.BlockSize);
        using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task sectorTask = FillBlocksChannel(input, index, sectorsChannel, header, cancellationTokenSource.Token);

        ChannelReader<UncompressedBlock> decompressStage;

        if (header.Magic == CisoMagic)
        {
            decompressStage = ChannelUtilities.OrderedStage<CompressedBlock, UncompressedBlock>(sectorsChannel, DecompressDeflateAsync, workerCount, workerCount * 2, cancellationToken);
        }
        else
        {
            decompressStage = ChannelUtilities.OrderedStage<CompressedBlock, UncompressedBlock>(sectorsChannel, DecompressLz4Async, workerCount, workerCount * 2, cancellationToken);
        }

        uint count = 1;
        ulong longCount = 0UL;
        var totalBytes = header.TotalBytes;
        var uintBlockSize = header.BlockSize;
        var blocksStoredRaw = 0;

        try
        {
#pragma warning disable CC009 // Loop should check for cancellation
            await foreach (var item in decompressStage.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                var lengthToWrite = unchecked((int)Math.Min((ulong)item.Length, totalBytes - longCount));
                await output.WriteAsync(item.Data.Memory.Slice(0, lengthToWrite), cancellationToken).ConfigureAwait(false);
                item.Data.Dispose();
                count++;
                longCount += (ulong)item.Length;
                if (!item.WasCompressed)
                {
                    blocksStoredRaw++;
                }

                if (progress is not null && stopwatch.Elapsed - lastReport >= ReportInterval)
                {
                    lastReport = stopwatch.Elapsed;
                    progress?.Report(new DecompressionProgress(longCount, longCount, totalBytes, blocksStoredRaw, count, index.Length - 1, lastReport));
                }
            }

            progress?.Report(new DecompressionProgress(longCount, longCount, totalBytes, blocksStoredRaw, count, index.Length - 1, stopwatch.Elapsed));
        }
        finally
        {
            cancellationTokenSource.Cancel(false);
            await sectorTask.ConfigureAwait(false);
            try
            {
                while (decompressStage.TryRead(out var buffer))
                {
                    buffer.Data.Dispose();
                }
            }
            catch { }
#pragma warning restore CC009 // Loop should check for cancellation
        }

        var totalElapsed = stopwatch.Elapsed;

        return new DecompressionSummary
        {
            Format = (header.Magic == CisoMagic ? Compression.IsoCompressionFormat.CSO : Compression.IsoCompressionFormat.ZSO).ToString(),
            BlockCount = count,
            CompressedSize = inputLength,
            UncompressedSize = (long)totalBytes,
            Align = header.Align,
            Version = header.Version,
            TotalOperationDuration = totalElapsed,
        };
    }

    internal static Task FillBlocksChannel(Stream input, uint[] index, Channel<CompressedBlock> sectorsChannel, CsoHeader header, CancellationToken cancellationToken)
    {
        var shift = header.Align;
        var blockSize = Convert.ToInt32(header.BlockSize);
        return Task.Run(
            async () =>
            {
                try
                {
                    for (int i = 0; i < index.Length - 1; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var (buffer, length, isCompressed) = await ReadBlockAsync(input, index, shift, i, cancellationToken).ConfigureAwait(false);

                        try
                        {
                            await sectorsChannel.Writer.WriteAsync(new CompressedBlock(buffer, length, isCompressed, blockSize, i), cancellationToken).ConfigureAwait(false);
                        }
                        catch
                        {
                            if (buffer != null)
                            {
                                buffer.Dispose();
                            }

                            throw;
                        }
                    }

                    sectorsChannel.Writer.Complete();
                }
                catch (Exception ex)
                {
                    sectorsChannel.Writer.Complete(ex);
                }
            });
    }

    internal static async Task<(IMemoryOwner<byte> Buffer, int Length, bool IsCompressed)> ReadBlockAsync(Stream input, uint[] index, byte shift, int i, CancellationToken cancellationToken)
    {
        IMemoryOwner<byte>? buffer = null;
        try
        {
            ulong off = OffsetOf(index[i], shift);
            ulong next = OffsetOf(index[i + 1], shift);
            int len = next >= off ? Convert.ToInt32(next - off) : throw new InvalidOperationException($"Invalid block length for block index {i}");
            bool isCompressed = (index[i] & NotCompressedFlag) == 0;
            buffer = MemoryPool<byte>.Shared.Rent(len);

            var read = await ReadExactlyUpToAsync(input, buffer, len, cancellationToken).ConfigureAwait(false);

            if (read != len)
            {
                throw new InvalidOperationException("Could not read block from input stream");
            }

            var block = (buffer, len, isCompressed);
            return block;
        }
        catch
        {
            if (buffer != null)
            {
                buffer.Dispose();
            }

            throw;
        }
    }

    internal static (IMemoryOwner<byte> Buffer, int Length, bool IsCompressed) ReadBlock(Stream input, uint[] index, byte shift, int i)
    {
        IMemoryOwner<byte>? buffer = null;
        try
        {
            ulong off = OffsetOf(index[i], shift);
            ulong next = OffsetOf(index[i + 1], shift);
            int len = next >= off ? Convert.ToInt32(next - off) : throw new InvalidOperationException($"Invalid block length for block index {i}");
            bool isCompressed = (index[i] & NotCompressedFlag) == 0;
            buffer = MemoryPool<byte>.Shared.Rent(len);

            var read = ReadExactlyUpTo(input, buffer.Memory, len);

            if (read != len)
            {
                throw new InvalidOperationException("Could not read block from input stream");
            }

            var block = (buffer, len, isCompressed);
            return block;
        }
        catch
        {
            buffer?.Dispose();

            throw;
        }
    }

    /// <summary>
    /// Reads and parses the fixed 24-byte CSO/ZSO header from the current position of <paramref name="stream"/>.
    /// </summary>
    /// <param name="stream">Readable stream positioned at the start of the image.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The parsed <see cref="CsoHeader"/>.</returns>
    /// <exception cref="EndOfStreamException">The stream contains fewer than 24 bytes.</exception>
    internal static async Task<CsoHeader> ReadHeaderAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[24];

        await stream.ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);

        ReadOnlySpan<byte> span = buffer;

        return new CsoHeader
        {
            Magic = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(0, 4)),
            HeaderSize = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(4, 4)),
            TotalBytes = BinaryPrimitives.ReadUInt64LittleEndian(span.Slice(8, 8)),
            BlockSize = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(16, 4)),
            Version = span[20],
            Align = span[21],
            Reserved = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(22, 2)),
        };
    }

    internal static async Task<uint[]> ReadIndexAsync(
            Stream stream,
            CsoHeader header,
            long fileSize,
            CancellationToken cancellationToken)
    {
        ulong entries = (header.BlockSize == 0 ? 0 : (header.TotalBytes + header.BlockSize - 1) / header.BlockSize) + 1;
        ulong indexBytes = entries * 4;

        if ((ulong)header.HeaderSize + indexBytes > (ulong)fileSize)
        {
            throw new InvalidDataException($"Index needs {indexBytes:N0} bytes at offset {header.HeaderSize}, but the file is only {fileSize:N0} bytes.");
        }

        // Safe: indexBytes <= fileSize, but arrays are still limited to int.MaxValue bytes.
        if (indexBytes > int.MaxValue)
        {
            throw new InvalidDataException($"Index of {indexBytes:N0} bytes is too large to load into memory.");
        }

        byte[] buffer = new byte[(int)indexBytes];

        await stream.ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);

        var index = new uint[entries];
        ReadOnlySpan<uint> source = MemoryMarshal.Cast<byte, uint>(buffer.AsSpan());

        if (BitConverter.IsLittleEndian)
        {
            source.CopyTo(index);
        }
        else
        {
            for (int i = 0; i < index.Length; i++)
            {
                index[i] = BinaryPrimitives.ReverseEndianness(source[i]);
            }
        }

        var offestOfEnd = OffsetOf(index[^1], header.Align);

        if (offestOfEnd > (ulong)fileSize)
        {
            throw new InvalidDataException($"End offset {offestOfEnd:N0} is past the end of the file ({fileSize:N0} bytes). The file may be truncated.");
        }

        return index;
    }

    internal static ValueTask<UncompressedBlock> DecompressDeflateAsync(CompressedBlock compressedBlock, CancellationToken cancellationToken)
    {
        if (!compressedBlock.IsCompressed)
        {
            return ValueTask.FromResult(new UncompressedBlock(compressedBlock.CompressedData, compressedBlock.Length, false));
        }

        return InnerDecompressDeflateAsync(compressedBlock, cancellationToken);
    }

    internal static ValueTask<UncompressedBlock> DecompressLz4Async(CompressedBlock compressedBlock, CancellationToken cancellationToken)
    {
        if (!compressedBlock.IsCompressed)
        {
            return ValueTask.FromResult(new UncompressedBlock(compressedBlock.CompressedData, compressedBlock.Length, false));
        }

        IMemoryOwner<byte>? outputBuffer = null;
        try
        {
            outputBuffer = MemoryPool<byte>.Shared.Rent(compressedBlock.BlockSize);
            var succeeded = Lz4Padded.TryDecompress(compressedBlock.CompressedData.Memory.Span.Slice(0, compressedBlock.Length), outputBuffer.Memory.Span.Slice(0, compressedBlock.BlockSize));
            if (!succeeded)
            {
                throw new InvalidDataException($"Could not decompress Lz4 block at index {compressedBlock.BlockIndex}");
            }

            var result = outputBuffer;
            outputBuffer = null;
            return ValueTask.FromResult(new UncompressedBlock(result, compressedBlock.BlockSize));
        }
        finally
        {
            outputBuffer?.Dispose();
            compressedBlock.CompressedData.Dispose();
        }
    }

    internal static UncompressedBlock DecompressLz4(CompressedBlock compressedBlock)
    {
        if (!compressedBlock.IsCompressed)
        {
            return new(compressedBlock.CompressedData, compressedBlock.Length, false);
        }

        IMemoryOwner<byte>? outputBuffer = null;
        try
        {
            outputBuffer = MemoryPool<byte>.Shared.Rent(compressedBlock.BlockSize);
            var succeeded = Lz4Padded.TryDecompress(compressedBlock.CompressedData.Memory.Span.Slice(0, compressedBlock.Length), outputBuffer.Memory.Span.Slice(0, compressedBlock.BlockSize));
            if (!succeeded)
            {
                throw new InvalidDataException("Could not decompress Lz4 block");
            }

            var result = outputBuffer;
            outputBuffer = null;
            return new(result, compressedBlock.BlockSize);
        }
        finally
        {
            outputBuffer?.Dispose();

            compressedBlock.CompressedData.Dispose();
        }
    }

    internal static UncompressedBlock DecompressDeflate(CompressedBlock compressedBlock)
    {
        if (!compressedBlock.IsCompressed)
        {
            return new UncompressedBlock(compressedBlock.CompressedData, compressedBlock.Length, false);
        }

        IMemoryOwner<byte>? outputBuffer = null;

        try
        {
            using var inputStream = new MemoryOwnerStream(compressedBlock.CompressedData.Memory);

            using var deflate = new DeflateStream(inputStream, CompressionMode.Decompress);
            outputBuffer = MemoryPool<byte>.Shared.Rent(compressedBlock.BlockSize);
            deflate.ReadAtLeast(outputBuffer.Memory.Span, compressedBlock.BlockSize, true);
            var result = outputBuffer;
            outputBuffer = null;
            return new(result, compressedBlock.BlockSize);
        }
        finally
        {
            outputBuffer?.Dispose();
            compressedBlock.CompressedData.Dispose();
        }
    }

    private static async ValueTask<UncompressedBlock> InnerDecompressDeflateAsync(CompressedBlock compressedBlock, CancellationToken cancellationToken)
    {
        IMemoryOwner<byte>? outputBuffer = null;

        try
        {
            using var inputStream = new MemoryOwnerStream(compressedBlock.CompressedData, compressedBlock.Length);
            using var deflate = new DeflateStream(inputStream, CompressionMode.Decompress);
            outputBuffer = MemoryPool<byte>.Shared.Rent(compressedBlock.BlockSize);
            var read = await deflate.ReadAtLeastAsync(outputBuffer.Memory, compressedBlock.BlockSize, false, cancellationToken).ConfigureAwait(false);
            var result = outputBuffer;
            outputBuffer = null;
            return new(result, read);// compressedBlock.BlockSize);
        }
        finally
        {
            outputBuffer?.Dispose();
            compressedBlock.CompressedData.Dispose();
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CC009:Loop should check for cancellation", Justification = "Small loop.")]
    private static async Task<int> ReadExactlyUpToAsync(Stream stream, IMemoryOwner<byte> buffer, int count, CancellationToken cancellationToken)
    {
        int totalRead = 0;

        while (totalRead < count)
        {
            int read = await stream.ReadAsync(buffer.Memory.Slice(totalRead, count - totalRead), cancellationToken).ConfigureAwait(false);

            if (read == 0)
            {
                break;
            }

            totalRead += read;
        }

        return totalRead;
    }

    private static int ReadExactlyUpTo(Stream stream, Memory<byte> buffer, int count)
    {
        int totalRead = 0;

        while (totalRead < count)
        {
            int read = stream.Read(buffer.Span.Slice(totalRead, count - totalRead));

            if (read == 0)
            {
                break;
            }

            totalRead += read;
        }

        return totalRead;
    }

    private static ulong OffsetOf(uint entry, int shift) => (ulong)(entry & OffsetMask) << shift;

    internal readonly record struct UncompressedBlock(IMemoryOwner<byte> Data, int Length, bool WasCompressed = true);

    internal record CompressedBlock(IMemoryOwner<byte> CompressedData, int Length, bool IsCompressed, int BlockSize, int BlockIndex);

    /// <summary>
    /// See https://github.com/Evariops/ManagedCompressions/issues/93#issuecomment-7885525153
    /// </summary>
    private static class Lz4Padded
    {
        // Decodes a block whose content is exactly destination.Length bytes, from a source that may end with padding.
        public static bool TryDecompress(ReadOnlySpan<byte> source, Span<byte> destination)
        {
            if (Lz4Block.TryDecompress(source, destination, out int written) && written == destination.Length)
            {
                return true; // no padding
            }

            int length = BlockLength(source, destination.Length);
            return length >= 0 && Lz4Block.TryDecompress(source[..length], destination, out written) && written == destination.Length;
        }

        // Walks the sequences, copying nothing, until they add up to contentLength: the block's length, or -1.
        private static int BlockLength(ReadOnlySpan<byte> source, int contentLength)
        {
            int ip = 0;
            long op = 0;
            while (ip < source.Length)
            {
                int token = source[ip++];
                long literals = ReadLength(source, ref ip, token >> 4);
                if (literals < 0 || literals > source.Length - ip)
                {
                    return -1;
                }

                ip += (int)literals;
                op += literals;
                if (op == contentLength)
                {
                    return ip; // the last sequence: literals only
                }

                if (source.Length - ip < 2)
                {
                    return -1;
                }

                ip += 2; // the match's offset
                long match = ReadLength(source, ref ip, token & 15);
                if (match < 0 || (op += match + 4) >= contentLength)
                {
                    return -1;
                }
            }

            return -1;
        }

        private static long ReadLength(ReadOnlySpan<byte> source, ref int ip, int nibble)
        {
            long length = nibble;
            if (nibble < 15)
            {
                return length;
            }

            int b;
            do
            {
                if (ip >= source.Length)
                {
                    return -1;
                }

                length += b = source[ip++];
            }
            while (b == 255);
            return length;
        }
    }
}
