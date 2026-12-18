// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Files;

using System;
using System.IO.Pipelines;
using SharpCSO.Decompression;

/// <summary>
/// Provides forward-only, read-only, high-troughput sequencial access to the decompressed data.
/// </summary>
internal sealed class ForwardOnlyStream : CsoStream, IDisposable, IAsyncDisposable
{
    private readonly Pipe ioPipe;
    private readonly CsoFile csoFile;
    private readonly bool leaveOpen;
    private readonly CancellationTokenSource disposeSource;
    private readonly Task producerTask;
    private Stream innerStream;
    private bool disposed;
    private long position = 0;

    /// <summary>
    /// Initializes a new instance of the <see cref="ForwardOnlyStream"/> class.
    /// </summary>
    /// <param name="csoFile">The file represented by this stream.</param>
    /// <param name="workerCount">>A value indicating the amount of worker task to use to decompress the input file.</param>
    /// <param name="leaveOpen">A flag indicating whether to dispose of the <paramref name="csoFile"/> when disposing this stream.</param>
    public ForwardOnlyStream(CsoFile csoFile, int workerCount, bool leaveOpen)
    {
        this.csoFile = csoFile;
        this.leaveOpen = leaveOpen;
        this.disposeSource = new CancellationTokenSource();
        this.Header = csoFile.Header;
        this.Index = csoFile.Index;
        this.ioPipe = new Pipe(new PipeOptions(
            pauseWriterThreshold: 1024 * 48 * workerCount,
            resumeWriterThreshold: 1024 * 2 * workerCount,
            minimumSegmentSize: (int)csoFile.Header.BlockSize * 4,
            useSynchronizationContext: false));

        this.innerStream = this.ioPipe.Reader.AsStream();
        var outputStream = this.ioPipe.Writer.AsStream();
        this.producerTask = Task.Run(
            async () =>
            {
                Exception? error = null;

                try
                {
                    await IsoDecompressor.DecompressAsync(csoFile.InnerStream, csoFile.Length, outputStream, new DecompressionOptions { WorkerCount = workerCount }, null, this.disposeSource.Token).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    error = ex;
                }
                finally
                {
                    await this.ioPipe.Writer.CompleteAsync(error).ConfigureAwait(false);
                }
            });
    }

    /// <inheritdoc/>
    public override bool CanSeek => false;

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
            throw new NotSupportedException();
        }
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        return this.Read(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc/>
    public override void CopyTo(Stream destination, int bufferSize)
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);
        this.innerStream.CopyTo(destination, bufferSize);
        this.position = this.Length;
    }

    /// <inheritdoc/>
    public override async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);
        await this.innerStream.CopyToAsync(destination, bufferSize, cancellationToken).ConfigureAwait(false);
        this.position = this.Length;
    }

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);
        var read = this.innerStream.Read(buffer);
        this.position += read;
        return read;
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
        var read = await this.innerStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        this.position += read;

        return read;
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override async ValueTask DisposeAsync()
    {
        await this.DisposeAsyncCore().ConfigureAwait(false);
        this.Dispose(disposing: false);   // release unmanaged resources only
        GC.SuppressFinalize(this);
    }

    protected override void Dispose(bool disposing)
    {
        if (this.disposed)
        {
            return;
        }

        if (disposing)
        {
            this.disposeSource.Cancel();
            this.ioPipe.Reader.Complete();
            this.innerStream?.Dispose();
            this.producerTask.Wait();
            if (!this.leaveOpen)
            {
                this.csoFile.Dispose();
            }
        }

        this.disposed = true;
        base.Dispose(disposing);
    }

    private async ValueTask DisposeAsyncCore()
    {
        if (this.innerStream is not null)
        {
            await this.disposeSource.CancelAsync().ConfigureAwait(false);
            await this.ioPipe.Reader.CompleteAsync().ConfigureAwait(false);
            await this.innerStream.DisposeAsync().ConfigureAwait(false);
            await this.producerTask.ConfigureAwait(false);
            if (!this.leaveOpen)
            {
                await this.csoFile.DisposeAsync().ConfigureAwait(false);
            }

            this.innerStream = null!;
        }
    }
}
