namespace SharpCSO.Tests.Checksums;

using System.Linq;
using SharpCSO.Checksums;
using SharpCSO.Checksums.Algorithms;
using Xunit;

public sealed class ChecksumOptionsBuilderTests
{
    private static ChecksumAlgorithmFactory Custom(string name) => new(name, () => new ProbeAlgorithm());

    private static readonly (string Name, Func<ChecksumOptionsBuilder, ChecksumOptionsBuilder> Add, Type Type)[] Named =
    [
        ("CRC32",    b => b.AddCrc32(),    typeof(Crc32Algorithm)),
        ("Adler32",  b => b.AddAdler32(),  typeof(Adler32Algorithm)),
        ("MD5",      b => b.AddMd5(),      typeof(Md5Algorithm)),
        ("XxHash3",  b => b.AddXxHash3(),  typeof(XxHash3Algorithm)),
        ("XxHash32", b => b.AddXxHash32(), typeof(XxHash32Algorithm)),
        ("XxHash64", b => b.AddXxHash64(), typeof(XxHash64Algorithm)),
        ("XxHash128",b => b.AddXxHash128(),typeof(XxHash128Algorithm)),
        ("SHA-1",    b => b.AddSha1(),     typeof(Sha1Algorithm)),
        ("SHA-256",  b => b.AddSha256(),   typeof(Sha256Algorithm)),
        ("SHA-384",  b => b.AddSha384(),   typeof(Sha384Algorithm)),
        ("SHA-512",  b => b.AddSha512(),   typeof(Sha512Algorithm)),
        ("SHA3-256", b => b.AddSha3_256(), typeof(Sha3_256Algorithm)),
        ("SHA3-384", b => b.AddSha3_384(), typeof(Sha3_384Algorithm)),
        ("SHA3-512", b => b.AddSha3_512(), typeof(Sha3_512Algorithm)),
    ];

    // ---- Build ------------------------------------------------------------

