// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Benchmarks.Raster;

/// <summary>Measures the export of a deck to PNG files of 1920 × 1080 pixels with four threads against NFR-RAS-007 (T25.16.05).</summary>
public static class DeckThroughputBenchmarks
{
    /// <summary>The slides of the benchmark deck.</summary>
    public const int SlideCount = 100;

    /// <summary>The time budget of the deck in milliseconds.</summary>
    public const double BudgetMilliseconds = 3000.0;

    /// <summary>The threads that build and draw pages.</summary>
    public const int Threads = 4;

    /// <summary>Exports a generated deck once and reports the times.</summary>
    /// <param name="slideCount">The number of slides; a smaller one than <see cref="SlideCount"/> only shows that the benchmark runs.</param>
    /// <param name="seed">The seed of the deck.</param>
    /// <param name="width">The width of the images; the height follows the 16:9 slide. A smaller one only shows that the benchmark runs.</param>
    /// <returns>The times of the export.</returns>
    public static DeckThroughputResult Measure(int slideCount = SlideCount, int seed = 1, int width = 1920)
    {
        using Presentation presentation = BenchmarkDeck.Create(slideCount, seed);

        // The spans of one page: the export span holds the render span, and what is left of it is the building of the scene.
        object gate = new();
        TimeSpan export = TimeSpan.Zero;
        TimeSpan raster = TimeSpan.Zero;

        // A listener hears every span of the process, so the export gets a trace of its own: other tests may render at the same time.
        using Activity trace = new Activity(nameof(DeckThroughputBenchmarks)).SetIdFormat(ActivityIdFormat.W3C).Start();
        ActivityTraceId traceId = trace.TraceId;
        using var listener = new ActivityListener
        {
            ShouldListenTo = static source => source.Name == PowerSharpTelemetry.SourceName,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity =>
            {
                if (activity.TraceId != traceId)
                {
                    return;
                }

                lock (gate)
                {
                    if (activity.OperationName == PowerSharpTelemetry.SpanNames.ExportPage)
                    {
                        export += activity.Duration;
                    }
                    else if (activity.OperationName == PowerSharpTelemetry.SpanNames.RenderPage)
                    {
                        raster += activity.Duration;
                    }
                }
            },
        };
        ActivitySource.AddActivityListener(listener);

        var files = new List<MemoryStream>(slideCount);
        var watch = Stopwatch.StartNew();
        presentation.SaveAsImages(
            _ =>
            {
                var stream = new MemoryStream();
                files.Add(stream);
                return stream;
            },
            new RasterOptions { Format = RasterFormat.Png, Width = width, Height = width * 9 / 16 },
            new RenderOptions { MaxDegreeOfParallelism = Threads });
        watch.Stop();

        long bytes = 0;
        foreach (MemoryStream file in files)
        {
            bytes += file.Length;
        }

        return new DeckThroughputResult(files.Count, watch.Elapsed, export - raster, raster, bytes);
    }
}
