using System.Threading.Channels;
using SharpCSO.CHD;
using SharpCSO.Cli;
using SharpCSO.Input;

namespace SharpCSO.Tests.Input;

internal static class FileHandles
{
    /// <summary>Fails if something still holds the file open (sharing is enforced by the OS or by flock on Unix).</summary>
    public static void AssertReleased(string path)
    {
        var ex = Record.Exception(() =>
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        });

        Assert.True(ex is null, $"'{Path.GetFileName(path)}' is still held open ({ex?.GetType().Name}).");
    }
    public static void AssertReleasedOrThrow(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);   // throws IOException while held
    }
}

public abstract class TempFilesTestBase : IDisposable
{
    private readonly List<string> files = [];

    protected string TempFile(byte[] content, string extension = ".bin")
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}{extension}");
        File.WriteAllBytes(path, content);
        files.Add(path);
        return path;
    }

    public void Dispose()
    {
        foreach (var file in files) try { File.Delete(file); } catch (IOException) { }
    }
}

public sealed class ChdInputFormatTests : InputFormatContractTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected override bool RequiresPath => true;
    protected override IInputFormat CreateFormat() => new ChdInputFormat();
    protected override byte[] ValidHeader => "MComprHD"u8.ToArray();
    protected override IReadOnlyList<InputTestCase> Cases { get; } = TestData.Valid("chd");
    protected override IReadOnlyList<string> CorruptInputs { get; } = TestData.Corrupt("chd");

    [Fact]
    public void Identity_IsChdWithAnEightByteHeader()
    {
        var format = CreateFormat();

        Assert.Equal("CHD", format.Name);
        Assert.Equal(8, format.HeaderSize);
    }

    [Theory]
    [InlineData("MComprHD", true)]
    [InlineData("mcomprhd", false)]            // the magic is case-sensitive
    [InlineData("MComprHE", false)]
    [InlineData(" MComprH", false)]            // shifted by one byte
    [InlineData("CISO\0\0\0\0", false)]        // another format's header
    public void IsMatch_ComparesTheEightMagicBytes(string header, bool expected)
        => Assert.Equal(expected, CreateFormat().IsMatch(System.Text.Encoding.ASCII.GetBytes(header)));

    [Fact]
    public void IsMatch_IgnoresWhatFollowsTheMagic()
    {
        var header = new byte[64];
        "MComprHD"u8.CopyTo(header);
        new Random(1).NextBytes(header.AsSpan(8));

        Assert.True(CreateFormat().IsMatch(header));
    }

    [Fact]
    public async Task CanOpenAsync_PathSource_ReturnsTrue_WithoutTouchingTheFile()
    {
        var source = new FileInputSource(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.chd"));   // does not exist

        Assert.True(await CreateFormat().CanOpenAsync(source, Ct));
    }

    [Fact] // GAP: nameof(source) is passed as the message, so ParamName is null and the message says only "source".
    public async Task OpenAsync_SourceWithoutAPath_ThrowsArgumentExceptionNamingTheParameter()
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(
            () => CreateFormat().OpenAsync(new FakeSource(ValidHeader), Ct).AsTask());

        Assert.Equal("source", ex.ParamName);
        Assert.Contains("path", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task OpenAsync_MissingFile_Throws()
    {
        var source = new FileInputSource(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.chd"));

        await Assert.ThrowsAsync<FileNotFoundException>(() => CreateFormat().OpenAsync(source, Ct).AsTask());
    }

    [Fact] // GAP: CreateAsync opens the FileStream and never closes it when ChdFile.Open fails.
    public async Task OpenAsync_CorruptFiles_ThrowAndReleaseTheFile()
    {
        if (CorruptInputs.Count == 0) Assert.Skip("No corrupt CHD inputs configured.");

        foreach (var path in CorruptInputs)
        {
            await Assert.ThrowsAnyAsync<Exception>(() => CreateFormat().OpenAsync(new FileInputSource(path), Ct).AsTask());

            FileHandles.AssertReleased(path);
        }
    }

    [Fact] // GAP: same leak when InitAsync rejects the CHD (the ChdInput that was just built is never disposed).
    [Trait("Flaky", "Flaky")]
    public async Task OpenAsync_UnsupportedChd_ThrowsNotSupported_AndReleasesTheFile()
    {
        var unsupported = TestData.Unsupported("chd");
        if (unsupported.Count == 0) Assert.Skip($"No unsupported CHDs under '{TestData.Root}/unsupported'.");

        foreach (var path in unsupported)
        {
            await Assert.ThrowsAsync<NotSupportedException>(() => CreateFormat().OpenAsync(new FileInputSource(path), Ct).AsTask());

            FileHandles.AssertReleased(path);
        }
    }

    [Fact]
    [Trait("Flaky", "Flaky")]
    public async Task OpenedInput_OwnsTheFile_UntilDisposed()
    {
        if (Cases.Count == 0) Assert.Skip($"No CHD test data under '{TestData.Root}'.");
        var path = Cases[0].InputPath;

        var input = await CreateFormat().OpenAsync(new FileInputSource(path), Ct);
        Assert.Throws<IOException>(() => FileHandles.AssertReleasedOrThrow(path));     // held while the input lives

        await input.DisposeAsync();
        FileHandles.AssertReleased(path);
    }
}

public sealed class ChdInputTests : InputContractTests
{
    protected override string ExpectedFormat => "CHD";
    protected override IReadOnlyList<InputTestCase> Cases { get; } = TestData.Valid("chd");
    protected override IReadOnlyList<string> CorruptInputs { get; } = TestData.Corrupt("chd");

    protected override bool ExpectedIsCompressed => true;

    protected override async ValueTask<IInput> OpenAsync(string inputPath, CancellationToken ct)
        => await ChdInput.CreateAsync(inputPath, ct);

    private IReadOnlyList<InputTestCase> Required()
    {
        if (Cases.Count == 0) Assert.Skip($"No CHD test data under '{TestData.Root}'.");
        return Cases;
    }

    // ---- Resizing hunks into blocks -------------------------------------------

    public static TheoryData<int, int> BlockShapes => new()
    {
        { 2048, 1 },          // smaller than any hunk
        { 4096, 3 },
        { 16384, 2 },         // often exactly one hunk: the zero-copy path
        { 49152, 2 },         // several hunks per block
        { 5000, 2 },          // not a divisor of the hunk: every boundary falls mid-chunk
        { 100_000, 4 },
        { 1 << 22, 1 },       // larger than most test images: one short block
    };

    [Theory]
    [Trait("Flaky", "Flaky")]
    [MemberData(nameof(BlockShapes))]
    public async Task Resizer_ReproducesTheReference_ForAnyBlockSize(int blockSize, int capacity)
    {
        foreach (var testCase in Required())
        {
            using var cts = WithTimeout();
            await using var input = await OpenAsync(testCase.InputPath, cts.Token);

            var reader = await input.GetChannelReaderAsync(Options(blockSize, capacity, workers: 2), cts.Token);

            await AssertMatchesReferenceAsync(reader, testCase, blockSize, $"{testCase.Name} [block={blockSize}, capacity={capacity}]", cts.Token);
        }
    }

    [Fact] // GAP: the resizer emits a short final block, and the last hunk is delivered whole, so data can run past the declared length.
    public async Task DeliveredBytes_AreTheDeclaredLengthRoundedUpToWholeBlocks()
    {
        foreach (var testCase in Required())
            foreach (var blockSize in new[] { 16384, 65536, 100_000 })
            {
                using var cts = WithTimeout();
                await using var input = await OpenAsync(testCase.InputPath, cts.Token);
                var reader = await input.GetChannelReaderAsync(Options(blockSize, 2, 2), cts.Token);

                long delivered = 0;
                int blocks = 0;
                await foreach (var item in reader.ReadAllAsync(cts.Token))
                {
                    using (item) { delivered += item.Length; blocks++; }
                }

                long declared = input.Info.UncompressedLength;
                long expectedBlocks = (declared + blockSize - 1) / blockSize;
                Assert.True(blocks == expectedBlocks && delivered == expectedBlocks * blockSize,
                    $"[{testCase.Name}, block={blockSize}] declared {declared:N0}: expected {expectedBlocks:N0} full blocks ({expectedBlocks * blockSize:N0} bytes) but got {blocks:N0} blocks and {delivered:N0} bytes.");
            }
    }

    [Fact]
    public async Task GetChannelReader_CalledTwiceInSequence_DeliversTheImageBothTimes()
    {
        var testCase = Required().MinBy(c => c.ReferenceLength)!;
        using var cts = WithTimeout();
        await using var input = await OpenAsync(testCase.InputPath, cts.Token);

        for (int pass = 1; pass <= 2; pass++)
        {
            var reader = await input.GetChannelReaderAsync(Options(16384, 2, 2), cts.Token);
            await AssertMatchesReferenceAsync(reader, testCase, 16384, $"{testCase.Name} pass {pass}", cts.Token);
        }
    }

    [Fact]
    public async Task ConcurrentReaders_DoNotInterfere()
    {
        var testCase = Required().MinBy(c => c.ReferenceLength)!;
        using var cts = WithTimeout();
        await using var input = await OpenAsync(testCase.InputPath, cts.Token);

        var readers = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => input.GetChannelReaderAsync(Options(8192, 2, 2), cts.Token)));

        await Task.WhenAll(readers.Select((r, i) => AssertMatchesReferenceAsync(r, testCase, 8192, $"{testCase.Name} reader {i}", cts.Token)));
    }

    // ---- Info ---------------------------------------------------------------------

    [Fact]
    public async Task Info_IsAvailableImmediately_WithoutReadingAnything()
    {
        foreach (var testCase in Required())
        {
            await using var input = await OpenAsync(testCase.InputPath, Ct);

            Assert.Equal("CHD", input.Info.Format);
            Assert.True(input.Info.IsCompressed);                                       // ADAPT: the bool behind InputInfo
            Assert.True(testCase.InputLength == input.Info.CompressedLength, $"[{testCase.Name}] compressed length");
            Assert.True(testCase.ReferenceLength == input.Info.UncompressedLength, $"[{testCase.Name}] uncompressed length");
        }
    }

    // ---- Options validation: CHD-specific gaps --------------------------------------

    [Fact] // GAP: WorkerCount is ignored (the pipeline uses Environment.ProcessorCount), so 0 or -1 passes silently.
    public async Task GetChannelReader_NonPositiveWorkerCount_Throws()
    {
        await using var input = await OpenAsync(Required()[0].InputPath, Ct);

        await Assert.ThrowsAnyAsync<ArgumentException>(() => input.GetChannelReaderAsync(Options(2048, 1, 0), Ct));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => input.GetChannelReaderAsync(Options(2048, 1, -1), Ct));
    }

    // ---- Disposal --------------------------------------------------------------------

    [Fact]
    public async Task DisposeAsync_ReleasesTheChdFile()
    {
        var path = Required()[0].InputPath;
        var input = await OpenAsync(path, Ct);

        await input.DisposeAsync();

        FileHandles.AssertReleased(path);
    }

    [Fact]
    public async Task Dispose_ReleasesTheChdFile()
    {
        var path = Required()[0].InputPath;
        var input = await OpenAsync(path, Ct);

        input.Dispose();

        FileHandles.AssertReleased(path);
    }
}

