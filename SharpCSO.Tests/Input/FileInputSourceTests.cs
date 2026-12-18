namespace SharpCSO.Tests.Input;

using SharpCSO.Input;
using File = System.IO.File;

public sealed class FileInputSourceTests : InputSourceContractTests
{
    protected override bool ExpectsPath => true;

    protected override IInputSource CreateSource(byte[] content) => new FileInputSource(WriteTempFile(content));

    private string WriteTempFile(byte[] content)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.bin");
        File.WriteAllBytes(path, content);
        OnCleanup(() => { File.Delete(path); return ValueTask.CompletedTask; });
        return path;
    }

    [Fact]
    public void DisplayName_IsTheFileName()
    {
        var path = WriteTempFile([1, 2, 3]);
        Assert.Equal(Path.GetFileName(path), new FileInputSource(path).DisplayName);
    }

    [Fact]
    public async Task OpenReadAsync_UsesAsynchronousIo()
    {
        await using var stream = await CreateSource(MakeContent(16)).OpenReadAsync(TestContext.Current.CancellationToken);
        var file = Assert.IsType<FileStream>(stream);
        Assert.True(file.IsAsync);                       // otherwise ReadAsync is sync I/O on a pool thread
    }

    [Fact]
    public async Task MissingFile_Throws()
    {
        var source = new FileInputSource(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.missing"));
        var ct = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<FileNotFoundException>(async () => await source.GetLengthAsync(ct));
        await Assert.ThrowsAsync<FileNotFoundException>(async () => await source.OpenReadAsync(ct));
        await Assert.ThrowsAsync<FileNotFoundException>(async () => await source.ReadHeaderAsync(new byte[4], ct));
    }

    [Fact]
    public async Task ReadHeaderAsync_ReleasesTheFileHandle()
    {
        var path = WriteTempFile(MakeContent(64));
        await new FileInputSource(path).ReadHeaderAsync(new byte[8], TestContext.Current.CancellationToken);

        File.Delete(path);                               // throws if the handle leaked (Windows)
        Assert.False(File.Exists(path));
    }
}
