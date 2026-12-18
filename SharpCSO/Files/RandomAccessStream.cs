// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Files;

using System;

/// <summary>
/// Provides seekable, random-access, read-only sequencial access to the decompressed data.
/// </summary>
internal class RandomAccessStream : CsoStream
{
    private readonly bool leaveOpen;
    private readonly CsoFile csoFile;
    private long position;
    private bool disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="RandomAccessStream"/> class.
    /// </summary>
    /// <param name="csoFile">The file represented by this stream.</param>
    /// <param name="leaveOpen">A flag indicating whether to dispose of the <paramref name="csoFile"/> when disposing this stream.</param>
    public RandomAccessStream(CsoFile csoFile, bool leaveOpen)
    {
        this.csoFile = csoFile;
        this.Header = csoFile.Header;
        this.Index = csoFile.Index;
        this.leaveOpen = leaveOpen;
    }

    /// <inheritdoc/>
    public override bool CanSeek => !this.disposed;
    public override bool CanRead => !this.disposed;

    /// <inheritdoc/>
    public override long Length => this.csoFile.Length;

    /// <inheritdoc/>
    public override long Position
    {
        get
        {
            ObjectDisposedException.ThrowIf(this.disposed, this);
            return this.position;
        }

        set
        {
            ObjectDisposedException.ThrowIf(this.disposed, this);
            ArgumentOutOfRangeException.ThrowIfNegative(value);

            this.position = value;
        }
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);

        return this.Read(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);

        int total = 0;
        while (!buffer.IsEmpty && this.position < this.Length)
        {
            int block = (int)(this.position / this.csoFile.Header.BlockSize);
            int offset = (int)(this.position - (block * this.csoFile.Header.BlockSize));

            byte[] data = this.csoFile.ReadBlock(block);
            int n = Math.Min(buffer.Length, this.BlockLength(block) - offset);

            data.AsSpan(offset, n).CopyTo(buffer);
            buffer = buffer.Slice(n);
            this.position += n;
            total += n;
        }

        return total;
    }

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        return this.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);

        int total = 0;
        while (!buffer.IsEmpty && this.position < this.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int block = (int)(this.position / this.csoFile.Header.BlockSize);
            int offset = (int)(this.position - (block * this.csoFile.Header.BlockSize));

            byte[] data = await this.csoFile.ReadBlockAsync(block, cancellationToken).ConfigureAwait(false);
            int n = Math.Min(buffer.Length, this.BlockLength(block) - offset);

            data.AsMemory(offset, n).CopyTo(buffer);
            buffer = buffer.Slice(n);
            this.position += n;
            total += n;
        }

        return total;
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);

        long target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => this.position + offset,
            SeekOrigin.End => this.Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };

        if (target < 0)
        {
            throw new IOException("Attempted to seek before the beginning of the stream.");
        }

        this.position = target;
        return target;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (!this.disposed)
        {
            this.disposed = true;
            if (disposing && !this.leaveOpen)
            {
                this.csoFile.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    private int BlockLength(int block) => (int)Math.Min(this.csoFile.Header.BlockSize, this.Length - (block * this.csoFile.Header.BlockSize));
}
