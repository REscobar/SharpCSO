// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums.Algorithms;

using System.Buffers.Binary;
using System.IO.Hashing;

/// <summary>
/// Represent the XxHash32 algorithm used for checksum calculations.
/// </summary>
internal class XxHash32Algorithm() : NonCryptographicHashAlgorithmBase(new XxHash32())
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

        return BinaryPrimitives.ReadUInt32BigEndian(this.Algorithm.GetCurrentHash()).ToString(format == "x" ? "x8" : "X8", formatProvider);
    }
}
