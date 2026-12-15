// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

/// <summary>
/// Represents a progress snapshot of a compression task.
/// </summary>
/// <param name="CurrentSize">The current size of the compressed data.</param>
/// <param name="BytesProcessed">The current amount bytes processed from the input data.</param>
/// <param name="TotalBytes">The total length of the input data.</param>
/// <param name="BlocksProcessed">The current number of blocks processed of the output data.</param>
/// <param name="TotalBlocks">The total number of blocks of the output data.</param>
/// <param name="BlocksStoredRaw">The current amount of blocks stored uncompressed.</param>
/// <param name="Elapsed">Total elapsed time for the current operation.</param>
/// <param name="FinalOutputProgress">The progress towards writing the compressed image to the output.</param>
public sealed record CompressionProgress(
    long CurrentSize,
    long BytesProcessed,
    long TotalBytes,
    int BlocksProcessed,
    int TotalBlocks,
    int BlocksStoredRaw,
    TimeSpan Elapsed,
    FinalOutputProgress FinalOutputProgress)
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
    /// Gets the current percentage of blocks stored uncompressed.
    /// </summary>
    public double RawRatio =>
        this.TotalBlocks == 0
            ? 0
            : (double)this.BlocksStoredRaw / this.TotalBlocks * 100d;

    /// <summary>
    /// Gets the current average compression speed.
    /// </summary>
    public double BytesPerSecond =>
        this.Elapsed > TimeSpan.Zero ? this.BytesProcessed / this.Elapsed.TotalSeconds : 0;

    /// <summary>
    /// Gets the current average of blocks processed per second.
    /// </summary>
    public double BlocksPerSecond =>
        this.Elapsed > TimeSpan.Zero ? this.BlocksProcessed / this.Elapsed.TotalSeconds : 0;
}
