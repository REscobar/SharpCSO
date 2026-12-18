// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums;

using SharpCSO.Checksums.Algorithms;

/// <summary>
/// Provides methods to configure the <see cref="ChecksumOptions"/>.
/// </summary>
public sealed class ChecksumOptionsBuilder
{
    private readonly Dictionary<string, ChecksumAlgorithmFactory> checksums =
        new(StringComparer.OrdinalIgnoreCase);

    private int workerCount = 1;
    private string formatSpecifier = "x";

    /// <summary>
    /// Specifies the worker count used to decompress a compressed input.
    /// </summary>
    /// <param name="count">The amount of workers to use.</param>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder WithWorkerCount(int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        this.workerCount = count;
        return this;
    }

    /// <summary>
    /// Specifies the worker count used to decompress a compressed input to a value equals to the core/thread count of the host cpu.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder WithMaxWorkers() => this.WithWorkerCount(Environment.ProcessorCount);

    /// <summary>
    /// Adds a <see cref="ChecksumAlgorithmFactory"/> to the checksums to calculate.
    /// </summary>
    /// <param name="factory">The factory.</param>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder AddChecksum(ChecksumAlgorithmFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(factory.Create);
        ArgumentException.ThrowIfNullOrWhiteSpace(factory.Name);

        this.checksums[factory.Name] = factory; // adding the same algorithm twice is a no-op
        return this;
    }

    /// <summary>
    /// Adds CRC32 to the checksums to calculate.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder AddCrc32() => this.AddChecksum(new("CRC32", () => new Crc32Algorithm()));

    /// <summary>
    /// Adds MD5 to the checksums to calculate.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder AddMd5() => this.AddChecksum(new("MD5", () => new Md5Algorithm()));

    /// <summary>
    /// Adds SHA-1 to the checksums to calculate.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder AddSha1() => this.AddChecksum(new("SHA-1", () => new Sha1Algorithm()));

    /// <summary>
    /// Adds SHA-256 to the checksums to calculate.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder AddSha256() => this.AddChecksum(new("SHA-256", () => new Sha256Algorithm()));

    /// <summary>
    /// Adds SHA-384 to the checksums to calculate.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder AddSha384() => this.AddChecksum(new("SHA-384", () => new Sha384Algorithm()));

    /// <summary>
    /// Adds SHA-512 to the checksums to calculate.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder AddSha512() => this.AddChecksum(new("SHA-512", () => new Sha512Algorithm()));

    /// <summary>
    /// Adds SHA3-256 to the checksums to calculate.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder AddSha3_256() => this.AddChecksum(new("SHA3-256", () => new Sha3_256Algorithm()));

    /// <summary>
    /// Adds SHA3-384 to the checksums to calculate.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder AddSha3_384() => this.AddChecksum(new("SHA3-384", () => new Sha3_384Algorithm()));

    /// <summary>
    /// Adds SHA3-512 to the checksums to calculate.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder AddSha3_512() => this.AddChecksum(new("SHA3-512", () => new Sha3_512Algorithm()));

    /// <summary>
    /// Adds Adler32 to the checksums to calculate.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder AddAdler32() => this.AddChecksum(new("Adler32", () => new Adler32Algorithm()));

    /// <summary>
    /// Adds XxHash3 to the checksums to calculate.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder AddXxHash3() => this.AddChecksum(new("XxHash3", () => new XxHash3Algorithm()));

    /// <summary>
    /// Adds XxHash32 to the checksums to calculate.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder AddXxHash32() => this.AddChecksum(new("XxHash32", () => new XxHash32Algorithm()));

    /// <summary>
    /// Adds XxHash64 to the checksums to calculate.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder AddXxHash64() => this.AddChecksum(new("XxHash64", () => new XxHash64Algorithm()));

    /// <summary>
    /// Adds XxHash128 to the checksums to calculate.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder AddXxHash128() => this.AddChecksum(new("XxHash128", () => new XxHash128Algorithm()));

    /// <summary>
    /// Adds all the default hashes to the checksums to calculate.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder AddDefaultHashes()
    {
        return this.AddCrc32()
            .AddAdler32()
            .AddMd5()
            .AddXxHash3()
            .AddXxHash32()
            .AddXxHash64()
            .AddXxHash128()
            .AddSha1()
            .AddSha256()
            .AddSha384()
            .AddSha512()
            .AddSha3_256()
            .AddSha3_384()
            .AddSha3_512();
    }

    /// <summary>
    /// Removes an algorithm from the checksusm to calculate.
    /// </summary>
    /// <param name="name">The algorithm name.</param>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder RemoveChecksum(string name)
    {
        this.checksums.Remove(name);
        return this;
    }

    /// <summary>
    /// Sets the format used to represent the checksum values.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    /// <remarks>Valid values are "x" and "X".</remarks>
    public ChecksumOptionsBuilder WithFormatSpecifier(string format)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(format);
        if (format != "x" && format != "X")
        {
            throw new ArgumentException("Valid values for format are \"x\" and \"X\"", nameof(format));
        }

        this.formatSpecifier = format;
        return this;
    }

    /// <summary>
    /// Sets the format used to represent the checksum values to lowercase hex.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder WithLowercase() => this.WithFormatSpecifier("x");

    /// <summary>
    /// Sets the format used to represent the checksum values to uppercase hex.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptionsBuilder"/> to chain additional calls.</returns>
    public ChecksumOptionsBuilder WithUppercase() => this.WithFormatSpecifier("X");

    /// <summary>
    /// Builds the <see cref="ChecksumOptions"/>.
    /// </summary>
    /// <returns>The <see cref="ChecksumOptions"/>.</returns>
    /// <exception cref="InvalidOperationException">At least one checksum algorithm must be selected.</exception>
    public ChecksumOptions Build()
    {
        if (this.checksums.Count == 0)
        {
            throw new InvalidOperationException("At least one checksum algorithm must be selected.");
        }

        return new ChecksumOptions
        {
            WorkerCount = this.workerCount,
            Checksums = new Dictionary<string, ChecksumAlgorithmFactory>(this.checksums, StringComparer.OrdinalIgnoreCase),
            FormatSpecifier = this.formatSpecifier,
        };
    }
}
