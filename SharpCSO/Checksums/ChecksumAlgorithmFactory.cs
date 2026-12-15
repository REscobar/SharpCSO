// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums;

/// <summary>
/// Provides a mechanism to instantiate and identify checksum algorithms.
/// </summary>
/// <param name="Name">The name of the algorithm.</param>
/// <param name="Create">The value factory.</param>
public sealed record ChecksumAlgorithmFactory(string Name, Func<IChecksumAlgorithm> Create);
