namespace SharpCSO.Tests.Compression;

internal sealed class ForwardOnlyOutput : Stream
{
    private readonly MemoryStream sink = new();
    public byte[] Written => sink.ToArray();
    public int FlushCalls { get; private set; }

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() => FlushCalls++;
    public override Task FlushAsync(CancellationToken ct) { FlushCalls++; return Task.CompletedTask; }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => sink.Write(buffer, offset, count);
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default) { sink.Write(buffer.Span); return ValueTask.CompletedTask; }
}
