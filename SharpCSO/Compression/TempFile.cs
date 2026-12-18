// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

using System;
using System.Collections.Generic;
using System.Text;

internal class TempFile : ITempFile
{
    private bool disposed = false;
    private FileStream? innerStream;

    public async ValueTask<Stream> CreateStreamAsync(CompressorOptions options)
    {
        var tempPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".tmp");
        if (this.innerStream != null)
        {
            await this.innerStream.DisposeAsync().ConfigureAwait(false);
        }

        this.innerStream = new FileStream(
            tempPath,
            FileMode.Create,
            FileAccess.ReadWrite,
            FileShare.None,
            1024 * 64 * options.WorkerCount,
            FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        return this.innerStream;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await this.DisposeAsyncCore().ConfigureAwait(false);
        this.Dispose(disposing: false);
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
        if (this.innerStream is not null)
        {
            await this.innerStream.DisposeAsync().ConfigureAwait(false);

            this.innerStream = null;
        }
    }

    private void Dispose(bool disposing)
    {
        if (this.disposed)
        {
            return;
        }

        if (disposing)
        {
            this.innerStream?.Dispose();
        }

        this.disposed = true;
    }
}
