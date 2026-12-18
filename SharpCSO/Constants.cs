// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO;

internal class Constants
{
    internal const uint CisoMagic = 0x4F534943; // "CISO"
    internal const uint ZisoMagic = 0x4F53495A; // ZISO
    internal const uint NotCompressedFlag = 0x80000000;
    internal const uint OffsetMask = 0x7FFFFFFF;
    internal const int MaxBlockSize = 1 << 24;
    internal const int IsoSectorSize = 2048;
}
