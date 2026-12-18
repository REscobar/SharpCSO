namespace SharpCSO.Tests.Input;

using System.Buffers;
using SharpCSO.Input;
using SharpCSO.Tests;
using File = System.IO.File;

public abstract class InputFormatContractTests
{
    protected abstract IInputFormat CreateFormat();
    protected abstract byte[] ValidHeader { get; }                              // exactly HeaderSize bytes that must match
    protected abstract IReadOnlyList<InputTestCase> Cases { get; }
    protected virtual IReadOnlyList<string> CorruptInputs => [];
    protected virtual bool RequiresPath => false;                               // e.g. CHD
    protected virtual IInputSource? UnsupportedSource => null;                  // a source CanOpenAsync must reject

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- Identity ---------------------------------------------------------

    [Fact]
    public void Name_IsNotEmpty() => Assert.False(string.IsNullOrWhiteSpace(CreateFormat().Name));

    [Fact]
    public void HeaderSize_IsPositive() => Assert.True(CreateFormat().HeaderSize > 0);

    [Fact]
    public void ValidHeader_HasExactlyHeaderSizeBytes() => Assert.Equal(CreateFormat().HeaderSize, ValidHeader.Length);

    // ---- IsMatch ----------------------------------------------------------

    [Fact]
    public void IsMatch_ValidHeader_ReturnsTrue() => Assert.True(CreateFormat().IsMatch(ValidHeader));

    [Fact]
    public void IsMatch_IgnoresBytesBeyondHeaderSize()
    {
        var longer = ValidHeader.Concat(new byte[] { 0xAA, 0xBB, 0xCC, 0xDD }).ToArray();
        Assert.True(CreateFormat().IsMatch(longer));
    }

    [Fact]
    public void IsMatch_IsDeterministic()
    {
        var format = CreateFormat();
        Assert.Equal(format.IsMatch(ValidHeader), format.IsMatch(ValidHeader));
    }

    [Fact]
    public void IsMatch_HeaderShorterThanHeaderSize_ReturnsFalseWithoutThrowing()
    {
        var format = CreateFormat();
        for (int length = 0; length < format.HeaderSize; length++)
            Assert.False(format.IsMatch(ValidHeader.AsSpan(0, length)), $"truncated to {length} bytes");
    }

    [Theory]
    [InlineData(0x00)]
    [InlineData(0xFF)]
    public void IsMatch_UniformGarbage_ReturnsFalse(byte fill)
    {
        var format = CreateFormat();
        var garbage = new byte[format.HeaderSize];
        Array.Fill(garbage, fill);

        Assert.False(format.IsMatch(garbage));
    }

    [Fact]
    public void IsMatch_CorruptedMagic_ReturnsFalse()
    {
        var format = CreateFormat();
        var header = (byte[])ValidHeader.Clone();
        header[0] ^= 0xFF;

        Assert.False(format.IsMatch(header));
    }

    // ---- Detection against real files ------------------------------------

    [Fact]
    public async Task IsMatch_RealFileHeaders_ReturnTrue()
    {
        if (Cases.Count == 0) Assert.Skip($"No test data found under '{TestData.Root}'.");
        var format = CreateFormat();

        foreach (var testCase in Cases)
        {
            var buffer = new byte[format.HeaderSize];
            int read = await new FileInputSource(testCase.InputPath).ReadHeaderAsync(buffer, Ct);

            Assert.True(read == format.HeaderSize, $"[{testCase.Name}] file shorter than the header");
            Assert.True(format.IsMatch(buffer), $"[{testCase.Name}] real header was not recognised");
        }
    }

    // ---- CanOpenAsync -----------------------------------------------------

    [Fact]
    public async Task CanOpenAsync_SupportedSource_ReturnsTrue()
    {
        if (Cases.Count == 0) Assert.Skip($"No test data found under '{TestData.Root}'.");

        var source = new FileInputSource(Cases[0].InputPath);
        Assert.True(await CreateFormat().CanOpenAsync(source, Ct));
    }

    [Fact]
    public async Task CanOpenAsync_UnsupportedSource_ReturnsFalse()
    {
        var source = UnsupportedSource ?? (RequiresPath ? new FakeSource(ValidHeader) : null);
        if (source is null) Assert.Skip("This format accepts every source.");

        Assert.False(await CreateFormat().CanOpenAsync(source, Ct));
    }

    [Fact]
    public async Task CanOpenAsync_IsACapabilityCheck_DoesNotOpenTheStream()
    {
        var source = new FakeSource(ValidHeader);
        await CreateFormat().CanOpenAsync(source, Ct);

        Assert.Equal(0, source.OpenCalls);
    }

    // ---- OpenAsync --------------------------------------------------------

    [Fact]
    public async Task OpenAsync_RealFiles_ReportsFormatAndLengths()
    {
        if (Cases.Count == 0) Assert.Skip($"No test data found under '{TestData.Root}'.");
        var format = CreateFormat();

        foreach (var testCase in Cases)
        {
            await using var input = await format.OpenAsync(new FileInputSource(testCase.InputPath), Ct);

            Assert.True(format.Name == input.Info.Format, $"[{testCase.Name}] format");
            Assert.True(testCase.ReferenceLength == input.Info.UncompressedLength, $"[{testCase.Name}] uncompressed length");
        }
    }

    [Fact]
    public async Task OpenAsync_PreCancelledToken_Throws()
    {
        if (Cases.Count == 0) Assert.Skip($"No test data found under '{TestData.Root}'.");

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await CreateFormat().OpenAsync(new FileInputSource(Cases[0].InputPath), cts.Token));
    }

    [Fact]
    public async Task OpenAsync_CorruptInput_ThrowsAndDisposesTheStreamItOpened()
    {
        if (RequiresPath) Assert.Skip("Path-based formats don't go through OpenReadAsync.");
        if (CorruptInputs.Count == 0) Assert.Skip("No corrupt inputs configured.");

        foreach (var path in CorruptInputs)
        {
            var source = new FakeSource(await File.ReadAllBytesAsync(path, Ct));

            await Assert.ThrowsAnyAsync<Exception>(async () => await CreateFormat().OpenAsync(source, Ct));

            Assert.All(source.OpenedStreams, s => Assert.True(s.WasDisposed, $"[{Path.GetFileName(path)}] stream leaked"));
        }
    }

    [Fact]
    public async Task OpenAsync_Success_InputOwnsTheStream_AndDisposeReleasesIt()
    {
        if (RequiresPath) Assert.Skip("Path-based formats don't go through OpenReadAsync.");
        if (Cases.Count == 0) Assert.Skip($"No test data found under '{TestData.Root}'.");

        var source = new FakeSource(await File.ReadAllBytesAsync(Cases[0].InputPath, Ct));
        var input = await CreateFormat().OpenAsync(source, Ct);

        Assert.All(source.OpenedStreams, s => Assert.False(s.WasDisposed, "stream closed while the input is still alive"));

        await input.DisposeAsync();

        Assert.NotEmpty(source.OpenedStreams);
        Assert.All(source.OpenedStreams, s => Assert.True(s.WasDisposed, "stream leaked after DisposeAsync"));
    }
}
