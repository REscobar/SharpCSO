namespace SharpCSO.Tests.Files;

using SharpCSO.Files;
using Xunit;

public sealed class ForwardOnlyStreamTests : CsoTestBase
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private static CancellationTokenSource WithTimeout()
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cts.CancelAfter(Patience);
        return cts;
    }

    [Theory]
    [InlineData(1, 2048)]
    [InlineData(2, 4096)]
    [InlineData(4, 4096)]
    [InlineData(8, 8192)]
    public async Task WorkerCount_DoesNotChangeTheContent(int workers, int blockSize)
    {
        var image = Image("CISO", blockSize, sectors: 512);
        var cso = await OpenAsync(image);
        using var cts = WithTimeout();

        await using var stream = await cso.OpenForwardOnlyStreamAsync(workers, cancellationToken: cts.Token);

        var result = await Assertions.ReadToEndAsync(stream, 10_000, cts.Token);
        Assertions.SameBytes(image.Iso, result, $"workers={workers}");
    }

    [Fact]
    public async Task Seek_AndPositionSet_AreNotSupported()
    {
        var cso = await OpenAsync(Image());
        await using var stream = await cso.OpenForwardOnlyStreamAsync(1, cancellationToken: Ct);

        Assert.Throws<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
        Assert.Throws<NotSupportedException>(() => stream.Position = 0);
    }

    // GAP: Position delegates to PipeReaderStream, which throws NotSupportedException.
    [Fact]
    public async Task Position_CountsTheBytesRead()
    {
        var cso = await OpenAsync(Image());
        await using var stream = await cso.OpenForwardOnlyStreamAsync(1, cancellationToken: Ct);

        Assert.Equal(0, stream.Position);
        await stream.ReadExactlyAsync(new byte[3000], Ct);

        Assert.Equal(3000, stream.Position);
    }

    [Fact]
    public async Task TruncatedFile_FailsTheReader_InsteadOfReturningAShortFile()
    {
        var image = Image("CISO", 4096, sectors: 512);
        var path = Write(image.File[..(image.File.Length * 2 / 3)], "truncated.cso");      // header and index survive, the data doesn't

        using var cts = WithTimeout();
        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            var cso = await CsoFile.OpenAsync(path, cancellationToken: Ct);
            Own(cso);
            await using var stream = await cso.OpenForwardOnlyStreamAsync(2, cancellationToken: cts.Token);

            await Assertions.ReadToEndAsync(stream, 8192, cts.Token);
        });
        Assert.False(cts.IsCancellationRequested, "Timed out instead of failing.");
    }

    [Fact]
    public async Task EarlyDispose_OfALargeFile_StopsTheDecompression_AndReleasesTheFile()
    {
        var image = CsoBuilder.Build(IsoContent.Make(sectors: 8192), "CISO", 4096);          // 16 MiB: far beyond the pipe's buffering
        var (cso, path) = await OpenWithPathAsync(image);
        var stream = await cso.OpenForwardOnlyStreamAsync(4, leaveOpen: false, Ct);

        await stream.ReadExactlyAsync(new byte[4096], Ct);

        await stream.DisposeAsync().AsTask().WaitAsync(Patience, Ct);                       // must not wait for the whole file
        Assertions.AssertReleased(path);
    }

    // GAP: with the sync path through the base type the producer is never cancelled and stays blocked on the full pipe.
    [Fact]
    public async Task EarlyDispose_SyncThroughTheBaseType_AlsoReleasesTheFile()
    {
        var image = CsoBuilder.Build(IsoContent.Make(sectors: 8192), "CISO", 4096);
        var (cso, path) = await OpenWithPathAsync(image);
        CsoStream stream = await cso.OpenForwardOnlyStreamAsync(4, leaveOpen: false, Ct);
        await stream.ReadExactlyAsync(new byte[4096], Ct);

        stream.Dispose();

        Assertions.AssertReleased(path);
    }

    // GAP, intermittent: DisposeAsync cancels the producer but never awaits it, so it may still be moving the
    // shared file position when the caller starts using the CsoFile again. Failing is a real bug, passing proves little.
    [Fact]
    public async Task LeaveOpenTrue_FileIsSafeToReuse_ImmediatelyAfterDisposeAsync()
    {
        var image = CsoBuilder.Build(IsoContent.Make(sectors: 8192), "CISO", 4096);
        var cso = await OpenAsync(image);
        var stream = await cso.OpenForwardOnlyStreamAsync(4, leaveOpen: true, Ct);
        await stream.ReadExactlyAsync(new byte[4096], Ct);
        await stream.DisposeAsync();

        for (int b = 0; b < image.BlockCount; b += 37)
        {
            var result = await cso.ReadBlockAsync(b, Ct);
            Assertions.SameBytes(image.Iso.AsSpan(b * 4096, 4096), result, $"block {b}");
        }
    }

    [Fact]
    public async Task Position_CountsReadsThroughEveryOverload()
    {
        var cso = await OpenAsync(Image("CISO", 4096, sectors: 128));
        await using var stream = await cso.OpenForwardOnlyStreamAsync(2, cancellationToken: Ct);

        stream.Read(new byte[100], 0, 100);                                   // byte[] sync
        stream.Read(new byte[200].AsSpan());                                  // Span sync
        await stream.ReadAsync(new byte[300].AsMemory(), Ct);                 // Memory async
        await stream.ReadAsync(new byte[400], 0, 400, Ct);                    // byte[] async: the overload that is easy to miss
        stream.ReadByte();

        Assert.Equal(100 + 200 + 300 + 400 + 1, stream.Position);
    }

    [Fact]
    public async Task Position_ReadThenCopy_EndsAtTheLength()
    {
        var cso = await OpenAsync(Image("CISO", 4096, sectors: 128));
        await using var stream = await cso.OpenForwardOnlyStreamAsync(2, cancellationToken: Ct);
        await stream.ReadExactlyAsync(new byte[1234], Ct);

        await stream.CopyToAsync(Stream.Null, 4096, Ct);

        Assert.Equal(stream.Length, stream.Position);                         // not Length + 1234, not just the copied part
    }

    [Fact]
    public async Task Position_CancelledCopy_DoesNotJumpToTheEnd()
    {
        var image = CsoBuilder.Build(IsoContent.Make(sectors: 8192), "CISO", 4096);
        var cso = await OpenAsync(image);
        await using var stream = await cso.OpenForwardOnlyStreamAsync(2, cancellationToken: Ct);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stream.CopyToAsync(Stream.Null, 4096, cts.Token));

        Assert.NotEqual(stream.Length, stream.Position);
    }
}
