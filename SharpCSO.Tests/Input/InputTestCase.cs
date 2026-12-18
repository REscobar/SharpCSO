namespace SharpCSO.Tests.Input;

public sealed record InputTestCase(string Name, string InputPath, string ReferencePath, Dictionary<string, string> Hashes)
{
    public long ReferenceLength => new FileInfo(ReferencePath).Length;
    public long InputLength => new FileInfo(InputPath).Length;
    public override string ToString() => Name;
}
