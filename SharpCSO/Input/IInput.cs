// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Channels;

/// <summary>
/// Represents an input that will be divided and streamed into blocks.
/// </summary>
public interface IInput : IAsyncDisposable, IDisposable
{
    /// <summary>
    /// Gets the information object describing the input.
    /// </summary>
    InputInfo Info { get; }

    /// <summary>
    /// Creates channel reader that provides the input divided in a stream of <see cref="StreamedInputData"/>. of <see cref="InputOptions.BlockSize" />.
    /// If input length is not evenly divisible by <see cref="InputOptions.BlockSize"/> the las block will be padded. Use <see cref="InputInfo.UncompressedLength"/> to account for total length of the input.
    /// </summary>
    /// <param name="options">The options to stream the input data.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A channel reader that streams the input data.</returns>
    Task<ChannelReader<StreamedInputData>> GetChannelReaderAsync(InputOptions options, CancellationToken cancellationToken);
}
