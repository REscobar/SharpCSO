// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

using System;

public sealed class ZisoInputFormat : IInputFormat
{
    /// <inheritdoc/>
    public string Name => "ZISO";

    /// <inheritdoc/>
    public int HeaderSize => 4;

    /// <inheritdoc/>
    public bool IsMatch(ReadOnlySpan<byte> header) => header.StartsWith("ZISO"u8);

    /// <inheritdoc/>
    public async Task<bool> CanOpenAsync(IInputSource source, CancellationToken ct)
    {
        return (await source.GetLengthAsync(ct).ConfigureAwait(false)) != null;
    }

    /// <inheritdoc/>
    public async ValueTask<IInput> OpenAsync(IInputSource source, CancellationToken ct)
    {
        var stream = await source.OpenReadAsync(ct).ConfigureAwait(false);
        var length = await source.GetLengthAsync(ct).ConfigureAwait(false) ?? throw new NotSupportedException("Input requires length");
        try
        {
            return await CsoZsoInput.CreateAsync(stream, length, false, ct).ConfigureAwait(false);
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}