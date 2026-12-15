// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

using System.IO.Compression;
using SharpCSO.Compressor;

/// <summary>
/// Provides methods to configure a <see cref="CompressorOptions"/>.
/// </summary>
public sealed class CompressorOptionsBuilder
{
    private readonly List<CompressorDescriptor> compressors = new();
    private readonly ITempFileProvider defaultTempFileProvider;
    private uint? blockSize;
    private int compressionLevel = 100;
    private int workerCount = Environment.ProcessorCount;
    private IsoCompressionFormat format = IsoCompressionFormat.CSO;
    private int storedUncompressedThresholdPercent;
    private ITempFileProvider tempFileProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="CompressorOptionsBuilder"/> class.
    /// </summary>
    public CompressorOptionsBuilder()
    {
        this.defaultTempFileProvider = new TempFileProvider();
        this.tempFileProvider = this.defaultTempFileProvider;
    }

    /// <summary>
    /// Creates a new <see cref="CompressorOptionsBuilder" /> with default algorithms depending on the <paramref name="format"/>.
    /// </summary>
    /// <param name="format">The compression format.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder Create(IsoCompressionFormat format)
    {
        var builder = Create().WithFormat(format);

        if (format == IsoCompressionFormat.CSO)
        {
            builder.AddAllDeflateStrategies();
        }
        else if (format == IsoCompressionFormat.ZSO)
        {
            builder.AddLz4();
        }

        return builder;
    }

    /// <summary>
    /// Creates a new <see cref="CompressorOptionsBuilder"/>.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public static CompressorOptionsBuilder Create()
    {
        return new CompressorOptionsBuilder();
    }

    /// <summary>
    /// Configures the block size.
    /// </summary>
    /// <param name="blockSize">The block size.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder WithBlockSize(uint? blockSize)
    {
        this.blockSize = blockSize;
        return this;
    }

    /// <summary>
    /// Configures the compression level.
    /// </summary>
    /// <param name="compressionLevel">The compression level.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level outside of the <see cref="CompressorOptions.MinCompressionLevel"/>-<see cref="CompressorOptions.MaxCompressionLevel"/> range.</exception>
    public CompressorOptionsBuilder WithCompressionLevel(int compressionLevel)
    {
        if (compressionLevel is < CompressorOptions.MinCompressionLevel or > CompressorOptions.MaxCompressionLevel)
        {
            throw new ArgumentOutOfRangeException(
                nameof(compressionLevel),
                compressionLevel,
                $"Compression level must be between {CompressorOptions.MinCompressionLevel} and {CompressorOptions.MaxCompressionLevel}.");
        }

        this.compressionLevel = compressionLevel;
        return this;
    }

    /// <summary>
    /// Configures the worker count.
    /// </summary>
    /// <param name="workerCount">The worker count.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    /// <exception cref="ArgumentOutOfRangeException"> <paramref name="workerCount"/> must be at least 1.</exception>
    public CompressorOptionsBuilder WithWorkerCount(int workerCount)
    {
        if (workerCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(workerCount), workerCount, "Worker count must be at least 1.");
        }

