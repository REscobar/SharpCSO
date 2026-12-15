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

    private InputInfo info;

    private CsoZsoInput(Stream stream, long length, bool leaveOpen = false)
    {
        this.stream = stream;
        this.length = length;
        this.leaveOpen = leaveOpen;
    }

    public InputInfo Info => this.info;

    public async Task<ChannelReader<StreamedInputData>> GetChannelReaderAsync(InputOptions options, CancellationToken cancellationToken)
    {
        uint[] index = await ReadIndexAsync(this.stream, this.header, this.length, cancellationToken).ConfigureAwait(false);

        var shift = this.header.Align;
        var inputBlockSize = Convert.ToInt32(this.header.BlockSize);

        var sectorsChannel = Channel.CreateBounded<CompressedBlock>(new BoundedChannelOptions(Convert.ToInt32((double)options.BlockSize / inputBlockSize * options.RequestedCapacity))
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.Wait,
        });

        Task sectorTask = FillBlocksChannel(this.stream, index, sectorsChannel, this.header, cancellationToken);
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

                try
                {
                    while (await input.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        while (input.TryRead(out var chunk))
                        {
                            var owner = chunk.Data;
                            try
                            {
                                // Zero-copy fast path: chunk is already a full block.
                                if (filled == 0 && chunk.Length == blockSize)
                                {
                                    await output.Writer.WriteAsync(new(owner, blockSize), cancellationToken).ConfigureAwait(false);
                                    owner = null!;
                                    continue;
                                }

                                var src = owner.Memory.Slice(0, chunk.Length);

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
                        await output.Writer.WriteAsync(new(buffer, filled), cancellationToken).ConfigureAwait(false);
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

    public static async Task<CsoZsoInput> CreateAsync(Stream stream, long length, bool leaveOpen = false, CancellationToken cancellationToken = default)
    {
        var res = new CsoZsoInput(stream, length, leaveOpen);

        await res.InitAsync(length, cancellationToken).ConfigureAwait(false);

        return res;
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
        this.info = new InputInfo(this.header.Magic == 0x4F534943 ? "CISO" : "ZISO", true, fileLength, (long)this.header.TotalBytes);
    }
}
