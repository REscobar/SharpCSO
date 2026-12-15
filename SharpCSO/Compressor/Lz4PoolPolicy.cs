// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compressor;

using ManagedCompressions.Lz4;
using Microsoft.Extensions.ObjectPool;

internal sealed class Lz4PoolPolicy : PooledObjectPolicy<Lz4Compressor>
{
    private readonly int level;

    public Lz4PoolPolicy(int level)
    {
        this.level = level;
    }

    /// <inheritdoc/>
    public override Lz4Compressor Create()
    {
        var compressor = new Lz4Compressor(this.level);
        return compressor;
    }

    /// <inheritdoc/>
    public override bool Return(Lz4Compressor obj)
    {
        return true;
    }
}
