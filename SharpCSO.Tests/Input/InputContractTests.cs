using System.Threading.Channels;
using SharpCSO.Input;

namespace SharpCSO.Tests.Input;

public abstract class InputContractTests
{
    protected const int Sector = 2048;

    // Real inputs are expensive, so use a few meaningful combinations rather than a full grid.
    private static readonly (int BlockSize, int Capacity, int Workers)[] Combos =
    [
        (2048, 1, 1),         // smallest blocks, no pipelining
        (4096, 2, 2),
        (65536, 4, 4),        // several workers: ordering is exercised by the reference comparison
        (1 << 20, 2, 3),      // block larger than many test files
    ];

    protected abstract string ExpectedFormat { get; }

    protected abstract bool ExpectedIsCompressed { get; }

    protected abstract IReadOnlyList<InputTestCase> Cases { get; }
    protected virtual IReadOnlyList<string> CorruptInputs => [];

    protected virtual CancellationToken Ct => TestContext.Current.CancellationToken;
    protected abstract ValueTask<IInput> OpenAsync(string inputPath, CancellationToken ct);
    protected virtual IReadOnlyList<int> BlockSizeCandidates => [2048, 4096, 8192, 65536, 1 << 20, 1 << 22];   // override if an implementation restricts block sizes

    private IEnumerable<(InputTestCase Case, int BlockSize)> OddTails()
        => RequireCases().SelectMany(c => BlockSizeCandidates.Where(b => c.ReferenceLength % b != 0).Take(2).Select(b => (c, b)));


    // ---- helpers ----------------------------------------------------------

    protected static InputOptions Options(int blockSize, int capacity, int workers) => new()
    {
        BlockSize = blockSize,
        RequestedCapacity = capacity,
        WorkerCount = workers,
    };

