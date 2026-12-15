// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Zopfli.Compressor;

using System.Buffers;

internal sealed class ArrayOwner : IMemoryOwner<byte>
{
    private byte[]? array;

    public ArrayOwner(byte[] array) => this.array = array;

    /// <inheritdoc/>
    public Memory<byte> Memory
    {
        get
        {
            byte[]? array = this.array;
            ObjectDisposedException.ThrowIf(array is null, this);
            return array;
        }
    }

    // Nothing to return to a pool. Dropping the reference lets the GC reclaim it.

    /// <inheritdoc/>
    public void Dispose() => this.array = null;
}
