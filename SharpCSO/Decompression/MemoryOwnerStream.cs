// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Decompression;

using System.Buffers;
public sealed class MemoryOwnerStream : Stream
{
    private readonly IMemoryOwner<byte>? _owner;
    private readonly ReadOnlyMemory<byte> _memory;
    private int _position;

    public MemoryOwnerStream(ReadOnlyMemory<byte> memory) => this._memory = memory;

    public MemoryOwnerStream(IMemoryOwner<byte> owner, int length)
    {
        this._owner = owner;
        this._memory = owner.Memory.Slice(0, length);
    }

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => this._memory.Length;

    public override long Position
    {
        get => this._position;
        set => this._position = checked((int)value);
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        this.Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> destination)
    {
        int n = Math.Min(destination.Length, this._memory.Length - this._position);
        if (n <= 0)
        {
            return 0;
        }

        this._memory.Span.Slice(this._position, n).CopyTo(destination);
        this._position += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        long target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => this._position + offset,
            SeekOrigin.End => this._memory.Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        };
        if (target < 0)
        {
            throw new IOException("Seek before start.");
        }

        this._position = checked((int)target);
        return target;
    }

    public override void Flush()
    {
    }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this._owner?.Dispose();
        }

        base.Dispose(disposing);
    }
}
