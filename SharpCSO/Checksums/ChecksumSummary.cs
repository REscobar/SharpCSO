// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums;

using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using SharpCSO.Decompression;

/// <summary>
/// Represents the summary of a completed checksum operation.
/// </summary>
public class ChecksumSummary
{
    /// <summary>
    /// Gets or initializes the results of the checksum operation.
    /// </summary>
    public required ReadOnlyDictionary<string, string> Results { get; init; }

    /// <summary>
    /// Gets or initializes the total checksum operation duration, including any amount of time spent decompressing the input.
    /// </summary>
    public TimeSpan TotalOperationDuration { get; init; }
}
