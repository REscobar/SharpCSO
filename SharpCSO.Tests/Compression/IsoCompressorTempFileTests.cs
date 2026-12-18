using SharpCSO.Compression;


namespace SharpCSO.Tests.Compression;

public sealed class IsoCompressorTempFileTests : CompressorTestBase
{
    private static CompressorOptions Forced(FakeTempFileProvider provider, Action<CompressorOptionsBuilder>? configure = null)
        => Opts(configure) with { ForceTemporaryFile = true, TempFileProvider = provider };

    [Fact]
    public async Task SeekableOutput_DoesNotUseTheProvider()
    {
        var provider = new FakeTempFileProvider();

        var (summary, _) = await RunAsync(InputOf(TestIso.Patterned(8)), Opts() with { TempFileProvider = provider });

        Assert.Empty(provider.Files);
        Assert.False(summary.UsedTemporaryFile);
    }

    [Fact]
    public async Task ForcedTempFile_ProducesTheSameBytes_AndReleasesTheTempFile()
    {
        var iso = TestIso.Mixed(32);
        var provider = new FakeTempFileProvider();
        var (_, direct) = await RunAsync(InputOf(iso));

        var (summary, viaTemp) = await RunAsync(InputOf(iso), Forced(provider));

        Assert.Equal(direct, viaTemp);
        Assert.True(summary.UsedTemporaryFile);
        Assert.Equal(viaTemp.Length, summary.OutputLength);
        var file = Assert.Single(provider.Files);
        Assert.Equal(1, file.DisposeCount);
        Assert.Equal(2, file.OptionsSeen!.WorkerCount);
        new ParsedCso(viaTemp).AssertDescribes(iso);
    }

    [Fact]
    public async Task NonSeekableOutput_UsesATempFile_AndDeliversTheCompleteImage()
    {
        var iso = TestIso.Mixed(32);
        var provider = new FakeTempFileProvider();
        var output = new ForwardOnlyOutput();
        var (_, direct) = await RunAsync(InputOf(iso));

        var summary = await IsoCompressor.CompressAsync(InputOf(iso), output, Opts() with { TempFileProvider = provider }, null, Ct);

        Assert.True(summary.UsedTemporaryFile);
        Assert.Equal(direct, output.Written);
        Assert.Equal(1, Assert.Single(provider.Files).DisposeCount);
    }

    [Fact] // GAP: the direct path flushes the output; the temp-file path copies into it and never flushes.
    public async Task TempFilePath_FlushesTheDestination()
    {
        var output = new ForwardOnlyOutput();

        await IsoCompressor.CompressAsync(InputOf(TestIso.Patterned(8)), output, Opts(), null, Ct);

        Assert.True(output.FlushCalls > 0);
    }

    [Fact]
    public async Task DirectPath_FlushesTheDestination()
    {
        using var output = new FlushCountingStream();

        await IsoCompressor.CompressAsync(InputOf(TestIso.Patterned(8)), output, Opts(), null, Ct);

        Assert.True(output.FlushCalls > 0);
    }

    [Fact]
    public async Task CompressorFailure_StillReleasesTheTempFile()
    {
        var provider = new FakeTempFileProvider();
        var failure = new InvalidOperationException("boom");
        var options = Forced(provider, b => b.UseCompressors(TestCompressors.Failing("bad", failure, onCall: 3)));

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => RunAsync(InputOf(TestIso.Patterned(32)), options));

        Assert.Same(failure, ex.GetBaseException());
        Assert.Equal(1, Assert.Single(provider.Files).DisposeCount);
    }

    [Fact]
    public async Task TempStreamCreationFailure_StillReleasesTheTempFile()
    {
        var provider = new FakeTempFileProvider(f => f.FailCreate = new IOException("disk full"));

        await Assert.ThrowsAsync<IOException>(() => RunAsync(InputOf(TestIso.Patterned(4)), Forced(provider)));

        Assert.Equal(1, Assert.Single(provider.Files).DisposeCount);
    }

    [Fact]
    public async Task ProviderFailure_Propagates()
    {
        var provider = new FakeTempFileProvider { FailGet = new IOException("no temp dir") };

        await Assert.ThrowsAsync<IOException>(() => RunAsync(InputOf(TestIso.Patterned(4)), Forced(provider)));
    }
}

