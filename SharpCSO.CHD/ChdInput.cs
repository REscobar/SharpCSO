namespace SharpCSO.CHD;

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Channels;
using CHDSharp;
using CHDSharp.Encoder;
using SharpCSO.Input;

public class ChdInput : IInput
{
    private readonly ChdFile file;
    private readonly CancellationTokenSource objectDisposed = new CancellationTokenSource();
    private long length;
    private bool disposed = false;

    private InputInfo info;

    private ChdInput(ChdFile file)
    {
        this.file = file;
    }

    public InputInfo Info => this.info;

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

        var disposingToken = CancellationTokenSource.CreateLinkedTokenSource(this.objectDisposed.Token, cancellationToken);

        var inputChannel = GetChdChannel(this.file, options, disposingToken.Token);

        return Task.FromResult(this.ResizeBlocks(inputChannel, options.BlockSize, options.RequestedCapacity, disposingToken.Token));
    }

    public static async Task<ChdInput> CreateAsync(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var chdFileStream = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.Asynchronous | FileOptions.RandomAccess,
            BufferSize = Math.Max(1024 * 64 * Environment.ProcessorCount, 1024 * 256),
        });

        var result = ChdFile.Open(chdFileStream, false, out var file, cancellationToken);

        if (result != CHDSharp.Models.ChdError.Chderrnone || file == null)
        {
            await chdFileStream.DisposeAsync();
            throw new InvalidOperationException("The file cannot be opened");
        }

        var input = new ChdInput(file);
        try
        {
            await input.InitAsync(chdFileStream.Length, cancellationToken);

            return input;
        }
        catch
        {
            await input.DisposeAsync();
            throw;
        }
    }

    private async ValueTask DisposeAsyncCore()
    {
        if (this.disposed)
        {
            return;
        }

        await this.objectDisposed.CancelAsync().ConfigureAwait(false);
        await this.file.DisposeAsync().ConfigureAwait(false);

        this.disposed = true;
    }

    private void Dispose(bool disposing)
    {
        if (this.disposed)
        {
            return;
        }

        if (disposing)
        {
            this.objectDisposed.Cancel();
            this.file.Dispose();
        }

        this.disposed = true;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CC009:Loop should check for cancellation", Justification = "Hot path")]
    private ChannelReader<StreamedInputData> ResizeBlocks(ChannelReader<byte[]> input, int blockSize, int capacity, CancellationToken cancellationToken)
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
                            var owner = chunk;
                            var chunkSize = unchecked((int)Math.Min(chunk.Length, uncompressedLength - bytesSoFar));

                            // Zero-copy fast path: chunk is already a full block.
                            if (filled == 0 && chunkSize == blockSize)
                            {
                                bytesSoFar += chunkSize;
                                await output.Writer.WriteAsync(new(new ArrayOwner(owner), blockSize), cancellationToken).ConfigureAwait(false);
                                owner = null!;
                                continue;
                            }

                            var offset = 0;

                            bytesSoFar += chunkSize;
                            while (offset < chunkSize)
                            {
                                buffer ??= MemoryPool<byte>.Shared.Rent(blockSize);

                                var count = Math.Min(blockSize - filled, chunkSize - offset);
                                chunk.AsSpan(offset, count).CopyTo(buffer.Memory.Span.Slice(filled));
                                offset += count;
                                filled += count;

                                if (filled == blockSize)
                                {
                                    await output.Writer.WriteAsync(new(buffer, blockSize), cancellationToken).ConfigureAwait(false);
                                    buffer = null;
                                    filled = 0;
                                }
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

    private async Task InitAsync(long length, CancellationToken cancellationToken)
    {
        long isoLength = GetIsoLength(this.file);
        this.info = new InputInfo("CHD", true, length, isoLength);
        this.length = isoLength;
    }

    private static long GetIsoLength(ChdFile chdfile)
    {
        if (chdfile.IsDvd)
        {
            return Convert.ToInt64(chdfile.TotalBytes);
        }

        if (chdfile.IsCd && chdfile.Tracks?.Count == 1 && chdfile.Tracks[0].TrackType == CHDSharp.Models.ChdTrackType.Mode1)
        {
            return (long)chdfile.Tracks[0].Frames * chdfile.Tracks[0].DataSize;
        }

        throw new NotSupportedException("Chd format not supported");
    }

    private static ChannelReader<byte[]> GetChdChannel(ChdFile chdFile, InputOptions options, CancellationToken cancellationToken)
    {
        var workerCount = options.WorkerCount;

        if (chdFile.IsDvd)
        {
            var count = chdFile.HunkCount;
            var hunkSize = Convert.ToInt32(chdFile.HunkBytes);

            var source = FromEnumerable(UintRange(count), cancellationToken);
            var read = OrderedStage(source, (index, ct) => ReadDvd(index, hunkSize, chdFile, ct), workerCount, options.RequestedCapacity, cancellationToken);

            return read;
        }

        if (chdFile.IsCd && chdFile.Tracks?.Count == 1 && chdFile.Tracks[0].TrackType == CHDSharp.Models.ChdTrackType.Mode1)
        {
            var count = chdFile.HunkCount;
            var framesPerHunk = Convert.ToInt32(chdFile.HunkBytes / chdFile.UnitBytes);
            var frameSize = chdFile.Tracks[0].DataSize;
            var unitSize = Convert.ToInt32(chdFile.UnitBytes);

            var source = FromEnumerable(UintRange(count), cancellationToken);

            var read = OrderedStage(source, (index, ct) => ReadCd(index, Convert.ToInt32(chdFile.HunkBytes), frameSize, unitSize, framesPerHunk, chdFile, ct), workerCount, options.RequestedCapacity, cancellationToken);

            return read;
        }

        throw new NotSupportedException("Only dvd, 1 track cd");
    }

    private static ValueTask<byte[]> ReadDvd(uint index, int blockSize, ChdFile chdfile, CancellationToken ct)
    {
        var result = GC.AllocateUninitializedArray<byte>(blockSize);
        chdfile.ReadHunkConcurrent(index, result, ct);
        return ValueTask.FromResult(result);
    }

    private static ValueTask<byte[]> ReadCd(uint index, int blockSize, int frameSize, int unitSize, int framesPerHunk, ChdFile chdfile, CancellationToken ct)
    {
        // Every byte gets overwritten, so skip the zeroing
        var result = GC.AllocateUninitializedArray<byte>(frameSize * framesPerHunk);

        // No stride difference and sizes match: read straight into the result, no copy at all
        if (unitSize == frameSize && blockSize == result.Length)
        {
            chdfile.ReadHunkConcurrent(index, result, ct);
            return ValueTask.FromResult(result);
        }

        var buffer = ArrayPool<byte>.Shared.Rent(blockSize);
        try
        {
            chdfile.ReadHunkConcurrent(index, buffer, ct);

            ReadOnlySpan<byte> src = buffer;
            Span<byte> dst = result;

            for (int i = 0; i < framesPerHunk; i++)
            {
                src.Slice(i * unitSize, frameSize).CopyTo(dst.Slice(i * frameSize));
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return ValueTask.FromResult(result);
    }

    private static IEnumerable<T> UintRange<T>(T count)
        where T : INumber<T>
    {
        for (T i = T.Zero; i < count; i++)
        {
            yield return i;
        }
    }

    private static ChannelReader<T> FromEnumerable<T>(IEnumerable<T> source, CancellationToken ct = default)
    {
        var ch = Channel.CreateBounded<T>(10);
        _ = Task.Run(
            async () =>
            {
                try
                {
                    ct.ThrowIfCancellationRequested();
                    foreach (var item in source)
                    {
                        await ch.Writer.WriteAsync(item, ct);
                    }

                    ch.Writer.Complete();
                }
                catch (Exception ex)
                {
                    ch.Writer.Complete(ex);
                }
            });
        return ch.Reader;
    }

    private static ChannelReader<TOut> OrderedStage<TIn, TOut>(
        ChannelReader<TIn> input,
        Func<TIn, CancellationToken, ValueTask<TOut>> map,
        int workers,
        int capacity,
        CancellationToken ct)
    {
        var ins = new Channel<TIn>[workers];
        var outs = new Channel<TOut>[workers];
        var channelOptions = new BoundedChannelOptions(capacity)
        {
            SingleWriter = true,
            SingleReader = true,
            FullMode = BoundedChannelFullMode.Wait,
            AllowSynchronousContinuations = false,
        };

        for (int i = 0; i < workers; i++)
        {
            ins[i] = Channel.CreateBounded<TIn>(channelOptions);
            outs[i] = Channel.CreateBounded<TOut>(channelOptions);
        }

        var result = Channel.CreateBounded<TOut>(channelOptions);

        // Dispatcher: item k -> worker k % workers
        _ = Task.Run(
            async () =>
            {
                try
                {
                    long k = 0;
                    await foreach (var item in input.ReadAllAsync(ct))
                    {
                        await ins[k++ % workers].Writer.WriteAsync(item, ct);
                    }

                    foreach (var c in ins)
                    {
                        c.Writer.Complete();
                    }
                }
                catch (Exception ex)
                {
                    foreach (var c in ins)
                    {
                        c.Writer.Complete(ex);
                    }
                }
            });

        // Workers: each processes its own lane sequentially
        for (int w = 0; w < workers; w++)
        {
            int lane = w;
            _ = Task.Run(
                async () =>
                {
                    try
                    {
                        await foreach (var item in ins[lane].Reader.ReadAllAsync(ct))
                        {
                            await outs[lane].Writer.WriteAsync(await map(item, ct), ct);
                        }

                        outs[lane].Writer.Complete();
                    }
                    catch (Exception ex)
                    {
                        outs[lane].Writer.Complete(ex);
                    }
                });
        }

        // Merger: read lanes in the same round-robin order
        _ = Task.Run(
            async () =>
            {
                try
                {
                    long k = 0;
                    while (true)
                    {
                        var reader = outs[k++ % workers].Reader;

                        // false => this lane is finished, so item k doesn't exist => all done
                        if (!await reader.WaitToReadAsync(ct))
                        {
                            break;
                        }

                        await result.Writer.WriteAsync(await reader.ReadAsync(ct), ct);
                    }

                    result.Writer.Complete();
                }
                catch (Exception ex)
                {
                    result.Writer.Complete(ex);
                }
            });

        return result.Reader;
    }

    internal sealed class ArrayOwner : IMemoryOwner<byte>
    {
        private byte[]? array;

        public ArrayOwner(byte[] array) => this.array = array ?? throw new ArgumentNullException(nameof(array));

        /// <inheritdoc/>
        public Memory<byte> Memory
        {
            get
            {
                byte[]? array = this.array;
                ObjectDisposedException.ThrowIf(array is null, this);
                return array;
            }
        }

        // Nothing to return to a pool. Dropping the reference lets the GC reclaim it.

        /// <inheritdoc/>
        public void Dispose() => this.array = null;
    }
}
