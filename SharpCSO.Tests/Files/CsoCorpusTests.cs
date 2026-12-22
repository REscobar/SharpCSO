namespace SharpCSO.Tests.Files;

using SharpCSO.Files;
using SharpCSO.Tests.Input;
using Xunit;

public sealed class CsoCorpusTests : CsoTestBase
{
    private static IReadOnlyList<InputTestCase> Cases => [.. TestData.Valid("cso"), .. TestData.Valid("zso")];

    private static IReadOnlyList<InputTestCase> RequireCases()
    {
        if (Cases.Count == 0) Assert.Skip($"No .cso/.zso test data under '{TestData.Root}'.");
        return Cases;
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

    private static CancellationTokenSource WithTimeout()
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cts.CancelAfter(TimeSpan.FromMinutes(10));
        return cts;
    }

    [Fact]
    public async Task Header_AndLength_MatchTheReference()
    {
        foreach (var testCase in RequireCases())
        {
            var cso = await CsoFile.OpenAsync(testCase.InputPath, cancellationToken: Ct);
            Own(cso);

            Assert.True(testCase.ReferenceLength == cso.Length, $"[{testCase.Name}] Length {cso.Length} vs {testCase.ReferenceLength}");
            Assert.True(testCase.ReferenceLength == (long)cso.Header.TotalBytes, $"[{testCase.Name}] TotalBytes");
            Assert.True(cso.Header.BlockSize % 2048 == 0, $"[{testCase.Name}] block size {cso.Header.BlockSize}");
            Assert.True(cso.Index.Length > 1, $"[{testCase.Name}] index too small");
        }
    }

    [Fact]
    public async Task RandomAccessStream_MatchesTheReference()
    {
        foreach (var testCase in RequireCases())
        {
            using var cts = WithTimeout();
            var cso = await CsoFile.OpenAsync(testCase.InputPath, cancellationToken: cts.Token);
            Own(cso);

            await using var stream = await cso.OpenRandomAccessStreamAsync(cancellationToken: cts.Token);

            await AssertMatchesReferenceAsync(stream, testCase.ReferencePath, 1 << 20, $"{testCase.Name} (random access)", cts.Token);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public async Task ForwardOnlyStream_MatchesTheReference(int workers)
    {
        foreach (var testCase in RequireCases())
        {
            using var cts = WithTimeout();
            var cso = await CsoFile.OpenAsync(testCase.InputPath, cancellationToken: cts.Token);
            Own(cso);

            await using var stream = await cso.OpenForwardOnlyStreamAsync(workers, cancellationToken: cts.Token);

            await AssertMatchesReferenceAsync(stream, testCase.ReferencePath, 1 << 20, $"{testCase.Name} (forward only, {workers} workers)", cts.Token);
        }
    }

    [Fact]
    public async Task EveryBlock_MatchesTheReference_ThroughReadBlock()
    {
        foreach (var testCase in RequireCases())
        {
            using var cts = WithTimeout();
            var cso = await CsoFile.OpenAsync(testCase.InputPath, cancellationToken: cts.Token);
            Own(cso);
            int blockSize = (int)cso.Header.BlockSize;
            int blocks = (int)(testCase.ReferenceLength / blockSize);

            await using var reference = new FileStream(testCase.ReferencePath, FileMode.Open, FileAccess.Read, FileShare.Read, 0, useAsync: true);
            var expected = new byte[blockSize];

            for (int b = 0; b < blocks; b++)
            {
                await reference.ReadExactlyAsync(expected, cts.Token);
                var result = await cso.ReadBlockAsync(b, cts.Token);
                Assertions.SameBytes(expected, result, $"{testCase.Name} block {b}");
            }
        }
    }
}