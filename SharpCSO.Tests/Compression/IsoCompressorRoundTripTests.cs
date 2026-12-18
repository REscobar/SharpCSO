using System.Buffers;
using System.Collections.Concurrent;
using SharpCSO.Compression;
using SharpCSO.Tests.Checksums;


namespace SharpCSO.Tests.Compression;

public sealed class IsoCompressorRoundTripTests : CompressorTestBase
{
    public static TheoryData<string, int, uint, int> Cases => new()
    {
        { "patterned", 1, 2048u, 1 },
        { "patterned", 64, 2048u, 1 },
        { "patterned", 64, 2048u, 4 },
        { "patterned", 65, 4096u, 3 },        // partial final block
        { "mixed", 97, 8192u, 4 },            // stored and compressed blocks interleaved
        { "random", 33, 4096u, 2 },           // everything stored, partial final block
        { "patterned", 5, 65536u, 2 },        // block larger than the whole image
        { "random", 1, 262144u, 1 },          // the maximum block size
    };

    private static byte[] Content(string kind, int sectors) => kind switch
    {
        "patterned" => TestIso.Patterned(sectors),
        "mixed" => TestIso.Mixed(sectors),
        "random" => TestIso.Incompressible(sectors),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Output_DecodesToTheOriginalImage(string kind, int sectors, uint blockSize, int workers)
    {
        var iso = Content(kind, sectors);

        var (summary, output) = await RunAsync(InputOf(iso), Opts(b => b.WithBlockSize(blockSize).WithWorkerCount(workers)));
        var cso = new ParsedCso(output);

        cso.AssertDescribes(iso);
        Assert.Equal(blockSize, cso.BlockSize);

        Assert.Equal(iso.Length, summary.InputLength);
        Assert.Equal(iso.Length, summary.DecompressedLength);
        Assert.Equal(output.Length, summary.OutputLength);
        Assert.Equal(cso.BlockCount, summary.OutputBlockCount);
        Assert.Equal(cso.RawCount, summary.OutputUncompressedBlockCount);
        Assert.Equal(cso.Align, summary.OutputAlignment);
        Assert.False(summary.UsedTemporaryFile);
        Assert.True(summary.TotalOperationDuration >= summary.TotalCompressionDuration);
        Assert.True(summary.TotalCompressionDuration > TimeSpan.Zero);
    }

    [Fact]
    public async Task IncompressibleBlocks_AreStoredRaw_AndCompressibleOnesAreNot()
    {
        var (_, random) = await RunAsync(InputOf(TestIso.Incompressible(16)));
        var (_, patterned) = await RunAsync(InputOf(TestIso.Patterned(16)));

        Assert.Equal(16, new ParsedCso(random).RawCount);
        Assert.Equal(0, new ParsedCso(patterned).RawCount);
    }

    [Fact]
    public async Task OutputOrder_IsPreserved_WhenWorkersFinishOutOfOrder()
    {
        var iso = TestIso.Patterned(48);
        var jitter = TestCompressors.Deflate(delay: data =>
            TimeSpan.FromMilliseconds(BitConverter.ToInt32(data.SectorData.Memory.Span) * 7 % 5 * 12));

        var (_, output) = await RunAsync(InputOf(iso), Opts(b => b.UseCompressors(jitter).WithWorkerCount(4)));

        new ParsedCso(output).AssertDescribes(iso);
    }

    [Fact]
    public async Task Output_IsDeterministic()
    {
        var iso = TestIso.Mixed(40);

        var (_, first) = await RunAsync(InputOf(iso), Opts(b => b.WithWorkerCount(4)));
        var (_, second) = await RunAsync(InputOf(iso), Opts(b => b.WithWorkerCount(1)));

        Assert.Equal(first, second);                               // worker count must not change the bytes
    }

    [Fact]
    public async Task ZsoOutput_RoundTrips_WithTheRealLz4Compressor()
    {
        if (ParsedCso.Lz4Decode is null) Assert.Skip("Set ParsedCso.Lz4Decode to verify ZSO payloads.");
        var iso = TestIso.Mixed(40);

        var (_, output) = await RunAsync(InputOf(iso), CompressorOptionsBuilder.Create(IsoCompressionFormat.ZSO).WithWorkerCount(2).Build());

        var cso = new ParsedCso(output);
        Assert.Equal("ZISO", cso.Magic);
        cso.AssertDescribes(iso);
    }

    // ---- Raw threshold -----------------------------------------------------

    [Theory]
    [InlineData(1843, 10, false)]      // 10% of 2048 = 204 (truncated); 1843 + 204 < 2048
    [InlineData(1844, 10, true)]       // 1844 + 204 = 2048, which is stored raw
    [InlineData(2047, 0, false)]
    [InlineData(2048, 0, true)]
    [InlineData(20, 99, false)]        // 99% of 2048 = 2027 (truncated)
    [InlineData(21, 99, true)]
    [InlineData(1, 100, true)]         // 100% means everything is stored raw
    public async Task StoredRawThreshold_Boundaries(int compressedLength, int thresholdPercent, bool expectRaw)
    {
        var iso = TestIso.Patterned(4);
        var options = Opts(b => b.UseCompressors(TestCompressors.Fixed("fixed", compressedLength, 0x5A)).WithStoredUncompressedThresholdPercent(thresholdPercent));

        var (summary, output) = await RunAsync(InputOf(iso), options);
        var cso = new ParsedCso(output);

        for (int b = 0; b < cso.BlockCount; b++)
        {
            Assert.Equal(expectRaw, cso.IsRaw(b));
            var stored = cso.StoredBlock(b);
            if (expectRaw) ParsedCso.Same(iso.AsSpan(b * 2048, 2048), stored, $"raw block {b}");
            else
            {
                Assert.Equal(compressedLength, stored.Length);
                Assert.All(stored, v => Assert.Equal(0x5A, v));
            }
        }

        Assert.Equal(expectRaw ? 4 : 0, summary.OutputUncompressedBlockCount);
    }

    [Fact] // GAP: the final block is 2048 bytes but the raw branch writes Memory[..blockSize]; with a pooled buffer that appends garbage.
    public async Task PartialFinalBlock_StoredRaw_TailIsNotBufferGarbage()
    {
        var iso = TestIso.Incompressible(3);                       // 6144 bytes; with 4096-byte blocks the last block has 2048
        var input = new FakeInput(iso, iso.Length) { Padding = 8192 };      // rented buffers hold 0xEE after Length

        var (_, output) = await RunAsync(input, Opts(b => b.WithBlockSize(4096)));
        var cso = new ParsedCso(output);

        Assert.True(cso.IsRaw(1));
        var stored = cso.StoredBlock(1);
        ParsedCso.Same(iso.AsSpan(4096), stored.AsSpan(0, 2048), "final block");
        Assert.All(stored.Skip(2048), v => Assert.Equal(0, v));
    }

    [Fact] // GAP: with a buffer that is exactly Length long, Memory[..blockSize] throws ArgumentOutOfRangeException.
    public async Task PartialFinalBlock_StoredRaw_WorksWhenTheBufferIsExactlyLength()
    {
        var iso = TestIso.Incompressible(3);
        var input = new FakeInput(iso, iso.Length) { Padding = 0 };

        var ex = await Record.ExceptionAsync(() => RunAsync(input, Opts(b => b.WithBlockSize(4096))));

        Assert.Null(ex);
    }

    // ---- Compressor selection ----------------------------------------------

    [Theory]
    [InlineData("A,B,C", 0xB2)]        // A=100, B=50, C=50: smallest wins, ties go to the earlier compressor
    [InlineData("C,B,A", 0xC3)]
    public async Task SmallestResultWins_AndTiesKeepTheEarlierCompressor(string order, byte expectedFill)
    {
        var created = new ConcurrentBag<TrackingMemoryOwner>();
        var all = new Dictionary<string, CompressorDescriptor>
        {
            ["A"] = TestCompressors.Fixed("A", 100, 0xA1, created: created),
            ["B"] = TestCompressors.Fixed("B", 50, 0xB2, created: created),
            ["C"] = TestCompressors.Fixed("C", 50, 0xC3, created: created),
        };
        var chosen = order.Split(',').Select(k => all[k]).ToArray();

        var (_, output) = await RunAsync(InputOf(TestIso.Patterned(4)), Opts(b => b.UseCompressors(chosen)));
        var cso = new ParsedCso(output);

        for (int b = 0; b < cso.BlockCount; b++)
        {
            var stored = cso.StoredBlock(b);
            Assert.Equal(50, stored.Length);
            Assert.All(stored, v => Assert.Equal(expectedFill, v));
        }

        Assert.Equal(3 * cso.BlockCount, created.Count);          // every compressor ran on every block
        Assert.All(created, o => Assert.Equal(1, o.DisposeCount)); // winners and losers are each released exactly once
    }

    [Fact] // GAP: when a later compressor throws, the best result so far is never disposed.
    public async Task CompressorFailure_DoesNotLeakTheBestResultSoFar()
    {
        var created = new ConcurrentBag<TrackingMemoryOwner>();
        var options = Opts(b => b.UseCompressors(
            TestCompressors.Fixed("good", 50, 0xB2, created: created),
            TestCompressors.Failing("bad", new InvalidOperationException("boom"))));

        await Assert.ThrowsAnyAsync<Exception>(() => RunAsync(InputOf(TestIso.Patterned(1)), options));

        var owner = Assert.Single(created);
        Assert.Equal(1, owner.DisposeCount);
    }
}
