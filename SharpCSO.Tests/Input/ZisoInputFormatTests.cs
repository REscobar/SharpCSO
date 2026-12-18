namespace SharpCSO.Tests.Input;

using SharpCSO.Input;
using SharpCSO.Tests;

public sealed class ZisoInputFormatTests : InputFormatContractTests
{
    protected override IInputFormat CreateFormat() => new ZisoInputFormat();
    protected override byte[] ValidHeader => CisoInputFormatTests.Pad("ZISO"u8, CreateFormat().HeaderSize);
    protected override IReadOnlyList<InputTestCase> Cases { get; } = TestData.Valid("zso");
    protected override IReadOnlyList<string> CorruptInputs { get; } = TestData.Corrupt("zso");
    protected override IInputSource? UnsupportedSource => new UnknownLengthFakeSource(ValidHeader);

    [Fact]
    public void IsMatch_CisoMagic_ReturnsFalse()
        => Assert.False(CreateFormat().IsMatch(CisoInputFormatTests.Pad("CISO"u8, CreateFormat().HeaderSize)));
}
