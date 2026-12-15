// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

using System.Buffers;
using System.Threading.Channels;
using SharpCSO.Input;

internal static class ChannelExtensions
{
    /// <summary>
    /// Re-chunks the byte arrays read from <paramref name="input"/> into blocks of exactly
    /// <paramref name="blockSize"/> bytes. Only the final block may be shorter.
    /// </summary>
    /// <param name="input">The channel to rechunk.</param>
    /// <param name="blockSize">The size of the output chunks.</param>
    /// <param name="capacity">The interim capacity of the output channel.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A channel of byte arrays read from <paramref name="input"/> chunked into blocks of exactly <paramref name="blockSize"/> bytes. Only the final block may be shorter.</returns>
    internal static ChannelReader<StreamedInputData> ToBlocks(
        this ChannelReader<byte[]> input,
        int blockSize,
        int capacity,
        bool isInputRented = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(blockSize, 0);

        // Bounded with capacity 1 so we apply backpressure to the producer.
        var output = Channel.CreateBounded<StreamedInputData>(new BoundedChannelOptions(capacity)
        {
            SingleWriter = true,
        });

        _ = Task.Run(
            async () =>
            {
                try
                {
                    var buffer = MemoryPool<byte>.Shared.Rent(blockSize);
                    var filled = 0;
                    int index = 0;
                    long bytesProcessed = 0;

                    await foreach (var chunk in input.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                    {
                        var offset = 0;
                        while (offset < chunk.Length)
                        {
                            var count = Math.Min(blockSize - filled, chunk.Length - offset);

                            chunk.AsSpan(offset, count).CopyTo(buffer.Memory.Span.Slice(filled));
                            filled += count;
                            offset += count;

                            if (filled == blockSize)
                            {
                                bytesProcessed += blockSize;
                                await output.Writer.WriteAsync(new(buffer, blockSize), cancellationToken).ConfigureAwait(false);
                                index++;
                                buffer = MemoryPool<byte>.Shared.Rent(blockSize);
                                filled = 0;
                            }
                        }

                        if (isInputRented)
                        {
                            ArrayPool<byte>.Shared.Return(chunk);
                        }
                    }

                    // Flush the remainder as a shorter final block.
                    if (filled > 0)
                    {
                        bytesProcessed += blockSize;
                        await output.Writer.WriteAsync(new(buffer, filled), cancellationToken).ConfigureAwait(false);
                    }

                    output.Writer.TryComplete();
                }
                catch (Exception ex)
                {
                    output.Writer.TryComplete(ex);
                }
            },
            CancellationToken.None);

        return output.Reader;
    }
}
