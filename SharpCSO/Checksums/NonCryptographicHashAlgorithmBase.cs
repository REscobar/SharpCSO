// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums;

using System;
using System.Buffers.Binary;
using System.IO.Hashing;

/// <summary>
/// Represet a <see cref="NonCryptographicHashAlgorithm"/>.
/// </summary>
internal abstract class NonCryptographicHashAlgorithmBase : IChecksumAlgorithm
{
    private readonly NonCryptographicHashAlgorithm algorithm;
    private bool disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="NonCryptographicHashAlgorithmBase"/> class.
    /// </summary>
    /// <param name="algorithm">The algorithm to use.</param>
    public NonCryptographicHashAlgorithmBase(NonCryptographicHashAlgorithm algorithm)
    {
        this.algorithm = algorithm;
    }

    protected NonCryptographicHashAlgorithm Algorithm => this.algorithm;

    /// <inheritdoc />
    public void Append(ReadOnlySpan<byte> data)
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);
        this.algorithm.Append(data);
    }

    /// <inheritdoc />
    public virtual void Dispose()
    {
        this.disposed = true;
    }

    /// <inheritdoc />
    public virtual string ToString(string? format, IFormatProvider? formatProvider)
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);
        if (string.IsNullOrWhiteSpace(format))
        {
            format = "x";
        }

        if (format != "x" && format != "X")
        {
            throw new FormatException("Valid values for format are \"x\" and \"X\"");
        }

        return BinaryPrimitives.ReadUInt32LittleEndian(this.algorithm.GetCurrentHash()).ToString(format == "x" ? "x8" : "X8", formatProvider);
    }
}
