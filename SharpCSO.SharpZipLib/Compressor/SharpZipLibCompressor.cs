// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.SharpZipLib.Compressor;

using System.Buffers;
using ICSharpCode.SharpZipLib.Zip.Compression;
using Microsoft.Extensions.ObjectPool;
using SharpCSO.Compression;
using SharpCSO.Input;

internal static class SharpZipLibCompressor
{
    private const int MinLevel = 1;
    private const int MaxLevel = 9;
    private const int LevelCount = MaxLevel - MinLevel + 1;
    private static readonly int StrategyCount = Enum.GetValues<DeflateStrategy>().Length;

    // Must be declared before DeflaterPools: static initializers run in textual order.
    private static readonly DefaultObjectPoolProvider Provider = new()
    {
        MaximumRetained = Environment.ProcessorCount,
    };

    // [level - MinLevel][strategy]
    private static readonly Lazy<ObjectPool<Deflater>>[][] DeflaterPools = CreatePools();

    internal static ValueTask<IMemoryOwner<byte>> CompressBlockAsync(
        StreamedInputData data,
        CompressorOptions options,
        DeflateStrategy strategy,
        CancellationToken cancellationToken)
    {
        var pool = GetPool(ScaleToDeflateLevel(options.CompressionLevel), strategy);
        var deflater = pool.Get();

        var buffer = ArrayPool<byte>.Shared.Rent(data.Length + 64);

        try
        {
            deflater.SetInput(data.SectorData.Memory[..data.Length].ToArray());
            deflater.Finish();

            int written = 0;
            while (!deflater.IsFinished)
            {
                if (written == buffer.Length)
                {
                    byte[] bigger = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                    Buffer.BlockCopy(buffer, 0, bigger, 0, written);
                    ArrayPool<byte>.Shared.Return(buffer);
                    buffer = bigger;
                }

                written += deflater.Deflate(buffer, written, buffer.Length - written);
            }

            var owner = new PooledBufferOwner(buffer, written);
            buffer = null!;
            return ValueTask.FromResult<IMemoryOwner<byte>>(owner);
        }
        finally
        {
            pool.Return(deflater);
            if (buffer is not null)
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }

    private static Lazy<ObjectPool<Deflater>>[][] CreatePools()
    {
        var pools = new Lazy<ObjectPool<Deflater>>[LevelCount][];
        for (int i = 0; i < LevelCount; i++)
        {
            pools[i] = new Lazy<ObjectPool<Deflater>>[StrategyCount];
            for (int s = 0; s < StrategyCount; s++)
            {
                int level = MinLevel + i;
                var strategy = (DeflateStrategy)s;
                pools[i][s] = new Lazy<ObjectPool<Deflater>>(
                    () => Provider.Create(new DeflaterPolicy(level, strategy)),
                    LazyThreadSafetyMode.ExecutionAndPublication);
            }
        }

        return pools;
    }

    private static ObjectPool<Deflater> GetPool(int level, DeflateStrategy strategy)
    {
        if ((uint)(level - MinLevel) >= LevelCount)
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, $"Level must be between {MinLevel} and {MaxLevel}.");
        }

        if ((uint)strategy >= (uint)StrategyCount)
        {
            throw new ArgumentOutOfRangeException(nameof(strategy), strategy, "Unknown deflate strategy.");
        }

        return DeflaterPools[level - MinLevel][(int)strategy].Value;
    }

    private static int ScaleToDeflateLevel(int value) => (int)Math.Round(value * 8.0 / 100.0, MidpointRounding.ToEven) + 1;
}
