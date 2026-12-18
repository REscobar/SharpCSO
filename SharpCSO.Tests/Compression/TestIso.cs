namespace SharpCSO.Tests.Compression;

internal static class TestIso
{
    /// <summary>Compressible; every sector starts with its own number.</summary>
    public static byte[] Patterned(int sectors)
    {
        var iso = new byte[sectors * 2048];
        for (int s = 0; s < sectors; s++)
        {
            var sector = iso.AsSpan(s * 2048, 2048);
            for (int i = 0; i < sector.Length; i++) sector[i] = (byte)(s + (i / 64));
            BitConverter.TryWriteBytes(sector, s);
        }
        return iso;
    }

    public static byte[] Incompressible(int sectors, int seed = 3)
    {
        var iso = new byte[sectors * 2048];
        new Random(seed).NextBytes(iso);
        return iso;
    }

    /// <summary>Every third sector is random, so both stored and compressed blocks occur.</summary>
    public static byte[] Mixed(int sectors, int seed = 7)
    {
        var iso = Patterned(sectors);
        var rng = new Random(seed);
        for (int s = 0; s < sectors; s += 3) rng.NextBytes(iso.AsSpan(s * 2048, 2048));
        return iso;
    }
}
