// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums;

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection.Metadata;
using System.Text;
using System.Threading.Channels;
using SharpCSO.Decompression;
using SharpCSO.Input;

internal abstract class ChecksumCalculatorBase : IDisposable, IAsyncDisposable
{
    private readonly IInput input;
    private bool disposed = false;

    protected ChecksumCalculatorBase(IInput input)
    {
        this.input = input;
    }

    /// <inheritdoc/>
    public virtual async ValueTask DisposeAsync()
    {
        await this.DisposeAsyncCore().ConfigureAwait(false);
        this.Dispose(disposing: false);   // release unmanaged resources only
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    public virtual void Dispose()
    {
        this.Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    internal abstract Task<ChecksumSummary> CalculateChecksumAsync(ChecksumOptions options, CancellationToken cancellationToken);

    private async ValueTask DisposeAsyncCore()
    {
        await this.input.DisposeAsync().ConfigureAwait(false);
    }

    private void Dispose(bool disposing)
    {
        if (this.disposed)
        {
            return;
        }

        if (disposing)
        {
            this.input.Dispose();
        }

        this.disposed = true;
    }
}
