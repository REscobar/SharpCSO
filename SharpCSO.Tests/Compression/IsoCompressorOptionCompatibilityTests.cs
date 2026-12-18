using SharpCSO.Compression;


namespace SharpCSO.Tests.Compression;

public sealed class IsoCompressorOptionCompatibilityTests : CompressorTestBase
{
    [Theory]
    [InlineData(false, CompressionAlgorithm.Lz4)]       // CSO file, LZ4 compressor
    [InlineData(true, CompressionAlgorithm.Deflate)]    // ZSO file, deflate compressor
    public async Task IncompatibleCompressor_ViaWith_IsRejected_BeforeAnythingIsReadOrWritten(bool zso, CompressionAlgorithm wrong)
    {
        var options = Opts(zso: zso) with { Compressors = [TestCompressors.Fixed("bad", 50, 0x11, wrong)] };
        var input = InputOf(TestIso.Patterned(4));
        using var output = new MemoryStream();

        var ex = await Record.ExceptionAsync(() => IsoCompressor.CompressAsync(input, output, options, null, Ct));

        Assert.True(ex is InvalidOperationException or ArgumentException, $"Expected a validation error but got {ex?.GetType().Name ?? "no exception"}.");
        Assert.Equal(0, input.GetReaderCalls);
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public async Task OneIncompatibleCompressor_AmongValidOnes_IsStillRejected()
    {
        var options = Opts() with
        {
            Compressors = [TestCompressors.Deflate(), TestCompressors.Fixed("bad", 50, 0x11, CompressionAlgorithm.Lz4)],
        };
        using var output = new MemoryStream();

        var ex = await Record.ExceptionAsync(() => IsoCompressor.CompressAsync(InputOf(TestIso.Patterned(4)), output, options, null, Ct));

        Assert.True(ex is InvalidOperationException or ArgumentException);
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public async Task UndefinedFormat_ViaWith_IsRejected_BeforeAnythingIsRead()
    {
        var options = Opts() with { Format = (IsoCompressionFormat)99 };
        var input = InputOf(TestIso.Patterned(4));
        using var output = new MemoryStream();

        var ex = await Record.ExceptionAsync(() => IsoCompressor.CompressAsync(input, output, options, null, Ct));

        Assert.True(ex is InvalidOperationException or ArgumentException);
        Assert.Equal(0, input.GetReaderCalls);
        Assert.Equal(0, output.Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompatibleOptions_ViaWith_StillWork(bool zso)
    {
        var options = Opts(zso: zso) with { WorkerCount = 3 };

        var ex = await Record.ExceptionAsync(() => RunAsync(InputOf(TestIso.Patterned(4)), options));

        Assert.Null(ex);
    }
}

