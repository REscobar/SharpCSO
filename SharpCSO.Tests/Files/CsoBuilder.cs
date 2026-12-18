namespace SharpCSO.Tests.Files;

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using ManagedCompressions.Lz4;

internal static class CsoBuilder
{
    public static CsoImage Build(byte[] iso, string magic = "CISO", int blockSize = 2048, byte align = 0, bool allPlain = false)
    {
        Func<byte[], byte[]>? compress = allPlain ? null : magic == "CISO" ? DeflateRaw : Lz4Compress;

        int blocks = (iso.Length + blockSize - 1) / blockSize;
        var index = new uint[blocks + 1];
        long step = 1L << align;

        using var ms = new MemoryStream();
        ms.SetLength(24 + ((blocks + 1) * 4L));
        ms.Position = ms.Length;

        for (int b = 0; b < blocks; b++)
        {
            var raw = iso.AsSpan(b * blockSize, Math.Min(blockSize, iso.Length - (b * blockSize))).ToArray();
            var packed = compress?.Invoke(raw);
            bool plain = packed is null || packed.Length >= raw.Length;

            PadTo(ms, step);
            index[b] = (uint)(ms.Position >> align) | (plain ? 0x8000_0000u : 0u);
            ms.Write(plain ? raw : packed!);
        }

        PadTo(ms, step);
        index[blocks] = (uint)(ms.Position >> align);                       // end-of-data sentinel

        var file = ms.ToArray();
        Encoding.ASCII.GetBytes(magic, file.AsSpan(0, 4));
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), 24);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(8), (ulong)iso.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(16), (uint)blockSize);
        file[20] = 1;
        file[21] = align;
        for (int i = 0; i < index.Length; i++)
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(24 + (i * 4)), index[i]);

        return new CsoImage(file, iso, index, magic, blockSize, align);
    }

    private static void PadTo(MemoryStream ms, long step)
    {
        while (ms.Position % step != 0) ms.WriteByte(0);
    }

    private static byte[] DeflateRaw(byte[] data)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
            deflate.Write(data);
        return output.ToArray();
    }

    private static byte[] Lz4Compress(byte[] data)
    {
        var tempBuffer = new byte[Lz4Block.MaxCompressedLength(data.Length)];
        var length = Lz4Block.Compress(data, tempBuffer);
        var buffer = new byte[length];
        tempBuffer.AsSpan(0, length).CopyTo(buffer);

        return buffer;
    }
}
