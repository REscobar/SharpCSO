// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compressor;

using System.Buffers;
using System.IO.Compression;
using SharpCSO.Compression;
using SharpCSO.Input;

/// <summary>
/// Provides methods for compressing blocks using deflate.
/// </summary>
internal static class DeflateCompressor
{
    private const int ZLibLevelCount = 10;
    private static readonly int ZLibStrategyCount = Enum.GetValues<ZLibCompressionStrategy>().Length;

    private static readonly ZLibCompressionOptions[,] ZLibOptions = CreateZLibOptions();

    internal static ValueTask<IMemoryOwner<byte>> CompressBlockDeflate(StreamedInputData data, CompressorOptions options, ZLibCompressionStrategy strategy = ZLibCompressionStrategy.Default, CancellationToken ct = default)
    {
        var blockSize = Convert.ToInt32(options.BlockSize);
        using var output = new PooledBufferWriteStream(blockSize + 64);
        using (var deflate = new DeflateStream(output, ZLibOptions[(int)strategy, ScaleToDeflateLevel(options.CompressionLevel)], leaveOpen: true))
        {
            deflate.Write(data.SectorData.Memory.Span[..data.Length]);
        }

        return ValueTask.FromResult(output.DetachOwner());
    }

    private static ZLibCompressionOptions[,] CreateZLibOptions()
    {
        var result = new ZLibCompressionOptions[ZLibStrategyCount, ZLibLevelCount];

        for (int s = 0; s < ZLibStrategyCount; s++)
        {
            for (int l = 0; l < ZLibLevelCount; l++)
            {
                result[s, l] = new ZLibCompressionOptions
                {
                    CompressionLevel = l,
                    CompressionStrategy = (ZLibCompressionStrategy)s,
                };
            }
        }

        return result;
    }

    private static int ScaleToDeflateLevel(int value) => (int)Math.Round(value * 8.0 / 100.0, MidpointRounding.ToEven) + 1;
}
