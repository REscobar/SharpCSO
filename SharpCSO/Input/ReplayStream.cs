// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

using System;

internal sealed class ReplayStream : Stream
{
    private readonly Stream inner;
    private readonly byte[] prefix;
    private readonly int prefixLength;
    private readonly bool leaveOpen;
    private int prefixPosition;
    private long position;

    private ReplayStream(Stream inner, byte[] prefix, int prefixLength, bool leaveOpen)
        => (this.inner, this.prefix, this.prefixLength, this.leaveOpen) = (inner, prefix, prefixLength, leaveOpen);

    /// <summary>Gets the captured bytes (may be shorter than requested if the stream ended early).</summary>
    public ReadOnlyMemory<byte> Header => this.prefix.AsMemory(0, this.prefixLength);

    /// <summary>Reads up to <paramref name="headerSize"/> bytes from <paramref name="inner"/> and keeps them for replay.</summary>
    public static async ValueTask<ReplayStream> CreateAsync(
        Stream inner, int headerSize, bool leaveOpen, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentOutOfRangeException.ThrowIfNegative(headerSize);
        if (!inner.CanRead)
        {
            throw new ArgumentException("Stream must be readable.", nameof(inner));
        }

        var buffer = new byte[headerSize];
        int read = await inner.ReadAtLeastAsync(buffer, headerSize, throwOnEndOfStream: false, ct).ConfigureAwait(false);
        return new ReplayStream(inner, buffer, read, leaveOpen);
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => this.position;
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.IsEmpty)
        {
            return 0;
        }

        int remaining = this.prefixLength - this.prefixPosition;
        if (remaining > 0)
        {
            // Short read is valid stream behaviour; callers must already loop (ReadExactly/ReadAtLeast do).
            int count = Math.Min(remaining, buffer.Length);
            this.prefix.AsMemory(this.prefixPosition, count).CopyTo(buffer);
            this.prefixPosition += count;
            this.position += count;
            return count;
        }

        int read = await this.inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        this.position += read;
        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => this.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    // Async-only: fail loudly rather than block.
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Use ReadAsync.");

    public override int Read(Span<byte> buffer) => throw new NotSupportedException("Use ReadAsync.");

    public override void Flush()
    {
    }

    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override async ValueTask DisposeAsync()
    {
        if (!this.leaveOpen)
        {
            await this.inner.DisposeAsync().ConfigureAwait(false);
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !this.leaveOpen)
        {
            this.inner.Dispose();   // sync fallback for `using` blocks
        }

        base.Dispose(disposing);
    }
}
