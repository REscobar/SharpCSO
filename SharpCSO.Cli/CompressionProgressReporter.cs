// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Cli;

using System.Diagnostics;
using System.Threading;
using SharpCSO.Compression;

internal sealed class CompressionProgressReporter
{
    private readonly string prefix;
    private readonly MyProgress<CompressionProgress> progress = new();
    private CompressionProgress? latest;

    public CompressionProgressReporter(string inputName)
    {
        this.prefix = inputName.Length <= 35 ? inputName : "..." + inputName[^35..];
        this.progress.ProgressChanged += (_, p) => this.PrintProgress(p);
    }

    /// <summary>
    /// Gets the <see cref="IProgress{T}" /> used to report progress.
    /// </summary>
    public IProgress<CompressionProgress> Progress { get => this.progress; }

    /// <summary>
    /// Stops the timer, waits for any in-flight tick, then prints the final line.
    /// </summary>
    /// <param name="summary">Final summary.</param>
    /// <returns>A task to observe the operation completion.</returns>
    public async ValueTask CompleteAsync(Func<CompressionProgress, string> summary)
    {
        var p = this.latest;
        if (p != null)
        {
            int width = Console.IsErrorRedirected ? 0 : Math.Max(0, Console.WindowWidth - 1);
            Console.Error.WriteLine($"\r{this.prefix,38}: {summary(p)}".PadRight(width));
        }
    }

    private void PrintProgress(CompressionProgress p)
    {
        this.latest = p;
        if (p == null)
        {
            return;
        }

        double mbps = p.BytesPerSecond / 1024.0 / 1024.0;
#if DEBUG
        Console.SetCursorPosition(0, 0);
        Console.Error.WriteLine($"\r{p.Percent:F2}% ({p.BytesProcessed:N0}/{p.TotalBytes:N0}) ({p.BlocksPerSecond:F2} Blocks/s) Ratio: {p.Ratio:F1}% Avg: {mbps:F2} MB/s, RawRatio: {p.RawRatio:F2}%  ");
#endif
        Console.Error.Write($"\r{this.prefix,38}: {p.Percent,3:0}%, ratio={p.Ratio,3:0}%, speed={mbps:F2} MB/s  ");
    }

    private class MyProgress<T> : IProgress<T>
    {
        public delegate void ProgressChangedEventHandler(object sender, T progress);

        public event ProgressChangedEventHandler? ProgressChanged;

        public void Report(T value)
        {
            this.ProgressChanged?.Invoke(this, value);
        }
    }
}
