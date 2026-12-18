namespace SharpCSO.Tests.Compression;

public sealed class IsoCompressorAlignmentTests : CompressorTestBase
{
    [Theory]
    [InlineData(2147483648L, 1)]
    [InlineData(4294967296L, 2)]
    public async Task AlignedImage_BlocksAreAddressableAndDecode(long declaredLength, int expectedAlign)
    {
        var iso = TestIso.Patterned(24);                           // 3 default-sized blocks (16 KiB) of a huge declared image

        var (_, output) = await RunAsync(new PartialInput(declaredLength, iso));
        var cso = new ParsedCso(output);

        Assert.Equal(expectedAlign, cso.Align);
        for (int b = 0; b < 2; b++)                                // block 2's end is the unwritten index[3]
            ParsedCso.Same(iso.AsSpan(b * 16384, 16384), cso.Decode(b), $"block {b}");
    }

    [Fact] // GAP: the index region is not padded, so for align >= 3 the first block can start between two addressable offsets.
    public async Task FirstBlock_IsAddressable_WhenTheIndexEndsOffTheAlignmentGrid()
    {
        var iso = TestIso.Patterned(24);

        // 2^33 bytes: align 3 (8-byte granularity); 24 + 4 * (524288 + 1) = 2,097,180, which is not a multiple of 8.
        var (_, output) = await RunAsync(new PartialInput(1L << 33, iso));
        var cso = new ParsedCso(output);

        Assert.Equal(3, cso.Align);
        Assert.True(cso.OffsetOf(0) >= 24 + (4L * (cso.BlockCount + 1)), "The first block is addressed inside the index.");
        ParsedCso.Same(iso.AsSpan(0, 16384), cso.Decode(0), "block 0");
    }
}

