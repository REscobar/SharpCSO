// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compressor;

using System.Buffers;
using ManagedCompressions.Lz4;
using Microsoft.Extensions.ObjectPool;
using SharpCSO.Compression;
using SharpCSO.Input;

internal static class Lz4BlockCompressor
{
    private static readonly DefaultObjectPoolProvider Provider = new()
    {
        MaximumRetained = Environment.ProcessorCount * 2,
    };

    private static readonly Lazy<ObjectPool<Lz4Compressor>>[] CompressorPool = CreatePool();

    internal static ValueTask<IMemoryOwner<byte>> CompressBlockLz4(StreamedInputData data, CompressorOptions options, CancellationToken ct = default(CancellationToken))
    {
        ObjectPool<Lz4Compressor> pool = GetPool(ScaleToLZ4Level(options.CompressionLevel));
        Lz4Compressor compressor = pool.Get();
        try
        {
            byte[] array = ArrayPool<byte>.Shared.Rent(Lz4Compressor.GetMaxCompressedLength(data.Length));
            int compressedLength = compressor.Compress(data.SectorData.Memory.Span[..data.Length], array.AsSpan());
            if (compressedLength <= 0)
            {
                throw new InvalidOperationException("Compression failed.");
            }

            return ValueTask.FromResult((IMemoryOwner<byte>)new PooledBufferOwner(array, compressedLength));
        }
        finally
        {
            pool.Return(compressor);
        }
    }

    internal static ValueTask<IMemoryOwner<byte>> CompressBlockLz4Brute(StreamedInputData data, CompressorOptions options, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        int maxCompressedLength = Lz4Compressor.GetMaxCompressedLength(data.Length);
        byte[] bnestBuffer = ArrayPool<byte>.Shared.Rent(maxCompressedLength);
        int bestCompressedLength = 0;
        ObjectPool<Lz4Compressor> pool = GetPool(0);
        Lz4Compressor compressor = pool.Get();
        var input = data.SectorData.Memory.Span[..data.Length];
        try
        {
            bestCompressedLength = compressor.Compress(input, bnestBuffer.AsSpan());
            for (int i = 1; i <= 12; i++)
            {
                ct.ThrowIfCancellationRequested();
                byte[] nextBuffer = ArrayPool<byte>.Shared.Rent(maxCompressedLength);
                ObjectPool<Lz4Compressor> pool2 = GetPool(i);
                Lz4Compressor nextCompressor = pool2.Get();
                try
                {
                    int nextCompressedLength = nextCompressor.Compress(input, nextBuffer.AsSpan());
                    if (bestCompressedLength > nextCompressedLength)
                    {
                        ArrayPool<byte>.Shared.Return(bnestBuffer);
                        bnestBuffer = nextBuffer;
                        bestCompressedLength = nextCompressedLength;
                    }
                    else
                    {
                        ArrayPool<byte>.Shared.Return(nextBuffer);
                    }
                }
                finally
                {
                    pool2.Return(nextCompressor);
                }
            }

            return ValueTask.FromResult((IMemoryOwner<byte>)new PooledBufferOwner(bnestBuffer, bestCompressedLength));
        }
        finally
        {
            pool.Return(compressor);
        }
    }

    private static int ScaleToLZ4Level(int value) => (int)Math.Round(value * 12.0 / 100.0, MidpointRounding.ToEven);

    private static Lazy<ObjectPool<Lz4Compressor>>[] CreatePool()
    {
        var pools = new Lazy<ObjectPool<Lz4Compressor>>[13];
        for (int i = 0; i < 13; i++)
        {
            int level = i;
            pools[i] = new Lazy<ObjectPool<Lz4Compressor>>(
                () => Provider.Create(new Lz4PoolPolicy(level)),
                LazyThreadSafetyMode.ExecutionAndPublication);
        }

        return pools;
    }

    private static ObjectPool<Lz4Compressor> GetPool(int level)
    {
        if ((uint)(level - 0) >= 13)
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, $"Level must be between {0} and {12}.");
        }

        return CompressorPool[level].Value;
    }
}
