// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums;

using System.Collections.Generic;

/// <summary>
/// Specifies the options used when calculating checksums.
/// </summary>
public class ChecksumOptions
{
    /// <summary>
    /// Gets the amount of workers to use when decompressing the input.
    /// </summary>
    public int WorkerCount { get; init; } = 1;

    /// <summary>
    /// Gets the factorires used to instantiate the algorithms.
    /// </summary>
    public IReadOnlyDictionary<string, ChecksumAlgorithmFactory> Checksums { get; init; } = new Dictionary<string, ChecksumAlgorithmFactory>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the format specifier used to format the checksum string.
    /// </summary>
    public string FormatSpecifier { get; init; } = "x";
}