    protected static CancellationTokenSource WithTimeout()
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(60));       // real files take longer than synthetic ones
        return cts;
    }

    private IReadOnlyList<InputTestCase> RequireCases()
    {
        if (Cases.Count == 0) Assert.Skip($"No test data found under '{TestData.Root}'.");
        return Cases;
    }

    private InputTestCase Smallest() => RequireCases().MinBy(c => c.ReferenceLength)!;

    private InputTestCase Largest(long minBytes)
    {
        var largest = RequireCases().MaxBy(c => c.ReferenceLength)!;
        if (largest.ReferenceLength < minBytes)
            Assert.Skip($"Needs a reference of at least {minBytes:N0} bytes; the largest is {largest.ReferenceLength:N0}.");
        return largest;
    }

    /// <summary>
    /// Streams the delivered blocks and compares each against the reference file at the matching offset.
    /// Nothing is buffered beyond one block. Every item is disposed. Returns the number of blocks.
    /// </summary>
    protected static async Task<int> AssertMatchesReferenceAsync(
     ChannelReader<StreamedInputData> reader, InputTestCase testCase, int blockSize, string context, CancellationToken ct)
    {
        await using var reference = new FileStream(testCase.ReferencePath, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
            BufferSize = 0,
        });

        var expected = new byte[blockSize];
        long offset = 0;
        int blocks = 0;

        await foreach (var item in reader.ReadAllAsync(ct))
        {
            using (item)
            {
                if (item.Length != blockSize)
                    Assert.Fail($"{context}: block {blocks} has Length {item.Length:N0}; every block, including the last, must be exactly {blockSize:N0} bytes.");
                if (item.SectorData.Memory.Length < blockSize)
                    Assert.Fail($"{context}: block {blocks} owns a {item.SectorData.Memory.Length:N0}-byte buffer, smaller than its Length.");

                int read = await reference.ReadAtLeastAsync(expected.AsMemory(0, blockSize), blockSize, throwOnEndOfStream: false, ct);
                if (read == 0)
                    Assert.Fail($"{context}: block {blocks} starts at byte {offset:N0}, at or past the end of the reference ({reference.Length:N0}); no block may consist only of padding.");

                var problem = FindProblem(item.SectorData.Memory[..blockSize], expected.AsMemory(0, blockSize), read, offset);
                if (problem is not null) Assert.Fail($"{context}: block {blocks} {problem}.");

                offset += read;
                blocks++;
            }
        }

        Assert.True(offset == reference.Length, $"{context}: delivered {offset:N0} bytes of image data but the reference has {reference.Length:N0}.");
        return blocks;
    }

    // Non-async on purpose: Span locals can't live in async methods before C# 13.
    private static string? FindProblem(ReadOnlyMemory<byte> actual, ReadOnlyMemory<byte> expected, int realBytes, long offset)
    {
        var a = actual.Span;
        int common = a[..realBytes].CommonPrefixLength(expected.Span[..realBytes]);
        if (common != realBytes) return $"differs from the reference at byte {offset + common:N0}";

        int nonZero = a[realBytes..].IndexOfAnyExcept((byte)0);
        return nonZero >= 0 ? $"has a non-zero padding byte at image offset {offset + realBytes + nonZero:N0}" : null;
    }

    // ---- Info -------------------------------------------------------------

    [Fact]
    public async Task Info_MatchesInputAndReference()
    {
        foreach (var testCase in RequireCases())
        {
            using var cts = WithTimeout();
            await using var input = await OpenAsync(testCase.InputPath, cts.Token);

            Assert.True(ExpectedFormat == input.Info.Format, $"[{testCase.Name}] format");
            Assert.True(ExpectedIsCompressed == input.Info.IsCompressed, $"[{testCase.Name}] is compressed?");
            Assert.True(testCase.ReferenceLength == input.Info.UncompressedLength, $"[{testCase.Name}] uncompressed length");
            Assert.True((long?)testCase.InputLength == input.Info.CompressedLength, $"[{testCase.Name}] compressed length");
        }
    }

    // ---- Data fidelity against the reference -----------------------------

    [Fact]
    public async Task GetChannelReader_DeliversReferenceContent_ForAllOptionCombos()
    {
        foreach (var testCase in RequireCases())
            foreach (var (blockSize, capacity, workers) in Combos)
            {
                var context = $"{testCase.Name} [block={blockSize}, capacity={capacity}, workers={workers}]";
                using var cts = WithTimeout();
                await using var input = await OpenAsync(testCase.InputPath, cts.Token);

                var reader = await input.GetChannelReaderAsync(Options(blockSize, capacity, workers), cts.Token);
                int blocks = await AssertMatchesReferenceAsync(reader, testCase, blockSize, context, cts.Token);

                Assert.True(blocks > 0, $"{context}: no blocks were delivered.");
                await reader.Completion.WaitAsync(cts.Token);
                Assert.True(reader.Completion.IsCompletedSuccessfully, $"{context}: channel did not complete successfully.");
            }
    }

    // ---- Options validation ----------------------------------------------

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(-2048, 1, 1)]
    [InlineData(2048, 0, 1)]
    [InlineData(2048, -1, 1)]
    [InlineData(2048, 1, 0)]
    [InlineData(2048, 1, -1)]
    public async Task GetChannelReader_InvalidOptions_Throws(int blockSize, int capacity, int workers)
    {
        using var cts = WithTimeout();
        await using var input = await OpenAsync(Smallest().InputPath, cts.Token);

        await Assert.ThrowsAnyAsync<ArgumentException>(
            () => input.GetChannelReaderAsync(Options(blockSize, capacity, workers), cts.Token));
    }

    [Fact]
    public async Task GetChannelReader_NullOptions_Throws()
    {
        using var cts = WithTimeout();
        await using var input = await OpenAsync(Smallest().InputPath, cts.Token);

        await Assert.ThrowsAsync<ArgumentNullException>(() => input.GetChannelReaderAsync(null!, cts.Token));
    }

    // ---- Back-pressure ----------------------------------------------------

    [Fact]
    public async Task Producer_DoesNotRunAheadOfRequestedCapacity()
    {
        var testCase = Largest(minBytes: 64 * Sector);
        using var cts = WithTimeout();
        await using var input = await OpenAsync(testCase.InputPath, cts.Token);

        var reader = await input.GetChannelReaderAsync(Options(Sector, capacity: 2, workers: 1), cts.Token);

        await Task.Delay(250, cts.Token);

        Assert.False(reader.Completion.IsCompleted, "Producer finished without any consumer.");
        if (reader.CanCount)
            Assert.True(reader.Count <= 2, $"Channel holds {reader.Count} items, capacity was 2.");

        await AssertMatchesReferenceAsync(reader, testCase, Sector, testCase.Name, cts.Token);
    }

    // ---- Cancellation -----------------------------------------------------

    [Fact]
    public async Task GetChannelReader_PreCancelledToken_Throws()
    {
        await using var input = await OpenAsync(Smallest().InputPath, TestContext.Current.CancellationToken);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            var reader = await input.GetChannelReaderAsync(Options(Sector, 1, 1), cts.Token);
            await foreach (var item in reader.ReadAllAsync(TestContext.Current.CancellationToken))
                item.Dispose();
        });
    }

    [Fact]
    public async Task GetChannelReader_CancelledMidStream_SurfacesCancellationToConsumer()
    {
        var testCase = Largest(minBytes: 64 * Sector);
        using var timeout = WithTimeout();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        await using var input = await OpenAsync(testCase.InputPath, timeout.Token);

        var reader = await input.GetChannelReaderAsync(Options(Sector, 1, 1), cts.Token);

        using (await reader.ReadAsync(timeout.Token)) { }     // consume one block, then cancel
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var item in reader.ReadAllAsync(timeout.Token))
                item.Dispose();
        });
    }

    // ---- Disposal ---------------------------------------------------------

    [Fact]
    public async Task DisposeAsync_WhileProducing_StopsProducerAndCompletesChannel()
    {
        var testCase = Largest(minBytes: 64 * Sector);
        using var cts = WithTimeout();
        var input = await OpenAsync(testCase.InputPath, cts.Token);

        var reader = await input.GetChannelReaderAsync(Options(Sector, 1, 1), cts.Token);
        using (await reader.ReadAsync(cts.Token)) { }

        await input.DisposeAsync();                            // must not hang or throw

        await Record.ExceptionAsync(async () =>
        {
            await foreach (var item in reader.ReadAllAsync(cts.Token))
                item.Dispose();
        });

        Assert.False(cts.IsCancellationRequested, "Consumer timed out: channel never completed after disposal.");
    }

    [Fact]
    public async Task Dispose_IsIdempotent_AcrossSyncAndAsync()
    {
        var input = await OpenAsync(Smallest().InputPath, TestContext.Current.CancellationToken);

        await input.DisposeAsync();
        await input.DisposeAsync();
        input.Dispose();
        input.Dispose();
    }

    // ---- Corrupt inputs ---------------------------------------------------

    [Fact]
    public async Task CorruptInputs_FailInsteadOfDeliveringData()
    {
        if (CorruptInputs.Count == 0) Assert.Skip("No corrupt inputs configured.");

        foreach (var path in CorruptInputs)
        {
            using var cts = WithTimeout();

            // Failing at open time or through the channel are both acceptable; hanging or succeeding is not.
            await Assert.ThrowsAnyAsync<Exception>(async () =>
            {
                await using var input = await OpenAsync(path, cts.Token);
                var reader = await input.GetChannelReaderAsync(Options(65536, 2, 2), cts.Token);
                await foreach (var item in reader.ReadAllAsync(cts.Token))
                    item.Dispose();
            });

            Assert.False(cts.IsCancellationRequested, $"[{Path.GetFileName(path)}] timed out instead of failing.");
        }
    }

    [Fact]
    public async Task Info_FlagsCompressionCorrectly()
    {
        await using var input = await OpenAsync(Smallest().InputPath, Ct);

        Assert.Equal(ExpectedIsCompressed, input.Info.IsCompressed);
    }

    [Fact]
    public async Task GetChannelReader_AfterDispose_ThrowsObjectDisposed()
    {
        var input = await OpenAsync(Smallest().InputPath, Ct);
        await input.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => input.GetChannelReaderAsync(Options(Sector, 1, 1), Ct));
    }

    [Fact]
    [Trait("Flaky", "Flaky")]
    public async Task OddTail_LastBlockIsZeroPaddedToTheBlockSize()
    {
        var tails = OddTails().ToList();
        if (tails.Count == 0)
            Assert.Skip("No test image has an odd tail. Add an 'odd-tail' fixture whose length is 2048 * an odd number, e.g. 37 sectors.");

        foreach (var (testCase, blockSize) in tails)
        {
            using var cts = WithTimeout();
            await using var input = await OpenAsync(testCase.InputPath, cts.Token);
            var reader = await input.GetChannelReaderAsync(Options(blockSize, 2, 2), cts.Token);

            int blocks = await AssertMatchesReferenceAsync(reader, testCase, blockSize, $"{testCase.Name} [block={blockSize}]", cts.Token);

            long padded = (long)blocks * blockSize;
            Assert.True(padded > testCase.ReferenceLength && padded - testCase.ReferenceLength < blockSize,
                $"{testCase.Name} [block={blockSize}]: {padded:N0} delivered for a {testCase.ReferenceLength:N0}-byte image.");
        }
    }

    [Fact]
    public async Task ExactMultiple_DeliversNoExtraBlock()
    {
        var testCase = Smallest();                                  // every ISO is a whole number of 2048-byte sectors
        using var cts = WithTimeout();
        await using var input = await OpenAsync(testCase.InputPath, cts.Token);
        var reader = await input.GetChannelReaderAsync(Options(2048, 2, 2), cts.Token);

        int blocks = await AssertMatchesReferenceAsync(reader, testCase, 2048, testCase.Name, cts.Token);

        Assert.Equal(testCase.ReferenceLength / 2048, blocks);
    }

    [Fact]
    public async Task ImageSmallerThanOneBlock_DeliversASingleFullBlock()
    {
        var testCase = Smallest();
        bool tested = false;

        foreach (var blockSize in new[] { 1 << 22, 1 << 24 })
        {
            if (testCase.ReferenceLength >= blockSize) continue;

            using var cts = WithTimeout();
            await using var input = await OpenAsync(testCase.InputPath, cts.Token);
            var reader = await input.GetChannelReaderAsync(Options(blockSize, 1, 1), cts.Token);

            Assert.Equal(1, await AssertMatchesReferenceAsync(reader, testCase, blockSize, $"{testCase.Name} [block={blockSize}]", cts.Token));
            tested = true;
        }

        if (!tested) Assert.Skip($"The smallest image ({testCase.ReferenceLength:N0} bytes) is larger than every candidate block size.");
    }

    [Fact]
    public async Task Info_UncompressedLength_IsTheRealLength_NotThePaddedOne()
    {
        foreach (var (testCase, _) in OddTails().DistinctBy(t => t.Case))
        {
            await using var input = await OpenAsync(testCase.InputPath, Ct);

            Assert.Equal(testCase.ReferenceLength, input.Info.UncompressedLength);
        }
    }
}
