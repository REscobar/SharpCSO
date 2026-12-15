// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.SharpZipLib.Compressor;

using ICSharpCode.SharpZipLib.Zip.Compression;
using Microsoft.Extensions.ObjectPool;

internal sealed class DeflaterPolicy : PooledObjectPolicy<Deflater>
{
    private readonly int level;
    private readonly DeflateStrategy strategy;

    public DeflaterPolicy(int level, DeflateStrategy strategy)
    {
        this.level = level;
        this.strategy = strategy;
    }

    /// <inheritdoc/>
    public override Deflater Create()
    {
        var deflater = new Deflater(this.level, noZlibHeaderOrFooter: true);
        deflater.SetStrategy(this.strategy);
        return deflater;
    }

    /// <inheritdoc/>
    public override bool Return(Deflater obj)
    {
        // Reset on return so a pooled instance doesn't keep a reference
        // to the last input block's byte[] via SetInput.
        obj.Reset();
        return true;
    }
}
