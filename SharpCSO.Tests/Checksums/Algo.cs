namespace SharpCSO.Tests.Checksums;

using System.Collections.Concurrent;
using System.Linq;
using System.Security.Cryptography;
using SharpCSO.Checksums;
using SharpCSO.Checksums.Algorithms;

internal static class Algo
{
    public static ChecksumAlgorithmFactory Probe(string name, ConcurrentBag<ProbeAlgorithm> created, Exception? throwOnFirstAppend = null)
        => new(name, () =>
        {
            var probe = new ProbeAlgorithm { ThrowOnFirstAppend = throwOnFirstAppend };
            created.Add(probe);
            return probe;
        });

    /// <summary>Dictionary keyed by factory name, like the builder produces.</summary>
    public static IReadOnlyDictionary<string, ChecksumAlgorithmFactory> Of(params ChecksumAlgorithmFactory[] factories)
        => factories.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyDictionary<string, ChecksumAlgorithmFactory> Standard() => Of(
        new("MD5", () => new Md5Algorithm()),
        new("SHA-1", () => new Sha1Algorithm()),
        new("SHA-256", () => new Sha256Algorithm()));

    public static byte[] Reference(string name, byte[] content) => name switch
    {
        "MD5" => MD5.HashData(content),
        "SHA-1" => SHA1.HashData(content),
        "SHA-256" => SHA256.HashData(content),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    public static string Hex(byte[] hash, bool upper = false)
        => upper ? Convert.ToHexString(hash) : Convert.ToHexString(hash).ToLowerInvariant();
}
