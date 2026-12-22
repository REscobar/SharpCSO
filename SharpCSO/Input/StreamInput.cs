// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

using System;
using System.Buffers;
using System.Drawing;
using System.Threading.Channels;

public class StreamInput : IInput
{
    private readonly Stream inputStream;
    private readonly bool leaveOpen;
    private readonly long length;
    private bool disposed;
    private InputInfo info;

    public StreamInput(Stream inputStream, long inputLength, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(inputStream);

        if (inputLength % 2048 != 0)
        {
            throw new ArgumentException("The input length must be a factor of 2048", nameof(inputLength));
        }

        if (!inputStream.CanRead)
        {
            throw new ArgumentException("Input stream must be readable.", nameof(inputStream));
        }

        this.inputStream = inputStream;
        this.length = inputLength;
        this.leaveOpen = leaveOpen;

        this.info = new InputInfo("ISO", false, inputLength, inputLength);
    }

    /// <inheritdoc/>
    public InputInfo Info => this.info;

    /// <inheritdoc/>
    public Task<ChannelReader<StreamedInputData>> GetChannelReaderAsync(InputOptions options, CancellationToken cancellationToken)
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

        int totalBlocks = checked((int)((this.length + options.BlockSize - 1) / options.BlockSize));
        Channel<StreamedInputData> blocksChannel = Channel.CreateBounded<StreamedInputData>(new BoundedChannelOptions(options.RequestedCapacity)
        {
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.Wait,
        });

        _ = Task.Run(
            async () =>
            {
                try
                {
                    long totalRead = 0;
                    for (int block = 0; block < totalBlocks; block++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        IMemoryOwner<byte> sectorBuffer = MemoryPool<byte>.Shared.Rent(options.BlockSize);
                        try
                        {
                            int bytesRead = await ReadExactlyUpToAsync(
                                    this.inputStream,
                                    sectorBuffer.Memory,
                                    options.BlockSize,
                                    cancellationToken).ConfigureAwait(false);

                            if (bytesRead == 0)
                            {
                                break;
                            }

                            if (bytesRead != options.BlockSize)
                            {
                                sectorBuffer.Memory[bytesRead..options.BlockSize].Span.Clear();
                            }

                            totalRead += bytesRead;
                            await blocksChannel.Writer.WriteAsync(new(sectorBuffer, options.BlockSize), cancellationToken).ConfigureAwait(false);
                        }
                        catch
                        {
                            sectorBuffer.Dispose();
                            throw;
                        }
                    }

                    if (totalRead % 2048 != 0)
                    {
                        throw new InvalidOperationException($"The stream length must be a factor of 2048, actual length was {totalRead}");
                    }

                    if (totalRead < this.info.UncompressedLength)
                    {
                        throw new InvalidOperationException($"The stream is truncated, actual length was {totalRead}");
                    }

                    blocksChannel.Writer.Complete();
                }
                catch (Exception ex)
                {
                    blocksChannel.Writer.Complete(ex);
                }
            });

        return Task.FromResult(blocksChannel.Reader);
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

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CC009:Loop should check for cancellation", Justification = "Small loop.")]
    private static async Task<int> ReadExactlyUpToAsync(
        Stream stream,
        Memory<byte> buffer,
        int count,
        CancellationToken cancellationToken)
    {
        int totalRead = 0;

        while (totalRead < count)
        {
            int read =
                await stream
                .ReadAsync(buffer[totalRead..count], cancellationToken)
                .ConfigureAwait(false);

            if (read == 0)
            {
                break;
            }

            totalRead += read;
        }

        return totalRead;
    }

    private async ValueTask DisposeAsyncCore()
    {
        if (this.disposed)
        {
            return;
        }

        if (this.leaveOpen == false)
        {
            await this.inputStream.DisposeAsync().ConfigureAwait(false);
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
            this.inputStream?.Dispose();
        }

        this.disposed = true;
    }
}
