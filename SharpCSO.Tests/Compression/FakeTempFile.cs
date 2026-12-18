using SharpCSO.Compression;


namespace SharpCSO.Tests.Compression;

internal sealed class FakeTempFile(Action<FakeTempFile>? configure = null) : ITempFile
{
    private int disposeAsyncCalls, disposeCalls;

    public MemoryStream? Stream { get; private set; }
    public Exception? FailCreate { get; set; }
    public CompressorOptions? OptionsSeen { get; private set; }
    public int DisposeCount => disposeAsyncCalls + disposeCalls;

    public ValueTask<Stream> CreateStreamAsync(CompressorOptions options)
    {
        configure?.Invoke(this);
        if (FailCreate is not null) throw FailCreate;
        OptionsSeen = options;
        Stream = new MemoryStream();
        return ValueTask.FromResult<Stream>(Stream);
    }

    public ValueTask DisposeAsync() { Interlocked.Increment(ref disposeAsyncCalls); Stream?.Dispose(); return ValueTask.CompletedTask; }
    public void Dispose() { Interlocked.Increment(ref disposeCalls); Stream?.Dispose(); }
}
