// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

/// <summary>
/// Provides a way to create temporary files.
/// </summary>
public interface ITempFileProvider
{
    /// <summary>
    /// Creates a temporary file.
    /// </summary>
    /// <returns>The object that represents the temporary file.</returns>
    ValueTask<ITempFile> GetTempFileAsync();
}
