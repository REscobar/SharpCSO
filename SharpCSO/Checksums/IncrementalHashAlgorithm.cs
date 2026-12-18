// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums;

using System.Security.Cryptography;

/// <summary>
/// Represents an <see cref="IncrementalHash"/> algorithm.
/// </summary>
internal abstract class IncrementalHashAlgorithm : IChecksumAlgorithm
{
    private readonly IncrementalHash hash;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncrementalHashAlgorithm"/> class.
    /// </summary>
    /// <param name="algorithm">The algorithm to use.</param>
    protected IncrementalHashAlgorithm(HashAlgorithmName algorithm)
    {
        this.hash = IncrementalHash.CreateHash(algorithm);
    }

    /// <inheritdoc />
    public void Append(ReadOnlySpan<byte> data)
    {
        this.hash.AppendData(data);
    }

    /// <inheritdoc />
    public void Dispose() => this.hash.Dispose();

    /// <inheritdoc />
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        if (string.IsNullOrWhiteSpace(format))
        {
            format = "x";
        }

        if (format != "x" && format != "X")
        {
            throw new FormatException("Valid values for format are \"x\" and \"X\"");
        }

        var bytes = this.hash.GetCurrentHash();
        return format == "x" ? Convert.ToHexStringLower(bytes) : Convert.ToHexString(bytes);
    }
}
