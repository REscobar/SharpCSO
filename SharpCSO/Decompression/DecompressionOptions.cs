// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Decompression;

/// <summary>
/// Options for <see cref="IsoDecompressor"/>.
/// </summary>
public class DecompressionOptions
{
    /// <summary>
    /// Gets or initializes the worker count.
    /// </summary>
    public int? WorkerCount { get; init; } = default;
}