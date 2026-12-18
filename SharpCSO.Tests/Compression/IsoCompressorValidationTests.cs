using SharpCSO.Compression;
using SharpCSO.Tests.Checksums;


namespace SharpCSO.Tests.Compression;

public sealed class IsoCompressorValidationTests : CompressorTestBase
{
    [Fact]
    public async Task NullInput_Throws()
        => await Assert.ThrowsAsync<ArgumentNullException>("input", () => IsoCompressor.CompressAsync(null!, new MemoryStream(), null, null, Ct));

    [Fact]
    public async Task NullOutput_Throws()
        => await Assert.ThrowsAsync<ArgumentNullException>("output", () => IsoCompressor.CompressAsync(InputOf(TestIso.Patterned(1)), null!, null, null, Ct));

    [Theory]
    [InlineData(1L)]
    [InlineData(1000L)]
    [InlineData(2047L)]
    [InlineData(2049L)]
    [InlineData(4097L)]
    public async Task InputNotAlignedToSectors_Throws(long length)
    {
        using var output = new MemoryStream();

        await Assert.ThrowsAsync<ArgumentException>(
            () => IsoCompressor.CompressAsync(FakeInput.Zeros(length), output, Opts(), null, Ct));

        Assert.Equal(0, output.Length);
    }

    [Fact]
    public async Task UnwritableOutput_Throws()
    {
        using var readOnly = new MemoryStream(new byte[16], writable: false);

        await Assert.ThrowsAsync<ArgumentException>("output", () => IsoCompressor.CompressAsync(InputOf(TestIso.Patterned(1)), readOnly, Opts(), null, Ct));
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1024u)]
    [InlineData(2047u)]
    [InlineData(3000u)]
    [InlineData(4095u)]
    [InlineData(6144u)]
    [InlineData(0x40001u)]
    [InlineData(0x80000u)]
    [InlineData(uint.MaxValue)]
    public async Task InvalidBlockSize_Throws_BeforeTouchingInputOrOutput(uint blockSize)
    {
        var input = InputOf(TestIso.Patterned(4));
        using var output = new MemoryStream();

        await Assert.ThrowsAsync<ArgumentException>(
            () => IsoCompressor.CompressAsync(input, output, Opts(b => b.WithBlockSize(blockSize)), null, Ct));

        Assert.Equal(0, input.GetReaderCalls);
        Assert.Equal(0, output.Length);
    }

    [Theory]
    [InlineData(2048u)]
    [InlineData(4096u)]
    [InlineData(0x40000u)]
    public async Task ValidBlockSizes_AreAccepted(uint blockSize)
    {
        var ex = await Record.ExceptionAsync(() => RunAsync(InputOf(TestIso.Patterned(8)), Opts(b => b.WithBlockSize(blockSize))));
        Assert.Null(ex);
    }

    [Fact] // GAP: with the compressor list emptied (the builder prevents this, `with` doesn't) compressors[0] throws IndexOutOfRangeException.
    public async Task NoCompressors_FailsWithAMeaningfulException()
    {
        var options = Opts() with { Compressors = [] };

        var ex = await Record.ExceptionAsync(() => RunAsync(InputOf(TestIso.Patterned(2)), options));

        Assert.NotNull(ex);
        Assert.IsNotType<IndexOutOfRangeException>(ex.GetBaseException());
    }
}
