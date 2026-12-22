// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Reflection.Metadata;
using System.Text;
using System.Threading.Channels;
using SharpCSO.Compression;
using SharpCSO.Decompression;
using static SharpCSO.Constants;
using static SharpCSO.Decompression.IsoDecompressor;

public sealed class CsoZsoInput : IInput
{
    private readonly Stream stream;
    private readonly long length;
    private readonly bool leaveOpen;
    private CsoHeader header;
    private bool disposed = false;
    private uint[] index;
    private InputInfo info;

    private CsoZsoInput(Stream stream, long length, bool leaveOpen = false)
    {
        this.stream = stream;
        this.length = length;
        this.leaveOpen = leaveOpen;
    }

    /// <inheritdoc/>
    public InputInfo Info => this.info;

    public static async Task<CsoZsoInput> CreateAsync(Stream stream, long length, bool leaveOpen = false, CancellationToken cancellationToken = default)
    {
        var res = new CsoZsoInput(stream, length, leaveOpen);

        await res.InitAsync(length, cancellationToken).ConfigureAwait(false);

        return res;
    }

    /// <inheritdoc/>
    public async Task<ChannelReader<StreamedInputData>> GetChannelReaderAsync(InputOptions options, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);
        ArgumentNullException.ThrowIfNull(options);
        if (options.BlockSize < 2048)
        {
            throw new ArgumentException($"Block size value {options.BlockSize} is below minimun of 2048", nameof(options));
        }

        if (options.WorkerCount < 1)
        {
            throw new ArgumentException($"Worker count value {options.WorkerCount} is not higher than 1", nameof(options));
        }

        if (options.RequestedCapacity < 1)
        {
            throw new ArgumentException($"Requested capacity value {options.WorkerCount} is not higher than 1", nameof(options));
        }

        var shift = this.header.Align;
        var inputBlockSize = Convert.ToInt32(this.header.BlockSize);

