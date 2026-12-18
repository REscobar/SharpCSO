using System.Buffers.Binary;
using System.IO.Compression;

namespace SharpCSO.Tests;

using System.Text.Json;
using ManagedCompressions.Lz4;
using SharpCSO.Decompression;
using Xunit;
using static SharpCSO.Constants;

public partial class IsoDecompressorTests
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

    private static async Task<DecompressionSummary> RunAsync(
        Stream input,
        Stream output,
        DecompressionOptions? options = null,
        IProgress<DecompressionProgress>? progress = null,
        CancellationToken ct = default)
    {
        return await IsoDecompressor.DecompressAsync(input, input.Length, output, options ?? new DecompressionOptions(), progress, ct);
    }

    // ---------- success paths ----------

    [Theory]
    [MemberData(nameof(DecompressionTestCases))]
    public async Task DecompressAsync_DecompressedToKnownGoodFile(DecompressionTestMemberData testCase)
    {
        string filePath = TestDataPaths.GetFilePath(testCase.CompressedPath);
        string goodPath = TestDataPaths.GetFilePath(testCase.IsoPath);
        using var input = new FileStream(filePath, FileMode.Open, FileAccess.Read);
        using var output = new AssertStream(new FileStream(goodPath, FileMode.Open, FileAccess.Read));

        await RunAsync(input, output, ct: TestContext.Current.CancellationToken);

        await output.AssertCompleteAsync();
    }

    [Theory]
    [MemberData(nameof(WorkerCountTestCases))]
    public async Task DecompressAsync_AnyWorkerCount_ProducesSameOutput(WorkerCountDecompressionData testCase)
    {
        string filePath = TestDataPaths.GetFilePath(testCase.CompressedPath);
        string goodPath = TestDataPaths.GetFilePath(testCase.IsoPath);
        using var input = new FileStream(filePath, FileMode.Open, FileAccess.Read);
        using var output = new AssertStream(new FileStream(goodPath, FileMode.Open, FileAccess.Read));

        await RunAsync(input, output, options: new DecompressionOptions { WorkerCount = testCase.WorkerCount }, ct: TestContext.Current.CancellationToken);

        await output.AssertCompleteAsync();
    }

    //// ---------- header / index validation ----------

    [Fact]
    public async Task DecompressAsync_InvalidMagic_ThrowsArgumentException()
    {
        var file = BuildHeader(0xDEADBEEF, BlockSize, BlockSize);
        var padded = file.Concat(new byte[8]).ToArray();
        using var input = new MemoryStream(file);
        using var output = new MemoryStream();

        await Assert.ThrowsAsync<ArgumentException>(() => RunAsync(input, output, ct: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DecompressAsync_ZeroBlockSize_ThrowsInvalidDataException()
    {
        var file = BuildHeader(CisoMagic, BlockSize, blockSize: 0);
        using var input = new MemoryStream(file);
        using var output = new MemoryStream();

        await Assert.ThrowsAsync<InvalidDataException>(() => RunAsync(input, output, ct: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(32)]
    [InlineData(255)]
    public async Task DecompressAsync_AlignAbove31_ThrowsInvalidDataException(byte align)
    {
        var file = BuildHeader(CisoMagic, BlockSize, BlockSize, align);
        using var input = new MemoryStream(file);
        using var output = new MemoryStream();

        await Assert.ThrowsAsync<InvalidDataException>(() => RunAsync(input, output, ct: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DecompressAsync_IndexLargerThanFile_ThrowsInvalidDataException()
    {
        // Claims a huge image but the file contains no index.
        var file = BuildHeader(CisoMagic, totalBytes: (ulong)BlockSize * 1_000_000, BlockSize);
        using var input = new MemoryStream(file);
        using var output = new MemoryStream();

        await Assert.ThrowsAsync<InvalidDataException>(() => RunAsync(input, output, ct: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DecompressAsync_StreamShorterThanHeader_ThrowsEndOfStream()
    {
        using var input = new MemoryStream(new byte[10]);
        using var output = new MemoryStream();
        await Assert.ThrowsAsync<EndOfStreamException>(() => RunAsync(input, output, ct: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task DecompressAsync_InvalidWorkerCount_ThrowsInvalidData(int workerCount)
    {
        using var input = new MemoryStream(new byte[10]);
        using var output = new MemoryStream();
        await Assert.ThrowsAsync<InvalidDataException>(() => RunAsync(input, output, options: new DecompressionOptions { WorkerCount = workerCount }, ct: TestContext.Current.CancellationToken));
    }

    //[Fact]
    //public async Task DecompressAsync_TruncatedBlockData_Throws()
    //{
    //    var blocks = MakeBlocks(3);
    //    var file = BuildFile(CisoMagic, blocks, new[] { true, true, true });
    //    var truncated = file.AsSpan(0, file.Length - 100).ToArray();

    //    // Index still describes the full file, so pass the original length to get past the size check.
    //    using var input = new MemoryStream(truncated);
    //    using var output = new MemoryStream();

    //    await Assert.ThrowsAnyAsync<Exception>(() =>
    //        IsoDecompressor.DecompressAsync(input, file.Length, output, new DecompressionOptions(), null, TestContext.Current.CancellationToken));
    //}

    //[Fact]
    //public async Task DecompressAsync_DecreasingIndexOffsets_Throws()
    //{
    //    var blocks = MakeBlocks(2);
    //    var file = BuildFile(CisoMagic, blocks, new[] { true, true });
    //    // Make index[1] smaller than index[0].
    //    BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(24 + 4, 4), 0x10 | NotCompressedFlag);

    //    await Assert.ThrowsAnyAsync<Exception>(() => RunAsync(file, ct: TestContext.Current.CancellationToken));
    //}

    //// ---------- cancellation ----------

    [Fact]
    public async Task DecompressAsync_PreCanceledToken_ThrowsOperationCanceled()
    {
        var file = BuildFile(CisoMagic, MakeBlocks(3), new bool[3]);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        using var input = new MemoryStream(file);
        using var output = new MemoryStream();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(input, output, ct: cts.Token));
    }

    public static IEnumerable<object[]> DecompressionTestCases
    {
        get
        {
            foreach (string file in Directory.EnumerateFiles(
                TestDataPaths.DataDirectory,
                "*.json",
                SearchOption.TopDirectoryOnly))
            {
                var fileContent = System.IO.File.ReadAllText(file);
                var cases = JsonSerializer.Deserialize<TestCaseFile>(
                    fileContent,
                    new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    }) ?? throw new InvalidDataException(
                        "No test cases found.");
                yield return [new DecompressionTestMemberData(cases.Files["iso"], cases.Files["cso"])];
                yield return [new DecompressionTestMemberData(cases.Files["iso"], cases.Files["zso"])];
            }
        }
    }
    public static IEnumerable<object[]> WorkerCountTestCases
    {
        get
        {
            foreach (string file in Directory.EnumerateFiles(
                TestDataPaths.DataDirectory,
                "*.json",
                SearchOption.TopDirectoryOnly))
            {
                var fileContent = System.IO.File.ReadAllText(file);
                var cases = JsonSerializer.Deserialize<TestCaseFile>(
                    fileContent,
                    new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    }) ?? throw new InvalidDataException("No test cases found.");

                foreach (var item in new int[] { 1, 4, 8 })
                {
                    yield return [new WorkerCountDecompressionData(item, cases.Files["iso"], cases.Files["cso"])];
                    yield return [new WorkerCountDecompressionData(item, cases.Files["iso"], cases.Files["zso"])];
                }
            }
        }
    }

    public record DecompressionTestMemberData(string IsoPath, string CompressedPath);
    public record WorkerCountDecompressionData(int WorkerCount, string IsoPath, string CompressedPath);
}

public sealed class AssertStream : Stream
{
    private readonly Stream _expected;

    public AssertStream(Stream expected)
    {
        _expected = expected;
    }

    public override async ValueTask WriteAsync(
        ReadOnlyMemory<byte> buffer,
        CancellationToken cancellationToken = default)
    {
        byte[] expectedBuffer = new byte[Math.Min(buffer.Length, 81920)];

        while (!buffer.IsEmpty)
        {
            int count = Math.Min(buffer.Length, expectedBuffer.Length);

            try
            {
                await _expected.ReadExactlyAsync(
                    expectedBuffer.AsMemory(0, count),
                    cancellationToken);
            }
            catch (EndOfStreamException)
            {
                throw new Xunit.Sdk.XunitException(
                    "Actual output exceeds expected file length.");
            }

            Assert.True(
                buffer.Span[..count].SequenceEqual(
                    expectedBuffer.AsSpan(0, count)),
                "Stream contents differ from expected file.");

            buffer = buffer[count..];
        }
    }

    public override Task WriteAsync(
        byte[] buffer,
        int offset,
        int count,
        CancellationToken cancellationToken)
        => WriteAsync(
            buffer.AsMemory(offset, count),
            cancellationToken).AsTask();

    public async Task AssertCompleteAsync()
    {
        byte[] remaining = new byte[1];

        int read = await _expected.ReadAsync(remaining);

        Assert.Equal(0, read);
    }

    public override void Write(
        byte[] buffer,
        int offset,
        int count)
    {
        Write(buffer.AsSpan(offset, count));
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        byte[] expectedBuffer = new byte[81920];

        while (!buffer.IsEmpty)
        {
            int count = Math.Min(buffer.Length, expectedBuffer.Length);

            try
            {
                _expected.ReadExactly(expectedBuffer.AsSpan(0, count));
            }
            catch (EndOfStreamException)
            {
                throw new Xunit.Sdk.XunitException(
                    "Actual output exceeds expected file length.");
            }

            Assert.True(
                buffer[..count].SequenceEqual(
                    expectedBuffer.AsSpan(0, count)),
                "Stream contents differ from expected file.");

            buffer = buffer[count..];
        }
    }

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;

    public override void Flush() { }

    public override long Length =>
        throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) =>
        throw new NotSupportedException();

    public override void SetLength(long value) =>
        throw new NotSupportedException();
}

