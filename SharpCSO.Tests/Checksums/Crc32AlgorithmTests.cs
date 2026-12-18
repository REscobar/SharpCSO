namespace SharpCSO.Tests.Checksums;

using System.IO.Hashing;
using SharpCSO.Checksums;
using SharpCSO.Checksums.Algorithms;

public sealed class Crc32AlgorithmTests : ChecksumAlgorithmContractTests
{
    protected override IChecksumAlgorithm Create() => new Crc32Algorithm();
    protected override string EmptyHash => "00000000";
    protected override IEnumerable<(byte[], string)> Vectors => [("123456789"u8.ToArray(), "cbf43926")];   // the standard check value
    protected override string? Oracle(byte[] data) => Crc32.HashToUInt32(data).ToString("x8");
}
