namespace SharpCSO.Tests.Files;

internal static class IsoContent
{
    /// <summary>Every sector starts with its own number. A third are incompressible, so both block kinds occur.</summary>
    public static byte[] Make(int sectors, int seed = 7)
    {
        var iso = new byte[sectors * 2048];
        var rng = new Random(seed);

        for (int s = 0; s < sectors; s++)
        {
            var sector = iso.AsSpan(s * 2048, 2048);
            if (s % 3 == 0) rng.NextBytes(sector);
            else for (int i = 0; i < sector.Length; i++) sector[i] = (byte)(s + (i / 64));

            BitConverter.TryWriteBytes(sector, s);
        }

        return iso;
    }
}
