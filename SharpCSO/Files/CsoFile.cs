// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Files;

using System;
using System.Buffers;
using System.Collections.Immutable;
using SharpCSO;
using SharpCSO.Decompression;
using static SharpCSO.Decompression.IsoDecompressor;

/// <summary>
/// Represents a Cso/Zso file, supports header, index, block and sector reading.
/// </summary>
public class CsoFile : IDisposable, IAsyncDisposable
{
    private readonly int cacheSize;
    private readonly int[] cachedIndexes;
    private readonly long[] cachedStamps;
    private readonly UncompressedBlock?[] cachedData;
    private FileStream innerStream;
    private CsoHeader header;
    private uint[] index;
    private ImmutableArray<uint> immutableIndex;
    private long cacheTick = 0;
    private bool disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="CsoFile"/> class.
    /// </summary>
    /// <param name="path">The filesystem path.</param>
    /// <param name="readBufferSize">The size of the buffer used for reading before decompression.</param>
    /// <param name="lruBlockCacheSize">The size in blocks of the cache, LRU based eviction, default is 16.</param>
    internal CsoFile(string path, int readBufferSize = 64 * 1024, int lruBlockCacheSize = 16)
    {
        this.index = null!;
        this.innerStream = new FileStream(path, new FileStreamOptions { BufferSize = readBufferSize, Mode = FileMode.Open, Access = FileAccess.Read, Options = FileOptions.Asynchronous | FileOptions.RandomAccess });
        this.cacheSize = lruBlockCacheSize;
        this.cachedData = new UncompressedBlock?[lruBlockCacheSize];
        this.cachedStamps = new long[lruBlockCacheSize];
        this.cachedIndexes = new int[lruBlockCacheSize];

        Array.Fill(this.cachedIndexes, -1);
    }

    /// <summary>
    /// Gets the <see cref="CsoHeader"/>.
    /// </summary>
    public CsoHeader Header => this.header;

    /// <summary>
    /// Gets the block index.
    /// </summary>
    public ImmutableArray<uint> Index => this.immutableIndex;

    /// <summary>
    /// Gets the length of the uncompressed file.
    /// </summary>
    public long Length { get; private set; }

    /// <summary>
    /// Gets the underlying compressed stream.
    /// </summary>
    internal FileStream InnerStream { get => this.innerStream; }

    /// <summary>
    /// Opens a Cso/Zso file.
    /// </summary>
    /// <param name="path">The filesystem path to a cso/zso file.</param>
    /// <param name="readBufferSize">The size of the buffer used for reading before decompression.</param>
    /// <param name="lruBlockCacheSize">The size in blocks of the cache, LRU based eviction, default is 16.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A <see cref="CsoFile"/>.</returns>
    public static async Task<CsoFile> OpenAsync(string path, int readBufferSize = 64 * 1024, int lruBlockCacheSize = 16, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(lruBlockCacheSize);
        CsoFile? result = new CsoFile(path, readBufferSize, lruBlockCacheSize);
        try
        {
            await result.InitAsync(cancellationToken).ConfigureAwait(false);
            var file = result;
            result = null;
            return file;
        }
        finally
        {
            if (result != null)
            {
                await result.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Creates a <see cref="CsoStream"/> suitable for random, read-only access to any part of the uncompressed file.
    /// </summary>
    /// <param name="leaveOpen">A flag indicating whether to dispose of the <see cref="CsoFile"/> when disposing the returned stream.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A <see cref="CsoStream"/> suitable for random access to any part of the uncompressed file.</returns>
    public async Task<CsoStream> OpenRandomAccessStreamAsync(bool leaveOpen = true, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);
        var stream = new RandomAccessStream(this, leaveOpen);

        return stream;
    }

    /// <summary>
    /// Creates a <see cref="CsoStream"/> suitable for forward-only, read-only, high-troughput acceess to the uncompressed file.
    /// </summary>
    /// <param name="workerCount">A value indicating the amount of worker task to use to decompress the input file.</param>
    /// <param name="leaveOpen">A flag indicating whether to dispose of the <see cref="CsoFile"/> when disposing the returned stream.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A <see cref="CsoStream"/> suitable for forward-only, read-only, high-troughput acceess to the uncompressed file.</returns>
    /// <remarks>Reading any part of the file outside of the returned stream will result corrupted data/undefined behavior.</remarks>
    public async Task<CsoStream> OpenForwardOnlyStreamAsync(int? workerCount = null, bool leaveOpen = true, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);
        workerCount ??= Environment.ProcessorCount;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workerCount.Value);
        this.InnerStream.Position = 0;
        var stream = new ForwardOnlyStream(this, workerCount.Value, leaveOpen);

        return stream;
    }

