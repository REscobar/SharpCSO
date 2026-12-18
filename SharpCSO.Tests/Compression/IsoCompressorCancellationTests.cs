using System.Collections.Concurrent;
using System.Diagnostics;
using SharpCSO.Tests.Checksums;


namespace SharpCSO.Tests.Compression;

public sealed class IsoCompressorCancellationTests : CompressorTestBase
{
    [Fact]
    public async Task PreCancelledToken_Throws()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(InputOf(TestIso.Patterned(8)), ct: cts.Token));
    }

    [Fact]
    public async Task CancelledMidRun_ThrowsPromptly_AndReleasesTheTempFileAndBlocks()
    {
        var provider = new FakeTempFileProvider();
        var created = new ConcurrentBag<TrackingMemoryOwner>();
        var slow = TestCompressors.Deflate(delay: _ => TimeSpan.FromMilliseconds(40), created: created);
        var options = Opts(b => b.UseCompressors(slow)) with { ForceTemporaryFile = true, TempFileProvider = provider };
        var input = InputOf(TestIso.Patterned(400));               // 400 blocks x 40 ms / 2 workers, unless cancellation works

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cts.CancelAfter(TimeSpan.FromMilliseconds(200));
        var watch = Stopwatch.StartNew();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(input, options, ct: cts.Token));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"Took {watch.Elapsed}.");
        Assert.Equal(1, Assert.Single(provider.Files).DisposeCount);
        Assert.All(created, o => Assert.True(o.DisposeCount <= 1, "a compressed block was released twice"));
        Assert.All(input.Owners, o => Assert.True(o.DisposeCount <= 1, "an input block was released twice"));
    }

    [Fact]
    public async Task CompressorFailure_Propagates_WithoutDoubleReleases()
    {
        var failure = new InvalidOperationException("boom");
        var input = InputOf(TestIso.Patterned(64));
        var options = Opts(b => b.UseCompressors(TestCompressors.Failing("bad", failure, onCall: 5)));

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => RunAsync(input, options));

        Assert.Same(failure, ex.GetBaseException());
        Assert.All(input.Owners, o => Assert.True(o.DisposeCount <= 1));
    }

    [Fact]
    public async Task InputFailure_Propagates()
    {
        var failure = new InvalidDataException("corrupt block");
        var input = new FakeInput(null, 1 << 20) { FailAfterBlocks = 3, Failure = failure };

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => RunAsync(input));

        Assert.Same(failure, ex.GetBaseException());
    }

    [Fact]
    public async Task Success_ReleasesEveryBlockExactlyOnce_AndLeavesTheInputToTheCaller()
    {
        var created = new ConcurrentBag<TrackingMemoryOwner>();
        var input = InputOf(TestIso.Patterned(64));

        await RunAsync(input, Opts(b => b.UseCompressors(TestCompressors.Deflate(created: created))));

        Assert.NotEmpty(input.Owners);
        Assert.All(input.Owners, o => Assert.Equal(1, o.DisposeCount));
        Assert.All(created, o => Assert.Equal(1, o.DisposeCount));
        Assert.Equal(0, input.DisposeCalls);                       // the caller owns the input
    }
}

