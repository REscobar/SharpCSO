using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Channels;
using SharpCSO.Input;

namespace SharpCSO.Playground;

internal class ZipFileInput : IInput
{
    public InputInfo Info => throw new NotImplementedException();

    public void Dispose()
    {
        throw new NotImplementedException();
    }

    public ValueTask DisposeAsync()
    {
        throw new NotImplementedException();
    }

    public Task<ChannelReader<StreamedInputData>> GetChannelReaderAsync(InputOptions options, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }
}
