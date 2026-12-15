// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Compression;

internal readonly record struct StreamedInputBlock(int Index, byte[] Data, int DataLength, long BytesProcessed);
