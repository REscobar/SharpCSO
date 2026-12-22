using SharpCSO.Input;
using SharpCSO.Tests.Compression;

namespace SharpCSO.Tests.Input;

public sealed class StreamInputPaddingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<List<byte[]>> ReadBlocksAsync(StreamInput input, int blockSize, CancellationToken ct)
    {
        var reader = await input.GetChannelReaderAsync(new InputOptions { BlockSize = blockSize, RequestedCapacity = 2, WorkerCount = 1 }, ct);
        var blocks = new List<byte[]>();

        await foreach (var item in reader.ReadAllAsync(ct))
        {
            using (item)
            {
                Assert.Equal(blockSize, item.Length);              // the contract, checked on every block
                blocks.Add(item.SectorData.Memory[..item.Length].ToArray());
            }
        }

        return blocks;
    }

    [Theory]
    [InlineData(5, 4096)]            // last block holds 2048 real bytes
    [InlineData(1, 65536)]           // image smaller than one block
    [InlineData(3, 8192)]
    [InlineData(33, 16384)]
    [Trait("Flaky", "Flaky")]
    public async Task OddTail_IsZeroPaddedToTheBlockSize(int sectors, int blockSize)
    {
        var iso = TestIso.Incompressible(sectors);
        await using var input = new StreamInput(new MemoryStream(iso), iso.Length);

        var blocks = await ReadBlocksAsync(input, blockSize, Ct);

        Assert.Equal((iso.Length + blockSize - 1) / blockSize, blocks.Count);
        var joined = blocks.SelectMany(b => b).ToArray();
        Assert.Equal(iso, joined[..iso.Length]);
        Assert.All(joined[iso.Length..], v => Assert.Equal(0, v));
        Assert.Equal(blocks.Count * blockSize, joined.Length);
    }

    [Theory]
    [InlineData(4, 4096)]
    [InlineData(4, 2048)]
    [InlineData(8, 16384)]
    public async Task ExactMultiple_HasNoExtraBlock(int sectors, int blockSize)
    {
        var iso = TestIso.Incompressible(sectors);
        await using var input = new StreamInput(new MemoryStream(iso), iso.Length);

        var blocks = await ReadBlocksAsync(input, blockSize, Ct);

        Assert.Equal(iso.Length / blockSize, blocks.Count);
        Assert.Equal(iso, blocks.SelectMany(b => b).ToArray());
    }

    [Fact]
    public async Task EmptyImage_DeliversNoBlocks()
    {
        await using var input = new StreamInput(new MemoryStream(), 0);

        Assert.Empty(await ReadBlocksAsync(input, 4096, Ct));
        Assert.Equal(0, input.Info.UncompressedLength);
    }

    [Fact]
    public async Task ShortReads_DoNotProduceShortBlocks()
    {
        var iso = TestIso.Incompressible(9);                       // 18432 bytes
        var stream = new ForwardOnlyStream(new MemoryStream(iso), maxChunk: 777);   // every read returns at most 777 bytes
        await using var input = new StreamInput(stream, iso.Length);

        var blocks = await ReadBlocksAsync(input, 4096, Ct);

        Assert.Equal(5, blocks.Count);                             // 4 full blocks + one padded
        Assert.Equal(iso, blocks.SelectMany(b => b).Take(iso.Length).ToArray());
    }

    [Fact]
    public async Task SourceShorterThanDeclared_IsAnError_NotPadding()
    {
        var content = TestIso.Incompressible(2);                   // 4096 bytes
        await using var input = new StreamInput(new MemoryStream(content), inputLength: 8192);   // claims 8192

        await Assert.ThrowsAnyAsync<Exception>(() => ReadBlocksAsync(input, 4096, Ct));
    }

    [Fact]
    public async Task Info_ReportsTheUnpaddedLength()
    {
        var iso = TestIso.Incompressible(5);
        await using var input = new StreamInput(new MemoryStream(iso), iso.Length);

        Assert.Equal(iso.Length, input.Info.UncompressedLength);
    }
}