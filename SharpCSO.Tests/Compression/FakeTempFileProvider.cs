using SharpCSO.Compression;


namespace SharpCSO.Tests.Compression;

internal sealed class FakeTempFileProvider(Action<FakeTempFile>? configure = null) : ITempFileProvider
{
    public List<FakeTempFile> Files { get; } = [];
    public Exception? FailGet { get; set; }

    public ValueTask<ITempFile> GetTempFileAsync()
    {
        if (FailGet is not null) throw FailGet;
        var file = new FakeTempFile(configure);
        lock (Files) Files.Add(file);
        return ValueTask.FromResult<ITempFile>(file);
    }
}
