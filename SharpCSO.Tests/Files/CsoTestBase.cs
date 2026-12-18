namespace SharpCSO.Tests.Files;

using SharpCSO.Files;
using Xunit;

public abstract class CsoTestBase : IAsyncDisposable
{
    protected const int Sectors = 64;                              // divisible by every block size used (2/4/8 KiB)

    private readonly TempDir dir = new();
    private readonly List<IAsyncDisposable> owned = [];

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static CsoImage Image(string magic = "CISO", int blockSize = 2048, byte align = 0, int sectors = Sectors, bool allPlain = false)
        => CsoBuilder.Build(IsoContent.Make(sectors), magic, blockSize, align, allPlain);

    internal string Write(byte[] bytes, string name = "test.cso") => dir.Write(name, bytes);

    internal async Task<(CsoFile Cso, string Location)> OpenWithPathAsync(CsoImage image, int lru = 16, string name = "test.cso")
    {
        var path = Write(image.File, name);
        var cso = await CsoFile.OpenAsync(path, lruBlockCacheSize: lru, cancellationToken: Ct);
        owned.Add(cso);
        return (cso, path);
    }

    internal async Task<CsoFile> OpenAsync(CsoImage image, int lru = 16) => (await OpenWithPathAsync(image, lru)).Cso;

    protected void Own(IAsyncDisposable disposable) => owned.Add(disposable);

    public async ValueTask DisposeAsync()
    {
        foreach (var item in owned) await item.DisposeAsync();
        dir.Dispose();
        GC.SuppressFinalize(this);
    }
}
