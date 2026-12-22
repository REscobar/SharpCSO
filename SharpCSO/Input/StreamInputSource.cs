// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

using System;

public sealed class StreamInputSource : IInputSource
{
    private readonly Stream stream;
    private ReplayStream? replayStream = null;
    bool opened = false;

    public StreamInputSource(Stream stream, string name = "stream")
    {
        this.stream = stream;
        this.DisplayName = name;
    }

    /// <inheritdoc/>
    public string DisplayName { get; }

    /// <inheritdoc/>
    public ValueTask<long?> GetLengthAsync(CancellationToken ct)
    {
        return ValueTask.FromResult<long?>(this.stream.CanSeek ? this.stream.Length : null);
    }

    /// <inheritdoc/>
    public async ValueTask<Stream> OpenReadAsync(CancellationToken ct)
    {
        if (this.opened)
        {
            throw new InvalidOperationException("The stream can only be opened once");
        }

        this.opened = true;

        if (this.replayStream == null)
        {
            this.replayStream = await ReplayStream.CreateAsync(this.stream, 0, false, ct).ConfigureAwait(false);
        }

        return this.replayStream;
    }

    /// <inheritdoc/>
    public async ValueTask<int> ReadHeaderAsync(Memory<byte> destination, CancellationToken ct)
    {
        if (this.opened)
        {
            throw new InvalidOperationException("The stream can only be opened once");
        }

        if (this.replayStream != null)
        {
            if (this.replayStream.Header.Length == destination.Length)
            {
                this.replayStream.Header.CopyTo(destination);

                return this.replayStream.Header.Length;
            }
            else
            {
                throw new InvalidOperationException("Header length cannot be read a second time with a different size.");
            }
        }

        this.replayStream = await ReplayStream.CreateAsync(this.stream, destination.Length, false, ct).ConfigureAwait(false);
        this.replayStream.Header.CopyTo(destination);

        return this.replayStream.Header.Length;
    }

    /// <inheritdoc/>
    public bool TryGetPath(out string? path)
    {
        path = null;
        return false;
    }
}
