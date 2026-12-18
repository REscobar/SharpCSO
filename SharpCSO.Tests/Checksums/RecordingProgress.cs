namespace SharpCSO.Tests.Checksums;

using SharpCSO.Checksums;

internal sealed class RecordingProgress : IProgress<ChecksumProgress>
{
    private readonly List<ChecksumProgress> reports = [];

    public IReadOnlyList<ChecksumProgress> Reports { get { lock (reports) return reports.ToArray(); } }

    public void Report(ChecksumProgress value) { lock (reports) reports.Add(value); }
}
