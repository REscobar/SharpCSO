namespace SharpCSO.Tests.Checksums;

using System.Linq;
using System.Security.Cryptography;
using SharpCSO.CHD;
using SharpCSO.Checksums;
using SharpCSO.Input;
using SharpCSO.Tests;
using SharpCSO.Tests.Input;
using Xunit;

public sealed class ChecksumCorpusTests
{
    private static readonly IInputFactory Factory = new InputFactoryBuilder().AddStandardFormats().AddFormat<ChdInputFormat>().Build();

    private static CancellationTokenSource WithTimeout(int minutes = 10)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromMinutes(minutes));
        return cts;
    }

    private static IReadOnlyList<InputTestCase> RequireCases(IReadOnlyList<InputTestCase> cases, string what = "test data")
    {
        if (cases.Count == 0) Assert.Skip($"No {what} found under '{TestData.Root}'.");
        return cases;
    }

    private static InputTestCase Smallest(IReadOnlyList<InputTestCase> cases) => cases.MinBy(c => c.ReferenceLength)!;

    private static IReadOnlyList<string> AllDefaultNames { get; } =
        [.. new ChecksumOptionsBuilder().AddDefaultHashes().Build().Checksums.Keys];

    /// <summary>Default algorithms narrowed to <paramref name="names"/>, so options match exactly what the oracle can answer.</summary>
    private static ChecksumOptions OptionsFor(IEnumerable<string> names, int workers = 2, bool upper = false)
    {
        var wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);

        var unknown = wanted.Where(n => !AllDefaultNames.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
        if (unknown.Count > 0) Assert.Fail($"No built-in algorithm named: {string.Join(", ", unknown)}.");

        var builder = new ChecksumOptionsBuilder().AddDefaultHashes().WithWorkerCount(workers);
        foreach (var name in AllDefaultNames.Where(n => !wanted.Contains(n))) builder.RemoveChecksum(name);

        return (upper ? builder.WithUppercase() : builder.WithLowercase()).Build();
    }

    private static async Task<ChecksumSummary> HashAsync(
        string path, ChecksumOptions options, IProgress<ChecksumProgress>? progress, CancellationToken ct)
    {
        await using var input = await Factory.CreateAsync(new FileInputSource(path), ct);
        return await Checksum.ComputeChecksumAsync(input, options, progress, ct);
    }

    private static void AssertSameHashes(string context, IReadOnlyDictionary<string, string> expected, IReadOnlyDictionary<string, string> actual)
    {
        var problems = new List<string>();

        foreach (var (name, hash) in expected)
        {
            if (!actual.TryGetValue(name, out var got)) problems.Add($"{name}: missing from the results");
            else if (!string.Equals(hash, got, StringComparison.Ordinal)) problems.Add($"{name}: expected {hash} but got {got}");
        }

        foreach (var name in actual.Keys.Where(k => !expected.ContainsKey(k)))
            problems.Add($"{name}: reported but not requested");

        Assert.True(problems.Count == 0, $"{context}:{Environment.NewLine}  {string.Join(Environment.NewLine + "  ", problems)}");
    }

    // ---- Independent oracle ----------------------------------------------

    [Fact]
    public async Task Results_MatchTheIndependentOracle_ForEveryFile()
    {
        foreach (var testCase in RequireCases(HashCorpus.All()))
        {
            using var cts = WithTimeout();
            var expected = testCase.Hashes;

            var summary = await HashAsync(testCase.InputPath, OptionsFor(expected.Keys), null, cts.Token);

            AssertSameHashes(testCase.Name, expected, summary.Results);
        }
    }

    [Fact]
    public async Task Results_CoverEveryBuiltInAlgorithm_ThePlatformSupports()
    {
        // Guards the oracle itself: a name missing here would silently shrink what the test above checks.
        var testCase = Smallest(RequireCases(HashCorpus.All()));

        var expected = testCase.Hashes;

        var unsupportedOnThisPlatform = new[] { "SHA3-256", "SHA3-384", "SHA3-512" }.Where(n => !expected.ContainsKey(n));
        Assert.Equal(
            AllDefaultNames.Except(unsupportedOnThisPlatform, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase),
            expected.Keys.Order(StringComparer.OrdinalIgnoreCase));
    }

    // ---- External-tool sidecars ------------------------------------------

    [Fact]
    public async Task Results_MatchExternalToolHashes_WhenASidecarExists()
    {
        var withSidecar = HashCorpus.All()
            .Select(c => (Case: c, Expected: c.Hashes))
            .Where(x => x.Expected is { Count: > 0 })
            .ToList();
        if (withSidecar.Count == 0) Assert.Skip("No .hashes sidecar files next to the reference ISOs.");

        foreach (var (testCase, expected) in withSidecar)
        {
            using var cts = WithTimeout();

            var summary = await HashAsync(testCase.InputPath, OptionsFor(expected!.Keys), null, cts.Token);

            AssertSameHashes($"{testCase.Name} vs {Path.GetFileName(Path.ChangeExtension(testCase.ReferencePath, ".hashes"))}",
                expected, summary.Results);
        }
    }

    // ---- Cross-format consistency ----------------------------------------

    [Fact]
    public async Task CompressedInput_HashesLikeItsPlainReferenceIso()
    {
        foreach (var testCase in RequireCases(HashCorpus.Compressed(), "compressed test data"))
        {
            using var cts = WithTimeout();
            var options = OptionsFor(AllDefaultNames.Where(n => !n.StartsWith("SHA3", StringComparison.Ordinal) || SHA3_256.IsSupported));

            var compressed = await HashAsync(testCase.InputPath, options, null, cts.Token);
            var plain = await HashAsync(testCase.ReferencePath, options, null, cts.Token);    // plain-ISO fallback path

            AssertSameHashes($"{testCase.Name} vs {Path.GetFileName(testCase.ReferencePath)}",
                plain.Results.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase), compressed.Results);
        }
    }

    // ---- Options ----------------------------------------------------------

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    public async Task Results_DoNotDependOnTheWorkerCount(int workers)
    {
        var cases = RequireCases(HashCorpus.Compressed(), "compressed test data");

        foreach (var testCase in cases.OrderBy(c => c.ReferenceLength).Take(2))          // the smallest few keep this fast
        {
            using var cts = WithTimeout();
            var expected = testCase.Hashes;

            var summary = await HashAsync(testCase.InputPath, OptionsFor(expected.Keys, workers), null, cts.Token);

            AssertSameHashes($"{testCase.Name} [workers={workers}]", expected, summary.Results);
        }
    }

    [Fact]
    public async Task UppercaseFormat_IsTheUppercaseOfLowercase_ForEveryAlgorithm()
    {
        var testCase = Smallest(RequireCases(HashCorpus.All()));
        using var cts = WithTimeout();
        var expected = testCase.Hashes;

        var lower = await HashAsync(testCase.InputPath, OptionsFor(expected.Keys, upper: false), null, cts.Token);
        var upper = await HashAsync(testCase.InputPath, OptionsFor(expected.Keys, upper: true), null, cts.Token);

        AssertSameHashes(testCase.Name,
            lower.Results.ToDictionary(kv => kv.Key, kv => kv.Value.ToUpperInvariant(), StringComparer.OrdinalIgnoreCase),
            upper.Results);
    }

    [Fact]
    public async Task ParallelRuns_DoNotInterfereWithEachOther()
    {
        var testCase = Smallest(RequireCases(HashCorpus.All()));
        using var cts = WithTimeout();
        var expected = testCase.Hashes;
        var options = OptionsFor(expected.Keys);

        var runs = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => HashAsync(testCase.InputPath, options, null, cts.Token)));

        for (int i = 0; i < runs.Length; i++)
            AssertSameHashes($"{testCase.Name} [parallel run {i}]", expected, runs[i].Results);   // catches static or shared-state bugs
    }

    // ---- Progress and timing ---------------------------------------------

    [Fact]
    public async Task Progress_ReflectsTheRealFile()
    {
        foreach (var testCase in RequireCases(HashCorpus.All()))
        {
            using var cts = WithTimeout();
            var progress = new RecordingProgress();

            await HashAsync(testCase.InputPath, OptionsFor(["MD5", "CRC32"]), progress, cts.Token);

            var reports = progress.Reports;
            Assert.True(reports.Count > 0, $"[{testCase.Name}] no progress was reported");

            var last = reports[^1];
            Assert.True((ulong)testCase.ReferenceLength == last.TotalBytes, $"[{testCase.Name}] total bytes {last.TotalBytes} vs reference {testCase.ReferenceLength}");
            Assert.True(last.BytesProcessed == last.TotalBytes, $"[{testCase.Name}] final report is not complete");
            Assert.True(last.BlocksProcessed == last.TotalBlocks, $"[{testCase.Name}] final block count is not complete");

            for (int i = 1; i < reports.Count; i++)
            {
                Assert.True(reports[i].BytesProcessed >= reports[i - 1].BytesProcessed, $"[{testCase.Name}] bytes went backwards at report {i}");
                Assert.True(reports[i].BlocksProcessed >= reports[i - 1].BlocksProcessed, $"[{testCase.Name}] blocks went backwards at report {i}");
            }
        }
    }

    [Fact]
    public async Task TotalOperationDuration_IsPositive_AndNeverExceedsTheWallClock()
    {
        var testCase = Smallest(RequireCases(HashCorpus.Compressed(), "compressed test data"));
        using var cts = WithTimeout();

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var summary = await HashAsync(testCase.InputPath, OptionsFor(["SHA-256"]), null, cts.Token);
        stopwatch.Stop();

        Assert.True(summary.TotalOperationDuration > TimeSpan.Zero);
        Assert.True(summary.TotalOperationDuration <= stopwatch.Elapsed + TimeSpan.FromMilliseconds(50),
            $"Reported {summary.TotalOperationDuration} but only {stopwatch.Elapsed} passed (opening the file is outside the measurement).");
    }

    // ---- Failure and cancellation ----------------------------------------

    [Fact]
    public async Task CorruptInputs_NeverProduceAHash()
    {
        var corrupt = HashCorpus.CorruptInputs();
        if (corrupt.Count == 0) Assert.Skip("No corrupt inputs configured.");

        foreach (var path in corrupt)
        {
            using var cts = WithTimeout();

            // Failing while opening or while hashing are both fine. Returning a value, or hanging, is not.
            await Assert.ThrowsAnyAsync<Exception>(
                () => HashAsync(path, OptionsFor(["CRC32", "SHA-256"]), null, cts.Token));

            Assert.False(cts.IsCancellationRequested, $"[{Path.GetFileName(path)}] timed out instead of failing.");
        }
    }

    [Fact]
    public async Task Cancellation_StopsARealRun()
    {
        var testCase = RequireCases(HashCorpus.All()).MaxBy(c => c.ReferenceLength)!;
        using var timeout = WithTimeout();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        var progress = new CancelOnFirstReportProgress(cts);

        var ex = await Record.ExceptionAsync(() => HashAsync(testCase.InputPath, OptionsFor(["CRC32"]), progress, cts.Token));

        Assert.False(timeout.IsCancellationRequested, "Timed out instead of honouring cancellation.");

        if (ex is null)
        {
            if (progress.FirstReportWasFinal) Assert.Skip($"'{testCase.Name}' is too small: it finished in a single report.");
            Assert.Fail("The run completed even though cancellation was requested after the first progress report.");
        }

        Assert.IsAssignableFrom<OperationCanceledException>(ex);
    }
}
