// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO;

using System.Threading.Channels;

internal class ChannelUtilities
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CC009:Loop should check for cancellation", Justification = "Small loops")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2016:Forward the 'CancellationToken' parameter to methods", Justification = "By design.")]
    internal static ChannelReader<TOut> OrderedStage<TIn, TOut>(
        ChannelReader<TIn> input,
        Func<TIn, CancellationToken, ValueTask<TOut>> map,
        int workers,
        int capacity,
        CancellationToken ct)
    {
        var ins = new Channel<TIn>[workers];
        var outs = new Channel<TOut>[workers];
        var channelOptions = new BoundedChannelOptions(capacity)
        {
            SingleWriter = true,
            SingleReader = true,
            FullMode = BoundedChannelFullMode.Wait,
            AllowSynchronousContinuations = false,
        };

        for (int i = 0; i < workers; i++)
        {
            ins[i] = Channel.CreateBounded<TIn>(channelOptions);
            outs[i] = Channel.CreateBounded<TOut>(channelOptions);
        }

        var result = Channel.CreateBounded<TOut>(channelOptions);

        // Dispatcher: item k -> worker k % workers
        _ = Task.Run(
            async () =>
            {
                try
                {
                    ct.ThrowIfCancellationRequested();
                    long k = 0;
                    await foreach (var item in input.ReadAllAsync(ct).ConfigureAwait(false))
                    {
                        await ins[k++ % workers].Writer.WriteAsync(item, ct).ConfigureAwait(false);
                    }

                    foreach (var c in ins)
                    {
                        c.Writer.Complete();
                    }
                }
                catch (Exception ex)
                {
                    foreach (var c in ins)
                    {
                        c.Writer.Complete(ex);
                    }
                }
            });

        // Workers: each processes its own lane sequentially
        for (int w = 0; w < workers; w++)
        {
            int lane = w;
            _ = Task.Run(
                async () =>
                {
                    try
                    {
                        ct.ThrowIfCancellationRequested();
                        await foreach (var item in ins[lane].Reader.ReadAllAsync(ct).ConfigureAwait(false))
                        {
                            await outs[lane].Writer.WriteAsync(await map(item, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
                        }

                        outs[lane].Writer.Complete();
                    }
                    catch (Exception ex)
                    {
                        outs[lane].Writer.Complete(ex);
                    }
                });
        }

        // Merger: read lanes in the same round-robin order
        _ = Task.Run(
            async () =>
            {
                try
                {
                    ct.ThrowIfCancellationRequested();
                    long k = 0;
                    while (true)
                    {
                        var reader = outs[k++ % workers].Reader;

                        // false => this lane is finished, so item k doesn't exist => all done
                        if (!await reader.WaitToReadAsync(ct).ConfigureAwait(false))
                        {
                            break;
                        }

                        await result.Writer.WriteAsync(await reader.ReadAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
                    }

                    result.Writer.Complete();
                }
                catch (Exception ex)
                {
                    result.Writer.Complete(ex);
                }
            });

        return result.Reader;
    }
}
