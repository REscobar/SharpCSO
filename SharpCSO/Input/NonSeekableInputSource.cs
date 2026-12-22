// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

using System;

public sealed class NonSeekableInputSource : IInputSource
{
    private readonly Stream stream;
    private readonly bool leaveOpen;
    private ReplayStream? replay;
    private int opened;

    public NonSeekableInputSource(Stream stream, string displayName = "stream", bool leaveOpen = false)
        => (this.stream, this.DisplayName, this.leaveOpen) = (stream, displayName, leaveOpen);

    /// <inheritdoc/>
    public string DisplayName { get; }

    /// <inheritdoc/>
    public bool TryGetPath(out string? path)
    {
        path = null;
        return false;
    }

    /// <inheritdoc/>
    public ValueTask<long?> GetLengthAsync(CancellationToken ct)
        => ValueTask.FromResult<long?>(this.stream.CanSeek ? this.stream.Length : null);

    /// <inheritdoc/>
    public async ValueTask<int> ReadHeaderAsync(Memory<byte> destination, CancellationToken ct)
    {
        if (Volatile.Read(ref this.opened) != 0)
        {
            throw new InvalidOperationException("The stream has already been handed out; the header can no longer be peeked.");
        }

        this.replay ??= await ReplayStream.CreateAsync(this.stream, destination.Length, this.leaveOpen, ct).ConfigureAwait(false);

        if (destination.Length > this.replay.Header.Length && destination.Length > 0 && this.replay.Header.Length < destination.Length)
        {
            // Header was captured with a smaller request earlier; only return what we have.
        }

        var header = this.replay.Header;
        int count = Math.Min(header.Length, destination.Length);
        header[..count].CopyTo(destination);
        return count;
    }

    /// <inheritdoc/>
    public async ValueTask<Stream> OpenReadAsync(CancellationToken ct)
    {
        if (Interlocked.Exchange(ref this.opened, 1) != 0)
        {
            throw new InvalidOperationException("A non-seekable source can only be opened once.");
        }

        return this.replay ?? await ReplayStream.CreateAsync(this.stream, 0, this.leaveOpen, ct).ConfigureAwait(false);
    }
}
