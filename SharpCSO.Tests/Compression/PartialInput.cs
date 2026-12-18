using System.Threading.Channels;
using SharpCSO.Input;
using SharpCSO.Tests.Checksums;


namespace SharpCSO.Tests.Compression;

/// <summary>Declares a huge image but only delivers the first bytes; lets alignment logic run without gigabytes of data.</summary>
internal sealed class PartialInput(long declaredLength, byte[] firstBytes) : IInput
{
    public InputInfo Info { get; } = new("PARTIAL", false, declaredLength, declaredLength);

    public Task<ChannelReader<StreamedInputData>> GetChannelReaderAsync(InputOptions options, CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<StreamedInputData>();
        for (int offset = 0; offset < firstBytes.Length; offset += options.BlockSize)
        {
            int size = Math.Min(options.BlockSize, firstBytes.Length - offset);
            var owner = new TrackingMemoryOwner(size, 0);
            firstBytes.AsSpan(offset, size).CopyTo(owner.Memory.Span);
            channel.Writer.TryWrite(new StreamedInputData(owner, size));
        }

        channel.Writer.Complete();
        return Task.FromResult(channel.Reader);
    }

    public void Dispose() { }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
