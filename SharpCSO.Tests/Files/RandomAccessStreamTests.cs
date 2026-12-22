namespace SharpCSO.Tests.Files;

using SharpCSO.Files;
using Xunit;

public sealed class RandomAccessStreamTests : CsoTestBase
{
    private async Task<(CsoImage Image, CsoStream Stream)> SetupAsync(string magic = "CISO", int blockSize = 4096, int lru = 16, int sectors = Sectors)
    {
        var image = Image(magic, blockSize, sectors: sectors);
        var cso = await OpenAsync(image, lru);
        var stream = await cso.OpenRandomAccessStreamAsync(cancellationToken: Ct);
        Own(stream);
        return (image, stream);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 100)]
    [InlineData(2047, 2)]                   // straddles a sector boundary inside a block
    [InlineData(4095, 2)]                   // straddles a block boundary
    [InlineData(4096, 4096)]                // exactly one aligned block
    [InlineData(4097, 9000)]                // several blocks, unaligned both ends
    [InlineData(60000, 5000)]               // reaches the final block
    public async Task Read_AtPosition_ReturnsThatSlice(int position, int count)
    {
        var (image, stream) = await SetupAsync();
        stream.Position = position;

        var buffer = new byte[count];
        int read = await stream.ReadAtLeastAsync(buffer, count, throwOnEndOfStream: false, Ct);

        Assertions.SameBytes(image.Iso.AsSpan(position, read), buffer.AsSpan(0, read), $"position {position}, count {count}");
        Assert.Equal(position + read, stream.Position);
    }

    [Fact]
    public async Task Read_NearTheEnd_ReturnsOnlyWhatRemains()
    {
        var (image, stream) = await SetupAsync();
        stream.Seek(-100, SeekOrigin.End);

        var buffer = new byte[500];
        int read = await stream.ReadAtLeastAsync(buffer, 500, throwOnEndOfStream: false, Ct);

        Assert.Equal(100, read);
        Assertions.SameBytes(image.Iso.AsSpan(image.Iso.Length - 100), buffer.AsSpan(0, 100), "tail");
        Assert.Equal(stream.Length, stream.Position);
    }

    [Fact]
    public async Task Seek_SupportsEveryOrigin()
    {
        var (_, stream) = await SetupAsync();

        Assert.Equal(1000, stream.Seek(1000, SeekOrigin.Begin));
        Assert.Equal(1500, stream.Seek(500, SeekOrigin.Current));
        Assert.Equal(1000, stream.Seek(-500, SeekOrigin.Current));
        Assert.Equal(stream.Length - 10, stream.Seek(-10, SeekOrigin.End));
        Assert.Equal(stream.Length - 10, stream.Position);
    }

    [Fact]
    public async Task Seek_BeforeTheStart_ThrowsIOException_AndKeepsThePosition()
    {
        var (_, stream) = await SetupAsync();
        stream.Position = 50;

        Assert.Throws<IOException>(() => stream.Seek(-1, SeekOrigin.Begin));
        Assert.Throws<IOException>(() => stream.Seek(-51, SeekOrigin.Current));
        Assert.Throws<IOException>(() => stream.Seek(-(stream.Length + 1), SeekOrigin.End));
        Assert.Equal(50, stream.Position);
    }

    [Fact]
    public async Task Position_NegativeValue_Throws()
    {
        var (_, stream) = await SetupAsync();

        Assert.Throws<ArgumentOutOfRangeException>(() => stream.Position = -1);
    }

    [Fact]
    public async Task Seek_InvalidOrigin_Throws()
    {
        var (_, stream) = await SetupAsync();

        Assert.Throws<ArgumentOutOfRangeException>(() => stream.Seek(0, (SeekOrigin)99));
    }

    [Fact]
    public async Task Seek_PastTheEnd_IsAllowed_AndReadsReturnZero()
    {
        var (_, stream) = await SetupAsync();

        stream.Seek(1000, SeekOrigin.End);

        Assert.Equal(0, await stream.ReadAsync(new byte[100], Ct));
        Assert.Equal(0, stream.Read(new byte[100], 0, 100));
    }

    [Fact]
    public async Task Position_AdvancesByTheBytesRead()
    {
        var (_, stream) = await SetupAsync();

        await stream.ReadExactlyAsync(new byte[1234], Ct);
        stream.ReadExactly(new byte[100]);

        Assert.Equal(1334, stream.Position);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Read_BackAndForth_IsCorrectUnderCachePressure(int lru)
    {
        var (image, stream) = await SetupAsync(lru: lru);
        var rng = new Random(5);

        for (int i = 0; i < 200; i++)
        {
            int position = rng.Next(image.Iso.Length - 3000);
            stream.Position = position;
            var buffer = new byte[3000];
            await stream.ReadExactlyAsync(buffer, Ct);

            Assertions.SameBytes(image.Iso.AsSpan(position, 3000), buffer, $"iteration {i} at {position}");
        }
    }

    [Fact]
    public async Task SyncAndAsyncReads_CanBeMixed()
    {
        var (image, stream) = await SetupAsync();

        var a = new byte[3000]; await stream.ReadExactlyAsync(a, Ct);
        var b = new byte[3000]; stream.ReadExactly(b);
        var c = new byte[3000]; await stream.ReadExactlyAsync(c, Ct);

        Assertions.SameBytes(image.Iso.AsSpan(0, 9000), [.. a, .. b, .. c], "mixed reads");
    }

    // Decide whether this is supported: the final block is shorter than BlockSize because TotalBytes
    // isn't a multiple of it. RandomAccessStream has special handling (BlockLength) for exactly this case.
    [Fact]
    public async Task Read_WhenTheFinalBlockIsShort_DeliversEveryByte()
    {
        var image = CsoBuilder.Build(IsoContent.Make(sectors: 5), "CISO", blockSize: 4096);     // 10240 bytes = 2.5 blocks
        var cso = await OpenAsync(image);
        await using var stream = await cso.OpenRandomAccessStreamAsync(cancellationToken: Ct);

        var actual = await Assertions.ReadToEndAsync(stream, 3000, Ct);

        Assertions.SameBytes(image.Iso, actual, "short final block");
    }
}
