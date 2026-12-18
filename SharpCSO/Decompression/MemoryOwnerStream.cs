// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Decompression;

using System.Buffers;
using System.Diagnostics.CodeAnalysis;

[ExcludeFromCodeCoverage]
internal sealed class MemoryOwnerStream : Stream
{
    private readonly IMemoryOwner<byte>? owner;
    private readonly ReadOnlyMemory<byte> memory;
    private int position;

    public MemoryOwnerStream(ReadOnlyMemory<byte> memory) => this.memory = memory;

    public MemoryOwnerStream(IMemoryOwner<byte> owner, int length)
    {
        this.owner = owner;
        this.memory = owner.Memory.Slice(0, length);
    }

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => this.memory.Length;

    public override long Position
    {
        get => this.position;
        set => this.position = checked((int)value);
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        this.Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        int n = Math.Min(buffer.Length, this.memory.Length - this.position);
        if (n <= 0)
        {
            return 0;
        }

        this.memory.Span.Slice(this.position, n).CopyTo(buffer);
        this.position += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        long target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => this.position + offset,
            SeekOrigin.End => this.memory.Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };
        if (target < 0)
        {
            throw new IOException("Seek before start.");
        }

        this.position = checked((int)target);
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
            this.owner?.Dispose();
        }

        base.Dispose(disposing);
    }
}
