// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

using System;
using System.Buffers;
using System.Collections.Generic;

public sealed class InputFactory : IInputFactory
{
    private readonly IReadOnlyList<IInputFormat> formats;
    private readonly int maxHeader;

    public InputFactory(IEnumerable<IInputFormat> formats)
    {
        this.formats = formats.ToList();
        this.maxHeader = this.formats.Max(f => f.HeaderSize);
    }

    public async ValueTask<IInput> CreateAsync(IInputSource source, CancellationToken ct)
    {
        var header = ArrayPool<byte>.Shared.Rent(this.maxHeader);
        try
        {
            int read = await source.ReadHeaderAsync(header.AsMemory(0, this.maxHeader), ct).ConfigureAwait(false);

            foreach (var format in this.formats)
            {
                if (read < format.HeaderSize || !format.IsMatch(header.AsSpan(0, read)))
                {
                    continue;
                }

                if (!await format.CanOpenAsync(source, ct).ConfigureAwait(false))
                {
                    throw new NotSupportedException($"{format.Name} input is not supported for this source.");
                }

                var input = await format.OpenAsync(source, ct).ConfigureAwait(false);
                return input;
            }
        }
        finally { ArrayPool<byte>.Shared.Return(header); }

        // Plain ISO fallback
        var length = await source.GetLengthAsync(ct).ConfigureAwait(false) ?? throw new NotSupportedException("Plain ISO input requires a known length.");
        var stream = await source.OpenReadAsync(ct).ConfigureAwait(false);
        return new StreamInput(stream, length);
    }
}
