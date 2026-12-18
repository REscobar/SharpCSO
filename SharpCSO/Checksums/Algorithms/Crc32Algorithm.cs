// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums.Algorithms;

using System.IO.Hashing;

/// <summary>
/// Represent the CRC32 algorithm used for checksum calculations.
/// </summary>
internal class Crc32Algorithm() : NonCryptographicHashAlgorithmBase(new Crc32());
