// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

using System.Buffers;

/// <summary>
/// Represents an <see cref="Stream" /> that writes to a pooled, rented array.
/// </summary>
public sealed class PooledBufferWriteStream : Stream
{
    private byte[]? buffer;
    private int length;

    /// <summary>
    /// Initializes a new instance of the <see cref="PooledBufferWriteStream"/> class.
    /// </summary>
    /// <param name="initialCapacity">The initial capacity of the rented array.</param>
    public PooledBufferWriteStream(int initialCapacity) =>
        this.buffer = ArrayPool<byte>.Shared.Rent(Math.Max(initialCapacity, 256));

    /// <inheritdoc/>
    public override bool CanRead => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override long Length => this.length;

    /// <inheritdoc/>
    public override long Position
    {
        get => this.length;
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        this.EnsureCapacity(buffer.Length);
        buffer.CopyTo(this.buffer.AsSpan(this.length));
        this.length += buffer.Length;
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) =>
        this.Write(new ReadOnlySpan<byte>(buffer, offset, count));

    // Purely in-memory, so the async paths complete synchronously.

    /// <inheritdoc/>
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        this.Write(buffer.Span);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        this.Write(buffer);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <summary>Transfers the buffer to an owner. The stream no longer owns it afterwards.</summary>
    /// <returns>The detached memory.</returns>
    /// <exception cref="ObjectDisposedException">The object has already been disposed.</exception>
    public IMemoryOwner<byte> DetachOwner()
    {
        byte[] array = this.buffer ?? throw new ObjectDisposedException(nameof(PooledBufferWriteStream));
        this.buffer = null;
        return new PooledBufferOwner(array, this.length);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        // Only returns the array if it was never detached (i.e. on failure).
        byte[]? array = this.buffer;
        this.buffer = null;
        if (array is not null)
        {
            ArrayPool<byte>.Shared.Return(array);
        }

        base.Dispose(disposing);
    }

    private void EnsureCapacity(int additional)
    {
        byte[] current = this.buffer ?? throw new ObjectDisposedException(nameof(PooledBufferWriteStream));
        int required = this.length + additional;
        if (required <= current.Length)
        {
            return;
        }

        byte[] bigger = ArrayPool<byte>.Shared.Rent(Math.Max(required, current.Length * 2));
        current.AsSpan(0, this.length).CopyTo(bigger);
        ArrayPool<byte>.Shared.Return(current);
        this.buffer = bigger;
    }
}