        var sectorsChannel = Channel.CreateBounded<CompressedBlock>(new BoundedChannelOptions(Convert.ToInt32((double)options.BlockSize / inputBlockSize * options.RequestedCapacity))
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.Wait,
        });

        Task sectorTask = FillBlocksChannel(this.stream, this.index, sectorsChannel, this.header, cancellationToken);
        ChannelReader<UncompressedBlock> decompressStage;
        if (this.header.Magic == CisoMagic)
        {
            decompressStage = ChannelUtilities.OrderedStage<CompressedBlock, UncompressedBlock>(sectorsChannel, DecompressDeflateAsync, options.WorkerCount, options.RequestedCapacity, cancellationToken);
        }
        else
        {
            decompressStage = ChannelUtilities.OrderedStage<CompressedBlock, UncompressedBlock>(sectorsChannel, DecompressLz4Async, options.WorkerCount, options.RequestedCapacity, cancellationToken);
        }

        return this.ResizeBlocks(decompressStage, options.BlockSize, options.RequestedCapacity, cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await this.DisposeAsyncCore().ConfigureAwait(false);
        this.Dispose(disposing: false);   // release unmanaged resources only
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        this.Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CC009:Loop should check for cancellation", Justification = "Hot path")]
    private ChannelReader<StreamedInputData> ResizeBlocks(ChannelReader<UncompressedBlock> input, int blockSize, int capacity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(blockSize, 0);

        var output = Channel.CreateBounded<StreamedInputData>(new BoundedChannelOptions(capacity)
        {
            SingleWriter = true,
            SingleReader = true,
            FullMode = BoundedChannelFullMode.Wait,
        });

        _ = Task.Run(
            async () =>
            {
                IMemoryOwner<byte>? buffer = null;
                var filled = 0;
                var bytesSoFar = 0L;
                var uncompressedLength = this.info.UncompressedLength;
                try
                {
                    while (await input.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        while (input.TryRead(out var chunk))
                        {
                            var owner = chunk.Data;
                            try
                            {
                                var chunkSize = unchecked((int)Math.Min(chunk.Length, uncompressedLength - bytesSoFar));

                                // Zero-copy fast path: chunk is already a full block.
                                if (filled == 0 && chunkSize == blockSize)
                                {
                                    bytesSoFar += chunkSize;
                                    await output.Writer.WriteAsync(new(owner, chunkSize), cancellationToken).ConfigureAwait(false);
                                    owner = null!;
                                    continue;
                                }

                                var src = owner.Memory.Slice(0, chunkSize);
                                bytesSoFar += chunkSize;

                                while (!src.IsEmpty)
                                {
                                    buffer ??= MemoryPool<byte>.Shared.Rent(blockSize);

                                    var count = Math.Min(blockSize - filled, src.Length);
                                    src.Slice(0, count).CopyTo(buffer.Memory.Slice(filled));
                                    src = src.Slice(count);
                                    filled += count;

                                    if (filled == blockSize)
                                    {
                                        await output.Writer.WriteAsync(new(buffer, blockSize), cancellationToken).ConfigureAwait(false);
                                        buffer = null;
                                        filled = 0;
                                    }
                                }
                            }
                            finally
                            {
                                owner?.Dispose();
                            }
                        }
                    }

                    if (filled > 0 && buffer is not null)
                    {
                        buffer.Memory.Span[filled..blockSize].Clear();
                        await output.Writer.WriteAsync(new(buffer, blockSize), cancellationToken).ConfigureAwait(false);
                        buffer = null;
                    }

                    output.Writer.TryComplete();
                }
                catch (Exception ex)
                {
                    buffer?.Dispose();
                    output.Writer.TryComplete(ex);
                }
            },
            CancellationToken.None);

        return output.Reader;
    }

    private async ValueTask DisposeAsyncCore()
    {
        if (this.disposed)
        {
            return;
        }

        if (this.leaveOpen == false)
        {
            await this.stream.DisposeAsync().ConfigureAwait(false);
        }
    }

    private void Dispose(bool disposing)
    {
        if (this.disposed)
        {
            return;
        }

        if (disposing && this.leaveOpen == false)
        {
            this.stream.Dispose();
        }

        this.disposed = true;
    }

    private async Task InitAsync(long fileLength, CancellationToken cancellationToken)
    {
        this.header = await ReadHeaderAsync(this.stream, cancellationToken).ConfigureAwait(false);
        if (this.header.Magic != CisoMagic && this.header.Magic != ZisoMagic)
        {
            throw new InvalidDataException($"Stream data has unknown magic value of {this.header.Magic}.");
        }

        if (
           this.header.Version > 1 ||
           this.header.HeaderSize > 24 ||
           this.header.Align > 31 ||
           this.header.TotalBytes > long.MaxValue ||
           this.header.TotalBytes % IsoSectorSize != 0 ||
           this.header.BlockSize == 0 ||
           this.header.BlockSize > MaxBlockSize ||
           this.header.BlockSize % IsoSectorSize != 0)
        {
            throw new InvalidDataException($"Stream data has invalid header data");
        }

        var blockCount = (long)((this.header.TotalBytes + this.header.BlockSize - 1) / this.header.BlockSize);

        if (blockCount >= fileLength / 4 || blockCount > int.MaxValue - 1)
        {
            throw new InvalidDataException($"Stream has invalid length");
        }

        int indexBytesSize = checked((int)(blockCount + 1) * 4);
        if (this.header.HeaderSize + indexBytesSize > fileLength)
        {
            throw new InvalidDataException($"Stream has invalid length");
        }

        this.index = await ReadIndexAsync(this.stream, this.header, fileLength, cancellationToken).ConfigureAwait(false);

        this.info = new InputInfo(this.header.Magic == 0x4F534943 ? "CISO" : "ZISO", true, fileLength, (long)this.header.TotalBytes);
    }
}
