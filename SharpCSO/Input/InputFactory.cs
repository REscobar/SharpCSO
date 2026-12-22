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
        ArgumentNullException.ThrowIfNull(formats);

        this.formats = formats.ToList();

        if (this.formats.Contains(null!))
        {
            throw new ArgumentException("Formats must not contain null.", nameof(formats));
        }

        var invalid = this.formats.FirstOrDefault(f => f.HeaderSize <= 0);
        if (invalid is not null)
        {
            throw new ArgumentException($"Format '{invalid.Name}' must report a positive HeaderSize.", nameof(formats));
        }

        this.maxHeader = this.formats.Count == 0 ? 0 : this.formats.Max(f => f.HeaderSize);
    }

    /// <inheritdoc/>
    public async ValueTask<IInput> CreateAsync(IInputSource source, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        ct.ThrowIfCancellationRequested();

        if (this.maxHeader > 0)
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
            finally
            {
                ArrayPool<byte>.Shared.Return(header);
            }
        }

        // Plain ISO fallback
        var length = await source.GetLengthAsync(ct).ConfigureAwait(false) ?? throw new NotSupportedException("Plain ISO input requires a known length.");
        var stream = await source.OpenReadAsync(ct).ConfigureAwait(false);
        try
        {
            var streamInput = new StreamInput(stream, length);
            stream = null;
            return streamInput;
        }
        finally
        {
            if (stream != null)
            {
                await stream.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
