namespace SharpCSO.Tests.Checksums;

using System.Security.Cryptography;
using SharpCSO.Checksums;

internal sealed class ProbeAlgorithm : IChecksumAlgorithm
{
    private readonly IncrementalHash inner = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private int appendCalls;

    public bool IsDisposed { get; private set; }
    public Exception? ThrowOnFirstAppend { get; init; }
    public string? LastFormat { get; private set; }
    public IFormatProvider? LastProvider { get; private set; }
    public int FormatCalls { get; private set; }

    public void Append(ReadOnlySpan<byte> data)
    {
        if (Interlocked.Increment(ref appendCalls) == 1 && ThrowOnFirstAppend is not null)
            throw ThrowOnFirstAppend;

        inner.AppendData(data);
    }

    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        FormatCalls++;
        LastFormat = format;
        LastProvider = formatProvider;

        var hex = Convert.ToHexString(inner.GetCurrentHash());
        return format == "X" ? hex : hex.ToLowerInvariant();
    }

    public void Dispose()
    {
        IsDisposed = true;
        inner.Dispose();
    }
}
