// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.Export.Pdf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Benchmarks.Cancellation;

/// <summary>The time from <c>Cancel()</c> to the exception, over the runs that were cancelled.</summary>
/// <param name="Operation">What was cancelled.</param>
/// <param name="Cancelled">The runs that ended with the exception.</param>
/// <param name="Finished">The runs that ended before the request.</param>
/// <param name="P99Milliseconds">The 99th percentile of the latency.</param>
/// <param name="MaxMilliseconds">The longest latency.</param>
public readonly record struct CancellationLatency(string Operation, int Cancelled, int Finished, double P99Milliseconds, double MaxMilliseconds)
{
    /// <summary>Gets a value indicating whether the 99th percentile keeps NFR-DIA-003.</summary>
    public bool WithinBudget => P99Milliseconds < CancellationLatencyBenchmarks.BudgetMilliseconds;
}

/// <summary>
/// T05.14.03: cancels the load of a large package, the render of a 4K page and the PDF export of 200 pages at random times and reports the 99th
/// percentile of the latency (NFR-DIA-003: under 100 ms). The times are drawn from a fixed seed over the duration of an undisturbed run.
/// </summary>
public static class CancellationLatencyBenchmarks
{
    /// <summary>The budget of the 99th percentile, in milliseconds.</summary>
    public const double BudgetMilliseconds = 100;

    // A run that ends before its request measures nothing and is repeated, so many times for each run at most.
    private const int MaxFinishedPerRun = 10;

    /// <summary>Measures the three operations.</summary>
    /// <param name="runs">The cancelled runs of each.</param>
    /// <param name="packageBytes">The size of the media of the package that is loaded.</param>
    /// <param name="pages">The pages of the PDF export.</param>
    /// <returns>The three results.</returns>
    public static IReadOnlyList<CancellationLatency> Measure(int runs = 200, int packageBytes = 500 * 1024 * 1024, int pages = 200)
    {
        var results = new List<CancellationLatency>(3);
        byte[] package = Package(packageBytes);
        results.Add(Measure("load", runs, token =>
        {
            using var stream = new MemoryStream(package);
            using Presentation presentation = Presentation.LoadAsync(stream, new LoadOptions(), token).AsTask().GetAwaiter().GetResult();
        }));

        using (Presentation typical = BenchmarkDeck.Create(1, seed: 1))
        {
            results.Add(Measure("render-4k", runs, token =>
            {
                using RenderedImage image = typical.Slides[0].RenderToImage(new RasterOptions { Width = 3840, Height = 2160 }, cancellationToken: token);
            }));
        }

        using Presentation deck = BenchmarkDeck.Create(pages, seed: 1);
        results.Add(Measure("export-pdf", runs, token => _ = deck.SaveAsPdf(Stream.Null, null, token)));
        return results;
    }

    private static CancellationLatency Measure(string name, int runs, Action<CancellationToken> operation)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(runs, 1);
        operation(CancellationToken.None);
        long start = Stopwatch.GetTimestamp();
        operation(CancellationToken.None);
        double duration = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        var random = new Random(1);
        var latencies = new List<double>(runs);
        int finished = 0;
        while (latencies.Count < runs && finished < runs * MaxFinishedPerRun)
        {
            using var source = new CancellationTokenSource();
            long requested = 0;
            var delay = TimeSpan.FromMilliseconds(random.NextDouble() * duration);

            // A thread of its own, so that a busy thread pool does not decide when the request comes.
            var canceller = new Thread(() =>
            {
                Thread.Sleep(delay);
                Volatile.Write(ref requested, Stopwatch.GetTimestamp());
                source.Cancel();
            });
            canceller.Start();
            start = Stopwatch.GetTimestamp();
            try
            {
                operation(source.Token);
                finished++;

                // The code gets faster while it is compiled again, and then most requests of the first duration come too late.
                duration += (Stopwatch.GetElapsedTime(start).TotalMilliseconds - duration) / 4;
            }
            catch (OperationCanceledException)
            {
                latencies.Add(Stopwatch.GetElapsedTime(Volatile.Read(ref requested)).TotalMilliseconds);
            }

            canceller.Join();
        }

        latencies.Sort();
        return latencies.Count == 0
            ? new CancellationLatency(name, 0, finished, double.PositiveInfinity, double.PositiveInfinity)
            : new CancellationLatency(name, latencies.Count, finished, latencies[(int)Math.Ceiling(latencies.Count * 0.99) - 1], latencies[^1]);
    }

    // One slide with a video of bytes that do not compress.
    private static byte[] Package(int bytes)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        byte[] media = new byte[bytes];
        new Random(1).NextBytes(media);
        byte[] header = new byte[] { 0, 0, 0, 24, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'m', (byte)'p', (byte)'4', (byte)'2' };
        header.CopyTo(media, 0);
        _ = slide.Shapes.Shapes.AddVideo(
            new MemoryStream(media), new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(400), Length.FromPoints(225)), "video/mp4");
        using var file = new MemoryStream();
        presentation.Save(file, DocumentFormat.Pptx);
        return file.ToArray();
    }
}
