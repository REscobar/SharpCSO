// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using SharpCSO.Input;

internal class SerialChecksumCalculator : IChecksumCalculatorBase
{
    private const int BlockSize = 131072;
    private static readonly TimeSpan ReportInterval = TimeSpan.FromMilliseconds(100);
    private readonly IInput input;
    private readonly Stopwatch stopwatch;
    private readonly IProgress<ChecksumProgress>? progress;
    private readonly ulong inputLength;
    private readonly int sectorCount;
    private TimeSpan lastReport = TimeSpan.Zero;
    private ulong bytesProcessed = 0;
    private int blocksProcessed = 0;

    public SerialChecksumCalculator(IInput input, Stopwatch stopwatch, IProgress<ChecksumProgress>? progress)
    {
        this.input = input;
        this.stopwatch = stopwatch;
        this.progress = progress;
        this.inputLength = (ulong)input.Info.UncompressedLength;
        this.sectorCount = Convert.ToInt32(Math.Ceiling((double)input.Info.UncompressedLength / BlockSize));
    }

    public async Task<ChecksumSummary> CalculateChecksumAsync(ChecksumOptions options, CancellationToken cancellationToken)
    {
        var blockReader = await this.input.GetChannelReaderAsync(new InputOptions { BlockSize = BlockSize, WorkerCount = options.WorkerCount, RequestedCapacity = options.WorkerCount * 4 }, cancellationToken).ConfigureAwait(false);
        var algorithms = options.Checksums.ToDictionary(k => k.Key, v => v.Value.Create());

        try
        {
            while (await blockReader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
            {
                while (blockReader.TryRead(out var item))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        var lengthToWrite = unchecked((int)Math.Min((ulong)item.Length, this.inputLength - this.bytesProcessed));
#pragma warning disable CC009 // Loop should check for cancellation
                        foreach (var alg in algorithms)
                        {
                            alg.Value.Append(item.SectorData.Memory.Span.Slice(0, lengthToWrite));
                        }
#pragma warning restore CC009 // Loop should check for cancellation

                        this.bytesProcessed += (ulong)lengthToWrite;
                        this.blocksProcessed++;
                        if (this.progress is not null && this.stopwatch.Elapsed - this.lastReport >= ReportInterval)
                        {
                            this.lastReport = this.stopwatch.Elapsed;
                            this.progress.Report(new ChecksumProgress(this.bytesProcessed, this.inputLength, this.blocksProcessed, this.sectorCount, this.lastReport));
                        }
                    }
                    finally
                    {
                        item.Dispose();
                    }
                }
            }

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
            foreach (var alg in algorithms)
            {
                alg.Value.Dispose();
            }
        }
    }
}
