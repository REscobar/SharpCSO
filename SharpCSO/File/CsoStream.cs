// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.File;

using System;

/// <summary>
/// Provides read-only sequencial access to the decompressed data.
/// </summary>
public abstract class CsoStream : Stream
{
    /// <summary>
    /// Gets the <see cref="CsoHeader"/> of the file being accessed by this stream.
    /// </summary>
    public CsoHeader Header { get; internal set; }

    /// <summary>
    /// Gets the block index of the file being accessed by this stream.
    /// </summary>
    public uint[] Index { get; internal set; } = null!;

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override void Flush()
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc />
    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }
}
