// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// Represents the summary of a completed compression operation.
/// </summary>
public record class CompressionSummary
{
    /// <summary>
    /// Gets or initializes a value indicating whether a temporary file was used during compression.
    /// </summary>
    public bool UsedTemporaryFile { get; init; }

    /// <summary>
    /// Gets or initializes the input length.
    /// </summary>
    public long InputLength { get; init; }

    /// <summary>
    /// Gets or initializes the decompressed length.
    /// </summary>
    public long DecompressedLength { get; init; }

    /// <summary>
    /// Gets or initializes the output length.
    /// </summary>
    public long OutputLength { get; init; }

    /// <summary>
    /// Gets or initializes the total compression duration.
    /// </summary>
    public TimeSpan TotalCompressionDuration { get; init; }

    /// <summary>
    /// Gets or initializes the total operation duration, including any extra time spent copying from a temporary file.
    /// </summary>
    public TimeSpan TotalOperationDuration { get; init; }

    /// <summary>
    /// Gets or initializes the resulting block count for the compressed output.
    /// </summary>
    public long OutputBlockCount { get; init; }

    /// <summary>
    /// Gets or initializes the resulting block count that were stored without any compression.
    /// </summary>
    public long OutputUncompressedBlockCount { get; init; }

    /// <summary>
    /// Gets or initializes the output block alignment.
    /// </summary>
    public byte OutputAlignment { get; init; }

    /// <summary>
    /// Gets or initializes the output block size.
    /// </summary>
    public uint BlockSize { get; init; }
}
