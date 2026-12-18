namespace SharpCSO.Tests.Files;

using SharpCSO.Files;
using Xunit;

public abstract class CsoStreamContractTests : CsoTestBase
{
    protected abstract bool ExpectsSeek { get; }
    protected abstract Task<CsoStream> OpenStreamAsync(CsoFile cso, bool leaveOpen);

    private async Task<(CsoImage Image, string Location, CsoFile Cso, CsoStream Stream)> SetupAsync(
        string magic = "CISO", int blockSize = 4096, bool leaveOpen = true, int sectors = Sectors)
    {
        var image = Image(magic, blockSize, sectors: sectors);
        var (cso, path) = await OpenWithPathAsync(image);
        var stream = await OpenStreamAsync(cso, leaveOpen);
        Own(stream);
        return (image, path, cso, stream);
    }

    // ---- Capabilities -----------------------------------------------------

    [Fact]
    public async Task Capabilities_AreReadOnly_AndSeekMatchesTheImplementation()
    {
        var (_, _, _, stream) = await SetupAsync();

        Assert.True(stream.CanRead);
        Assert.False(stream.CanWrite);
        Assert.Equal(ExpectsSeek, stream.CanSeek);
    }

    [Fact]
    public async Task WriteAndSetLength_AreNotSupported()
    {
        var (_, _, _, stream) = await SetupAsync();

        Assert.Throws<NotSupportedException>(() => stream.Write(new byte[1], 0, 1));
        Assert.Throws<NotSupportedException>(() => stream.SetLength(0));
    }

    // GAP: Flush is a no-op on read-only BCL streams; throwing breaks wrappers that flush on dispose.
    [Fact]
    public async Task Flush_IsANoOp()
    {
        var (_, _, _, stream) = await SetupAsync();

        stream.Flush();
        await stream.FlushAsync(Ct);
    }

    [Fact]
    public async Task Length_IsTheUncompressedLength()
    {
        var (image, _, _, stream) = await SetupAsync();

        Assert.Equal(image.Iso.Length, stream.Length);
    }

    // GAP: Header and Index are declared 'internal set' but nothing assigns them.
    [Fact]
    public async Task HeaderAndIndex_DescribeTheUnderlyingFile()
    {
        var (image, _, cso, stream) = await SetupAsync();

        Assert.Equal(cso.Header, stream.Header);
        Assert.Equal(image.Index, stream.Index);
    }

    // ---- Content ----------------------------------------------------------

    [Theory]
    [InlineData("CISO", 2048, 1)]
    [InlineData("CISO", 4096, 100)]
    [InlineData("CISO", 4096, 2048)]
    [InlineData("CISO", 4096, 5000)]
    [InlineData("CISO", 8192, 65536)]
    [InlineData("ZISO", 2048, 3000)]
    public async Task ReadAsync_DeliversTheWholeFile_ForAnyBufferSize(string magic, int blockSize, int chunk)
    {
        var (image, _, _, stream) = await SetupAsync(magic, blockSize, sectors: chunk == 1 ? 8 : Sectors);   // 1-byte reads: keep it short

        var actual = await Assertions.ReadToEndAsync(stream, chunk, Ct);

        Assertions.SameBytes(image.Iso.AsSpan(0, stream.Length is var len ? (int)len : 0), actual, $"{magic}/{blockSize} chunk {chunk}");
    }

    [Fact]
    public async Task Read_Sync_DeliversTheWholeFile()
    {
        var (image, _, _, stream) = await SetupAsync();

        using var ms = new MemoryStream();
        var buffer = new byte[3000];
        int n;
        while ((n = stream.Read(buffer, 0, buffer.Length)) > 0) ms.Write(buffer, 0, n);

        Assertions.SameBytes(image.Iso, ms.ToArray(), "sync read");
    }

    [Fact]
    public async Task Read_SpanOverload_DeliversTheWholeFile()
    {
        var (image, _, _, stream) = await SetupAsync();

        var actual = new byte[image.Iso.Length];
        int total = 0, n;
        while (total < actual.Length && (n = stream.Read(actual.AsSpan(total, Math.Min(777, actual.Length - total)))) > 0) total += n;

        Assertions.SameBytes(image.Iso, actual.AsSpan(0, total), "span read");
    }

    [Fact]
    public async Task CopyToAsync_And_CopyTo_DeliverTheWholeFile()
    {
        var (image, _, cso, stream) = await SetupAsync();
        using var asyncCopy = new MemoryStream();
        await stream.CopyToAsync(asyncCopy, 8192, Ct);

        Assertions.SameBytes(image.Iso, asyncCopy.ToArray(), "CopyToAsync");

        await using var second = await OpenStreamAsync(cso, leaveOpen: true);
        if (!second.CanSeek || second.Position == 0)
        {
            using var syncCopy = new MemoryStream();
            second.CopyTo(syncCopy, 8192);
            Assertions.SameBytes(image.Iso, syncCopy.ToArray(), "CopyTo");
        }
    }

