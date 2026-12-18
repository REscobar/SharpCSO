namespace SharpCSO.Tests.Compression;

internal sealed class Recorder<T> : IProgress<T>
{
    private readonly List<T> items = [];
    public IReadOnlyList<T> Items { get { lock (items) return items.ToArray(); } }
    public void Report(T value) { lock (items) items.Add(value); }
}
