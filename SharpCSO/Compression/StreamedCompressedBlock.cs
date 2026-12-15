// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

using System.Buffers;
using SharpCSO.Input;

internal readonly record struct StreamedCompressedBlock(IMemoryOwner<byte> Data, StreamedInputData Input) : IDisposable
{
    public void Dispose()
    {
        this.Data.Dispose();
        this.Input.Dispose();
    }
}