public sealed class ChdInputCreateTests : TempFilesTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreateAsync_MissingFile_Throws()
        => await Assert.ThrowsAsync<FileNotFoundException>(
            () => ChdInput.CreateAsync(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.chd"), Ct));

    [Fact] // GAP: the FileStream is never closed when ChdFile.Open fails, and the exception carries no message or error code.
    public async Task CreateAsync_NotAChdFile_Throws_AndReleasesTheFile()
    {
        var buffer = new byte[4096];
        new Random(5).NextBytes(buffer);
        var path = TempFile(buffer, ".chd");

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => ChdInput.CreateAsync(path, Ct));

        Assert.False(string.IsNullOrWhiteSpace(ex.Message) || ex.Message.StartsWith("Operation is not valid"), "The failure should say why the file was rejected.");
        FileHandles.AssertReleased(path);
    }

    [Fact] // GAP: a header-only file is rejected the same way, and leaks the same way.
    public async Task CreateAsync_MagicOnly_Throws_AndReleasesTheFile()
    {
        var path = TempFile("MComprHD"u8.ToArray(), ".chd");

        await Assert.ThrowsAnyAsync<Exception>(() => ChdInput.CreateAsync(path, Ct));

        FileHandles.AssertReleased(path);
    }

    [Fact] // GAP: InitAsync throws NotSupportedException after the ChdInput was built; nobody disposes it.
    public async Task CreateAsync_UnsupportedChd_ThrowsNotSupported_AndReleasesTheFile()
    {
        var unsupported = TestData.Unsupported("chd");
        if (unsupported.Count == 0) Assert.Skip($"No unsupported CHDs under '{TestData.Root}/unsupported'.");

        foreach (var path in unsupported)
        {
            await Assert.ThrowsAsync<NotSupportedException>(() => ChdInput.CreateAsync(path, Ct));

            FileHandles.AssertReleased(path);
        }
    }

    [Fact] // GAP: corrupt CHDs are rejected, but the stream is left open.
    public async Task CreateAsync_CorruptFiles_ReleaseTheFile()
    {
        var corrupt = TestData.Corrupt("chd");
        if (corrupt.Count == 0) Assert.Skip($"No corrupt CHDs under '{TestData.Root}/corrupt'.");

        foreach (var path in corrupt)
        {
            await Assert.ThrowsAnyAsync<Exception>(() => ChdInput.CreateAsync(path, Ct));

            FileHandles.AssertReleased(path);
        }
    }

    [Fact] // CreateAsync should observe its token before opening anything.
    public async Task CreateAsync_PreCancelledToken_Throws_AndReleasesTheFile()
    {
        var valid = TestData.Valid("chd");
        if (valid.Count == 0) Assert.Skip($"No CHD test data under '{TestData.Root}'.");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ChdInput.CreateAsync(valid[0].InputPath, cts.Token));

        FileHandles.AssertReleased(valid[0].InputPath);
    }
}

