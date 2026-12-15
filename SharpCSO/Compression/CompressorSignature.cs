// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

using System.Buffers;
using SharpCSO.Input;

/// <summary>
/// Encapsulates a function that performs a compression on a block of data.
/// </summary>
/// <param name="blockData">The data to compress.</param>
/// <param name="dataLength">The length of the data to compress.</param>
/// <param name="options">The compressor options.</param>
/// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
/// <returns>An <see cref="IMemoryOwner{T}"/> that contains the data and an implementation used to release the memory when no longer needed.</returns>
public delegate ValueTask<IMemoryOwner<byte>> CompressorSignature(StreamedInputData inputData, CompressorOptions options, CancellationToken cancellationToken = default);
