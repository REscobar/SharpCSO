using System.Diagnostics;
using Moq;
using SharpCSO.Compression;


namespace SharpCSO.Tests.Compression;

public sealed class IsoCompressorProgressTests : CompressorTestBase
{
    private static CompressorDescriptor Slow(int ms = 120) => TestCompressors.Deflate(delay: _ => TimeSpan.FromMilliseconds(ms));

    [Fact]
    public async Task FinalReport_ShowsCompletion_EvenForTinyInputs()
    {
        var iso = TestIso.Patterned(3);
        var progress = new Recorder<CompressionProgress>();

        var (summary, _) = await RunAsync(InputOf(iso), Opts(b => b.WithBlockSize(4096)), progress);

        var last = progress.Items[^1];
        Assert.Equal(iso.Length, last.TotalBytes);
        Assert.Equal(last.TotalBytes, last.BytesProcessed);
        Assert.Equal(last.TotalBlocks, last.BlocksProcessed);
        Assert.Equal(100.0, last.Percent, 9);
        Assert.Equal(summary.OutputLength, last.CurrentSize);
        Assert.Equal(100.0, last.FinalOutputProgress.Percent, 9);
    }

    [Fact]
    public async Task Reports_NeverMoveBackwards()
    {
        var progress = new Recorder<CompressionProgress>();

        await RunAsync(InputOf(TestIso.Patterned(8)), Opts(b => b.UseCompressors(Slow()).WithWorkerCount(1)), progress);

        var reports = progress.Items;
        Assert.True(reports.Count >= 3, $"Only {reports.Count} reports.");
        for (int i = 1; i < reports.Count; i++)
        {
            Assert.True(reports[i].BytesProcessed >= reports[i - 1].BytesProcessed, $"bytes, report {i}");
            Assert.True(reports[i].BlocksProcessed >= reports[i - 1].BlocksProcessed, $"blocks, report {i}");
            Assert.True(reports[i].CurrentSize >= reports[i - 1].CurrentSize, $"size, report {i}");
            Assert.True(reports[i].Elapsed >= reports[i - 1].Elapsed, $"elapsed, report {i}");
        }
    }

    [Fact] // GAP: bytesProcessed adds a whole block for the final partial block, so a report can exceed the image size.
    public async Task Reports_NeverExceedTheTotals_WhenTheFinalBlockIsPartial()
    {
        var iso = TestIso.Patterned(3);                            // blocks of 4096 + 2048
        var progress = new Recorder<CompressionProgress>();

        await RunAsync(InputOf(iso), Opts(b => b.WithBlockSize(4096).UseCompressors(Slow()).WithWorkerCount(1)), progress);

        Assert.All(progress.Items, r =>
        {
            Assert.True(r.BytesProcessed <= r.TotalBytes, $"{r.BytesProcessed} of {r.TotalBytes} bytes");
            Assert.True(r.Percent <= 100.0, $"{r.Percent}%");
        });
    }

    [Fact]
    public async Task Reporting_IsThrottled()
    {
        var progress = new Recorder<CompressionProgress>();
        var watch = Stopwatch.StartNew();

        await RunAsync(InputOf(TestIso.Patterned(200)), Opts(), progress);

        Assert.True(progress.Items.Count <= (watch.Elapsed.TotalMilliseconds / 100) + 2, $"{progress.Items.Count} reports in {watch.Elapsed}");
    }

    [Fact]
    public async Task Progress_IsOptional()
    {
        var ex = await Record.ExceptionAsync(() => RunAsync(InputOf(TestIso.Patterned(4)), progress: null));
        Assert.Null(ex);
    }

    [Fact]
    public async Task Progress_IsReported_WhenProvided()
    {
        var progress = new Mock<IProgress<CompressionProgress>>();

        await RunAsync(InputOf(TestIso.Patterned(4)), progress: progress.Object);

        progress.Verify(p => p.Report(It.IsAny<CompressionProgress>()), Times.AtLeastOnce);
    }

    [Fact]
    public async Task TempFilePath_FinalReport_ShowsTheCopyAsComplete()
    {
        var provider = new FakeTempFileProvider();
        var progress = new Recorder<CompressionProgress>();

        var (summary, _) = await RunAsync(InputOf(TestIso.Patterned(16)),
            Opts() with { ForceTemporaryFile = true, TempFileProvider = provider }, progress);

        var copy = progress.Items[^1].FinalOutputProgress;
        Assert.Equal(summary.OutputLength, copy.BytesCopied);
        Assert.Equal(copy.TotalBytes, copy.BytesCopied);
        Assert.Equal(100.0, copy.Percent, 9);
    }

    [Fact] // GAP: the final copy report is stamped with lastReport (zero when no throttled report happened), not the elapsed time.
    public async Task TempFilePath_FinalReport_HasAnElapsedTime()
    {
        var provider = new FakeTempFileProvider();
        var progress = new Recorder<CompressionProgress>();

        await RunAsync(InputOf(TestIso.Patterned(16)), Opts() with { ForceTemporaryFile = true, TempFileProvider = provider }, progress);

        Assert.True(progress.Items[^1].FinalOutputProgress.Elapsed > TimeSpan.Zero);
    }
}

