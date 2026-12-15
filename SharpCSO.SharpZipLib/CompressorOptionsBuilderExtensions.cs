// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO;

using ICSharpCode.SharpZipLib.Zip.Compression;
using SharpCSO.Compression;
using SharpCSO.SharpZipLib.Compressor;

/// <summary>
/// Contains extensions for adding compression algorithms.
/// </summary>
public static class CompressorOptionsBuilderExtensions
{
    private const string KeyPrefix = "SharpZipLib";
    private const string DefaultKey = KeyPrefix + ":Default";
    private const string FilteredKey = KeyPrefix + ":Filtered";
    private const string HuffmanOnlyKey = KeyPrefix + ":HuffmanOnly";

    /// <summary>
    /// Adds SharpZipLib Default deflate compression.
    /// </summary>
    /// <param name="builder">The builder to add the compression to.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder AddSharpZipLibDefault(this CompressorOptionsBuilder builder)
        => AddSharpZipLib(builder, DefaultKey, DeflateStrategy.Default);

    /// <summary>
    /// Removes SharpZipLib Default deflate compression.
    /// </summary>
    /// <param name="builder">The builder to remove the compression from.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder RemoveSharpZipLibDefault(this CompressorOptionsBuilder builder)
        => builder.RemoveCompressor(DefaultKey);

    /// <summary>
    /// Adds SharpZipLib Filtered deflate compression.
    /// </summary>
    /// <param name="builder">The builder to add the compression to.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder AddSharpZipLibFiltered(this CompressorOptionsBuilder builder)
        => AddSharpZipLib(builder, FilteredKey, DeflateStrategy.Filtered);

    /// <summary>
    /// Removes SharpZipLib Filtered deflate compression.
    /// </summary>
    /// <param name="builder">The builder to remove the compression from.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder RemoveSharpZipLibFiltered(this CompressorOptionsBuilder builder)
        => builder.RemoveCompressor(FilteredKey);

    /// <summary>
    /// Adds SharpZipLib Huffman deflate compression.
    /// </summary>
    /// <param name="builder">The builder to add the compression to.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder AddSharpZipLibHuffmanOnly(this CompressorOptionsBuilder builder)
        => AddSharpZipLib(builder, HuffmanOnlyKey, DeflateStrategy.HuffmanOnly);

    /// <summary>
    /// Removes SharpZipLib Huffman deflate compression.
    /// </summary>
    /// <param name="builder">The builder to remove the compression from.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder RemoveSharpZipLibHuffmanOnly(this CompressorOptionsBuilder builder)
        => builder.RemoveCompressor(HuffmanOnlyKey);

    /// <summary>
    /// Adds all SharpZipLib deflate compression.
    /// </summary>
    /// <param name="builder">The builder to add the compression to.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder AddSharpZipLibAllStrategies(this CompressorOptionsBuilder builder)
        => builder
            .AddSharpZipLibDefault()
            .AddSharpZipLibFiltered()
            .AddSharpZipLibHuffmanOnly();

    /// <summary>
    /// Removes all SharpZipLib deflate compression.
    /// </summary>
    /// <param name="builder">The builder to remove the compression from.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder RemoveSharpZipLibAllStrategies(this CompressorOptionsBuilder builder)
        => builder
            .RemoveSharpZipLibDefault()
            .RemoveSharpZipLibFiltered()
            .RemoveSharpZipLibHuffmanOnly();

    private static CompressorOptionsBuilder AddSharpZipLib(
        CompressorOptionsBuilder builder,
        string key,
        DeflateStrategy strategy)
    {
        return builder.AddCompressor(
                    key,
                    CompressionAlgorithm.Deflate,
                    (data, options, ct) =>
                        SharpZipLibCompressor.CompressBlockAsync(data, options, strategy, ct));
    }
}
