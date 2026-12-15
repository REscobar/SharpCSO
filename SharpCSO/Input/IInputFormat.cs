// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

using System;

public interface IInputFormat
{
    string Name { get; }

    int HeaderSize { get; }

    bool IsMatch(ReadOnlySpan<byte> header);

    Task<bool> CanOpenAsync(IInputSource source, CancellationToken ct);

    ValueTask<IInput> OpenAsync(IInputSource source, CancellationToken ct);
}
