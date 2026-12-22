namespace SharpCSO.Tests.Files;

using SharpCSO.Files;

public sealed class RandomAccessStreamContractTests : CsoStreamContractTests
{
    protected override bool ExpectsSeek => true;

    protected override Task<CsoStream> OpenStreamAsync(CsoFile cso, bool leaveOpen)
        => cso.OpenRandomAccessStreamAsync(leaveOpen, Ct);
}
