using SharpCSO.Compression;


namespace SharpCSO.Tests.Compression;

public sealed class TempFileTests : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly List<string> toClean = [];
    private static readonly CompressorOptions Options = CompressorOptionsBuilder.Create(IsoCompressionFormat.CSO).Build();

    public ValueTask DisposeAsync()
    {
        foreach (var path in toClean) try { System.IO.File.Delete(path); } catch (IOException) { }
        return ValueTask.CompletedTask;
    }

    private async Task<(TempFile File, FileStream Stream)> CreateAsync()
    {
        var file = new TempFile();
        var stream = Assert.IsType<FileStream>(await file.CreateStreamAsync(Options));
        toClean.Add(stream.Name);
        return (file, stream);
    }

    [Fact]
    public async Task Provider_ReturnsADistinctTempFileEachTime()
    {
        var provider = new TempFileProvider();

        var a = await provider.GetTempFileAsync();
        var b = await provider.GetTempFileAsync();

        Assert.NotSame(a, b);
    }

    [Fact]
    public async Task Stream_IsReadableWritableSeekableAndAsync_InTheTempDirectory()
    {
        var (file, stream) = await CreateAsync();
        await using var _ = file;

        Assert.True(stream.CanRead && stream.CanWrite && stream.CanSeek);
        Assert.True(stream.IsAsync);
        Assert.Equal(Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetDirectoryName(stream.Name));
        Assert.EndsWith(".tmp", stream.Name);
    }

    [Fact]
    public async Task Stream_RoundTripsWhatWasWritten()
    {
        var (file, stream) = await CreateAsync();
        await using var _ = file;
        var data = TestIso.Incompressible(4);

        await stream.WriteAsync(data, Ct);
        stream.Position = 0;
        var back = new byte[data.Length];
        await stream.ReadExactlyAsync(back, Ct);

        Assert.Equal(data, back);
    }

    [Fact] // GAP on Windows: the file is deleted before its stream is closed, so the delete fails and is swallowed.
    public async Task DisposeAsync_DeletesTheFile()
    {
        var (file, stream) = await CreateAsync();

        await file.DisposeAsync();

        Assert.False(System.IO.File.Exists(stream.Name), "The temp file was left behind.");
        Assert.False(stream.CanWrite);
    }

    [Fact] // GAP on Windows, same cause.
    public async Task Dispose_DeletesTheFile()
    {
        var (file, stream) = await CreateAsync();

        file.Dispose();

        Assert.False(System.IO.File.Exists(stream.Name), "The temp file was left behind.");
        Assert.False(stream.CanWrite);
    }

    [Fact]
    public async Task Dispose_IsIdempotent_AcrossSyncAndAsync()
    {
        var (file, _) = await CreateAsync();

        await file.DisposeAsync();
        await file.DisposeAsync();
        file.Dispose();
        file.Dispose();
    }

    [Fact]
    public async Task Dispose_BeforeAnyStreamWasCreated_DoesNotThrow()
    {
        var file = new TempFile();
        file.Dispose();
        await new TempFile().DisposeAsync();
    }

    [Fact] // GAP: a second CreateStreamAsync overwrites the field, so the first file is never deleted or closed.
    public async Task CreateStreamAsync_CalledTwice_ReleasesBothFiles()
    {
        var file = new TempFile();
        var first = Assert.IsType<FileStream>(await file.CreateStreamAsync(Options));
        var second = Assert.IsType<FileStream>(await file.CreateStreamAsync(Options));
        toClean.AddRange([first.Name, second.Name]);

        await file.DisposeAsync();

        Assert.False(System.IO.File.Exists(first.Name), "first temp file leaked");
        Assert.False(System.IO.File.Exists(second.Name), "second temp file leaked");
    }
}

