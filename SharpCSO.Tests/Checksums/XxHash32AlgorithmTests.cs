namespace SharpCSO.Tests.Checksums;

using System.IO.Hashing;
using SharpCSO.Checksums;
using SharpCSO.Checksums.Algorithms;

public sealed class XxHash32AlgorithmTests : ChecksumAlgorithmContractTests
{
    protected override IChecksumAlgorithm Create() => new XxHash32Algorithm();
    protected override string EmptyHash => "02cc5d05";
    protected override string? Oracle(byte[] data) => XxHash32.HashToUInt32(data).ToString("x8");
}
