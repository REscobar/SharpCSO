// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums.Algorithms;

using System.Buffers.Binary;
using System.IO.Hashing;

/// <summary>
/// Represent the XxHash128 algorithm used for checksum calculations.
/// </summary>
internal class XxHash128Algorithm() : NonCryptographicHashAlgorithmBase(new XxHash128())
{
    /// <inheritdoc />
    public override string ToString(string? format, IFormatProvider? formatProvider)
    {
        if (string.IsNullOrWhiteSpace(format))
        {
            format = "x";
        }

        if (format != "x" && format != "X")
        {
            throw new FormatException("Valid values for format are \"x\" and \"X\"");
        }

        return BinaryPrimitives.ReadUInt128BigEndian(this.Algorithm.GetCurrentHash()).ToString(format == "x" ? "x32" : "X32", formatProvider);
    }
}