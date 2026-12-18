namespace SharpCSO.Tests.Files;

using Xunit;

internal static class Assertions
{
    /// <summary>Fails if something still holds the file open (sharing is enforced on Windows and via flock on Unix).</summary>
    public static void AssertReleased(string path)
    {
        var ex = Record.Exception(() =>
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        });

        Assert.True(ex is null, $"'{System.IO.Path.GetFileName(path)}' is still held open ({ex?.GetType().Name}).");
    }

    public static void SameBytes(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual, string context)
    {
        if (expected.Length != actual.Length)
            Assert.Fail($"{context}: expected {expected.Length:N0} bytes but got {actual.Length:N0}.");

        int mismatch = expected.CommonPrefixLength(actual);
        if (mismatch != expected.Length)
            Assert.Fail($"{context}: first difference at byte {mismatch:N0}.");
    }

    public static async Task<byte[]> ReadToEndAsync(Stream stream, int chunk, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[chunk];
        int n;
        while ((n = await stream.ReadAsync(buffer, ct)) > 0) ms.Write(buffer, 0, n);
        return ms.ToArray();
    }
}
