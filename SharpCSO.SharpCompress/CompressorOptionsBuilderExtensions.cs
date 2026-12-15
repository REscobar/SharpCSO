// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO;

using global::SharpCompress.Compressors.Deflate;
using SharpCSO.Compression;
using SharpCSO.SharpCompress.Compressor;

/// <summary>
/// Contains extensions to confiugre the compressor options.
/// </summary>
public static class CompressorOptionsBuilderExtensions
{
    private const string SharpCompressKey = "SharpCompress";

    /// <summary>
    /// Adds SharpCompress Deflate with the specified strategy.
    /// </summary>
    /// <param name="builder">The builder to add SharpCompress to.</param>
    /// <param name="strategy">The strategy to add.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder AddSharpCompress(this CompressorOptionsBuilder builder, CompressionStrategy strategy)
    {
        return builder.AddCompressor($"{SharpCompressKey}:{strategy}", CompressionAlgorithm.Deflate, (d, o, ct) => SharpCompressCompressor.CompressBlockSharpCompressDefault(d, o, strategy, ct));
    }

    /// <summary>
    /// Adds SharpCompress Deflate with default strategy.
    /// </summary>
    /// <param name="builder">The builder to add SharpCompress to.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder AddSharpCompressDefault(this CompressorOptionsBuilder builder)
    {
        return builder.AddSharpCompress(CompressionStrategy.Default);
    }

    /// <summary>
    /// Adds SharpCompress Deflate with filtered strategy.
    /// </summary>
    /// <param name="builder">The builder to add SharpCompress to.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder AddSharpCompressFiltered(this CompressorOptionsBuilder builder)
    {
        return builder.AddSharpCompress(CompressionStrategy.Filtered);
    }

    /// <summary>
    /// Adds SharpCompress Deflate with huffman strategy.
    /// </summary>
    /// <param name="builder">The builder to add SharpCompress to.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder AddSharpCompressHuffman(this CompressorOptionsBuilder builder)
    {
        return builder.AddSharpCompress(CompressionStrategy.HuffmanOnly);
    }

    /// <summary>
    /// Adds SharpCompress Deflate with all strategies.
    /// </summary>
    /// <param name="builder">The builder to add SharpCompress to.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder AddSharpCompressAllStrategies(this CompressorOptionsBuilder builder)
    {
        return builder.AddSharpCompressDefault()
            .AddSharpCompressFiltered()
            .AddSharpCompressHuffman();
    }

    /// <summary>
    /// Removes all SharpCompress Deflate strategies.
    /// </summary>
    /// <param name="builder">The builder to remove SharpCompress from.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder RemoveSharpCompressAllStrategies(this CompressorOptionsBuilder builder)
    {
        return builder.RemoveSharpCompress(CompressionStrategy.Default)
            .RemoveSharpCompress(CompressionStrategy.Filtered)
            .RemoveSharpCompress(CompressionStrategy.HuffmanOnly);
    }

    /// <summary>
    /// Removes a SharpCompress Deflate strategy.
    /// </summary>
    /// <param name="builder">The builder to remove SharpCompress from.</param>
    /// <param name="strategy">The strategy to remove.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder RemoveSharpCompress(this CompressorOptionsBuilder builder, CompressionStrategy strategy)
    {
        return builder.RemoveCompressor($"{SharpCompressKey}:{strategy}");
    }

    /// <summary>
    /// Removes SharpCompress Deflate default strategy.
    /// </summary>
    /// <param name="builder">The builder to remove SharpCompress from.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder RemoveSharpCompressDefault(this CompressorOptionsBuilder builder)
    {
        return builder.RemoveSharpCompress(CompressionStrategy.Default);
    }

    /// <summary>
    /// Removes SharpCompress Deflate filtered strategy.
    /// </summary>
    /// <param name="builder">The builder to remove SharpCompress from.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder RemoveSharpCompressFiltered(this CompressorOptionsBuilder builder)
    {
        return builder.RemoveSharpCompress(CompressionStrategy.Filtered);
    }

    /// <summary>
    /// Removes SharpCompress Deflate huffman strategy.
    /// </summary>
    /// <param name="builder">The builder to remove SharpCompress from.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder RemoveSharpCompressHuffman(this CompressorOptionsBuilder builder)
    {
        return builder.RemoveSharpCompress(CompressionStrategy.HuffmanOnly);
    }
}
