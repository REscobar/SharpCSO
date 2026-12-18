namespace SharpCSO.Tests.Input;

using SharpCSO.Input;

public sealed class NonSeekableInputSourceTests : InputSourceContractTests
{
    protected override bool AllowsMultipleOpens => false;
    protected override bool ExpectsLength => false;

    // maxChunk = 3 forces short reads, so header capture must loop until it has enough bytes.
    protected override IInputSource CreateSource(byte[] content)
        => new NonSeekableInputSource(new ForwardOnlyStream(new MemoryStream(content), maxChunk: 3), "stdin");

    [Fact]
    public async Task ReadHeaderAsync_AfterOpen_Throws()
    {
        var source = CreateSource(MakeContent(64));
        var ct = TestContext.Current.CancellationToken;

        await using var _ = await source.OpenReadAsync(ct);

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await source.ReadHeaderAsync(new byte[8], ct));
    }

    [Fact]
    public async Task OpenReadAsync_WithoutPeek_StillDeliversFullContent()
    {
        var content = MakeContent(500);
        await using var stream = await CreateSource(content).OpenReadAsync(TestContext.Current.CancellationToken);

        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms, TestContext.Current.CancellationToken);
        Assert.Equal(content, ms.ToArray());
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task DisposingOpenedStream_HonoursLeaveOpen(bool leaveOpen, bool expectDisposed)
    {
        var inner = new ForwardOnlyStream(new MemoryStream(MakeContent(32)));
        var source = new NonSeekableInputSource(inner, "stdin", leaveOpen);

        var stream = await source.OpenReadAsync(TestContext.Current.CancellationToken);
        await stream.DisposeAsync();

        Assert.Equal(expectDisposed, inner.WasDisposed);
    }
}
