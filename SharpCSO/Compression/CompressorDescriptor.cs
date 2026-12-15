// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

/// <summary>
/// Represents a record describing a compressor.
/// </summary>
/// <param name="Key">The compressor key.</param>
/// <param name="Algorithm">The compressor <see cref="CompressionAlgorithm"/>.</param>
/// <param name="Compress">The compressor function.</param>
public sealed record CompressorDescriptor(string Key, CompressionAlgorithm Algorithm, CompressorSignature Compress);