        this.workerCount = workerCount;
        return this;
    }

    /// <summary>
    /// Adds Lz4Compression.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder AddLz4()
    {
        return this.AddCompressor("Lz4", CompressionAlgorithm.Lz4, Lz4BlockCompressor.CompressBlockLz4);
    }

    /// <summary>
    /// Adds Lz4 Brute compression strategy.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder AddLz4Brute()
    {
        return this.AddCompressor("Lz4Brute", CompressionAlgorithm.Lz4, Lz4BlockCompressor.CompressBlockLz4Brute);
    }

    /// <summary>
    /// Removes Lz4.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder RemoveLz4()
    {
        return this.RemoveCompressor("lz4");
    }

    /// <summary>
    /// Removes Lz4 Brute compression strategy.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder RemoveLz4Brute()
    {
        return this.RemoveCompressor("lz4Brute");
    }

    /// <summary>
    /// Adds zLib Deflate.
    /// </summary>
    /// <param name="strategy">The Zlib strategy.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder AddDeflateCompressor(ZLibCompressionStrategy strategy)
    {
        return this.AddCompressor(
            DeflateKey(strategy),
            CompressionAlgorithm.Deflate,
            (data, opts, ct) => DeflateCompressor.CompressBlockDeflate(data, opts, strategy, ct));
    }

    /// <summary>
    /// Adds zLib Deflate with default strategy.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder AddDeflateDefaultStrategy() => this.AddDeflateCompressor(ZLibCompressionStrategy.Default);

    /// <summary>
    /// Adds zLib Deflate with filtered strategy.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder AddDeflateFilteredStrategy() => this.AddDeflateCompressor(ZLibCompressionStrategy.Filtered);

    /// <summary>
    /// Adds zLib Deflate with fixed strategy.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder AddDeflateFixedStrategy() => this.AddDeflateCompressor(ZLibCompressionStrategy.Fixed);

    /// <summary>
    /// Adds zLib Deflate with huffman strategy.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder AddDeflateHuffmanOnlyStrategy() => this.AddDeflateCompressor(ZLibCompressionStrategy.HuffmanOnly);

    /// <summary>
    /// Adds zLib Deflate with run length encoding strategy.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder AddDeflateRunLengthEncodingStrategy() => this.AddDeflateCompressor(ZLibCompressionStrategy.RunLengthEncoding);

    /// <summary>
    /// Adds zLib Deflate with all strategies.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder AddAllDeflateStrategies()
    {
        return this.AddDeflateDefaultStrategy()
            .AddDeflateFilteredStrategy()
            .AddDeflateFixedStrategy()
            .AddDeflateHuffmanOnlyStrategy()
            .AddDeflateRunLengthEncodingStrategy();
    }

    /// <summary>
    /// Removes zLib Deflate default strategy.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder RemoveDeflateDefaultStrategy()
        => this.RemoveDeflateCompressor(ZLibCompressionStrategy.Default);

    /// <summary>
    /// Removes zLib Deflate filtered strategy.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder RemoveDeflateFilteredStrategy()
        => this.RemoveDeflateCompressor(ZLibCompressionStrategy.Filtered);

    /// <summary>
    /// Removes zLib Deflate fixed strategy.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder RemoveDeflateFixedStrategy()
        => this.RemoveDeflateCompressor(ZLibCompressionStrategy.Fixed);

    /// <summary>
    /// Removes zLib Deflate huffman strategy.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder RemoveDeflateHuffmanOnlyStrategy()
        => this.RemoveDeflateCompressor(ZLibCompressionStrategy.HuffmanOnly);

    /// <summary>
    /// Removes zLib Deflate run length encoding strategy.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder RemoveDeflateRunLengthEncodingStrategy()
        => this.RemoveDeflateCompressor(ZLibCompressionStrategy.RunLengthEncoding);

    /// <summary>
    /// Removes zLib Deflate with all strategies.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder RemoveAllDeflateStrategies()
    {
        foreach (var strategy in Enum.GetValues<ZLibCompressionStrategy>())
        {
            this.RemoveDeflateCompressor(strategy);
        }

        return this;
    }

    /// <summary>
    /// Removes a zLib Deflate strategy.
    /// </summary>
    /// <param name="strategy">The strategy to remove.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder RemoveDeflateCompressor(ZLibCompressionStrategy strategy)
        => this.RemoveCompressor(DeflateKey(strategy));

    /// <summary>
    /// Determines whether a compressor is alredy present.
    /// </summary>
    /// <param name="key">The compressor key.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public bool ContainsKey(string key) => this.compressors.Exists(e => string.Equals(e.Key, key, StringComparison.Ordinal));

    /// <summary>
    /// Appends a compressor under <paramref name="key"/>. Skipped if the key is already registered.
    /// </summary>
    /// <param name="key">The compressor key.</param>
    /// <param name="algorithm">The compressor algorithm.</param>
    /// <param name="compressor">The compressor implementation.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder AddCompressor(string key, CompressionAlgorithm algorithm, CompressorSignature compressor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(compressor);

        if (!Enum.IsDefined(algorithm))
        {
            throw new ArgumentOutOfRangeException(nameof(algorithm), algorithm, "Unknown algorithm.");
        }

        if (!this.ContainsKey(key))
        {
            this.compressors.Add(new CompressorDescriptor(key, algorithm, compressor));
        }

        return this;
    }

    /// <summary>
    /// Appends compressors. Compressors are skipped if the key is already registered.
    /// </summary>
    /// <param name="compressors">The compressors to append.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder AddCompressors(params CompressorDescriptor[] compressors)
    {
        ArgumentNullException.ThrowIfNull(compressors);
        ValidateEntries(compressors);

        foreach (var c in compressors)
        {
            this.AddCompressor(c.Key, c.Algorithm, c.Compress);
        }

        return this;
    }

    /// <summary>Replaces all previously added compressors.</summary>
    /// <param name="compressors">The compressors to add.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder UseCompressors(params CompressorDescriptor[] compressors)
    {
        ArgumentNullException.ThrowIfNull(compressors);
        ValidateEntries(compressors); // validate before clearing so a bad entry can't leave a half-filled builder

        return this.ClearCompressors().AddCompressors(compressors);
    }

    /// <summary>Removes the compressor registered under <paramref name="key"/>, if any.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder RemoveCompressor(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        this.compressors.RemoveAll(e => string.Equals(e.Key, key, StringComparison.Ordinal));
        return this;
    }

    /// <summary>Removes every compressor that uses <paramref name="algorithm"/>.</summary>
    /// <param name="algorithm">The algorithm.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder RemoveCompressors(CompressionAlgorithm algorithm)
    {
        this.compressors.RemoveAll(c => c.Algorithm == algorithm);
        return this;
    }

    /// <summary>Removes all registered compressors.</summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder ClearCompressors()
    {
        this.compressors.Clear();
        return this;
    }

    /// <summary>
    /// Removes all registered compressors and adds a fast compressor.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder UseFastCompressor()
    {
        this.compressors.Clear();
        if (this.format == IsoCompressionFormat.ZSO)
        {
            return this.AddLz4();
        }

        return this.AddDeflateDefaultStrategy();
    }

    /// <summary>Sets compression format.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder WithFormat(IsoCompressionFormat format)
    {
        if (!Enum.IsDefined(format))
        {
            throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown format.");
        }

        this.format = format;
        return this;
    }

    /// <summary>
    /// Sets the threshold that the compressor will use to prefer an uncompressed block when it's compressed version woul not be <paramref name="percent"/> smaller.
    /// </summary>
    /// <param name="percent">The percentage.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Cost increase can't be negative or Cost increase can't be larger than 100%.</exception>
    public CompressorOptionsBuilder WithStoredUncompressedThresholdPercent(int percent)
    {
        if (percent < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(percent), percent, "Cost increase can't be negative");
        }
        else if (percent > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(percent), percent, "Cost increase can't be larger than 100%");
        }

        this.storedUncompressedThresholdPercent = percent;
        return this;
    }

    /// <summary>
    /// Sets the temporary file provider to the default value.
    /// </summary>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    public CompressorOptionsBuilder UseDefaultTempFileProvider()
    {
        this.tempFileProvider = this.defaultTempFileProvider;
        return this;
    }

    /// <summary>
    /// Sets the temporary file provider.
    /// </summary>
    /// <param name="tempProvider">The temporary file provider.</param>
    /// <returns>The <see cref="CompressorOptionsBuilder"/> to chain additional calls.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tempProvider"/> is <see langword="null"/>.</exception>
    public CompressorOptionsBuilder UseTempFileProvider(ITempFileProvider tempProvider)
    {
        this.tempFileProvider = tempProvider ?? throw new ArgumentNullException(nameof(tempProvider));
        return this;
    }

    /// <summary>
    /// Builds the <see cref="CompressorOptions"/>.
    /// </summary>
    /// <returns>The build object.</returns>
    /// <exception cref="InvalidOperationException">At least one compressor must be registered. Call AddCompressor, AddLz4, AddDeflateCompressor (or one of the AddDeflate*Strategy methods) before Build().</exception>
    public CompressorOptions Build()
    {
        if (this.compressors.Count == 0)
        {
            throw new InvalidOperationException("At least one compressor must be registered. Call AddCompressor, AddLz4, AddDeflateCompressor (or one of the AddDeflate*Strategy methods) before Build().");
        }

        this.ValidateFormatCompatibility();

        return new CompressorOptions
        {
            BlockSize = this.blockSize,
            CompressionLevel = this.compressionLevel,
            Compressors = this.compressors.ToArray(),
            Format = this.format,
            WorkerCount = this.workerCount,
            StoredUncompressedThresholdPercent = this.storedUncompressedThresholdPercent,
            TempFileProvider = this.tempFileProvider,
        };
    }

    private static bool IsAllowed(IsoCompressionFormat format, CompressionAlgorithm algorithm) => format switch
    {
        IsoCompressionFormat.CSO => algorithm == CompressionAlgorithm.Deflate,
        IsoCompressionFormat.ZSO => algorithm == CompressionAlgorithm.Lz4,
        _ => false,
    };

    private static string DeflateKey(ZLibCompressionStrategy strategy) => $"Deflate:{strategy}";

    private static void ValidateEntries(CompressorDescriptor[] entries)
    {
        foreach (var e in entries)
        {
            ArgumentNullException.ThrowIfNull(e);
            ArgumentException.ThrowIfNullOrWhiteSpace(e.Key);
            ArgumentNullException.ThrowIfNull(e.Compress);
        }
    }

    private void ValidateFormatCompatibility()
    {
        var invalid = this.compressors.Where(c => !IsAllowed(this.format, c.Algorithm)).ToArray();
        if (invalid.Length > 0)
        {
            throw new InvalidOperationException(
                $"Format {this.format} does not support these compressors: {string.Join(", ", invalid.Select(c => $"{c.Key} ({c.Algorithm})"))}.");
        }
    }
}
