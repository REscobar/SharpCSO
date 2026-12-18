namespace SharpCSO.Tests.Checksums;

using System.Globalization;
using SharpCSO.Checksums;
using Xunit;

public abstract class ChecksumAlgorithmContractTests
{
    protected abstract IChecksumAlgorithm Create();
    protected abstract string EmptyHash { get; }                                   // lowercase hex, canonical (display) byte order
    protected virtual IEnumerable<(byte[] Data, string Hash)> Vectors => [];      // published known answers
    protected virtual string? Oracle(byte[] data) => null;                         // independent reference, lowercase hex
    protected virtual string? SkipReason => null;

    private void RequireSupported() { if (SkipReason is { } reason) Assert.Skip(reason); }

    private static byte[] Random(int length, int seed = 99)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    private string HashOf(byte[] data, string format = "x")
    {
        using var algorithm = Create();
        algorithm.Append(data);
        return algorithm.ToString(format, CultureInfo.InvariantCulture);
    }

    // ---- Correctness ------------------------------------------------------

    [Fact]
    public void NoData_ProducesTheEmptyHash()
    {
        RequireSupported();
        Assert.Equal(EmptyHash, HashOf([]));
    }

    [Fact]
    public void KnownVectors_Match()
    {
        RequireSupported();
        foreach (var (data, hash) in Vectors)
            Assert.True(hash == HashOf(data), $"vector of {data.Length} bytes");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(255)]
    [InlineData(241)]
    [InlineData(2048)]
    [InlineData(4096 + 13)]
    [InlineData((1 << 20) + 7)]
    public void RandomData_MatchesTheOracle(int length)
    {
        RequireSupported();
        var data = Random(length);
        var expected = Oracle(data);
        if (expected is null) Assert.Skip("No independent oracle configured.");

        Assert.Equal(expected, HashOf(data));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(64)]
    [InlineData(2047)]
    [InlineData(4096)]
    public void ChunkSize_DoesNotChangeTheResult(int chunk)
    {
        RequireSupported();
        var data = Random((1 << 16) + 123);

        using var algorithm = Create();
        for (int i = 0; i < data.Length; i += chunk)
            algorithm.Append(data.AsSpan(i, Math.Min(chunk, data.Length - i)));

        Assert.Equal(HashOf(data), algorithm.ToString("x", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void EmptyAppends_AreNoOps()
    {
        RequireSupported();
        var data = Random(1000);

        using var algorithm = Create();
        algorithm.Append([]);
        algorithm.Append(data.AsSpan(0, 400));
        algorithm.Append([]);
        algorithm.Append(data.AsSpan(400));
        algorithm.Append([]);

        Assert.Equal(HashOf(data), algorithm.ToString("x", null));
    }

    // ---- Formatting -------------------------------------------------------

    [Fact]
    public void UppercaseFormat_IsTheUppercaseOfLowercase()
    {
        RequireSupported();
        var data = Random(500);

        Assert.Equal(HashOf(data).ToUpperInvariant(), HashOf(data, "X"));
    }

    [Fact]
    public void Output_IsFixedWidthLowercaseHex_AcrossInputs()
    {
        RequireSupported();

        for (int seed = 0; seed < 200; seed++)                   // enough to hit hashes with leading zero digits
        {
            var hash = HashOf(Random(1 + seed % 17, seed));
            Assert.True(hash.Length == EmptyHash.Length, $"seed {seed}: '{hash}' is not {EmptyHash.Length} characters");
            Assert.Matches("^[0-9a-f]+$", hash);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void NullOrEmptyFormat_UsesTheDefaultLowercaseHex(string? format)
    {
        RequireSupported();
        using var algorithm = Create();
        algorithm.Append(Random(100));

        Assert.Equal(algorithm.ToString("x", null), algorithm.ToString(format, null));
    }

    [Theory]
    [InlineData("d")]
    [InlineData("banana")]
    public void UnsupportedFormat_ThrowsFormatException(string format)
    {
        RequireSupported();
        using var algorithm = Create();

        Assert.Throws<FormatException>(() => algorithm.ToString(format, null));
    }

    [Fact]
    public void Output_DoesNotDependOnTheCulture()
    {
        RequireSupported();
        using var algorithm = Create();
        algorithm.Append(Random(100));

        Assert.Equal(
            algorithm.ToString("X", CultureInfo.InvariantCulture),
            algorithm.ToString("X", new CultureInfo("tr-TR")));
    }

    // ---- State ------------------------------------------------------------

    [Fact]
    public void ToString_CalledTwice_ReturnsTheSameValue()
    {
        RequireSupported();
        using var algorithm = Create();
        algorithm.Append(Random(100));

        Assert.Equal(algorithm.ToString("x", null), algorithm.ToString("x", null));
    }

    [Fact]
    public void ToString_DoesNotFinalise_AppendingCanContinue()
    {
        RequireSupported();
        var data = Random(5000);

        using var algorithm = Create();
        algorithm.Append(data.AsSpan(0, 2000));
        _ = algorithm.ToString("x", null);                       // progress snapshot
        algorithm.Append(data.AsSpan(2000));

        Assert.Equal(HashOf(data), algorithm.ToString("x", null));
    }

    [Fact]
    public void Instances_AreIndependent()
    {
        RequireSupported();
        using var a = Create();
        using var b = Create();

        a.Append(Random(1000));

        Assert.Equal(EmptyHash, b.ToString("x", null));
    }

    // ---- Disposal ---------------------------------------------------------

    [Fact]
    public void Dispose_IsIdempotent()
    {
        RequireSupported();
        var algorithm = Create();

        algorithm.Dispose();
        algorithm.Dispose();
    }

    [Fact]
    public void AppendAfterDispose_ThrowsObjectDisposedException()
    {
        RequireSupported();
        var algorithm = Create();
        algorithm.Dispose();

        Assert.Throws<ObjectDisposedException>(() => algorithm.Append(new byte[] { 1 }));
    }
}
