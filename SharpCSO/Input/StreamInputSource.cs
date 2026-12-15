// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

using System;

public sealed class StreamInputSource : IInputSource
{
    private readonly Stream stream;

    public StreamInputSource(Stream stream, string name = "stream")
    {
        this.stream = stream;
        this.DisplayName = name;
    }

    public string DisplayName { get; }
    public long Length => this.stream.Length;

    public ValueTask<long?> GetLengthAsync(CancellationToken ct)
    {
        return ValueTask.FromResult<long?>(this.stream.CanSeek ? this.stream.Length : null);
    }

    public Stream OpenRead()
    {
        this.stream.Position = 0;
        return this.stream;
    } // shared; caller must not dispose

    public ValueTask<Stream> OpenReadAsync(CancellationToken ct)
    {
        throw new NotImplementedException();
    }

    public ValueTask<int> ReadHeaderAsync(Memory<byte> destination, CancellationToken ct)
    {
        throw new NotImplementedException();
    }

    public bool TryGetPath(out string? p)
    {
        p = null;
        return false;
    }
}
