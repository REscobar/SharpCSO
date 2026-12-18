namespace SharpCSO.Tests.Input;

using SharpCSO.Input;
using SharpCSO.Tests;

public sealed class CisoInputFormatTests : InputFormatContractTests
{
    protected override IInputFormat CreateFormat() => new CisoInputFormat();
    protected override byte[] ValidHeader => Pad("CISO"u8, CreateFormat().HeaderSize);
    protected override IReadOnlyList<InputTestCase> Cases { get; } = TestData.Valid("cso");
    protected override IReadOnlyList<string> CorruptInputs { get; } = TestData.Corrupt("cso");
    protected override IInputSource? UnsupportedSource => new UnknownLengthFakeSource(ValidHeader);

    internal static byte[] Pad(ReadOnlySpan<byte> magic, int size)
    {
        var header = new byte[size];
        magic.CopyTo(header);
        return header;
    }

    [Fact]
    public void IsMatch_ZisoMagic_ReturnsFalse() // formats must not claim each other's files
        => Assert.False(CreateFormat().IsMatch(Pad("ZISO"u8, CreateFormat().HeaderSize)));
}
