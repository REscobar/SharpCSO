namespace SharpCSO.Tests.Checksums;

using System.IO.Hashing;
using SharpCSO.Checksums;
using SharpCSO.Checksums.Algorithms;

public sealed class XxHash3AlgorithmTests : ChecksumAlgorithmContractTests
{
    protected override IChecksumAlgorithm Create() => new XxHash3Algorithm();
    protected override string EmptyHash => "2d06800538d394c2";
    protected override string? Oracle(byte[] data) => XxHash3.HashToUInt64(data).ToString("x16");
}
