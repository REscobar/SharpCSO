using SharpCSO.Compression;
using SharpCSO.Input;
using SharpCSO.Tests.Checksums;


namespace SharpCSO.Tests.Compression;

public sealed class CompressionRecordTests
{
    private static CompressionProgress Progress(
        long size = 0, long bytes = 0, long total = 0, int blocks = 0, int totalBlocks = 0, int raw = 0, double seconds = 0)
        => new(size, bytes, total, blocks, totalBlocks, raw, TimeSpan.FromSeconds(seconds), new FinalOutputProgress(0, 0, TimeSpan.Zero));

    [Theory]
    [InlineData(0L, 0L, 0.0)]
    [InlineData(50L, 0L, 0.0)]
    [InlineData(50L, 100L, 50.0)]
    [InlineData(100L, 100L, 100.0)]
    public void Percent(long bytes, long total, double expected)
        => Assert.Equal(expected, Progress(bytes: bytes, total: total).Percent, 9);

    [Theory]
    [InlineData(0L, 0L, 0.0)]
    [InlineData(25L, 100L, 25.0)]
    [InlineData(150L, 100L, 150.0)]        // output larger than input: possible with stored blocks plus headers
    public void Ratio_IsCurrentSizeOverBytesProcessed(long size, long bytes, double expected)
        => Assert.Equal(expected, Progress(size: size, bytes: bytes).Ratio, 9);

    [Theory]
    [InlineData(0, 0, 0.0)]
    [InlineData(1, 4, 25.0)]
    [InlineData(4, 4, 100.0)]
    public void RawRatio_IsRawBlocksOverTotalBlocks(int raw, int totalBlocks, double expected)
        => Assert.Equal(expected, Progress(raw: raw, totalBlocks: totalBlocks).RawRatio, 9);

    [Theory]
    [InlineData(2_097_152L, 2.0, 1_048_576.0)]
    [InlineData(1000L, 0.0, 0.0)]
    [InlineData(1000L, -1.0, 0.0)]
    public void BytesPerSecond(long bytes, double seconds, double expected)
        => Assert.Equal(expected, Progress(bytes: bytes, seconds: seconds).BytesPerSecond, 9);

    [Theory]
    [InlineData(10, 4.0, 2.5)]
    [InlineData(10, 0.0, 0.0)]
    [InlineData(10, -2.0, 0.0)]
    public void BlocksPerSecond(int blocks, double seconds, double expected)
        => Assert.Equal(expected, Progress(blocks: blocks, seconds: seconds).BlocksPerSecond, 9);

    [Theory]
    [InlineData(0L, 0L, 0.0)]
    [InlineData(5L, 0L, 0.0)]
    [InlineData(50L, 200L, 25.0)]
    public void FinalOutputProgress_Percent(long copied, long total, double expected)
        => Assert.Equal(expected, new FinalOutputProgress(copied, total, TimeSpan.Zero).Percent, 9);

    [Theory]
    [InlineData(2048L, 2.0, 1024.0)]
    [InlineData(2048L, 0.0, 0.0)]
    [InlineData(2048L, -1.0, 0.0)]
    public void FinalOutputProgress_BytesPerSecond(long copied, double seconds, double expected)
        => Assert.Equal(expected, new FinalOutputProgress(copied, 4096, TimeSpan.FromSeconds(seconds)).BytesPerSecond, 9);

    [Fact]
    public void StreamedCompressedBlock_Dispose_ReleasesBothOwnersOnce()
    {
        var compressed = new TrackingMemoryOwner(10, 0);
        var input = new TrackingMemoryOwner(20, 0);

        new StreamedCompressedBlock(compressed, new StreamedInputData(input, 20)).Dispose();

        Assert.Equal(1, compressed.DisposeCount);
        Assert.Equal(1, input.DisposeCount);
    }
}

