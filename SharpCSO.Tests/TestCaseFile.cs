namespace SharpCSO.Tests;

public partial class IsoDecompressorTests
{
    public record TestCaseFile(Dictionary<string, string> Hashes, Dictionary<string, string> Files, int Blocks);
}

