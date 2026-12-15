// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Zopfli.Compressor;

using System.Buffers;
using SharpCSO.Input;
using ZopfliSharp;

internal static class ZopfliCompressor
{
    internal static ValueTask<IMemoryOwner<byte>> CompressBlockDeflateZopfli(StreamedInputData data, ZopfliOptions? zopfliOptions = null, CancellationToken cancellationToken = default)
    {
        byte[] compressed = Zopfli.Compress(data.SectorData.Memory.Span[..data.Length], ZopfliFormat.Deflate, zopfliOptions, cancellationToken);

        return ValueTask.FromResult<IMemoryOwner<byte>>(new ArrayOwner(compressed));
    }
}
