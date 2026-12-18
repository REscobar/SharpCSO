using System.Diagnostics.CodeAnalysis;
using SharpCSO.Input;


namespace SharpCSO.Tests.Input;

internal sealed class FakeSource(byte[] content) : IInputSource
{
    private int headerCalls, openCalls;

    public long? Length { get; set; } = content.Length;
    public string DisplayName => "fake";

    public int HeaderCalls => headerCalls;
    public int OpenCalls => openCalls;
    public int LastHeaderRequest { get; private set; }
    public List<TrackingStream> OpenedStreams { get; } = [];

    public ValueTask<long?> GetLengthAsync(CancellationToken ct) => ValueTask.FromResult(Length);

    public ValueTask<Stream> OpenReadAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref openCalls);
        var stream = new TrackingStream(content);
        lock (OpenedStreams) OpenedStreams.Add(stream);
        return ValueTask.FromResult<Stream>(stream);
    }

    public ValueTask<int> ReadHeaderAsync(Memory<byte> destination, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Interlocked.Increment(ref headerCalls);
        LastHeaderRequest = destination.Length;

        int n = Math.Min(content.Length, destination.Length);
        content.AsSpan(0, n).CopyTo(destination.Span);
        return ValueTask.FromResult(n);
    }

    public bool TryGetPath([NotNullWhen(true)] out string? path) { path = null; return false; }
}

internal sealed class UnknownLengthFakeSource(byte[] content) : IInputSource
{
    private int headerCalls, openCalls;

    public long? Length { get; set; } = null;
    public string DisplayName => "fake";

    public int HeaderCalls => headerCalls;
    public int OpenCalls => openCalls;
    public int LastHeaderRequest { get; private set; }
    public List<TrackingStream> OpenedStreams { get; } = [];

    public ValueTask<long?> GetLengthAsync(CancellationToken ct) => ValueTask.FromResult(Length);

    public ValueTask<Stream> OpenReadAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref openCalls);
        var stream = new TrackingStream(content);
        lock (OpenedStreams) OpenedStreams.Add(stream);
        return ValueTask.FromResult<Stream>(stream);
    }

    public ValueTask<int> ReadHeaderAsync(Memory<byte> destination, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Interlocked.Increment(ref headerCalls);
        LastHeaderRequest = destination.Length;

        int n = Math.Min(content.Length, destination.Length);
        content.AsSpan(0, n).CopyTo(destination.Span);
        return ValueTask.FromResult(n);
    }

    public bool TryGetPath([NotNullWhen(true)] out string? path) { path = null; return false; }
}
