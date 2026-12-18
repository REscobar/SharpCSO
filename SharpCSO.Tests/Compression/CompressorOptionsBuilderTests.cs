using System.Buffers;
using System.IO.Compression;
using Moq;
using SharpCSO.Compression;
using SharpCSO.Tests.Checksums;


namespace SharpCSO.Tests.Compression;

public sealed class CompressorOptionsBuilderTests
{
    private static CompressorDescriptor Desc(string key, CompressionAlgorithm algorithm = CompressionAlgorithm.Deflate)
        => new(key, algorithm, (_, _, _) => ValueTask.FromResult<IMemoryOwner<byte>>(new TrackingMemoryOwner(1, 0)));

    private static string[] Keys(CompressorOptions o) => [.. o.Compressors.Select(c => c.Key)];

    private static readonly string[] AllDeflateKeys =
        ["Deflate:Default", "Deflate:Filtered", "Deflate:Fixed", "Deflate:HuffmanOnly", "Deflate:RunLengthEncoding"];

    // ---- Defaults and Create ----------------------------------------------

    [Fact]
    public void Build_Defaults()
    {
        var options = CompressorOptionsBuilder.Create().AddLz4().WithFormat(IsoCompressionFormat.ZSO).Build();

        Assert.Null(options.BlockSize);
        Assert.Equal(100, options.CompressionLevel);
        Assert.Equal(Environment.ProcessorCount, options.WorkerCount);
        Assert.Equal(0, options.StoredUncompressedThresholdPercent);
        Assert.NotNull(options.TempFileProvider);
    }

    [Fact]
    public void Create_Cso_RegistersEveryDeflateStrategy()
    {
        var options = CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO).Build();

