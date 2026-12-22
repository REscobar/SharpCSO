// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums;

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Channels;
using SharpCSO.Input;

internal class ParallelChecksumCalculator : IChecksumCalculatorBase
{
    private const int BlockSize = 131072;
    private static readonly TimeSpan ReportInterval = TimeSpan.FromMilliseconds(100);
    private readonly int queueDepth;
    private readonly IInput input;
    private readonly Stopwatch stopwatch;
    private readonly IProgress<ChecksumProgress>? progress;
    private readonly ulong inputLength;
    private readonly int sectorCount;
    private ulong bytesProcessed = 0;
    private int blocksProcessed = 0;

    public ParallelChecksumCalculator(IInput input, Stopwatch stopwatch, IProgress<ChecksumProgress>? progress, int queueDepth = 32)
    {
        this.input = input;
        this.stopwatch = stopwatch;
        this.progress = progress;
        this.queueDepth = queueDepth;
        this.inputLength = (ulong)input.Info.UncompressedLength;
        this.sectorCount = Convert.ToInt32(Math.Ceiling((double)input.Info.UncompressedLength / BlockSize));
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CC009:Loop should check for cancellation", Justification = "Small loop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2016:Forward the 'CancellationToken' parameter to methods", Justification = "By design.")]
    public async Task<ChecksumSummary> CalculateChecksumAsync(ChecksumOptions options, CancellationToken cancellationToken)
    {
        var blockReader = await this.input.GetChannelReaderAsync(new InputOptions { BlockSize = BlockSize, WorkerCount = options.WorkerCount, RequestedCapacity = options.WorkerCount * 4 }, cancellationToken).ConfigureAwait(false);
        var algorithmsDict = options.Checksums.ToDictionary(k => k.Key, v => v.Value.Create());
        var channels = new Channel<Chunk>[algorithmsDict.Count];
        var workers = new Task[algorithmsDict.Count];
        var lastReport = TimeSpan.Zero;

        var algorithms = algorithmsDict.ToArray();
        try
        {
            for (int i = 0; i < algorithms.Length; i++)
            {
                var channel = Channel.CreateBounded<Chunk>(new BoundedChannelOptions(this.queueDepth)
                {
                    SingleReader = true,
                    SingleWriter = true,
                    FullMode = BoundedChannelFullMode.Wait,
                });
                channels[i] = channel;

                var algorithm = algorithms[i].Value;
                workers[i] = Task.Run(async () =>
                {
                    while (await channel.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        while (channel.Reader.TryRead(out var chunk))
                        {
                            algorithm.Append(chunk.Data.SectorData.Memory.Span.Slice(0, chunk.Length));
                            Release(chunk);
                        }
                    }
                });
            }

            await foreach (var item in blockReader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var lengthToWrite = unchecked((int)Math.Min((ulong)item.Length, this.inputLength - this.bytesProcessed));
                var chunk = new Chunk(item, lengthToWrite, channels.Length);
                foreach (var channel in channels)
                {
                    await channel.Writer.WriteAsync(chunk, cancellationToken).ConfigureAwait(false);
                }

                this.bytesProcessed += (ulong)lengthToWrite;
                this.blocksProcessed++;
                if (this.progress is not null && this.stopwatch.Elapsed - lastReport >= ReportInterval)
                {
                    lastReport = this.stopwatch.Elapsed;
                    this.progress.Report(new ChecksumProgress(this.bytesProcessed, this.inputLength, this.blocksProcessed, this.sectorCount, lastReport));
                }
            }

            foreach (var channel in channels)
            {
                channel.Writer.TryComplete();
            }

            await Task.WhenAll(workers).ConfigureAwait(false);
            this.progress?.Report(new ChecksumProgress(this.bytesProcessed, this.inputLength, this.blocksProcessed, this.sectorCount, this.stopwatch.Elapsed));

            var hashes = algorithms.ToDictionary(k => k.Key, v => v.Value.ToString(options.FormatSpecifier, null)).AsReadOnly();

            return new ChecksumSummary
            {
                Results = hashes,
                TotalOperationDuration = this.stopwatch.Elapsed,
            };
        }
        finally
        {
            foreach (var item in algorithms)
            {
                item.Value.Dispose();
            }
        }
    }

    private static void Release(Chunk chunk)
    {
        if (Interlocked.Decrement(ref chunk.Refs) == 0)
        {
            chunk.Data.Dispose();
        }
    }

    private sealed class Chunk(StreamedInputData data, int length, int refs)
    {
        [System.Diagnostics.CodeAnalysis.SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1401:Fields should be private", Justification = "Perf")]
        public readonly int Length = length;

        [System.Diagnostics.CodeAnalysis.SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1401:Fields should be private", Justification = "Perf")]
        public int Refs = refs;

        public StreamedInputData Data { get; } = data;
    }
}