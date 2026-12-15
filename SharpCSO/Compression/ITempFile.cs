// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

using System;

/// <summary>
/// Represents a temporary file.
/// </summary>
public interface ITempFile : IDisposable, IAsyncDisposable
{
    /// <summary>
    /// Obtains a writable stream to a temporary file.
    /// </summary>
    /// <param name="options">The compressor options.</param>
    /// <returns>A writable stream to the temporary file.</returns>
    ValueTask<Stream> CreateStreamAsync(CompressorOptions options);
}
