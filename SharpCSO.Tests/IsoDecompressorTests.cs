using System.Buffers.Binary;
using System.IO.Compression;

namespace SharpCSO.Tests;

using ManagedCompressions.Lz4;
using SharpCSO.Decompression;
using Xunit;
using static SharpCSO.Constants;

public class IsoDecompressorTests
{
    private const int BlockSize = 2048;

    // ---------- helpers ----------

    private static byte[] BuildHeader(uint magic, ulong totalBytes, uint blockSize, byte align = 0, uint headerSize = 24)
    {
        var h = new byte[24];
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(0, 4), magic);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(4, 4), headerSize);
        BinaryPrimitives.WriteUInt64LittleEndian(h.AsSpan(8, 8), totalBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(16, 4), blockSize);
        h[20] = 1;      // version
        h[21] = align;  // index shift
        return h;
    }

    private static byte[] Deflate(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var ds = new DeflateStream(ms, CompressionLevel.Optimal, leaveOpen: true))
        {
            ds.Write(data);
        }
        return ms.ToArray();
    }
    private static byte[] CompressLz4(byte[] data)
    {
        var output = new byte[Lz4Compressor.GetMaxCompressedLength(data.Length)];
        int compressedLength = Lz4Block.Compress(data.AsSpan(0, data.Length), output.AsSpan());
        return output.AsSpan(0, compressedLength).ToArray();
    }

    /// <summary>Builds a complete CSO/ZSO file. Blocks flagged "stored" are written uncompressed.</summary>
    private static byte[] BuildFile(uint magic, byte[][] blocks, bool[] stored, ulong? totalBytesOverride = null)
    {
        var payloads = new byte[blocks.Length][];
        var isStored = new bool[blocks.Length];

        for (int i = 0; i < blocks.Length; i++)
        {
            if (stored[i])
            {
                payloads[i] = blocks[i];
                isStored[i] = true;
                continue;
            }

            var compressed = magic == ZisoMagic ? CompressLz4(blocks[i]) : Deflate(blocks[i]);

            if (magic == ZisoMagic && compressed.Length >= blocks[i].Length)
            {
                payloads[i] = blocks[i];
                isStored[i] = true;
            }
            else
            {
                payloads[i] = compressed;
            }
        }

        int indexBytes = (blocks.Length + 1) * 4;
        uint offset = (uint)(24 + indexBytes);

        var file = new MemoryStream();
        file.Write(BuildHeader(magic, totalBytesOverride ?? (ulong)blocks.Length * BlockSize, BlockSize));

        var index = new byte[indexBytes];
        for (int i = 0; i < payloads.Length; i++)
        {
            uint entry = offset | (isStored[i] ? NotCompressedFlag : 0);
            BinaryPrimitives.WriteUInt32LittleEndian(index.AsSpan(i * 4, 4), entry);
            offset += (uint)payloads[i].Length;
        }
        BinaryPrimitives.WriteUInt32LittleEndian(index.AsSpan(payloads.Length * 4, 4), offset);

        file.Write(index);
        foreach (var p in payloads)
        {
            file.Write(p);
        }
        return file.ToArray();
    }

    private static byte[][] MakeBlocks(int count)
    {
        var rng = new Random(1234);
        return Enumerable.Range(0, count).Select(i =>
        {
            var b = new byte[BlockSize];
            if (i % 2 == 0)
            {
                Array.Fill(b, (byte)(i + 1));   // highly compressible
            }
            else
            {
                rng.NextBytes(b);               // poorly compressible
            }
            return b;
        }).ToArray();
    }

    private static async Task<byte[]> RunAsync(
        byte[] file,
        DecompressionOptions? options = null,
        IProgress<DecompressionProgress>? progress = null,
        CancellationToken ct = default)
    {
        using var input = new MemoryStream(file);
        using var output = new MemoryStream();
        await IsoDecompressor.DecompressAsync(input, file.Length, output, options ?? new DecompressionOptions(), progress, ct);
        return output.ToArray();
    }

    private sealed class SyncProgress<T> : IProgress<T>
    {
        public List<T> Reports { get; } = new();
        public void Report(T value) { lock (this.Reports) { this.Reports.Add(value); } }
    }

    // ---------- success paths ----------

    [Fact]
    public async Task DecompressAsync_DeflateBlocks_RoundTrips()
    {
        var blocks = MakeBlocks(5);
        var file = BuildFile(CisoMagic, blocks, new bool[5]);

        var result = await RunAsync(file, ct: TestContext.Current.CancellationToken);

        Assert.Equal(blocks.SelectMany(b => b).ToArray(), result);
    }

    [Fact]
    public async Task DecompressAsync_StoredBlocksInCiso_AreCopiedVerbatim()
    {
        var blocks = MakeBlocks(3);
        var file = BuildFile(CisoMagic, blocks, new[] { true, true, true });

        var result = await RunAsync(file, ct: TestContext.Current.CancellationToken);

        Assert.Equal(blocks.SelectMany(b => b).ToArray(), result);
    }

    [Fact]
    public async Task DecompressAsync_MixedStoredAndDeflatedBlocks_PreservesOrder()
    {
        var blocks = MakeBlocks(6);
        var file = BuildFile(CisoMagic, blocks, new[] { false, true, false, true, false, true });

        var result = await RunAsync(file, ct: TestContext.Current.CancellationToken);

        Assert.Equal(blocks.SelectMany(b => b).ToArray(), result);
    }

    [Fact]
    public async Task DecompressAsync_ZisoStoredBlocks_RoundTrips()
    {
        var blocks = MakeBlocks(4);
        var file = BuildFile(ZisoMagic, blocks, new bool[4]); // ZSO path: all blocks flagged uncompressed

        var result = await RunAsync(file, ct: TestContext.Current.CancellationToken);

        Assert.Equal(blocks.SelectMany(b => b).ToArray(), result);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(8)]
    public async Task DecompressAsync_AnyWorkerCount_ProducesSameOutput(int workers)
    {
        var blocks = MakeBlocks(200); // more than the 96-slot channel to exercise back-pressure
        var file = BuildFile(CisoMagic, blocks, new bool[200]);

        var result = await RunAsync(file, new DecompressionOptions { WorkerCount = workers }, ct: TestContext.Current.CancellationToken);

        Assert.Equal(blocks.SelectMany(b => b).ToArray(), result);
    }

    [Fact]
    public async Task DecompressAsync_ReportsProgressOncePerBlock()
    {
        var blocks = MakeBlocks(5);
        var file = BuildFile(CisoMagic, blocks, new bool[5]);
        var progress = new SyncProgress<DecompressionProgress>();

        await RunAsync(file, progress: progress, ct: TestContext.Current.CancellationToken);

        Assert.Equal(5, progress.Reports.Count);
    }

    // ---------- header / index validation ----------

    [Fact]
    public async Task DecompressAsync_InvalidMagic_ThrowsArgumentException()
    {
        var file = BuildHeader(0xDEADBEEF, BlockSize, BlockSize);
        var padded = file.Concat(new byte[8]).ToArray();

        await Assert.ThrowsAsync<ArgumentException>(() => RunAsync(padded, ct: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DecompressAsync_ZeroBlockSize_ThrowsInvalidDataException()
    {
        var file = BuildHeader(CisoMagic, BlockSize, blockSize: 0);

        await Assert.ThrowsAsync<InvalidDataException>(() => RunAsync(file, ct: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(32)]
    [InlineData(255)]
    public async Task DecompressAsync_AlignAbove31_ThrowsInvalidDataException(byte align)
    {
        var file = BuildHeader(CisoMagic, BlockSize, BlockSize, align);

        await Assert.ThrowsAsync<InvalidDataException>(() => RunAsync(file, ct: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DecompressAsync_IndexLargerThanFile_ThrowsInvalidDataException()
    {
        // Claims a huge image but the file contains no index.
        var file = BuildHeader(CisoMagic, totalBytes: (ulong)BlockSize * 1_000_000, BlockSize);

        await Assert.ThrowsAsync<InvalidDataException>(() => RunAsync(file, ct: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DecompressAsync_StreamShorterThanHeader_ThrowsEndOfStream()
    {
        await Assert.ThrowsAsync<EndOfStreamException>(() => RunAsync(new byte[10], ct: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DecompressAsync_TruncatedBlockData_Throws()
    {
        var blocks = MakeBlocks(3);
        var file = BuildFile(CisoMagic, blocks, new[] { true, true, true });
        var truncated = file.AsSpan(0, file.Length - 100).ToArray();

        // Index still describes the full file, so pass the original length to get past the size check.
        using var input = new MemoryStream(truncated);
        using var output = new MemoryStream();

        await Assert.ThrowsAnyAsync<Exception>(() =>
            IsoDecompressor.DecompressAsync(input, file.Length, output, new DecompressionOptions(), null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DecompressAsync_DecreasingIndexOffsets_Throws()
    {
        var blocks = MakeBlocks(2);
        var file = BuildFile(CisoMagic, blocks, new[] { true, true });
        // Make index[1] smaller than index[0].
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(24 + 4, 4), 0x10 | NotCompressedFlag);

        await Assert.ThrowsAnyAsync<Exception>(() => RunAsync(file, ct: TestContext.Current.CancellationToken));
    }

    // ---------- cancellation ----------

    [Fact]
    public async Task DecompressAsync_PreCanceledToken_ThrowsOperationCanceled()
    {
        var file = BuildFile(CisoMagic, MakeBlocks(3), new bool[3]);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(file, ct: cts.Token));
    }
}
