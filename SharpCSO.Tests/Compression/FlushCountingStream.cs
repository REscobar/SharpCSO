namespace SharpCSO.Tests.Compression;

internal sealed class FlushCountingStream : MemoryStream
{
    public int FlushCalls { get; private set; }
    public override void Flush() { FlushCalls++; base.Flush(); }
    public override Task FlushAsync(CancellationToken ct) { FlushCalls++; return base.FlushAsync(ct); }
}
