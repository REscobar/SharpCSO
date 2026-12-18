// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Decompression;

/// <summary>
/// Represents a progress snapshot of a decompression task.
/// </summary>
/// <param name="CurrentSize">The current size of the decompressed data.</param>
/// <param name="BytesProcessed">The current amount bytes processed from the input data.</param>
/// <param name="TotalBytes">The total length of the input data.</param>
/// <param name="BlocksStoredRaw">The current amount of blocks stored raw on the input data.</param>
/// <param name="BlocksProcessed">The current number of blocks processed of the input data.</param>
/// <param name="TotalBlocks">The total number of blocks of the input data.</param>
/// <param name="Elapsed">Total elapsed time for the current operation.</param>
public sealed record DecompressionProgress(
    ulong CurrentSize,
    ulong BytesProcessed,
    ulong TotalBytes,
    int BlocksStoredRaw,
    uint BlocksProcessed,
    int TotalBlocks,
    TimeSpan Elapsed)
{
    /// <summary>
    /// Gets a value representing the processed amount as a percentage.
    /// </summary>
    public double Percent =>
        this.TotalBytes == 0
            ? 0
            : (double)this.BytesProcessed / this.TotalBytes * 100d;

    /// <summary>
    /// Gets the current compression ratio.
    /// </summary>
    public double Ratio =>
        this.BytesProcessed == 0
            ? 0
            : (double)this.CurrentSize / this.BytesProcessed * 100d;

    /// <summary>
    /// Gets the current average decompression speed.
    /// </summary>
    public double BytesPerSecond =>
        this.Elapsed > TimeSpan.Zero ? this.BytesProcessed / this.Elapsed.TotalSeconds : 0;

    /// <summary>
    /// Gets the current average of blocks processed per second.
    /// </summary>
    public double BlocksPerSecond =>
        this.Elapsed > TimeSpan.Zero ? this.BlocksProcessed / this.Elapsed.TotalSeconds : 0;
}
