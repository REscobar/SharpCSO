using SharpCSO.Compression;
using SharpCSO.Input;
using SharpCSO.Tests.Checksums;


namespace SharpCSO.Tests.Compression;

public abstract class CompressorTestBase
{
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Padding makes each rented buffer larger than its data, like a pooled buffer.</summary>
    internal static FakeInput InputOf(byte[] iso, int padding = 1 << 18) => new(iso, iso.Length) { Padding = padding };

    internal static CompressorOptions Opts(Action<CompressorOptionsBuilder>? configure = null, bool zso = false)
    {
        var builder = CompressorOptionsBuilder.Create().WithWorkerCount(2);
        if (zso)
            builder.WithFormat(IsoCompressionFormat.ZSO).UseCompressors(TestCompressors.Fixed("fake-lz4", 100, 0x11, CompressionAlgorithm.Lz4));
        else
            builder.UseCompressors(TestCompressors.Deflate());

        configure?.Invoke(builder);
        return builder.Build();
    }

    internal static async Task<(CompressionSummary Summary, byte[] Output)> RunAsync(
        IInput input, CompressorOptions? options = null, IProgress<CompressionProgress>? progress = null, CancellationToken? ct = null)
    {
        using var output = new MemoryStream();
        var summary = await IsoCompressor.CompressAsync(input, output, options ?? Opts(), progress, ct ?? Ct);
        return (summary, output.ToArray());
    }
}
