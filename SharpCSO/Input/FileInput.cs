// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

using System;
using System.Threading.Channels;

public class FileInput : IInput
{
    private readonly string filePath;
    private readonly StreamInput streamInput;
    private bool disposed = false;

    private InputInfo info;

    public FileInput(string filePath)
        : this(filePath, GetDefaultOptions())
    {
    }

    public FileInput(string filePath, FileStreamOptions options)
    {
        this.filePath = filePath;
        var stream = new FileStream(filePath, options);
        this.streamInput = new StreamInput(stream, stream.Length);
        this.info = this.streamInput.Info;
    }

    /// <inheritdoc/>
    public InputInfo Info => this.info;

    /// <inheritdoc/>
    public Task<ChannelReader<StreamedInputData>> GetChannelReaderAsync(InputOptions options, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);
        return this.streamInput.GetChannelReaderAsync(options, cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await this.DisposeAsyncCore().ConfigureAwait(false);
        this.Dispose(disposing: false);   // release unmanaged resources only
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        this.Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    private async ValueTask DisposeAsyncCore()
    {
        if (this.disposed)
        {
            return;
        }

        await this.streamInput.DisposeAsync().ConfigureAwait(false);
    }

    private void Dispose(bool disposing)
    {
        if (this.disposed)
        {
            return;
        }

        if (disposing)
        {
            this.streamInput.Dispose();
        }

        this.disposed = true;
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
