namespace SharpCSO.Tests.Checksums;

using System.IO.Hashing;
using SharpCSO.Checksums;
using SharpCSO.Checksums.Algorithms;

public sealed class XxHash64AlgorithmTests : ChecksumAlgorithmContractTests
{
    protected override IChecksumAlgorithm Create() => new XxHash64Algorithm();
    protected override string EmptyHash => "ef46db3751d8e999";
    protected override string? Oracle(byte[] data) => XxHash64.HashToUInt64(data).ToString("x16");
}
