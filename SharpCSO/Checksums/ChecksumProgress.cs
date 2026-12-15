// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums;

using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// Represents a progress snapshot of a checksum task.
/// </summary>
/// <param name="BytesProcessed">The current amount bytes processed from the input data.</param>
/// <param name="TotalBytes">The total length of the input data.</param>
/// <param name="BlocksProcessed">The current number of blocks processed of the input data.</param>
/// <param name="TotalBlocks">The total number of blocks of the input data.</param>
/// <param name="Elapsed">Total elapsed time for the current operation.</param>
public sealed record ChecksumProgress(
    ulong BytesProcessed,
    ulong TotalBytes,
    int BlocksProcessed,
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