    [Fact]
    public async Task Read_AtEndOfFile_ReturnsZero_Repeatedly()
    {
        var (_, _, _, stream) = await SetupAsync(sectors: 8);
        await Assertions.ReadToEndAsync(stream, 4096, Ct);

        var buffer = new byte[100];
        Assert.Equal(0, await stream.ReadAsync(buffer, Ct));
        Assert.Equal(0, await stream.ReadAsync(buffer, Ct));
        Assert.Equal(0, stream.Read(buffer, 0, buffer.Length));
    }

    [Fact]
    public async Task Read_EmptyBuffer_ReturnsZero_WithoutConsumingData()
    {
        var (image, _, _, stream) = await SetupAsync(sectors: 8);

        Assert.Equal(0, await stream.ReadAsync(Memory<byte>.Empty, Ct));
        Assert.Equal(0, stream.Read(Span<byte>.Empty));

        var result = await Assertions.ReadToEndAsync(stream, 4096, Ct);

        Assertions.SameBytes(image.Iso, result, "after empty reads");
    }

    [Fact]
    public async Task Read_InvalidArguments_Throw()
    {
        var (_, _, _, stream) = await SetupAsync();
        var buffer = new byte[10];

        Assert.ThrowsAny<ArgumentException>(() => stream.Read(buffer, -1, 5));
        Assert.ThrowsAny<ArgumentException>(() => stream.Read(buffer, 0, -1));
        Assert.ThrowsAny<ArgumentException>(() => stream.Read(buffer, 5, 10));
        Assert.ThrowsAny<ArgumentException>(() => stream.Read(null!, 0, 1));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => stream.ReadAsync(buffer, 5, 10, Ct));
    }

    [Fact]
    public async Task ReadAsync_PreCancelledToken_Throws()
    {
        var (_, _, _, stream) = await SetupAsync();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await stream.ReadAsync(new byte[100], cts.Token));
    }

    // ---- Disposal ---------------------------------------------------------

    [Fact]
    public async Task ReadAfterDispose_ThrowsObjectDisposed()
    {
        var (_, _, _, stream) = await SetupAsync();
        await stream.DisposeAsync();

        Assert.Throws<ObjectDisposedException>(() => stream.Read(new byte[10], 0, 10));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await stream.ReadAsync(new byte[10], Ct));
    }

    [Fact]
    public async Task Dispose_IsIdempotent_AcrossSyncAndAsync()
    {
        var (_, _, _, stream) = await SetupAsync();

        await stream.DisposeAsync();
        await stream.DisposeAsync();
        stream.Dispose();
        stream.Dispose();
    }

    [Fact]
    public async Task SyncDispose_ThenAsyncDispose_DoesNotThrow()
    {
        var (_, _, _, stream) = await SetupAsync();

        stream.Dispose();
        await stream.DisposeAsync();
    }

    // GAP (convention): closed streams report CanRead/CanSeek as false.
    [Fact]
    public async Task AfterDispose_CanReadAndCanSeek_AreFalse()
    {
        var (_, _, _, stream) = await SetupAsync();
        await stream.DisposeAsync();

        Assert.False(stream.CanRead);
        Assert.False(stream.CanSeek);
    }

    [Fact]
    public async Task LeaveOpenTrue_KeepsTheFileUsable()
    {
        var (image, _, cso, stream) = await SetupAsync(leaveOpen: true, sectors: 8);
        await stream.DisposeAsync();

        var block = await cso.ReadBlockAsync(1, Ct);

        Assertions.SameBytes(image.Iso.AsSpan(image.BlockSize, image.BlockSize), block, "block 1 after the stream was disposed");
    }

    [Fact]
    public async Task LeaveOpenFalse_AsyncDispose_ReleasesTheFile()
    {
        var (_, path, _, stream) = await SetupAsync(leaveOpen: false);
        await stream.ReadAsync(new byte[1000], Ct);

        await stream.DisposeAsync();

        Assertions.AssertReleased(path);
    }

    // GAP (ForwardOnlyStream): its private 'new Dispose(bool)' hides Stream.Dispose(bool), so disposing
    // through the CsoStream type (every caller sees that type) skips all cleanup.
    [Fact]
    public async Task LeaveOpenFalse_SyncDisposeThroughTheBaseType_ReleasesTheFile()
    {
        var (_, path, _, stream) = await SetupAsync(leaveOpen: false);
        await stream.ReadAsync(new byte[1000], Ct);

        using (stream) { }                                                      // statically a CsoStream

        Assertions.AssertReleased(path);
    }
}
