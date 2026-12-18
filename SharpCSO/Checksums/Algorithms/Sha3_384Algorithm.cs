// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums.Algorithms;

using System.Security.Cryptography;

/// <summary>
/// Represent the SHA3-384 algorithm used for checksum calculations.
/// </summary>
internal sealed class Sha3_384Algorithm() : IncrementalHashAlgorithm(HashAlgorithmName.SHA3_384);
