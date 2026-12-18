namespace SharpCSO.Tests.Input;

using SharpCSO.CHD;
using SharpCSO.Input;
using SharpCSO.Tests;
using File = System.IO.File;

public sealed class InputFactoryDetectionTests : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly List<string> tempFiles = [];

    private static IInputFactory StandardFactory() => new InputFactoryBuilder().AddStandardFormats().AddFormat<ChdInputFormat>().Build();

    public ValueTask DisposeAsync()
    {
        foreach (var file in tempFiles) File.Delete(file);
        return ValueTask.CompletedTask;
    }

    private static async Task AssertDetectedAsync(IEnumerable<InputTestCase> cases, string expectedFormat)
    {
        var factory = StandardFactory();

        foreach (var testCase in cases)
        {
            await using var input = await factory.CreateAsync(new FileInputSource(testCase.InputPath), Ct);

            Assert.True(expectedFormat == input.Info.Format, $"[{testCase.Name}] detected as {input.Info.Format}");
            Assert.True(testCase.ReferenceLength == input.Info.UncompressedLength, $"[{testCase.Name}] uncompressed length");
        }
    }

    [Fact]
    public async Task Cso_Files_AreDetectedAsCiso()
    {
        var cases = TestData.Valid("cso");
        if (cases.Count == 0) Assert.Skip($"No .cso test data under '{TestData.Root}'.");
        await AssertDetectedAsync(cases, "CISO");
    }

    [Fact]
    public async Task Zso_Files_AreDetectedAsZiso()
    {
        var cases = TestData.Valid("zso");
        if (cases.Count == 0) Assert.Skip($"No .zso test data under '{TestData.Root}'.");
        await AssertDetectedAsync(cases, "ZISO");
    }

    [Fact]
    public async Task Chd_Files_AreDetectedAsChd()
    {
        var cases = TestData.Valid("chd");
        if (cases.Count == 0) Assert.Skip($"No .chd test data under '{TestData.Root}'.");
        await AssertDetectedAsync(cases, "CHD");
    }

    [Fact]
    public async Task PlainIso_Files_FallBackToIso()
    {
        var cases = TestData.References();
        if (cases.Count == 0) Assert.Skip($"No reference ISOs under '{TestData.Root}'.");
        await AssertDetectedAsync(cases, "ISO");
    }

    [Fact]
    public async Task Detection_UsesTheHeader_NotTheFileExtension()
    {
        var cases = TestData.Valid("cso");
        if (cases.Count == 0) Assert.Skip($"No .cso test data under '{TestData.Root}'.");

        var disguised = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.iso");   // compressed content, plain-ISO name
        File.Copy(cases[0].InputPath, disguised);
        tempFiles.Add(disguised);

        await using var input = await StandardFactory().CreateAsync(new FileInputSource(disguised), Ct);

        Assert.Equal("CISO", input.Info.Format);
    }

    [Fact]
    public async Task Detection_SameResultForSeekableAndNonSeekableSources()
    {
        var cases = TestData.Valid("cso");
        if (cases.Count == 0) Assert.Skip($"No .cso test data under '{TestData.Root}'.");

        // The format's CanOpenAsync decides whether a non-seekable source is acceptable;
        // either outcome is valid, but detection itself must see the same header.
        var bytes = await File.ReadAllBytesAsync(cases[0].InputPath, Ct);
        var source = new NonSeekableInputSource(new ForwardOnlyStream(new MemoryStream(bytes), maxChunk: 5), "stdin");

        var ex = await Record.ExceptionAsync(async () =>
        {
            await using var input = await StandardFactory().CreateAsync(source, Ct);
            Assert.Equal("CISO", input.Info.Format);
        });

        Assert.True(ex is null or NotSupportedException, $"Unexpected failure: {ex}");
    }
}