    /// <summary>
    /// Reads a sector of the uncompressed file.
    /// </summary>
    /// <param name="sectorNumber">The sector to read.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A buffer of 2048 bytes length containing the uncompressed sector data.</returns>
    public async Task<byte[]> ReadSectorAsync(int sectorNumber, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);
        ArgumentOutOfRangeException.ThrowIfLessThan(sectorNumber, 0);

        int blockSize = (int)this.header.BlockSize;
        int block = sectorNumber * Constants.IsoSectorSize / blockSize;
        int offset = (sectorNumber * Constants.IsoSectorSize) % blockSize;

        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(block, this.index.Length - 1);

        UncompressedBlock data = await this.GetBlockAsync(block, cancellationToken).ConfigureAwait(false);
        var buffer = new byte[Constants.IsoSectorSize];

        data.Data.Memory.Span.Slice(offset, buffer.Length).CopyTo(buffer);
        return buffer;
    }

    /// <summary>
    /// Reas a block of the uncompressed file.
    /// </summary>
    /// <param name="blockNumber">The block number to read.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A buffer of <see cref="CsoHeader.BlockSize"/> bytes length containing the uncompressed block data.</returns>
    /// <remarks>The returned value may contain 1 or more sectors and its length is always a factor of 2048.</remarks>
    public async Task<byte[]> ReadBlockAsync(int blockNumber, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);
        ArgumentOutOfRangeException.ThrowIfLessThan(blockNumber, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(blockNumber, this.index.Length - 1);
        int blockSize = (int)this.header.BlockSize;
        UncompressedBlock data = await this.GetBlockAsync(blockNumber, cancellationToken).ConfigureAwait(false);
        var buffer = new byte[blockSize];

        data.Data.Memory.Span.Slice(0, buffer.Length).CopyTo(buffer);
        return buffer;
    }

    /// <summary>
    /// Reads a sector of the uncompressed file.
    /// </summary>
    /// <param name="sectorNumber">The sector to read.</param>
    /// <returns>A buffer of 2048 bytes length containing the uncompressed sector data.</returns>
    public byte[] ReadSector(int sectorNumber)
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);
        ArgumentOutOfRangeException.ThrowIfLessThan(sectorNumber, 0);
        int blockSize = (int)this.header.BlockSize;
        int block = sectorNumber * Constants.IsoSectorSize / blockSize;
        int offset = (sectorNumber * Constants.IsoSectorSize) % blockSize;

        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(block, this.index.Length - 1);

        UncompressedBlock data = this.GetBlock(block);
        var buffer = new byte[Constants.IsoSectorSize];

        data.Data.Memory.Span.Slice(offset, buffer.Length).CopyTo(buffer);
        return buffer;
    }

    /// <summary>
    /// Reas a block of the uncompressed file.
    /// </summary>
    /// <param name="blockNumber">The block number to read.</param>
    /// <returns>A buffer of <see cref="CsoHeader.BlockSize"/> bytes length containing the uncompressed block data.</returns>
    /// <remarks>The returned value may contain 1 or more sectors and its length is always a factor of 2048.</remarks>
    public byte[] ReadBlock(int blockNumber)
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);
        ArgumentOutOfRangeException.ThrowIfLessThan(blockNumber, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(blockNumber, this.index.Length - 1);

        int blockSize = (int)this.header.BlockSize;
        UncompressedBlock data = this.GetBlock(blockNumber);
        var buffer = new byte[blockSize];

        data.Data.Memory.Span.Slice(0, buffer.Length).CopyTo(buffer);
        return buffer;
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

    private async Task InitAsync(CancellationToken cancellationToken)
    {
        this.header = await IsoDecompressor.ReadHeaderAsync(this.InnerStream, cancellationToken).ConfigureAwait(false);

        if (this.header.Magic != Constants.CisoMagic && this.header.Magic != Constants.ZisoMagic)
        {
           throw new InvalidDataException($"Stream data has unknown magic value of {this.header.Magic}.");
        }

        if (this.header.Version > 1 ||
           this.header.HeaderSize > 24 ||
           this.header.Align > 31 ||
           this.header.TotalBytes > long.MaxValue ||
           this.header.TotalBytes % 2048 != 0 ||
           this.header.BlockSize == 0 ||
           this.header.BlockSize > 1 << 24 ||
           this.header.BlockSize % 2048 != 0)
        {
            throw new InvalidDataException($"Stream data has invalid header data");
        }

        var blockCount = (long)((this.header.TotalBytes + this.header.BlockSize - 1) / this.header.BlockSize);

        if (blockCount >= this.innerStream.Length / 4 || blockCount > int.MaxValue - 1)
        {
            throw new InvalidDataException($"Stream has invalid length");
        }

        int indexBytesSize = checked((int)(blockCount + 1) * 4);
        if (this.header.HeaderSize + indexBytesSize > this.innerStream.Length)
        {
            throw new InvalidDataException($"Stream has invalid length");
        }

        this.index = await IsoDecompressor.ReadIndexAsync(this.InnerStream, this.header, this.InnerStream.Length, cancellationToken).ConfigureAwait(false);
        this.immutableIndex = ImmutableArray.Create(this.index);
        this.Length = (long)this.header.TotalBytes;
    }

    private async Task<UncompressedBlock> DecodeBlockAsync(int blockNumber, CancellationToken cancellationToken)
    {
        int blockSize = (int)this.header.BlockSize;
        uint entry = this.index[blockNumber];
        long start = (long)(entry & ~Constants.NotCompressedFlag) << this.header.Align;
        this.InnerStream.Position = start;
        var buffer = await IsoDecompressor.ReadBlockAsync(this.InnerStream, this.index, this.header.Align, blockNumber, cancellationToken).ConfigureAwait(false);

        var compressedBlock = new CompressedBlock(buffer.Buffer, buffer.Length, buffer.IsCompressed, blockSize, blockNumber);

        if (this.header.Magic == Constants.CisoMagic)
        {
            var decompressed = await IsoDecompressor.DecompressDeflateAsync(compressedBlock, cancellationToken).ConfigureAwait(false);

            return decompressed;
        }
        else
        {
            var decompressed = await IsoDecompressor.DecompressLz4Async(compressedBlock, cancellationToken).ConfigureAwait(false);

            return decompressed;
        }
    }

    private async Task<UncompressedBlock> GetBlockAsync(int block, CancellationToken cancellationToken)
    {
        // Hit?
        for (int i = 0; i < this.cacheSize; i++)
        {
            if (this.cachedIndexes[i] == block)
            {
                this.cachedStamps[i] = ++this.cacheTick;
                return this.cachedData[i]!.Value;
            }
        }

        // Miss: pick the least recently used slot (empty slots have stamp 0, so they go first).
        int victim = 0;
        for (int i = 1; i < this.cacheSize; i++)
        {
            if (this.cachedStamps[i] < this.cachedStamps[victim])
            {
                victim = i;
            }
        }

        this.cachedIndexes[victim] = -1;
        var oldCachedData = this.cachedData[victim];
        oldCachedData?.Data.Dispose();

        var buffer = await this.DecodeBlockAsync(block, cancellationToken).ConfigureAwait(false);
        this.cachedData[victim] = buffer;

        this.cachedIndexes[victim] = block;
        this.cachedStamps[victim] = ++this.cacheTick;
        return buffer;
    }

    private UncompressedBlock DecodeBlock(int blockNumber)
    {
        int blockSize = (int)this.header.BlockSize;
        uint entry = this.index[blockNumber];
        long start = (long)(entry & ~Constants.NotCompressedFlag) << this.header.Align;
        this.InnerStream.Position = start;
        var buffer = IsoDecompressor.ReadBlock(this.InnerStream, this.index, this.header.Align, blockNumber);

        var compressedBlock = new CompressedBlock(buffer.Buffer, buffer.Length, buffer.IsCompressed, blockSize, blockNumber);

        if (this.header.Magic == Constants.CisoMagic)
        {
            var decompressed = IsoDecompressor.DecompressDeflate(compressedBlock);

            return decompressed;
        }
        else
        {
            var decompressed = IsoDecompressor.DecompressLz4(compressedBlock);

            return decompressed;
        }
    }

    private UncompressedBlock GetBlock(int block)
    {
        // Hit?
        for (int i = 0; i < this.cacheSize; i++)
        {
            if (this.cachedIndexes[i] == block)
            {
                this.cachedStamps[i] = ++this.cacheTick;
                return this.cachedData[i]!.Value;
            }
        }

        // Miss: pick the least recently used slot (empty slots have stamp 0, so they go first).
        int victim = 0;
        for (int i = 1; i < this.cacheSize; i++)
        {
            if (this.cachedStamps[i] < this.cachedStamps[victim])
            {
                victim = i;
            }
        }

        this.cachedIndexes[victim] = -1;
        var oldCachedData = this.cachedData[victim];
        oldCachedData?.Data.Dispose();

        var buffer = this.DecodeBlock(block);
        this.cachedData[victim] = buffer;

        this.cachedIndexes[victim] = block;
        this.cachedStamps[victim] = ++this.cacheTick;
        return buffer;
    }

    private async ValueTask DisposeAsyncCore()
    {
        if (this.InnerStream is not null)
        {
            await this.InnerStream.DisposeAsync().ConfigureAwait(false);

            this.innerStream = null!;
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
            this.InnerStream?.Dispose();
        }

        this.disposed = true;
    }
}
