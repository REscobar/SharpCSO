// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums.Algorithms;

using System.Security.Cryptography;

/// <summary>
/// Represent the MD5 algorithm used for checksum calculations.
/// </summary>
internal sealed class Md5Algorithm() : IncrementalHashAlgorithm(HashAlgorithmName.MD5);
