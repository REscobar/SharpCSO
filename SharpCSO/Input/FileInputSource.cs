// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

using System;

public sealed class FileInputSource : IInputSource
{
    private readonly string path;
    private readonly FileStreamOptions options;

    public FileInputSource(string path)
        : this(path, GetDefaultOptions())
    {
    }

    public FileInputSource(string path, FileStreamOptions options)
    {
        this.path = path;
        this.options = options;
    }

    /// <inheritdoc/>
    public string DisplayName => Path.GetFileName(this.path);

    /// <inheritdoc/>
    public ValueTask<long?> GetLengthAsync(CancellationToken ct)
    {
        return ValueTask.FromResult<long?>(new FileInfo(this.path).Length);
    }

    /// <inheritdoc/>
    public ValueTask<Stream> OpenReadAsync(CancellationToken ct)
    {
        return ValueTask.FromResult<Stream>(new FileStream(this.path, this.options));
    }

    /// <inheritdoc/>
    public async ValueTask<int> ReadHeaderAsync(Memory<byte> destination, CancellationToken ct)
    {
        var s = await this.OpenReadAsync(ct).ConfigureAwait(false);
        await using var _ = s.ConfigureAwait(false);

        return await s.ReadAtLeastAsync(destination, destination.Length, throwOnEndOfStream: false, ct).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public bool TryGetPath(out string? path)
    {
        path = this.path;
        return true;
    }

    private static FileStreamOptions GetDefaultOptions()
    {
        return new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
            BufferSize = 1024 * 64 * Environment.ProcessorCount,
        };
    }
}
