namespace SharpCSO.Tests.Checksums;

using System.IO.Hashing;
using SharpCSO.Checksums;
using SharpCSO.Checksums.Algorithms;

public sealed class XxHash128AlgorithmTests : ChecksumAlgorithmContractTests
{
    protected override IChecksumAlgorithm Create() => new XxHash128Algorithm();
    protected override string EmptyHash => "99aa06d3014798d86001c324468d497f";
    protected override string? Oracle(byte[] data) => XxHash128.HashToUInt128(data).ToString("x32");
}