    [Fact]
    public void Build_WithNoChecksums_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new ChecksumOptionsBuilder().Build());
        Assert.Contains("checksum", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Build_AfterRemovingEveryChecksum_Throws()
    {
        var builder = new ChecksumOptionsBuilder().AddMd5().RemoveChecksum("MD5");
        Assert.Throws<InvalidOperationException>(builder.Build);
    }

    [Fact]
    public void Build_Defaults_AreSingleWorkerAndLowercase()
    {
        var options = new ChecksumOptionsBuilder().AddMd5().Build();

        Assert.Equal(1, options.WorkerCount);
        Assert.Equal("x", options.FormatSpecifier);
    }

    [Fact]
    public void Build_ProducesASnapshot_LaterBuilderChangesDoNotLeak()
    {
        var builder = new ChecksumOptionsBuilder().AddMd5().WithWorkerCount(2).WithLowercase();
        var options = builder.Build();

        builder.AddSha1().WithWorkerCount(8).WithUppercase().RemoveChecksum("MD5");

        Assert.Equal(["MD5"], options.Checksums.Keys);
        Assert.Equal(2, options.WorkerCount);
        Assert.Equal("x", options.FormatSpecifier);
    }

    [Fact]
    public void Build_CalledTwice_ReturnsIndependentOptions()
    {
        var builder = new ChecksumOptionsBuilder().AddMd5();

        var first = builder.Build();
        var second = builder.Build();

        Assert.NotSame(first, second);
        Assert.NotSame(first.Checksums, second.Checksums);
    }

    [Fact]
    public void BuiltChecksums_AreLookedUpCaseInsensitively()
    {
        var options = new ChecksumOptionsBuilder().AddSha256().Build();

        Assert.True(options.Checksums.ContainsKey("sha-256"));
        Assert.True(options.Checksums.ContainsKey("SHA-256"));
    }

    // ---- Fluent API -------------------------------------------------------

    [Fact]
    public void EveryConfigurationMethod_ReturnsTheSameBuilder()
    {
        var b = new ChecksumOptionsBuilder();
        var calls = new List<Func<ChecksumOptionsBuilder>>
        {
            () => b.WithWorkerCount(2),
            () => b.WithMaxWorkers(),
            () => b.AddChecksum(Custom("custom")),
            () => b.AddDefaultHashes(),
            () => b.RemoveChecksum("custom"),
            () => b.WithFormatSpecifier("x"),
            () => b.WithLowercase(),
            () => b.WithUppercase(),
        };
        calls.AddRange(Named.Select<(string Name, Func<ChecksumOptionsBuilder, ChecksumOptionsBuilder> Add, Type Type), Func<ChecksumOptionsBuilder>>(n => () => n.Add(b)));

        foreach (var call in calls) Assert.Same(b, call());
    }

    // ---- Named algorithms -------------------------------------------------

    [Fact]
    public void EachNamedAdd_RegistersExactlyOneFactory_WithTheRightNameAndType()
    {
        foreach (var (name, add, type) in Named)
        {
            var options = add(new ChecksumOptionsBuilder()).Build();

            var entry = Assert.Single(options.Checksums);
            Assert.True(name == entry.Key, $"[{name}] dictionary key was '{entry.Key}'");
            Assert.True(name == entry.Value.Name, $"[{name}] factory name was '{entry.Value.Name}'");

            using var algorithm = entry.Value.Create();
            Assert.True(type == algorithm.GetType(), $"[{name}] created {algorithm.GetType().Name}");
        }
    }

    [Fact]
    public void Factories_CreateAFreshInstanceEachCall()
    {
        foreach (var (name, add, _) in Named)
        {
            var factory = add(new ChecksumOptionsBuilder()).Build().Checksums[name];

            using var first = factory.Create();
            using var second = factory.Create();

            Assert.False(ReferenceEquals(first, second), $"[{name}] factory returned a shared instance");
        }
    }

    [Fact]
    public void AddDefaultHashes_RegistersEveryNamedAlgorithmOnce()
    {
        var options = new ChecksumOptionsBuilder().AddDefaultHashes().Build();

        Assert.Equal(
            Named.Select(n => n.Name).Order(StringComparer.OrdinalIgnoreCase),
            options.Checksums.Keys.Order(StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void AddDefaultHashes_IsIdempotent()
    {
        var options = new ChecksumOptionsBuilder().AddDefaultHashes().AddDefaultHashes().Build();
        Assert.Equal(Named.Length, options.Checksums.Count);
    }

    // ---- AddChecksum / RemoveChecksum -------------------------------------

    [Fact]
    public void AddChecksum_Null_Throws()
        => Assert.Throws<ArgumentNullException>("factory", () => new ChecksumOptionsBuilder().AddChecksum(null!));

    [Fact]
    public void AddChecksum_NullName_Throws()
        => Assert.Throws<ArgumentNullException>(() => new ChecksumOptionsBuilder().AddChecksum(new ChecksumAlgorithmFactory(null!, () => new ProbeAlgorithm())));

    [Fact]
    public void AddChecksum_CustomFactory_IsUsedAsGiven()
    {
        var factory = Custom("Mine");

        var options = new ChecksumOptionsBuilder().AddChecksum(factory).Build();

        Assert.Same(factory, options.Checksums["Mine"]);
    }

    [Fact]
    public void AddChecksum_SameNameTwice_KeepsOneEntry_AndTheLatestFactoryWins()
    {
        var first = Custom("Dup");
        var second = Custom("dup");                              // names are case-insensitive

        var options = new ChecksumOptionsBuilder().AddChecksum(first).AddChecksum(second).Build();

        Assert.Single(options.Checksums);
        Assert.Same(second, options.Checksums["DUP"]);
    }

    [Fact]
    public void AddChecksum_CustomFactory_CanReplaceABuiltInOne()
    {
        var custom = new ChecksumAlgorithmFactory("MD5", () => new ProbeAlgorithm());

        var options = new ChecksumOptionsBuilder().AddMd5().AddChecksum(custom).Build();

        Assert.Same(custom, options.Checksums["MD5"]);
    }

    [Fact]
    public void RemoveChecksum_RemovesByName_CaseInsensitively()
    {
        var options = new ChecksumOptionsBuilder().AddMd5().AddSha1().RemoveChecksum("md5").Build();

        Assert.Equal(["SHA-1"], options.Checksums.Keys);
    }

    [Fact]
    public void RemoveChecksum_UnknownName_IsANoOp()
    {
        var options = new ChecksumOptionsBuilder().AddMd5().RemoveChecksum("nope").Build();
        Assert.Single(options.Checksums);
    }

    [Fact]
    public void RemoveChecksum_Null_Throws()
        => Assert.Throws<ArgumentNullException>(() => new ChecksumOptionsBuilder().RemoveChecksum(null!));

    // ---- Worker count -----------------------------------------------------

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(256)]
    public void WithWorkerCount_AcceptsPositiveValues(int count)
        => Assert.Equal(count, new ChecksumOptionsBuilder().AddMd5().WithWorkerCount(count).Build().WorkerCount);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void WithWorkerCount_BelowOne_Throws(int count)
        => Assert.Throws<ArgumentOutOfRangeException>("count", () => new ChecksumOptionsBuilder().WithWorkerCount(count));

    [Fact]
    public void WithWorkerCount_LastCallWins()
        => Assert.Equal(3, new ChecksumOptionsBuilder().AddMd5().WithWorkerCount(8).WithWorkerCount(3).Build().WorkerCount);

    [Fact]
    public void WithMaxWorkers_UsesTheProcessorCount()
        => Assert.Equal(Environment.ProcessorCount, new ChecksumOptionsBuilder().AddMd5().WithMaxWorkers().Build().WorkerCount);

    [Fact]
    public void FailedWithWorkerCount_LeavesThePreviousValue()
    {
        var builder = new ChecksumOptionsBuilder().AddMd5().WithWorkerCount(5);

        Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithWorkerCount(0));

        Assert.Equal(5, builder.Build().WorkerCount);
    }

    // ---- Format specifier -------------------------------------------------

    [Fact]
    public void WithLowercase_And_WithUppercase_SetTheSpecifier()
    {
        Assert.Equal("x", new ChecksumOptionsBuilder().AddMd5().WithUppercase().WithLowercase().Build().FormatSpecifier);
        Assert.Equal("X", new ChecksumOptionsBuilder().AddMd5().WithLowercase().WithUppercase().Build().FormatSpecifier);
    }

    [Theory]
    [InlineData("x")]
    [InlineData("X")]
    public void WithFormatSpecifier_AcceptsDocumentedValues(string format)
        => Assert.Equal(format, new ChecksumOptionsBuilder().AddMd5().WithFormatSpecifier(format).Build().FormatSpecifier);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void WithFormatSpecifier_NullOrBlank_Throws(string? format)
        => Assert.ThrowsAny<ArgumentException>(() => new ChecksumOptionsBuilder().WithFormatSpecifier(format!));

    // ---- Known gaps: these fail against the current implementation --------

    [Theory]
    [InlineData("d")]
    [InlineData("banana")]
    [InlineData("x2")]
    public void WithFormatSpecifier_ValuesOtherThanXAndUpperX_Throw(string format)
        => Assert.Throws<ArgumentException>(() => new ChecksumOptionsBuilder().WithFormatSpecifier(format));

    [Fact]
    public void AddChecksum_NullCreateDelegate_Throws()
        => Assert.ThrowsAny<ArgumentException>(() => new ChecksumOptionsBuilder().AddChecksum(new ChecksumAlgorithmFactory("Broken", null!)));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void AddChecksum_BlankName_Throws(string name)
        => Assert.Throws<ArgumentException>(() => new ChecksumOptionsBuilder().AddChecksum(Custom(name)));
}
