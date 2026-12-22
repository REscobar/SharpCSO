namespace SharpCSO.Tests.Checksums;

using System.Collections.Concurrent;
using System.Threading.Channels;
using SharpCSO.Input;

// <summary>Controllable IInput. Honours the channel contract and tracks buffer ownership.</summary>
internal sealed class FakeInput : IInput
{
    private readonly byte[]? content;                 // null = generated zeros (cheap for huge "files")
    private readonly long length;
    private int getReaderCalls, disposeCalls;

    public FakeInput(byte[]? content, long length)
    {
        this.content = content;
        this.length = length;
        Info = new InputInfo("FAKE", false, length, length);          // ADAPT to InputInfo's constructor
    }

    public InputInfo Info { get; }

    public TimeSpan InitialDelay { get; init; }
    public TimeSpan DelayPerBlock { get; init; }
    public int Padding { get; init; }                           // garbage bytes after Length in each rented buffer
    public int FailAfterBlocks { get; init; } = -1;
    public Exception? Failure { get; init; }

    public int GetReaderCalls => getReaderCalls;
    public int DisposeCalls => disposeCalls;
    public InputOptions? ReceivedOptions { get; private set; }
    public ConcurrentQueue<TrackingMemoryOwner> Owners { get; } = new();
    public bool ProducerSawCancellation { get; private set; }
    public Task ProducerCompleted { get; private set; } = Task.CompletedTask;

    public static FakeInput Of(byte[] content) => new(content, content.Length);
    public static FakeInput Zeros(long length) => new(null, length);

    public Task<ChannelReader<StreamedInputData>> GetChannelReaderAsync(InputOptions options, CancellationToken ct)
    {
        Interlocked.Increment(ref getReaderCalls);
        ReceivedOptions = options;

        var channel = Channel.CreateBounded<StreamedInputData>(options.RequestedCapacity);
        ProducerCompleted = Task.Run(() => ProduceAsync(channel.Writer, options, ct), CancellationToken.None);
        return Task.FromResult(channel.Reader);
    }

    private async Task ProduceAsync(ChannelWriter<StreamedInputData> writer, InputOptions options, CancellationToken ct)
    {
        try
        {
            if (InitialDelay > TimeSpan.Zero) await Task.Delay(InitialDelay, ct);

            long offset = 0;
            int index = 0;

            while (offset < length)
            {
                ct.ThrowIfCancellationRequested();

                if (FailAfterBlocks >= 0 && index == FailAfterBlocks)
                    throw Failure ?? new InvalidOperationException("Injected input failure.");

                int data = (int)Math.Min(options.BlockSize, length - offset);
                var owner = new TrackingMemoryOwner(options.BlockSize, Padding);   // zero-filled, so the tail of the last block is already the required padding
                Owners.Enqueue(owner);

                if (content is not null)
                    content.AsSpan((int)offset, data).CopyTo(owner.Memory.Span);

                if (DelayPerBlock > TimeSpan.Zero) await Task.Delay(DelayPerBlock, ct);

                try { await writer.WriteAsync(new StreamedInputData(owner, options.BlockSize), ct); }   // always a full block
                catch { owner.Dispose(); throw; }

                offset += data;
                index++;
            }

            writer.TryComplete();
        }
        catch (OperationCanceledException ex) when (ct.IsCancellationRequested)
        {
            ProducerSawCancellation = true;
            writer.TryComplete(ex);
        }
        catch (Exception ex)
        {
            writer.TryComplete(ex);
        }
    }

    public void Dispose() => Interlocked.Increment(ref disposeCalls);

    public ValueTask DisposeAsync()
    {
        Interlocked.Increment(ref disposeCalls);
        return ValueTask.CompletedTask;
    }
}
