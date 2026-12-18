// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Checksums;

using System.Diagnostics;
using SharpCSO.Compression;
using SharpCSO.Decompression;
using SharpCSO.Input;
using static SharpCSO.Constants;

/// <summary>
/// Provides access to calculate checksum data.
/// </summary>
public class Checksum
{
    /// <summary>
    /// Computes the checksum of the provided input optionally reporting the progress.
    /// </summary>
    /// <param name="input">The <see cref="Stream"/> to calculate the checksum of.</param>
    /// <param name="options">The <see cref="ChecksumOptions"/> containing the options and checksum algorithms to calculate.</param>
    /// <param name="progress">Optional progress report.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A dictionary containing an entry for each of the algorithms used.</returns>
    public static async Task<ChecksumSummary> ComputeChecksumAsync(IInput input, ChecksumOptions options, IProgress<ChecksumProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        if (options.Checksums.Count < 1)
        {
            throw new ArgumentException("At least one checksum algorithm is required.", nameof(options));
        }

        if (options.WorkerCount < 1)
        {
            throw new ArgumentException($"Worker count {options.WorkerCount} must be at least one or higher", nameof(options));
        }

        var stopwatch = Stopwatch.StartNew();

        using var exCancellation = new CancellationTokenSource();
        using var lct = CancellationTokenSource.CreateLinkedTokenSource(exCancellation.Token, cancellationToken);
        try
        {
            IChecksumCalculatorBase checksumCalculator = options.Checksums.Count == 1
                ? new ChecksumCalculator(input, stopwatch, progress)
                : options.WorkerCount > 1
                    ? new ParallelChecksumCalculator(input, stopwatch, progress)
                    : new SerialChecksumCalculator(input, stopwatch, progress);

            return await checksumCalculator.CalculateChecksumAsync(options, lct.Token).ConfigureAwait(false);
        }
        catch
        {
            exCancellation.Cancel();
            throw;
        }
    }
}
