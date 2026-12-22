// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.SharpCompress.Compressor;

using System.Buffers;
using global::SharpCompress.Compressors;
using global::SharpCompress.Compressors.Deflate;
using SharpCSO.Compression;
using SharpCSO.Input;

internal static class SharpCompressCompressor
{
    internal static ValueTask<IMemoryOwner<byte>> CompressBlockSharpCompressDefault(StreamedInputData data, CompressorOptions options, CompressionStrategy strategy, CancellationToken cancellationToken)
    {
        using var output = new PooledBufferWriteStream(data.Length + 64);

        using (var deflate = new DeflateStream(output, CompressionMode.Compress, level: ScaleToDeflateLevel(options.CompressionLevel), leaveOpen: true))
        {
            deflate.Strategy = strategy;
            deflate.Write(data.SectorData.Memory.Span[..data.Length]);
        }

        return ValueTask.FromResult(output.DetachOwner());
    }

    private static CompressionLevel ScaleToDeflateLevel(int value) => (CompressionLevel)Math.Round(value * 8.0 / 100.0, MidpointRounding.ToEven) + 1;
}
