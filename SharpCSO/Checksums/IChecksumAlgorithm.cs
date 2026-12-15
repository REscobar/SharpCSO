// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums;

using System;

/// <summary>
/// Represents a checksum algorithm.
/// </summary>
public interface IChecksumAlgorithm : IDisposable, IFormattable
{
    /// <summary>
    /// Appends data to the current algorithm calculation.
    /// </summary>
    /// <param name="data">The data to append.</param>
    void Append(ReadOnlySpan<byte> data);
}
