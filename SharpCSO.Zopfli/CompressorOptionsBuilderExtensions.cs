// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO;

using SharpCSO.Compression;
using SharpCSO.Zopfli.Compressor;
using ZopfliSharp;

/// <summary>
/// Contains extensions for adding compression algorithms.
/// </summary>
public static class CompressorOptionsBuilderExtensions
{
    private const string ZopfliKey = "Zopfli";

    /// <summary>
    /// Adds Zopfli deflate compression.
    /// </summary>
    /// <param name="builder">The builder to add the compression to.</param>
    /// <param name="options">The <see cref="ZopfliOptions"/>.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder AddZopfli(this CompressorOptionsBuilder builder, ZopfliOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        options ??= new ZopfliOptions
        {
            Iterations = 5,
        };
        return builder.AddCompressor(
            ZopfliKey,
            CompressionAlgorithm.Deflate,
            (data, o, ct) => ZopfliCompressor.CompressBlockDeflateZopfli(data, options, ct));
    }

    /// <summary>
    /// Removes Zopfli deflate compression.
    /// </summary>
    /// <param name="builder">The builder to remove the compression to.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder RemoveZopfli(this CompressorOptionsBuilder builder)
        => builder.RemoveCompressor(ZopfliKey);
}
