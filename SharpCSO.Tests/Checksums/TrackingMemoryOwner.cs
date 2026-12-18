namespace SharpCSO.Tests.Checksums;

using System.Buffers;

/// <summary>Pooled-buffer stand-in: oversized, padded with 0xEE, and counts disposals.</summary>
internal sealed class TrackingMemoryOwner : IMemoryOwner<byte>
{
    private readonly byte[] buffer;
    private int disposeCount;

    public TrackingMemoryOwner(int length, int padding)
    {
        buffer = new byte[length + padding];
        Array.Fill(buffer, (byte)0xEE, length, padding);        // hashing beyond Length corrupts the result
    }

    public Memory<byte> Memory => buffer;
    public int DisposeCount => disposeCount;
    public void Dispose() => Interlocked.Increment(ref disposeCount);
}
