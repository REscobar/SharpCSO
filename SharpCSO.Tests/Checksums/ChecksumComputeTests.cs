namespace SharpCSO.Tests.Checksums;

using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using Moq;
using SharpCSO.Checksums;
using SharpCSO.Input;
using Xunit;

public sealed class ChecksumComputeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static CancellationTokenSource WithTimeout(int seconds = 30)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cts.CancelAfter(TimeSpan.FromSeconds(seconds));
        return cts;
    }

    private static ChecksumOptions Options(
        IReadOnlyDictionary<string, ChecksumAlgorithmFactory>? checksums = null, int workers = 1, string spec = "x")
        => new() { Checksums = checksums ?? Algo.Standard(), WorkerCount = workers, FormatSpecifier = spec };

    private static byte[] MakeContent(int sectors)
    {
        var bytes = new byte[sectors * 2048];
        new Random(1234).NextBytes(bytes);
        return bytes;
    }

    private static Task<ChecksumSummary> Run(
        IInput input, ChecksumOptions options, IProgress<ChecksumProgress>? progress, CancellationToken ct)
        => Checksum.ComputeChecksumAsync(input, options, progress, ct);

    // ---- Result correctness ----------------------------------------------

    [Theory]
    [InlineData(1, 1)]
    [InlineData(7, 1)]
    [InlineData(64, 2)]
    [InlineData(513, 4)]
    [InlineData(4099, 3)]
    public async Task Results_MatchReferenceHashes(int sectors, int workers)
    {
        var content = MakeContent(sectors);
        using var cts = WithTimeout();

        var summary = await Run(FakeInput.Of(content), Options(workers: workers), null, cts.Token);

        Assert.Equal(3, summary.Results.Count);
        foreach (var name in new[] { "MD5", "SHA-1", "SHA-256" })
            Assert.Equal(Algo.Hex(Algo.Reference(name, content)), summary.Results[name]);
    }

    [Fact]
    public async Task Results_AreKeyedByTheFactoryNames()
    {
        var created = new ConcurrentBag<ProbeAlgorithm>();
        var options = Options(Algo.Of(Algo.Probe("My SHA-256!", created), Algo.Probe("md5", created)));

        var summary = await Run(FakeInput.Of(MakeContent(3)), options, null, Ct);

        Assert.Equal(["My SHA-256!", "md5"], summary.Results.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task EmptyInput_ReturnsTheHashesOfNothing()
    {
        var summary = await Run(FakeInput.Of([]), Options(), null, Ct);

        foreach (var name in new[] { "MD5", "SHA-1", "SHA-256" })
            Assert.Equal(Algo.Hex(Algo.Reference(name, [])), summary.Results[name]);
    }

    [Fact]
    public async Task Hashing_IgnoresBytesBeyondLength()
    {
        var content = MakeContent(sectors: 33);
        var input = new FakeInput(content, content.Length) { Padding = 64 };

        var summary = await Run(input, Options(), null, Ct);

        Assert.Equal(Algo.Hex(Algo.Reference("SHA-256", content)), summary.Results["SHA-256"]);
    }

    [Fact]
    public async Task RepeatedRuns_WithTheSameOptions_ProduceTheSameResults()
    {
        var content = MakeContent(40);
        var options = Options();

        var first = await Run(FakeInput.Of(content), options, null, Ct);
        var second = await Run(FakeInput.Of(content), options, null, Ct);

        Assert.Equal(first.Results.OrderBy(kv => kv.Key), second.Results.OrderBy(kv => kv.Key));   // no state shared between runs
    }

    // ---- Formatting -------------------------------------------------------

    [Theory]
    [InlineData("x", false)]
    [InlineData("X", true)]
    public async Task FormatSpecifier_IsPassedToEveryAlgorithm_WithAnInvariantProvider(string specifier, bool upper)
    {
        var content = MakeContent(2);
        var created = new ConcurrentBag<ProbeAlgorithm>();
        var options = Options(Algo.Of(Algo.Probe("a", created), Algo.Probe("b", created)), spec: specifier);

        var summary = await Run(FakeInput.Of(content), options, null, Ct);

        Assert.Equal(2, created.Count);
        Assert.All(created, p =>
        {
            Assert.Equal(specifier, p.LastFormat);
            Assert.True(p.LastProvider is null || Equals(p.LastProvider, CultureInfo.InvariantCulture),
                "Checksums must not depend on the current culture.");
            Assert.Equal(1, p.FormatCalls);                          // formatted once, after all data was appended
        });
        Assert.Equal(Algo.Hex(SHA256.HashData(content), upper), summary.Results["a"]);
    }

    // ---- Algorithm lifetime ------------------------------------------------

    [Fact]
    public async Task EachRun_CreatesExactlyOneInstancePerAlgorithm()
    {
        var created = new ConcurrentBag<ProbeAlgorithm>();
        var options = Options(Algo.Of(Algo.Probe("a", created), Algo.Probe("b", created)), workers: 3);

        await Run(FakeInput.Of(MakeContent(1025)), options, null, Ct);
        Assert.Equal(2, created.Count);                              // hashing is sequential, so workers don't get their own

        await Run(FakeInput.Of(MakeContent(1025)), options, null, Ct);
        Assert.Equal(4, created.Count);                              // nothing is shared or cached between runs
    }

    [Fact]
    public async Task NoAlgorithms_Throws()
        => await Assert.ThrowsAnyAsync<ArgumentException>(
            () => Run(FakeInput.Of(MakeContent(1)), new ChecksumOptions(), null, Ct));   // the builder prevents this; direct construction doesn't

    // ---- How the input is consumed ---------------------------------------

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public async Task Input_IsReadOnce_WithValidOptions_AndWorkerCountIsForwarded(int workers)
    {
        var input = FakeInput.Of(MakeContent(8));

        await Run(input, Options(workers: workers), null, Ct);

        Assert.Equal(1, input.GetReaderCalls);
        Assert.NotNull(input.ReceivedOptions);
        Assert.Equal(workers, input.ReceivedOptions!.WorkerCount);
        Assert.True(input.ReceivedOptions.BlockSize > 0);
        Assert.True(input.ReceivedOptions.RequestedCapacity > 0);
    }

    // ---- Progress ---------------------------------------------------------

    [Fact]
    public async Task Progress_FinalReport_ShowsCompletion()
    {
        var content = MakeContent(sectors: 1025);
        var progress = new RecordingProgress();
        var created = new ConcurrentBag<ProbeAlgorithm>();

        var input = new FakeInput(content, content.Length) { InitialDelay = TimeSpan.FromMilliseconds(150) };
        await Run(input, Options(Algo.Of(Algo.Probe("a", created))), progress, Ct);

        Assert.NotEmpty(progress.Reports);
        var last = progress.Reports[^1];
        Assert.Equal((ulong)content.Length, last.TotalBytes);
        Assert.Equal(last.TotalBytes, last.BytesProcessed);
        Assert.Equal(last.TotalBlocks, last.BlocksProcessed);
        Assert.Equal(100.0, last.Percent, tolerance: 1e-9);
    }

    [Fact]
    public async Task Progress_FinalReport_ShowsCompletion_WithMultipleAlgo()
    {
        var content = MakeContent(sectors: 1025);
        var progress = new RecordingProgress();
        var created = new ConcurrentBag<ProbeAlgorithm>();

        var input = new FakeInput(content, content.Length) { InitialDelay = TimeSpan.FromMilliseconds(150) };
        await Run(input, Options(), progress, Ct);

        Assert.NotEmpty(progress.Reports);
        var last = progress.Reports[^1];
        Assert.Equal((ulong)content.Length, last.TotalBytes);
        Assert.Equal(last.TotalBytes, last.BytesProcessed);
        Assert.Equal(last.TotalBlocks, last.BlocksProcessed);
        Assert.Equal(100.0, last.Percent, tolerance: 1e-9);
    }

    [Fact]
    public async Task Progress_TotalsDescribeTheInput_InEveryReport()
    {
        var content = MakeContent(sectors: 4099);

        var input = new FakeInput(content, content.Length) { InitialDelay = TimeSpan.FromMilliseconds(150) };
        var progress = new RecordingProgress();

        await Run(input, Options(workers: 2), progress, Ct);

        long blockSize = input.ReceivedOptions!.BlockSize;
        int expectedBlocks = (int)((content.Length + blockSize - 1) / blockSize);

        Assert.All(progress.Reports, r =>
        {
            Assert.Equal((ulong)content.Length, r.TotalBytes);
            Assert.Equal(expectedBlocks, r.TotalBlocks);
        });
    }

    [Fact]
    public async Task Progress_NeverMovesBackwards_AndNeverExceedsTotals()
    {
        var progress = new RecordingProgress();

        await Run(FakeInput.Of(MakeContent(4099)), Options(workers: 3), progress, Ct);

        var reports = progress.Reports;
        for (int i = 0; i < reports.Count; i++)
        {
            Assert.True(reports[i].BytesProcessed <= reports[i].TotalBytes, $"report {i}: bytes beyond total");
            Assert.True(reports[i].BlocksProcessed <= reports[i].TotalBlocks, $"report {i}: blocks beyond total");
            Assert.True(reports[i].Elapsed >= TimeSpan.Zero, $"report {i}: negative elapsed");

            if (i == 0) continue;
            Assert.True(reports[i].BytesProcessed >= reports[i - 1].BytesProcessed, $"report {i}: bytes went backwards");
            Assert.True(reports[i].BlocksProcessed >= reports[i - 1].BlocksProcessed, $"report {i}: blocks went backwards");
            Assert.True(reports[i].Elapsed >= reports[i - 1].Elapsed, $"report {i}: elapsed went backwards");
        }
    }

    [Fact]
    public async Task Progress_EmptyInput_StaysAtZeroPercentWithoutFailing()
    {
        var progress = new RecordingProgress();

        await Run(FakeInput.Of([]), Options(), progress, Ct);

        Assert.All(progress.Reports, r =>
        {
            Assert.Equal(0UL, r.TotalBytes);
            Assert.Equal(0.0, r.Percent);
        });
    }

    [Fact]
    public async Task Progress_IsOptional()
    {
        var ex = await Record.ExceptionAsync(() => Run(FakeInput.Of(MakeContent(4)), Options(), null, Ct));
        Assert.Null(ex);
    }

    [Fact]
    public async Task Progress_IsReported_WhenProvided()
    {
        var progress = new Mock<IProgress<ChecksumProgress>>();

        await Run(FakeInput.Of(MakeContent(16)), Options(), progress.Object, Ct);

        progress.Verify(p => p.Report(It.IsAny<ChecksumProgress>()), Times.AtLeastOnce);
    }

    // ---- Summary ----------------------------------------------------------

    [Fact]
    public async Task TotalOperationDuration_IncludesTimeSpentProducingTheInput()
    {
        var content = MakeContent(8);
        var input = new FakeInput(content, content.Length) { InitialDelay = TimeSpan.FromMilliseconds(150) };

        var summary = await Run(input, Options(), null, Ct);

        Assert.True(summary.TotalOperationDuration >= TimeSpan.FromMilliseconds(120),   // 150 ms delay minus timer slack
            $"Duration was {summary.TotalOperationDuration}");
    }

    [Fact]
    public async Task TotalOperationDuration_IsPositive()
    {
        var summary = await Run(FakeInput.Of(MakeContent(64)), Options(), null, Ct);
        Assert.True(summary.TotalOperationDuration > TimeSpan.Zero);
    }

    // ---- Arguments --------------------------------------------------------

    [Fact]
    public async Task NullInput_Throws()
        => await Assert.ThrowsAsync<ArgumentNullException>("input", () => Run(null!, Options(), null, Ct));

    [Fact]
    public async Task NullOptions_Throws()
        => await Assert.ThrowsAsync<ArgumentNullException>("options", () => Run(FakeInput.Of(MakeContent(1)), null!, null, Ct));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task NonPositiveWorkerCount_Throws(int workers)
        => await Assert.ThrowsAnyAsync<ArgumentException>(
            () => Run(FakeInput.Of(MakeContent(1)), Options(workers: workers), null, Ct));

    // ---- Cancellation -----------------------------------------------------

    [Fact]
    public async Task PreCancelledToken_Throws()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Run(FakeInput.Of(MakeContent(8)), Options(), null, cts.Token));
    }

    [Fact]
    public async Task CancelledMidStream_Throws_StopsTheProducer_AndReleasesResources()
    {
        var input = new FakeInput(null, length: 4L << 30) { DelayPerBlock = TimeSpan.FromMilliseconds(10) };
        var created = new ConcurrentBag<ProbeAlgorithm>();
        var options = Options(Algo.Of(Algo.Probe("probe", created)));

        using var timeout = WithTimeout();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        cts.CancelAfter(TimeSpan.FromMilliseconds(150));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run(input, options, null, cts.Token));

        Assert.False(timeout.IsCancellationRequested, "Timed out instead of honouring cancellation.");
        await AssertProducerStopsAsync(input);
        Assert.All(created, p => Assert.True(p.IsDisposed, "algorithm leaked after cancellation"));
        Assert.All(input.Owners, o => Assert.True(o.DisposeCount <= 1, "a block was disposed twice"));
    }

    // ---- Failures ---------------------------------------------------------

    [Fact]
    public async Task InputFault_Propagates_AndAlgorithmsAreDisposed()
    {
        var failure = new InvalidDataException("corrupt block");
        var input = new FakeInput(null, length: 4L << 30) { FailAfterBlocks = 2, Failure = failure };
        var created = new ConcurrentBag<ProbeAlgorithm>();
        var options = Options(Algo.Of(Algo.Probe("a", created), Algo.Probe("b", created)));

        using var cts = WithTimeout();
        var thrown = await Assert.ThrowsAsync<InvalidDataException>(() => Run(input, options, null, cts.Token));

        Assert.Same(failure, thrown);
        Assert.Equal(2, created.Count);
        Assert.All(created, p => Assert.True(p.IsDisposed));
        Assert.All(input.Owners, o => Assert.True(o.DisposeCount <= 1));
    }

    [Fact]
    public async Task AlgorithmFault_Propagates_StopsTheProducer_AndReleasesResources()
    {
        var failure = new InvalidOperationException("hash exploded");
        var input = new FakeInput(null, length: 4L << 30);
        var created = new ConcurrentBag<ProbeAlgorithm>();
        var options = Options(Algo.Of(
            Algo.Probe("bad", created, throwOnFirstAppend: failure),
            Algo.Probe("good", created)));

        using var cts = WithTimeout();
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => Run(input, options, null, cts.Token));

        Assert.Same(failure, thrown);
        await AssertProducerStopsAsync(input);
        Assert.Equal(2, created.Count);
        Assert.All(created, p => Assert.True(p.IsDisposed, "algorithm leaked after failure"));

        Assert.True(input.Owners.TryPeek(out var first));
        Assert.Equal(1, first!.DisposeCount);                        // the block in hand when the algorithm threw
        Assert.All(input.Owners, o => Assert.True(o.DisposeCount <= 1));
    }


    // ---- Ownership --------------------------------------------------------

    [Fact]
    public async Task Success_DisposesEveryBlockExactlyOnce_AndEveryAlgorithm()
    {
        var input = FakeInput.Of(MakeContent(sectors: 1025));
        var created = new ConcurrentBag<ProbeAlgorithm>();
        var options = Options(Algo.Of(Algo.Probe("a", created), Algo.Probe("b", created)), workers: 2);

        await Run(input, options, null, Ct);

        Assert.NotEmpty(input.Owners);
        Assert.All(input.Owners, o => Assert.Equal(1, o.DisposeCount));
        Assert.Equal(2, created.Count);
        Assert.All(created, p => Assert.True(p.IsDisposed));
    }

    [Fact]
    public async Task Input_IsNotDisposed_ByTheCaller()                   // the caller owns the input it passed in
    {
        var input = FakeInput.Of(MakeContent(4));

        await Run(input, Options(), null, Ct);

        Assert.Equal(0, input.DisposeCalls);
    }

    [Theory]
    [InlineData(513)]
    [InlineData(4099)]
    public async Task OddTail_HashesOnlyTheRealBytes_NotThePadding(int sectors)
    {
        var content = MakeContent(sectors);
        var input = FakeInput.Of(content);

        var summary = await Run(input, Options(), null, Ct);

        long blockSize = input.ReceivedOptions!.BlockSize;
        Assert.True(content.Length % blockSize != 0, "The fixture has no odd tail for this block size.");
        foreach (var name in new[] { "MD5", "SHA-1", "SHA-256" })
            Assert.Equal(Algo.Hex(Algo.Reference(name, content)), summary.Results[name]);
    }

    [Fact]
    public async Task OddTail_ProgressNeverCountsPaddingAsData()
    {
        var content = MakeContent(sectors: 1025);
        var progress = new RecordingProgress();

        await Run(FakeInput.Of(content), Options(), progress, Ct);

        Assert.All(progress.Reports, r => Assert.True(r.BytesProcessed <= r.TotalBytes, $"{r.BytesProcessed} of {r.TotalBytes}"));
        Assert.Equal((ulong)content.Length, progress.Reports[^1].BytesProcessed);
    }

    // ---- Helpers ----------------------------------------------------------

    private static async Task AssertProducerStopsAsync(FakeInput input)
    {
        var finished = await Task.WhenAny(input.ProducerCompleted, Task.Delay(TimeSpan.FromSeconds(10), Ct)) == input.ProducerCompleted;

        Assert.True(finished, "The input's producer is still running: the token passed to GetChannelReaderAsync was never cancelled.");
        Assert.True(input.ProducerSawCancellation, "The producer ended without observing cancellation.");
    }
}