        Assert.Equal(IsoCompressionFormat.CSO, options.Format);
        Assert.Equal(AllDeflateKeys, Keys(options));
    }

    [Fact]
    public void Create_Zso_RegistersLz4Only()
    {
        var options = CompressorOptionsBuilder.Create(IsoCompressionFormat.ZSO).Build();

        Assert.Equal(IsoCompressionFormat.ZSO, options.Format);
        Assert.Equal(["Lz4"], Keys(options));
    }

    [Fact]
    public void Create_UndefinedFormat_Throws()
        => Assert.Throws<ArgumentOutOfRangeException>("format", () => CompressorOptionsBuilder.Create((IsoCompressionFormat)99));

    [Fact]
    public void Create_WithoutAFormat_StartsEmpty_AndBuildThrows()
        => Assert.Throws<InvalidOperationException>(() => CompressorOptionsBuilder.Create().Build());

    [Fact]
    public void EveryConfigurationMethod_ReturnsTheSameBuilder()
    {
        var b = CompressorOptionsBuilder.Create();
        var calls = new List<Func<CompressorOptionsBuilder>>
        {
            () => b.WithBlockSize(4096), () => b.WithCompressionLevel(CompressorOptions.MinCompressionLevel),
            () => b.WithWorkerCount(2), () => b.WithFormat(IsoCompressionFormat.CSO),
            () => b.WithStoredUncompressedThresholdPercent(5), () => b.AddLz4(), () => b.AddLz4Brute(),
            () => b.RemoveLz4(), () => b.RemoveLz4Brute(), () => b.AddAllDeflateStrategies(),
            () => b.RemoveAllDeflateStrategies(), () => b.AddDeflateDefaultStrategy(), () => b.RemoveDeflateDefaultStrategy(),
            () => b.AddCompressor("k", CompressionAlgorithm.Deflate, Desc("k").Compress), () => b.RemoveCompressor("k"),
            () => b.AddCompressors(Desc("a")), () => b.UseCompressors(Desc("a")), () => b.RemoveCompressors(CompressionAlgorithm.Deflate),
            () => b.ClearCompressors(), () => b.UseFastCompressor(), () => b.UseDefaultTempFileProvider(),
            () => b.UseTempFileProvider(Mock.Of<ITempFileProvider>()),
        };

        foreach (var call in calls) Assert.Same(b, call());
    }

    // ---- Workers, level, threshold, block size --------------------------------

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public void WithWorkerCount_AcceptsPositiveValues(int count)
        => Assert.Equal(count, CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO).WithWorkerCount(count).Build().WorkerCount);

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void WithWorkerCount_BelowOne_Throws(int count)
        => Assert.Throws<ArgumentOutOfRangeException>("workerCount", () => CompressorOptionsBuilder.Create().WithWorkerCount(count));

    [Fact]
    public void CompressionLevel_AcceptsTheDocumentedRange_AndRejectsOutsideIt()
    {
        var b = CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO);

        b.WithCompressionLevel(CompressorOptions.MinCompressionLevel);
        b.WithCompressionLevel(CompressorOptions.MaxCompressionLevel);

        Assert.Throws<ArgumentOutOfRangeException>("compressionLevel", () => b.WithCompressionLevel(CompressorOptions.MinCompressionLevel - 1));
        Assert.Throws<ArgumentOutOfRangeException>("compressionLevel", () => b.WithCompressionLevel(CompressorOptions.MaxCompressionLevel + 1));
        Assert.Equal(CompressorOptions.MaxCompressionLevel, b.Build().CompressionLevel);       // a failed call keeps the previous value
    }

    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(100)]
    public void Threshold_AcceptsZeroToOneHundred(int percent)
        => Assert.Equal(percent, CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO).WithStoredUncompressedThresholdPercent(percent).Build().StoredUncompressedThresholdPercent);

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Threshold_OutsideZeroToOneHundred_Throws(int percent)
        => Assert.Throws<ArgumentOutOfRangeException>("percent", () => CompressorOptionsBuilder.Create().WithStoredUncompressedThresholdPercent(percent));

    [Fact]
    public void BlockSize_CanBeSetAndCleared()
    {
        var b = CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO).WithBlockSize(8192);
        Assert.Equal(8192u, b.Build().BlockSize);

        Assert.Null(b.WithBlockSize(null).Build().BlockSize);
    }

    // ---- Compressors --------------------------------------------------------

    [Fact]
    public void AddCompressor_DuplicateKey_IsSkipped_FirstWins()
    {
        var first = Desc("k");
        var second = Desc("k");

        var options = CompressorOptionsBuilder.Create()
            .AddCompressor("k", first.Algorithm, first.Compress)
            .AddCompressor("k", second.Algorithm, second.Compress)
            .Build();

        Assert.Same(first.Compress, Assert.Single(options.Compressors).Compress);
    }

    [Fact]
    public void AddLz4_Twice_RegistersOnce()
        => Assert.Single(CompressorOptionsBuilder.Create().WithFormat(IsoCompressionFormat.ZSO).AddLz4().AddLz4().Build().Compressors);

    [Fact]
    public void AddCompressor_ValidatesArguments()
    {
        var b = CompressorOptionsBuilder.Create();

        Assert.ThrowsAny<ArgumentException>(() => b.AddCompressor(null!, CompressionAlgorithm.Deflate, Desc("x").Compress));
        Assert.ThrowsAny<ArgumentException>(() => b.AddCompressor("  ", CompressionAlgorithm.Deflate, Desc("x").Compress));
        Assert.Throws<ArgumentNullException>(() => b.AddCompressor("x", CompressionAlgorithm.Deflate, null!));
        Assert.Throws<ArgumentOutOfRangeException>("algorithm", () => b.AddCompressor("x", (CompressionAlgorithm)999, Desc("x").Compress));
    }

    [Fact]
    public void ContainsKey_IsCaseSensitive()
    {
        var b = CompressorOptionsBuilder.Create().AddLz4();

        Assert.True(b.ContainsKey("Lz4"));
        Assert.False(b.ContainsKey("lz4"));
    }

    [Fact] // GAP: AddLz4 registers "Lz4" but RemoveLz4 removes "lz4"; the comparison is ordinal, so nothing is removed.
    public void RemoveLz4_RemovesWhatAddLz4Added()
        => Assert.False(CompressorOptionsBuilder.Create().WithFormat(IsoCompressionFormat.ZSO).AddLz4().RemoveLz4().ContainsKey("Lz4"));

    [Fact] // GAP: same casing mismatch ("Lz4Brute" vs "lz4Brute").
    public void RemoveLz4Brute_RemovesWhatAddLz4BruteAdded()
        => Assert.False(CompressorOptionsBuilder.Create().WithFormat(IsoCompressionFormat.ZSO).AddLz4Brute().RemoveLz4Brute().ContainsKey("Lz4Brute"));

    [Fact]
    public void RemoveCompressor_RemovesByExactKey_AndIgnoresUnknownKeys()
    {
        var b = CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO);

        b.RemoveCompressor("nope");
        b.RemoveCompressor("Deflate:Default");

        Assert.Equal(AllDeflateKeys.Skip(1), Keys(b.Build()));
    }

    [Fact]
    public void RemoveCompressor_NullOrBlank_Throws()
    {
        var b = CompressorOptionsBuilder.Create();

        Assert.ThrowsAny<ArgumentException>(() => b.RemoveCompressor(null!));
        Assert.ThrowsAny<ArgumentException>(() => b.RemoveCompressor(" "));
    }

    public static TheoryData<ZLibCompressionStrategy> Strategies => new(Enum.GetValues<ZLibCompressionStrategy>());

    [Theory]
    [MemberData(nameof(Strategies))]
    public void RemoveDeflateCompressor_RemovesOnlyThatStrategy(ZLibCompressionStrategy strategy)
    {
        var options = CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO).RemoveDeflateCompressor(strategy).Build();

        Assert.DoesNotContain($"Deflate:{strategy}", Keys(options));
        Assert.Equal(AllDeflateKeys.Length - 1, options.Compressors.Length);
    }

    [Fact]
    public void RemoveAllDeflateStrategies_EmptiesACsoBuilder()
        => Assert.Throws<InvalidOperationException>(() => CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO).RemoveAllDeflateStrategies().Build());

    [Fact]
    public void RemoveCompressors_RemovesEveryCompressorOfThatAlgorithm()
    {
        var b = CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO).AddCompressor("extra", CompressionAlgorithm.Deflate, Desc("x").Compress);

        b.RemoveCompressors(CompressionAlgorithm.Deflate);

        Assert.Throws<InvalidOperationException>(b.Build);
    }

    [Fact]
    public void UseCompressors_ReplacesEverything()
    {
        var options = CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO).UseCompressors(Desc("only")).Build();

        Assert.Equal(["only"], Keys(options));
    }

    [Fact]
    public void UseCompressors_WithAnInvalidEntry_LeavesTheBuilderUntouched()
    {
        var b = CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO);

        Assert.Throws<ArgumentNullException>(() => b.UseCompressors(Desc("good"), null!));

        Assert.Equal(AllDeflateKeys, Keys(b.Build()));
    }

    [Fact]
    public void AddCompressors_WithAnInvalidEntry_AddsNothing()
    {
        var b = CompressorOptionsBuilder.Create().AddCompressor("keep", CompressionAlgorithm.Deflate, Desc("x").Compress);

        Assert.ThrowsAny<ArgumentException>(() => b.AddCompressors(Desc("new"), Desc(" ")));

        Assert.Equal(["keep"], Keys(b.Build()));
    }

    [Fact]
    public void UseFastCompressor_PicksByTheFormatSetAtCallTime()
    {
        Assert.Equal(["Deflate:Default"], Keys(CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO).UseFastCompressor().Build()));
        Assert.Equal(["Lz4"], Keys(CompressorOptionsBuilder.Create(IsoCompressionFormat.ZSO).UseFastCompressor().Build()));
    }

    [Fact]
    public void ChangingTheFormatAfterAddingCompressors_FailsAtBuild()   // documents an order dependence
        => Assert.Throws<InvalidOperationException>(() => CompressorOptionsBuilder.Create().UseFastCompressor().WithFormat(IsoCompressionFormat.ZSO).Build());

    // ---- Build --------------------------------------------------------------

    [Fact]
    public void Build_WithNoCompressors_Throws()
        => Assert.Throws<InvalidOperationException>(() => CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO).ClearCompressors().Build());

    [Theory]
    [InlineData(IsoCompressionFormat.CSO, CompressionAlgorithm.Deflate, true)]
    [InlineData(IsoCompressionFormat.CSO, CompressionAlgorithm.Lz4, false)]
    [InlineData(IsoCompressionFormat.ZSO, CompressionAlgorithm.Lz4, true)]
    [InlineData(IsoCompressionFormat.ZSO, CompressionAlgorithm.Deflate, false)]
    public void Build_ChecksFormatCompatibility(IsoCompressionFormat format, CompressionAlgorithm algorithm, bool valid)
    {
        var b = CompressorOptionsBuilder.Create().WithFormat(format).AddCompressor("probe", algorithm, Desc("probe").Compress);

        if (valid) Assert.NotNull(b.Build());
        else Assert.Contains("probe", Assert.Throws<InvalidOperationException>(b.Build).Message);
    }

    [Fact]
    public void Build_ProducesASnapshot()
    {
        var b = CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO).WithWorkerCount(2).WithBlockSize(4096);
        var options = b.Build();

        b.ClearCompressors().WithWorkerCount(9).WithBlockSize(null);

        Assert.Equal(AllDeflateKeys, Keys(options));
        Assert.Equal(2, options.WorkerCount);
        Assert.Equal(4096u, options.BlockSize);
    }

    [Fact]
    public void Build_CalledTwice_ReturnsIndependentCompressorArrays()
    {
        var b = CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO);

        Assert.NotSame(b.Build().Compressors, b.Build().Compressors);
    }

    // ---- Temp file provider ---------------------------------------------------

    [Fact]
    public void TempFileProvider_CanBeReplacedAndRestored()
    {
        var b = CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO);
        var original = b.Build().TempFileProvider;
        var custom = Mock.Of<ITempFileProvider>();

        Assert.Same(custom, b.UseTempFileProvider(custom).Build().TempFileProvider);
        Assert.Same(original, b.UseDefaultTempFileProvider().Build().TempFileProvider);
    }

    [Fact]
    public void UseTempFileProvider_Null_Throws()
        => Assert.Throws<ArgumentNullException>("tempProvider", () => CompressorOptionsBuilder.Create().UseTempFileProvider(null!));

    // ---- Format / algorithm compatibility ----------------------------------------

    private static bool IsValidPair(IsoCompressionFormat format, CompressionAlgorithm algorithm)
        => (format, algorithm) is (IsoCompressionFormat.CSO, CompressionAlgorithm.Deflate)
                               or (IsoCompressionFormat.ZSO, CompressionAlgorithm.Lz4);

    /// <summary>Every (format, algorithm) pair from the enums, so a newly added member must be classified explicitly.</summary>
    public static TheoryData<IsoCompressionFormat, CompressionAlgorithm, bool> AllPairs()
    {
        var data = new TheoryData<IsoCompressionFormat, CompressionAlgorithm, bool>();
        foreach (var format in Enum.GetValues<IsoCompressionFormat>())
            foreach (var algorithm in Enum.GetValues<CompressionAlgorithm>())
                data.Add(format, algorithm, IsValidPair(format, algorithm));
        return data;
    }

    [Theory]
    [MemberData(nameof(AllPairs))]
    public void Build_AcceptsOnlyCsoWithDeflate_AndZsoWithLz4(IsoCompressionFormat format, CompressionAlgorithm algorithm, bool valid)
    {
        var builder = CompressorOptionsBuilder.Create().WithFormat(format).AddCompressor("probe", algorithm, Desc("probe").Compress);

        if (valid)
        {
            Assert.Equal(["probe"], Keys(builder.Build()));
        }
        else
        {
            var ex = Assert.Throws<InvalidOperationException>(builder.Build);
            Assert.Contains($"probe ({algorithm})", ex.Message);
            Assert.Contains(format.ToString(), ex.Message);
        }
    }

    [Theory]
    [InlineData(IsoCompressionFormat.CSO, CompressionAlgorithm.Deflate, CompressionAlgorithm.Lz4)]
    [InlineData(IsoCompressionFormat.ZSO, CompressionAlgorithm.Lz4, CompressionAlgorithm.Deflate)]
    public void Build_OneIncompatibleCompressor_RejectsTheWholeSet_AndNamesOnlyTheOffender(
        IsoCompressionFormat format, CompressionAlgorithm valid, CompressionAlgorithm invalid)
    {
        var builder = CompressorOptionsBuilder.Create().WithFormat(format)
            .AddCompressor("good", valid, Desc("good").Compress)
            .AddCompressor("bad", invalid, Desc("bad").Compress);

        var ex = Assert.Throws<InvalidOperationException>(builder.Build);

        Assert.Contains($"bad ({invalid})", ex.Message);
        Assert.DoesNotContain("good", ex.Message);
    }

    [Fact]
    public void Build_SeveralIncompatibleCompressors_AreAllReported()
    {
        var builder = CompressorOptionsBuilder.Create().WithFormat(IsoCompressionFormat.CSO)
            .AddCompressor("ok", CompressionAlgorithm.Deflate, Desc("ok").Compress)
            .AddCompressor("bad1", CompressionAlgorithm.Lz4, Desc("bad1").Compress)
            .AddCompressor("bad2", CompressionAlgorithm.Lz4, Desc("bad2").Compress);

        var ex = Assert.Throws<InvalidOperationException>(builder.Build);

        Assert.Contains("bad1", ex.Message);
        Assert.Contains("bad2", ex.Message);
        Assert.DoesNotContain("ok", ex.Message);
    }

    [Theory]
    [InlineData(true)]      // format chosen before the compressors
    [InlineData(false)]     // format chosen after, so the check must happen at Build, not at Add
    public void Build_Validation_DoesNotDependOnCallOrder(bool formatFirst)
    {
        var builder = CompressorOptionsBuilder.Create();
        if (formatFirst) builder.WithFormat(IsoCompressionFormat.ZSO);
        builder.AddCompressor("deflate", CompressionAlgorithm.Deflate, Desc("deflate").Compress);
        if (!formatFirst) builder.WithFormat(IsoCompressionFormat.ZSO);

        Assert.Throws<InvalidOperationException>(builder.Build);
    }

    [Fact]
    public void Build_BuiltInHelpers_AreRejectedForTheWrongFormat()
    {
        var csoWithLz4 = Assert.Throws<InvalidOperationException>(
            CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO).AddLz4().Build);
        Assert.Contains("Lz4", csoWithLz4.Message);

        var zsoWithDeflate = Assert.Throws<InvalidOperationException>(
            CompressorOptionsBuilder.Create(IsoCompressionFormat.ZSO).AddAllDeflateStrategies().Build);
        foreach (var key in AllDeflateKeys) Assert.Contains(key, zsoWithDeflate.Message);
    }

    [Fact]
    public void Build_AfterAFailedBuild_RemovingTheOffenderMakesItSucceed()
    {
        var builder = CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO).AddLz4Brute();
        Assert.Throws<InvalidOperationException>(builder.Build);

        builder.RemoveCompressor("Lz4Brute");                      // the exact key; RemoveLz4Brute() has the casing bug

        Assert.Equal(AllDeflateKeys, Keys(builder.Build()));       // the failed Build did not modify the builder
    }

    [Fact]
    public void WithFormat_UndefinedValue_IsRejectedImmediately()
        => Assert.Throws<ArgumentOutOfRangeException>("format", () => CompressorOptionsBuilder.Create().WithFormat((IsoCompressionFormat)99));
}

