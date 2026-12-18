namespace SharpCSO.Tests.Checksums;

using SharpCSO.Checksums;
using SharpCSO.Checksums.Algorithms;

public sealed class Adler32AlgorithmTests : ChecksumAlgorithmContractTests
{
    protected override IChecksumAlgorithm Create() => new Adler32Algorithm();
    protected override string EmptyHash => "00000001";
    protected override IEnumerable<(byte[], string)> Vectors => [("Wikipedia"u8.ToArray(), "11e60398")];

    protected override string? Oracle(byte[] data)               // RFC 1950, written out directly
    {
        uint a = 1, b = 0;
        foreach (var x in data) { a = (a + x) % 65521; b = (b + a) % 65521; }
        return ((b << 16) | a).ToString("x8");
    }
}