public sealed class ChdArrayOwnerTests
{
    [Fact]
    public void Memory_WrapsTheArrayWithoutCopying()
    {
        var data = new byte[] { 1, 2, 3 };
        var owner = new ChdInput.ArrayOwner(data);

        owner.Memory.Span[0] = 9;

        Assert.Equal(9, data[0]);
        Assert.Equal(3, owner.Memory.Length);
    }

    [Fact]
    public void Dispose_DropsTheReference_ButLeavesTheArrayIntact()
    {
        var data = new byte[] { 1, 2, 3 };
        var owner = new ChdInput.ArrayOwner(data);

        owner.Dispose();

        Assert.Throws<ObjectDisposedException>(() => owner.Memory);
        Assert.Equal(new byte[] { 1, 2, 3 }, data);
    }

    [Fact]
    public void Dispose_IsIdempotent()
    {
        var owner = new ChdInput.ArrayOwner(new byte[1]);

        owner.Dispose();
        owner.Dispose();
    }

    [Fact] // GAP: a null array is accepted, then Memory reports "disposed" for an owner that was never usable.
    public void Constructor_NullArray_Throws()
        => Assert.Throws<ArgumentNullException>(() => new ChdInput.ArrayOwner(null!));
}
public sealed class OrderedStageTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static CancellationTokenSource WithTimeout(int seconds = 15)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cts.CancelAfter(TimeSpan.FromSeconds(seconds));
        return cts;
    }

    private static ChannelReader<int> Range(int count, CancellationToken ct = default)
    {
        var channel = Channel.CreateBounded<int>(4);
        _ = Task.Run(async () =>
        {
            try
            {
                for (int i = 0; i < count; i++) await channel.Writer.WriteAsync(i, ct);
                channel.Writer.Complete();
            }
            catch (Exception ex) { channel.Writer.TryComplete(ex); }
        }, CancellationToken.None);
        return channel.Reader;
    }

    private static async Task<List<T>> DrainAsync<T>(ChannelReader<T> reader, CancellationToken ct)
    {
        var items = new List<T>();
        await foreach (var item in reader.ReadAllAsync(ct)) items.Add(item);
        return items;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(8)]
    public async Task Order_IsPreserved_WhenLanesFinishOutOfOrder(int workers)
    {
        using var cts = WithTimeout();

        var reader = ChannelUtilities.OrderedStage(
            Range(200, cts.Token),
            async (i, ct) => { await Task.Delay((i * 7 % 5) * 3, ct); return i * 2; },
            workers: workers, capacity: 3, ct: cts.Token);

        Assert.Equal(Enumerable.Range(0, 200).Select(i => i * 2), await DrainAsync(reader, cts.Token));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]          // fewer items than lanes: the merger must stop at the first idle lane
    [InlineData(7)]
    public async Task ItemCounts_AroundTheWorkerCount_AreDeliveredCompletely(int count)
    {
        using var cts = WithTimeout();

        var reader = ChannelUtilities.OrderedStage(Range(count, cts.Token), (i, _) => ValueTask.FromResult(i), workers: 8, capacity: 2, ct: cts.Token);

        Assert.Equal(Enumerable.Range(0, count), await DrainAsync(reader, cts.Token));
    }

    [Fact]
    public async Task MapFailure_ReachesTheConsumer_AfterTheItemsBeforeIt()
    {
        var failure = new InvalidDataException("bad hunk");
        using var cts = WithTimeout();
        var reader = ChannelUtilities.OrderedStage(
            Range(100, cts.Token),
            (i, _) => i == 5 ? throw failure : ValueTask.FromResult(i),
            workers: 3, capacity: 2, ct: cts.Token);

        var seen = new List<int>();
        var ex = await Record.ExceptionAsync(async () =>
        {
            await foreach (var item in reader.ReadAllAsync(cts.Token)) seen.Add(item);
        });

        Assert.False(cts.IsCancellationRequested, "Timed out instead of failing.");
        Assert.Same(failure, ex?.GetBaseException());
        Assert.Equal(Enumerable.Range(0, seen.Count), seen);       // whatever arrived is an ordered prefix
        Assert.True(seen.Count <= 5);
    }

    [Fact]
    public async Task Cancellation_MidRun_TerminatesTheOutput()
    {
        using var timeout = WithTimeout();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        cts.CancelAfter(TimeSpan.FromMilliseconds(100));
        var reader = ChannelUtilities.OrderedStage(
            Range(100_000, cts.Token),
            async (i, ct) => { await Task.Delay(5, ct); return i; },
            workers: 2, capacity: 2, ct: cts.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DrainAsync(reader, timeout.Token));

        Assert.False(timeout.IsCancellationRequested, "Timed out instead of honouring cancellation.");
    }

    [Fact] // GAP: Task.Run(..., ct) with an already-cancelled token never runs the body, so no channel is ever completed and the consumer hangs.
    public async Task PreCancelledToken_StillTerminatesTheOutput()
    {
        using var timeout = WithTimeout(seconds: 5);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var reader = ChannelUtilities.OrderedStage(Range(10, cts.Token), (i, _) => ValueTask.FromResult(i), workers: 2, capacity: 2, ct: cts.Token);

        await Record.ExceptionAsync(() => DrainAsync(reader, timeout.Token));

        Assert.False(timeout.IsCancellationRequested, "The output never completed.");
    }

    [Fact]
    public async Task UnreadOutput_BoundsTheWorkDone()
    {
        int calls = 0;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var reader = ChannelUtilities.OrderedStage(
            Range(100_000, cts.Token),
            (i, _) => { Interlocked.Increment(ref calls); return ValueTask.FromResult(i); },
            workers: 2, capacity: 2, ct: cts.Token);

        await Task.Delay(300, Ct);

        Assert.True(calls < 100, $"{calls} items were processed with nobody reading.");
        Assert.Equal(0, await reader.ReadAsync(Ct));              // and the stage resumes once someone does
        await cts.CancelAsync();
    }
}