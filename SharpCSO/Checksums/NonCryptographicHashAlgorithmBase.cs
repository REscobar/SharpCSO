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

    /// <summary>
    /// Initializes a new instance of the <see cref="NonCryptographicHashAlgorithmBase"/> class.
    /// </summary>
    /// <param name="algorithm">The algorithm to use.</param>
    public NonCryptographicHashAlgorithmBase(NonCryptographicHashAlgorithm algorithm)
    {
        this.algorithm = algorithm;
    }

    /// <inheritdoc />
    public void Append(ReadOnlySpan<byte> data)
    {
        this.algorithm.Append(data);
    }

    /// <inheritdoc />
    public virtual void Dispose()
    {
    }

    /// <inheritdoc />
    public virtual string ToString(string? format, IFormatProvider? formatProvider)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(this.algorithm.GetCurrentHash()).ToString(format == "x" ? "x8" : "X8", formatProvider);
    }
}
