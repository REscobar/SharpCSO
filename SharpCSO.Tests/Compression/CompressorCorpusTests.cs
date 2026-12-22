using SharpCSO.CHD;
using SharpCSO.Compression;
using SharpCSO.Files;
using SharpCSO.Input;
using SharpCSO.Tests.Files;


namespace SharpCSO.Tests.Compression;

[Trait("Category", "Corpus")]
public sealed class CompressorCorpusTests : CompressorTestBase
{
    private static readonly IInputFactory Factory = new InputFactoryBuilder().AddStandardFormats().AddFormat<ChdInputFormat>().Build();
    public static TheoryData<string, uint, int, bool> Matrix => new()
    {
        { "CSO", 2048u, 1 , true }, { "CSO", 16384u, 4 , true }, { "ZSO", 16384u, 4 , true },
        { "CSO", 2048u, 1 , false }, { "CSO", 16384u, 4 , false }, { "ZSO", 16384u, 4 , false },
    };

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task RoundTrip_MatchesTheReference(string format, uint blockSize, int workers, bool useExtendedCompressors)
    {
        var cases = TestData.References();
        if (cases.Count == 0) Assert.Skip($"No reference ISOs under '{TestData.Root}'.");

        foreach (var testCase in cases)
        {
            var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.{format.ToLowerInvariant()}");
            try
            {
                var optionsBuilder = CompressorOptionsBuilder.Create(Enum.Parse<IsoCompressionFormat>(format))
                    .WithBlockSize(blockSize).WithWorkerCount(workers);

                if (useExtendedCompressors && format == "CSO")
                {
                    optionsBuilder
                        .AddSharpCompressAllStrategies()
                        .AddSharpZipLibAllStrategies();
                }
                else if (useExtendedCompressors && format == "ZSO")
                {
                    optionsBuilder.RemoveLz4().AddLz4Brute();
                }

                var options = optionsBuilder.Build();

                await using (var input = await Factory.CreateAsync(new FileInputSource(testCase.ReferencePath), Ct))
                await using (var output = new FileStream(path, FileMode.Create, FileAccess.ReadWrite))
                    await IsoCompressor.CompressAsync(input, output, options, null, Ct);

                // Decode with an independent reader and compare as a stream against the reference.
                var cso = await CsoFile.OpenAsync(path, cancellationToken: Ct);
                await using var decoded = await cso.OpenForwardOnlyStreamAsync(workers, leaveOpen: false, Ct);
                await AssertMatchesReferenceAsync(decoded, testCase.ReferencePath, 1 << 17, $"{testCase.Name} [{format}, {blockSize}, {workers}]", Ct);
            }
            finally { File.Delete(path); }
        }
    }

    private static async Task AssertMatchesReferenceAsync(Stream actual, string referencePath, int chunk, string context, CancellationToken ct)
    {
        await using var reference = new FileStream(referencePath, new FileStreamOptions
        {
            Access = FileAccess.Read,
            Mode = FileMode.Open,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
            BufferSize = 0,
        });

        var expected = new byte[chunk];
        var got = new byte[chunk];
        long offset = 0;

        while (true)
        {
            int e = await reference.ReadAtLeastAsync(expected, chunk, throwOnEndOfStream: false, ct);
            int g = await actual.ReadAtLeastAsync(got, chunk, throwOnEndOfStream: false, ct);

            Assertions.SameBytes(expected.AsSpan(0, e), got.AsSpan(0, g), $"{context} at offset {offset:N0}");
            if (e == 0) return;
            offset += e;
        }
    }
}

