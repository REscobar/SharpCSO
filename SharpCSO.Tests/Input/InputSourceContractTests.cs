namespace SharpCSO.Tests.Input;

using System.Buffers;
using SharpCSO.Input;
using File = System.IO.File;

public abstract class InputSourceContractTests : IAsyncDisposable
{
    private readonly List<Func<ValueTask>> cleanups = [];

    protected abstract IInputSource CreateSource(byte[] content);

    protected virtual bool AllowsMultipleOpens => true;
    protected virtual bool ExpectsLength => true;
    protected virtual bool ExpectsPath => false;

    protected void OnCleanup(Func<ValueTask> cleanup) => cleanups.Add(cleanup);

    public async ValueTask DisposeAsync()
    {
        for (int i = cleanups.Count - 1; i >= 0; i--) await cleanups[i]();
    }

    protected static byte[] MakeContent(int length)
    {
        var bytes = new byte[length];
        new Random(42).NextBytes(bytes);
        return bytes;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<byte[]> ReadToEndAsync(Stream stream)
    {
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms, Ct);
        return ms.ToArray();
    }

    // ---- Metadata ---------------------------------------------------------

    [Fact]
    public void DisplayName_IsNotEmpty()
        => Assert.False(string.IsNullOrWhiteSpace(CreateSource(MakeContent(16)).DisplayName));

    [Fact]
    public async Task GetLengthAsync_ReportsLengthWhenKnown()
    {
        var content = MakeContent(4096);
        var length = await CreateSource(content).GetLengthAsync(Ct);

        if (ExpectsLength) Assert.Equal(content.Length, length);
        else Assert.Null(length);
    }

    [Fact]
    public void TryGetPath_MatchesCapability()
    {
        var content = MakeContent(64);
        var source = CreateSource(content);

        Assert.Equal(ExpectsPath, source.TryGetPath(out var path));

        if (ExpectsPath)
        {
            Assert.NotNull(path);
            Assert.True(File.Exists(path));
            Assert.Equal(content, File.ReadAllBytes(path));
        }
        else
        {
            Assert.Null(path);
        }
    }

    // ---- OpenReadAsync ----------------------------------------------------

    [Fact]
    public async Task OpenReadAsync_ReturnsReadableStreamWithFullContent()
    {
        var content = MakeContent(10_000);
        var buffer = ArrayPool<byte>.Shared.Rent(24);
        try
        {
            var sourec = CreateSource(content);
            await sourec.ReadHeaderAsync(new Memory<byte>(buffer), Ct);
            await using var stream = await sourec.OpenReadAsync(Ct);

            Assert.True(stream.CanRead);
            Assert.Equal(content, await ReadToEndAsync(stream));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    [Fact]
    public async Task OpenReadAsync_SecondOpen_FollowsCapability()
    {
        var content = MakeContent(1024);
        var source = CreateSource(content);

        await using var first = await source.OpenReadAsync(Ct);

        if (AllowsMultipleOpens)
        {
            await using var second = await source.OpenReadAsync(Ct);
            Assert.Equal(content, await ReadToEndAsync(second));
            Assert.Equal(content, await ReadToEndAsync(first));      // independent streams
        }
        else
        {
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await source.OpenReadAsync(Ct));
        }
    }

    // ---- ReadHeaderAsync --------------------------------------------------

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(24)]
    public async Task ReadHeaderAsync_ReturnsLeadingBytes(int size)
    {
        var content = MakeContent(4096);
        var buffer = new byte[size];

        int read = await CreateSource(content).ReadHeaderAsync(buffer, Ct);

        Assert.Equal(size, read);
        Assert.Equal(content[..size], buffer);
    }

    [Fact]
    public async Task ReadHeaderAsync_SourceShorterThanRequest_ReturnsActualCount()
    {
        var content = MakeContent(5);
        var buffer = new byte[16];

        int read = await CreateSource(content).ReadHeaderAsync(buffer, Ct);

        Assert.Equal(5, read);
        Assert.Equal(content, buffer[..5]);
    }

    [Fact]
    public async Task ReadHeaderAsync_EmptySource_ReturnsZero()
        => Assert.Equal(0, await CreateSource([]).ReadHeaderAsync(new byte[8], Ct));

    [Fact]
    public async Task ReadHeaderAsync_DoesNotConsumeContent()
    {
        var content = MakeContent(8192);
        var source = CreateSource(content);

        await source.ReadHeaderAsync(new byte[24], Ct);
        await using var stream = await source.OpenReadAsync(Ct);

        Assert.Equal(content, await ReadToEndAsync(stream));    // the later read still starts at byte 0
    }

    [Fact]
    public async Task ReadHeaderAsync_CalledTwiceWithSameSize_ReturnsSameBytes()
    {
        var source = CreateSource(MakeContent(4096));
        var first = new byte[16];
        var second = new byte[16];

        await source.ReadHeaderAsync(first, Ct);
        await source.ReadHeaderAsync(second, Ct);

        Assert.Equal(first, second);
    }

    [Fact]
    public async Task ReadHeaderAsync_PreCancelledToken_Throws()
    {
        var source = CreateSource(MakeContent(64));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await source.ReadHeaderAsync(new byte[8], cts.Token));
    }
}
