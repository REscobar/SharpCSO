namespace SharpCSO.Tests.Files;

using SharpCSO.Files;

public sealed class ForwardOnlyStreamContractTests : CsoStreamContractTests
{
    protected override bool ExpectsSeek => false;

    protected override Task<CsoStream> OpenStreamAsync(CsoFile cso, bool leaveOpen)
        => cso.OpenForwardOnlyStream(workerCount: 2, leaveOpen, Ct);
}
