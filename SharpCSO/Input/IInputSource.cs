// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

using System;
using System.Diagnostics.CodeAnalysis;

public interface IInputSource
{
    string DisplayName { get; }

    ValueTask<long?> GetLengthAsync(CancellationToken ct);

    ValueTask<Stream> OpenReadAsync(CancellationToken ct);

    ValueTask<int> ReadHeaderAsync(Memory<byte> destination, CancellationToken ct);

    bool TryGetPath([NotNullWhen(true)] out string? path);
}
