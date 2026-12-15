// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Decompression;

using System;
using System.Collections.Generic;
using System.Text;
using SharpCSO.Compression;

/// <summary>
/// Represents the summary of a completed decompression operation.
/// </summary>
public class DecompressionSummary
{
    /// <summary>
    /// Gets or initializes a string representing the input format.
    /// </summary>
    public required string Format { get; init; }

    /// <summary>
    /// Gets or initializes the compressed size.
    /// </summary>
    public long CompressedSize { get; init; }

    /// <summary>
    /// Gets or initializes the uncompressed size.
    /// </summary>
    public long UncompressedSize { get; init; }

    /// <summary>
    /// Gets or initializes the input file block count.
    /// </summary>
    public long BlockCount { get; init; }

    /// <summary>
    /// Gets or initializes the input file alignment.
    /// </summary>
    public byte Align { get; init; }

    /// <summary>
    /// Gets or initializes the input file version.
    /// </summary>
    public byte Version { get; init; }

    /// <summary>
    /// Gets or initializes the total decompression operation duration.
    /// </summary>
    public TimeSpan TotalOperationDuration { get; init; }
}
