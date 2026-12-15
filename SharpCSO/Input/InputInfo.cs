// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

public sealed record InputInfo(string Format, bool IsCompressed, long CompressedLength, long UncompressedLength);
