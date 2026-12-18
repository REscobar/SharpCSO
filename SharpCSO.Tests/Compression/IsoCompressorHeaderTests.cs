using System.Buffers.Binary;
using System.Collections.Concurrent;
using SharpCSO.Compression;
using SharpCSO.Tests.Checksums;


namespace SharpCSO.Tests.Compression;

public sealed class IsoCompressorHeaderTests : CompressorTestBase
{
    [Theory]
    [InlineData(false, "CISO")]
    [InlineData(true, "ZISO")]
    public async Task Header_DescribesTheImage(bool zso, string magic)
    {
        var iso = TestIso.Patterned(8);

        var (summary, output) = await RunAsync(InputOf(iso), Opts(b => b.WithBlockSize(4096), zso));
        var cso = new ParsedCso(output);

        Assert.Equal(magic, cso.Magic);
        Assert.Equal(24u, cso.HeaderSize);
        Assert.Equal((ulong)iso.Length, cso.TotalBytes);
        Assert.Equal(4096u, cso.BlockSize);
        Assert.Equal(1, cso.Version);
        Assert.Equal(0, cso.Align);
        Assert.Equal(0, cso.Reserved);
        Assert.Equal(4096u, summary.BlockSize);
    }

    [Fact]
    public async Task DefaultBlockSize_ForSmallInputs_Is2048()
    {
        var (summary, output) = await RunAsync(InputOf(TestIso.Patterned(8)));

        Assert.Equal(2048u, new ParsedCso(output).BlockSize);
        Assert.Equal(2048u, summary.BlockSize);
    }

    [Theory]
    [InlineData(2048L, 0, 2048)]
    [InlineData(2147481600L, 0, 2048)]          // 2^31 - 2048
    [InlineData(2147483648L, 1, 16384)]         // 2^31: first size that needs alignment, and the large-image block size
    [InlineData(4294965248L, 1, 16384)]         // 2^32 - 2048
    [InlineData(4294967296L, 2, 16384)]         // 2^32
    public async Task HeaderAlignmentAndDefaultBlockSize_FollowTheImageSize(long length, int expectedAlign, int expectedBlockSize)
    {
        // The input fails on its first block, so only the header is written, and no gigabytes get processed.
        var input = new FakeInput(null, length) { FailAfterBlocks = 0, Failure = new InvalidDataException("stop") };
        using var output = new MemoryStream();

        await Assert.ThrowsAnyAsync<Exception>(() => IsoCompressor.CompressAsync(input, output, Opts(), null, Ct));

        var header = output.ToArray();
        Assert.Equal(expectedAlign, header[21]);
        Assert.Equal((uint)expectedBlockSize, BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(16)));
        Assert.Equal(expectedBlockSize, input.ReceivedOptions!.BlockSize);
        Assert.Equal((ulong)length, BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(8)));
    }

    [Fact]
    public async Task EmptyInput_ProducesAHeaderAndASentinel()
    {
        var (summary, output) = await RunAsync(InputOf([]));
        var cso = new ParsedCso(output);

        Assert.Equal(28, output.Length);
        Assert.Equal(0, cso.BlockCount);
        Assert.Equal(28, cso.OffsetOf(0));
        Assert.Equal(0, summary.OutputBlockCount);
        Assert.Equal(0, summary.InputLength);
    }

    [Fact]
    public async Task NullOptions_UseTheDefaults_AndProduceAValidFile()
    {
        var iso = TestIso.Patterned(16);
        using var output = new MemoryStream();

        await IsoCompressor.CompressAsync(InputOf(iso), output, null, null, Ct);

        var cso = new ParsedCso(output.ToArray());
        Assert.Contains(cso.Magic, new[] { "CISO", "ZISO" });
        if (cso.Magic == "CISO" || ParsedCso.Lz4Decode is not null) cso.AssertDescribes(iso);
    }

    [Fact]
    public async Task Compressors_ReceiveTheResolvedOptions()
    {
        var seen = new ConcurrentBag<CompressorOptions>();
        var compressor = TestCompressors.Fixed("probe", 50, 0x22, seen: seen.Add);

        await RunAsync(InputOf(TestIso.Patterned(4)), Opts(b => b.UseCompressors(compressor)));
        await RunAsync(InputOf(TestIso.Patterned(4)), Opts(b => b.UseCompressors(compressor).WithBlockSize(4096)));

        Assert.Contains(seen, o => o.BlockSize == 2048u);          // the default was filled in
        Assert.Contains(seen, o => o.BlockSize == 4096u);
        Assert.DoesNotContain(seen, o => o.BlockSize is null);
        Assert.All(seen, o => Assert.Equal(2, o.WorkerCount));
    }
}
