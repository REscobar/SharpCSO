using Moq;
using SharpCSO.Input;


namespace SharpCSO.Tests.Input;

internal sealed class TrackingStream(byte[] content) : MemoryStream(content)
{
    public bool WasDisposed { get; private set; }

    protected override void Dispose(bool disposing)
    {
        WasDisposed = true;
        base.Dispose(disposing);
    }

    public override ValueTask DisposeAsync()
    {
        WasDisposed = true;
        return base.DisposeAsync();
    }
}

/// <summary>Async-only, non-seekable wrapper. maxChunk forces short reads, like a pipe or socket.</summary>
internal sealed class ForwardOnlyStream(Stream inner, int maxChunk = int.MaxValue) : Stream
{
    public bool WasDisposed { get; private set; }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        => inner.ReadAsync(buffer[..Math.Min(buffer.Length, maxChunk)], ct);

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct)
        => ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        WasDisposed = true;
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class FakeFormat : IInputFormat
{
    private readonly Func<byte[], bool> match;
    private readonly bool canOpen;
    private int isMatchCalls, canOpenCalls, openCalls;

    public FakeFormat(string name, int headerSize = 4, Func<byte[], bool>? match = null, bool canOpen = true, IInput? result = null)
    {
        Name = name;
        HeaderSize = headerSize;
        this.match = match ?? (_ => true);
        this.canOpen = canOpen;
        Result = result ?? Mock.Of<IInput>();
    }

    public static Func<byte[], bool> FirstByte(byte value) => h => h.Length > 0 && h[0] == value;

    public string Name { get; }
    public int HeaderSize { get; }
    public IInput Result { get; }

    public int IsMatchCalls => isMatchCalls;
    public int CanOpenCalls => canOpenCalls;
    public int OpenCalls => openCalls;
    public byte[]? LastHeader { get; private set; }
    public IInputSource? LastOpenSource { get; private set; }
    public CancellationToken LastOpenToken { get; private set; }
    public Func<IInputSource, CancellationToken, ValueTask<IInput>>? OpenBehavior { get; set; }

    public bool IsMatch(ReadOnlySpan<byte> header)
    {
        Interlocked.Increment(ref isMatchCalls);
        var headerBytes = header.ToArray();
        LastHeader = headerBytes;
        return match(headerBytes);
    }

    public Task<bool> CanOpenAsync(IInputSource source, CancellationToken ct)
    {
        Interlocked.Increment(ref canOpenCalls);
        return Task.FromResult(canOpen);
    }

    public ValueTask<IInput> OpenAsync(IInputSource source, CancellationToken ct)
    {
        Interlocked.Increment(ref openCalls);
        LastOpenSource = source;
        LastOpenToken = ct;
        return OpenBehavior is null ? ValueTask.FromResult(Result) : OpenBehavior(source, ct);
    }
}
