namespace SharpCSO.Tests.Checksums;

using SharpCSO.Checksums;

internal sealed class CancelOnFirstReportProgress(CancellationTokenSource cts) : IProgress<ChecksumProgress>
{
    private int reported;

    public bool FirstReportWasFinal { get; private set; }

    public void Report(ChecksumProgress value)
    {
        if (Interlocked.Increment(ref reported) != 1) return;

        FirstReportWasFinal = value.TotalBlocks > 0 && value.BlocksProcessed >= value.TotalBlocks;
        cts.Cancel();
    }
}