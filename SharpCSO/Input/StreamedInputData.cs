// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

using System;
using System.Buffers;

public readonly record struct StreamedInputData(IMemoryOwner<byte> SectorData, int Length) : IDisposable
{
    /// <inheritdoc/>
    public void Dispose()
    {
        this.SectorData.Dispose();
    }
}
