using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using ManagedCompressions.Lz4;


namespace SharpCSO.Tests.Compression;

/// <summary>An independent CSO/ZSO reader used as the oracle.</summary>
internal sealed class ParsedCso
{
    /// <summary>
    /// ADAPT: set this once (module initializer or test fixture) to verify ZSO payloads, for example with K4os:
    /// (stored, expected) => { var t = new byte[expected]; LZ4Codec.Decode(stored, 0, stored.Length, t, 0, t.Length); return t; }
    /// </summary>
    public static Func<byte[], int, byte[]>? Lz4Decode { get; set; } = Lz4DecodeImpl;


    public static byte[] Lz4DecodeImpl(byte[] data, int length)
    {
        var outputBuffer = new byte[length];
        var succeeded = Lz4Block.TryDecompress(data, outputBuffer, out var decoded);
        return outputBuffer;
    }

    public ParsedCso(byte[] bytes)
    {
        Assert.True(bytes.Length >= 28, $"Output is only {bytes.Length} bytes.");
        Bytes = bytes;
        Magic = Encoding.ASCII.GetString(bytes, 0, 4);
        HeaderSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4));
        TotalBytes = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(8));
        BlockSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16));
        Version = bytes[20];
        Align = bytes[21];
        Reserved = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(22));

        Assert.True(BlockSize > 0, "Block size is zero.");
        int blocks = checked((int)((long)(TotalBytes + BlockSize - 1) / BlockSize));
        Index = new uint[blocks + 1];
        Assert.True(bytes.Length >= 24 + (Index.Length * 4L), "Output is too short for its own index.");
        for (int i = 0; i < Index.Length; i++)
            Index[i] = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(24 + (i * 4)));
    }

    public byte[] Bytes { get; }
    public string Magic { get; }
    public uint HeaderSize { get; }
    public ulong TotalBytes { get; }
    public uint BlockSize { get; }
    public byte Version { get; }
    public byte Align { get; }
    public ushort Reserved { get; }
    public uint[] Index { get; }

    public int BlockCount => Index.Length - 1;
    public int RawCount => Enumerable.Range(0, BlockCount).Count(IsRaw);
    public bool IsRaw(int block) => (Index[block] & 0x8000_0000) != 0;
    public long OffsetOf(int block) => (long)(Index[block] & 0x7FFF_FFFF) << Align;

    public byte[] StoredBlock(int block)
        => Bytes.AsSpan((int)OffsetOf(block), (int)(OffsetOf(block + 1) - OffsetOf(block))).ToArray();

    public byte[] Decode(int block)
    {
        int expected = (int)Math.Min(BlockSize, (long)TotalBytes - (block * (long)BlockSize));
        var stored = StoredBlock(block);

        if (IsRaw(block))
        {
            Assert.True(stored.Length >= expected, $"Raw block {block} stores {stored.Length} bytes but needs {expected}.");
            return stored[..expected];
        }

        if (Magic == "CISO")
        {
            using var input = new MemoryStream(stored);
            using var inflate = new DeflateStream(input, CompressionMode.Decompress);
            var result = new byte[expected];
            inflate.ReadExactly(result);                       // padding after the deflate stream is ignored
            return result;
        }

        if (Lz4Decode is null) Assert.Skip("Set ParsedCso.Lz4Decode to verify ZSO payloads.");
        return Lz4Decode(stored, expected);
    }

    /// <summary>Checks the container layout and that every block decodes to the matching slice of the ISO.</summary>
    public void AssertDescribes(byte[] iso)
    {
        Assert.Equal((ulong)iso.Length, TotalBytes);
        Assert.Equal(24u, HeaderSize);
        Assert.Equal(1, Version);
        Assert.Equal(0, Reserved);

        if (BlockCount > 0) Assert.Equal(24L + (4L * (BlockCount + 1)), OffsetOf(0));
        for (int b = 0; b < BlockCount; b++)
            Assert.True(OffsetOf(b) <= OffsetOf(b + 1), $"Index goes backwards at block {b}.");
        Assert.Equal(Bytes.Length, OffsetOf(BlockCount));

        for (int b = 0; b < BlockCount; b++)
        {
            int size = (int)Math.Min(BlockSize, iso.Length - (b * (long)BlockSize));
            Same(iso.AsSpan(b * (int)BlockSize, size), Decode(b), $"block {b}");
        }
    }

    public static void Same(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual, string context)
    {
        if (expected.Length != actual.Length) Assert.Fail($"{context}: expected {expected.Length:N0} bytes, got {actual.Length:N0}.");
        int common = expected.CommonPrefixLength(actual);
        if (common != expected.Length) Assert.Fail($"{context}: first difference at byte {common:N0}.");
    }
}
