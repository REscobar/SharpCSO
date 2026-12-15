// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Cli;

using System.Diagnostics;
using SharpCSO.Checksums;
using SharpCSO.Decompression;

internal sealed class ChecksumReporter
{
    private readonly string prefix;
    private readonly MyProgress<ChecksumProgress> progress = new();
    private ChecksumProgress? latest;

    public ChecksumReporter(string inputName)
    {
        this.prefix = inputName.Length <= 35 ? inputName : "..." + inputName[^35..];
        this.progress.ProgressChanged += (_, p) => this.PrintProgress(p);
    }

    public IProgress<ChecksumProgress> Progress { get => this.progress; }

    public async ValueTask CompleteAsync(Func<ChecksumProgress, string> summary)
    {
        var p = this.latest;
        if (p != null)
        {
            // pad so the final line fully overwrites the progress line
            int width = Console.IsErrorRedirected ? 0 : Math.Max(0, Console.WindowWidth - 1);
            Console.Error.WriteLine($"\r{this.prefix,38}: {summary(p)}".PadRight(width));
        }
    }

    private void PrintProgress(ChecksumProgress p)
    {
        this.latest = p;
        if (p == null)
        {
            return;
        }

        double mbps = p.BytesPerSecond / 1024.0 / 1024.0;
#if DEBUG
        double blocksps = p.BlocksPerSecond;
        Console.SetCursorPosition(0, 0);
        Console.Error.WriteLine($"\r{p.Percent:F2}% ({p.BytesProcessed:N0}/{p.TotalBytes:N0}) ({blocksps:F2} Blocks/s) Avg: {mbps:F2} MB/s  ");
#endif
        Console.Error.Write($"\r{this.prefix,38}: {p.Percent,3:0}%, speed={mbps:F2} MB/s  ");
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
