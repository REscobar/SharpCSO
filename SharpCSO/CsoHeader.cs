// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO;

using System.Runtime.InteropServices;

/// <summary>
/// Represents a CSO/ZSO header.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct CsoHeader
{
    /// <summary>"CISO" (0x4F534943 LE) or "ZISO" (0x4F53495A LE).</summary>
    public uint Magic;

    /// <summary>This header size, always 24 (0x18).</summary>
    public uint HeaderSize;

    /// <summary>Uncompressed disc size in bytes.</summary>
    public ulong TotalBytes;

    /// <summary>Size of each uncompressed block, must be a factor of 2048.</summary>
    public uint BlockSize;

    /// <summary>Format version, must be 1.</summary>
    public byte Version;

    /// <summary>Compressed block address shift.</summary>
    public byte Align;

    /// <summary>Reserved.</summary>
    public ushort Reserved;
}
