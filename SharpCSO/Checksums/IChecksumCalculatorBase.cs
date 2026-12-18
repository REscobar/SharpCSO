// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums;

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection.Metadata;
using System.Text;
using System.Threading.Channels;
using SharpCSO.Decompression;
using SharpCSO.Input;

internal interface IChecksumCalculatorBase
{
    Task<ChecksumSummary> CalculateChecksumAsync(ChecksumOptions options, CancellationToken cancellationToken);
}
