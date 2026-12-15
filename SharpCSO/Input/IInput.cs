// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Channels;

public interface IInput : IAsyncDisposable, IDisposable
{
    InputInfo Info { get; }

    Task<ChannelReader<StreamedInputData>> GetChannelReaderAsync(InputOptions options, CancellationToken cancellationToken);
}
