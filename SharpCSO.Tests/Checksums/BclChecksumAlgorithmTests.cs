namespace SharpCSO.Tests.Checksums;

using SharpCSO.Checksums;

// BCL-backed: the oracle is independent, so no hand-written vectors are needed.
public abstract class BclChecksumAlgorithmTests(Func<IChecksumAlgorithm> create, Func<byte[], byte[]> oracle, Func<bool>? isSupported = null)
    : ChecksumAlgorithmContractTests
{
    protected override IChecksumAlgorithm Create() => create();
    protected override string EmptyHash => Hex(oracle([]));
    protected override string? Oracle(byte[] data) => Hex(oracle(data));
    protected override string? SkipReason => isSupported is null || isSupported() ? null : "Not supported on this platform.";

    private static string Hex(byte[] hash) => Convert.ToHexString(hash).ToLowerInvariant();
}
