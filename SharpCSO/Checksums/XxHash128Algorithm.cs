// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums;

using System.IO.Hashing;

/// <summary>
/// Represent the XxHash128 algorithm used for checksum calculations.
/// </summary>
internal class XxHash128Algorithm() : NonCryptographicHashAlgorithmBase(new XxHash128());
