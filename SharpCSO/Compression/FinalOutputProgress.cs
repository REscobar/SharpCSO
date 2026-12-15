// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

/// <summary>
/// Represents a progress snapshot of writing the compressed image to the output.
/// </summary>
/// <param name="BytesCopied">The bytes copied.</param>
/// <param name="TotalBytes">The total bytes to copy.</param>
/// <param name="Elapsed">The elapsed amount of time since the operation started.</param>
public sealed record class FinalOutputProgress(long BytesCopied, long TotalBytes, TimeSpan Elapsed)
{
    /// <summary>
    /// Gets a value representing the copied amount as a percentage.
    /// </summary>
    public double Percent => this.TotalBytes > 0 ? this.BytesCopied * 100.0 / this.TotalBytes : 0;

    /// <summary>
    /// Gets the current average copy speed.
    /// </summary>
    public double BytesPerSecond =>
        this.Elapsed > TimeSpan.Zero ? this.BytesCopied / this.Elapsed.TotalSeconds : 0;
}