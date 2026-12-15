// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

using System;
using System.Collections.Generic;
using System.Text;

internal class TempFileProvider : ITempFileProvider
{
    public ValueTask<ITempFile> GetTempFileAsync()
    {
        return ValueTask.FromResult<ITempFile>(new TempFile());
    }
}
