namespace SharpCSO.Tests.Files;

internal sealed record CsoImage(byte[] File, byte[] Iso, uint[] Index, string Magic, int BlockSize, byte Align)
{
    public int BlockCount => Index.Length - 1;
}
