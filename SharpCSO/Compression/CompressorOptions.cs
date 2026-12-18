// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

/// <summary>
/// Options for <see cref="IsoCompressor"/>.
/// </summary>
public record CompressorOptions
{
    /// <summary>
    /// The minimum compression level allowed.
    /// </summary>
    public const int MinCompressionLevel = 0;

    /// <summary>
    /// The maximum compression level allowed.
    /// </summary>
    public const int MaxCompressionLevel = 100;
    private int compressionLevel = 100;

    /// <summary>
    /// Gets the defaul options.
    /// </summary>
    public static CompressorOptions Default { get; } = CompressorOptionsBuilder.Create().AddAllDeflateStrategies().Build();

    /// <summary>
    /// Gets or initializes the compression format.
    /// </summary>
    public IsoCompressionFormat Format { get; init; } = IsoCompressionFormat.CSO;

    /// <summary>
    /// Gets or initializes the block size, may be <see langword="null"/> for automatic size.
    /// </summary>
    public uint? BlockSize { get; init; }

    /// <summary>
    /// Gets or initializes the compression level.
    /// </summary>
    public int CompressionLevel
    {
        get
        {
            return this.compressionLevel;
        }

        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, MinCompressionLevel);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MaxCompressionLevel);
            this.compressionLevel = value;
        }
    }

    /// <summary>
    /// Gets or initializes the worker count.
    /// </summary>
    public int WorkerCount { get; init; } = Environment.ProcessorCount;

    /// <summary>
    /// Gets or initializes the compressors.
    /// </summary>
    public required CompressorDescriptor[] Compressors { get; init; }

    /// <summary>
    /// Gets or initializes the threshold used to store a block uncompressed even if the compressed size is smaller.
    /// </summary>
    public int StoredUncompressedThresholdPercent { get; init; } = 0;

    /// <summary>
    /// Gets or initializes the file provider used when a temporary file is required.
    /// </summary>
    public ITempFileProvider TempFileProvider { get; init; } = new TempFileProvider();

    /// <summary>
    /// Gets or initializes a value indicating whether a temporary file will be used even under circunstances where it would not be required otherwise.
    /// </summary>
    public bool ForceTemporaryFile { get; init; } = false;

    /// <summary>
    /// Gets the compressors specified by the <paramref name="algorithm"/>.
    /// </summary>
    /// <param name="algorithm">The algorithm.</param>
    /// <returns>A list of compressors.</returns>
    public IEnumerable<CompressorDescriptor> GetCompressors(CompressionAlgorithm algorithm)
        => this.Compressors.Where(c => c.Algorithm == algorithm);

    public void Validate()
    {
        if (!Enum.IsDefined(this.Format))
        {
            throw new ArgumentException($"Unknown format {this.Format}.", nameof(this.Format));
        }

        if (this.Compressors.Length == 0)
        {
            throw new ArgumentException("At least a compressor must be specified");
        }

        var invalid = this.Compressors.Where(c => !IsAllowed(this.Format, c.Algorithm)).ToArray();
        if (invalid.Length > 0)
        {
            throw new InvalidOperationException($"Format {this.Format} does not support these compressors: {string.Join(", ", invalid.Select(c => $"{c.Key} ({c.Algorithm})"))}.");
        }
    }

    private static bool IsAllowed(IsoCompressionFormat format, CompressionAlgorithm algorithm) => format switch
    {
        IsoCompressionFormat.CSO => algorithm == CompressionAlgorithm.Deflate,
        IsoCompressionFormat.ZSO => algorithm == CompressionAlgorithm.Lz4,
        _ => false,
    };
}
