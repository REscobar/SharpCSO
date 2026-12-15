// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

using System.Buffers;

/// <summary>
/// Represents a memory object obtained from the shared <see cref="ArrayPool{T}"/>.
/// </summary>
public sealed class PooledBufferOwner : IMemoryOwner<byte>
{
    private readonly int length;
    private byte[]? array;

    /// <summary>
    /// Initializes a new instance of the <see cref="PooledBufferOwner"/> class.
    /// </summary>
    /// <param name="array">The pooled array.</param>
    /// <param name="length">The usable length of the array.</param>
    public PooledBufferOwner(byte[] array, int length)
    {
        this.array = array;
        this.length = length;
    }

    /// <inheritdoc/>
    public Memory<byte> Memory
    {
        get
        {
            byte[]? array = this.array;
            ObjectDisposedException.ThrowIf(array is null, this);
            return array.AsMemory(0, this.length);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        byte[]? array = Interlocked.Exchange(ref this.array, null);
        if (array is not null)
        {
            ArrayPool<byte>.Shared.Return(array);
        }
    }
}
