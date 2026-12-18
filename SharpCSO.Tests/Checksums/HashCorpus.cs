namespace SharpCSO.Tests.Checksums;

using SharpCSO.Tests;
using SharpCSO.Tests.Input;

public static class HashCorpus
{
    public static IReadOnlyList<InputTestCase> All() =>
        [.. TestData.Valid("cso"), .. TestData.Valid("zso"), .. TestData.Valid("chd"), .. TestData.References()];

    public static IReadOnlyList<InputTestCase> Compressed() =>
        [.. TestData.Valid("cso"), .. TestData.Valid("zso"), .. TestData.Valid("chd")];

    public static IReadOnlyList<string> CorruptInputs() =>
        [.. TestData.Corrupt("cso"), .. TestData.Corrupt("zso"), .. TestData.Corrupt("chd"), .. TestData.Corrupt("iso")];
}
