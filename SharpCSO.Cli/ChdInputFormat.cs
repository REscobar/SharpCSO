namespace SharpCSO.Cli;

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Channels;
using CHDSharp;
using SharpCSO.Input;

internal class ChdInputFormat : IInputFormat
{
    public string Name => "Mame CHD";

    public int HeaderSize => 8;

    public Task<bool> CanOpenAsync(IInputSource source, CancellationToken ct)
    {
        return Task.FromResult(source.TryGetPath(out var _));
    }

    public bool IsMatch(ReadOnlySpan<byte> header) => header.StartsWith("MComprHD"u8);

    public async ValueTask<IInput> OpenAsync(IInputSource source, CancellationToken ct)
    {
        if (source.TryGetPath(out var path))
        {
            return await ChdInput.CreateAsync(path, ct);
        }

        throw new ArgumentException(nameof(source));
    }
}
