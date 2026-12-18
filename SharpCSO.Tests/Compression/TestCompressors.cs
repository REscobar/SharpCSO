using System.Buffers;
using System.Collections.Concurrent;
using System.IO.Compression;
using SharpCSO.Compression;
using SharpCSO.Input;
using SharpCSO.Tests.Checksums;


namespace SharpCSO.Tests.Compression;

internal static class TestCompressors
{
    public static IMemoryOwner<byte> Own(byte[] bytes, ConcurrentBag<TrackingMemoryOwner>? created = null)
    {
        var owner = new TrackingMemoryOwner(bytes.Length, 0);          // Memory.Length is exactly the compressed length
        bytes.AsSpan().CopyTo(owner.Memory.Span);
        created?.Add(owner);
        return owner;
    }

    /// <summary>Real raw deflate, so the output can be decoded by an independent decoder.</summary>
    public static CompressorDescriptor Deflate(
        string key = "test-deflate", Func<StreamedInputData, TimeSpan>? delay = null, ConcurrentBag<TrackingMemoryOwner>? created = null)
        => new(key, CompressionAlgorithm.Deflate, async (data, options, ct) =>
        {
            if (delay?.Invoke(data) is { } wait && wait > TimeSpan.Zero) await Task.Delay(wait, ct);

            using var ms = new MemoryStream();
            using (var deflate = new DeflateStream(ms, CompressionLevel.Fastest, leaveOpen: true))
                deflate.Write(data.SectorData.Memory.Span[..data.Length]);

            return Own(ms.ToArray(), created);
        });

    /// <summary>Always returns <paramref name="length"/> bytes of <paramref name="fill"/>. Not decodable, but fully predictable.</summary>
    public static CompressorDescriptor Fixed(
        string key, int length, byte fill, CompressionAlgorithm algorithm = CompressionAlgorithm.Deflate,
        ConcurrentBag<TrackingMemoryOwner>? created = null, Action<CompressorOptions>? seen = null)
        => new(key, algorithm, (data, options, ct) =>
        {
            seen?.Invoke(options);
            var bytes = new byte[length];
            Array.Fill(bytes, fill);
            return ValueTask.FromResult(Own(bytes, created));
        });

    public static CompressorDescriptor Failing(string key, Exception failure, int onCall = 1)
    {
        int calls = 0;
        return new(key, CompressionAlgorithm.Deflate, (data, options, ct) =>
            Interlocked.Increment(ref calls) >= onCall
                ? throw failure
                : ValueTask.FromResult(Own(new byte[10])));
    }
}
