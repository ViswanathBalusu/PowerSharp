// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.IO;
using System.Runtime;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.Export.Svg;

namespace PowerSharp.Benchmarks.Svg;

/// <summary>The time, size and allocations of an export: of one slide after warm-up, and of the whole deck one slide after the other.</summary>
/// <param name="Slide">The time of one slide.</param>
/// <param name="SlideBytes">The size of that slide.</param>
/// <param name="Deck">The time of the deck.</param>
/// <param name="DeckBytes">The size of all its pages.</param>
/// <param name="SlideAllocated">The bytes that the export of the slide allocates.</param>
/// <param name="DeckAllocated">The bytes that the export of the deck allocates.</param>
public readonly record struct PageExportResult(TimeSpan Slide, long SlideBytes, TimeSpan Deck, long DeckBytes, long SlideAllocated, long DeckAllocated);

/// <summary>The SVG export of the 50-slide reference deck (T29.17.01, NFR-SVG-001 to NFR-SVG-003).</summary>
public static class SvgExportBenchmarks
{
    // More than the 30 calls after which the runtime compiles a method again.
    private const int WarmUps = 40;

    // The median of these is the time of the slide.
    private const int MeasuredExports = 9;

    // More than two exports of one slide allocate.
    private const long NoCollectionBytes = 128L * 1024 * 1024;

    /// <summary>Measures the export.</summary>
    /// <param name="slides">The slides of the deck.</param>
    /// <param name="warmUps">The exports before the first measured one.</param>
    /// <returns>The times and sizes.</returns>
    public static PageExportResult Run(int slides = 50, int warmUps = WarmUps)
    {
        return Measure(static (slide, output) => _ = slide.SaveAsSvg(output), slides, warmUps);
    }

    internal static PageExportResult Measure(Action<Slide, Stream> export, int slides, int warmUps)
    {
        using Presentation presentation = BenchmarkDeck.Create(slides, seed: 1);
        using var output = new MemoryStream();

        // The budgets hold after warm-up (NFR-SVG-001, NFR-SVG-004). One export does not warm up: the runtime compiles a method again in its fast form only after 30 calls, on a thread
        // that starts later.
        for (int i = 0; i < warmUps; i++)
        {
            output.SetLength(0);
            export(presentation.Slides[0], output);
        }

        long start;
        var times = new TimeSpan[MeasuredExports];
        for (int i = 0; i < times.Length; i++)
        {
            output.SetLength(0);
            start = Stopwatch.GetTimestamp();
            export(presentation.Slides[0], output);
            times[i] = Stopwatch.GetElapsedTime(start);
        }

        Array.Sort(times);
        TimeSpan slideTime = times[times.Length / 2];
        long slideBytes = output.Length;

        long bytes = 0;
        start = Stopwatch.GetTimestamp();
        foreach (Slide slide in presentation.Slides)
        {
            output.SetLength(0);
            export(slide, output);
            bytes += output.Length;
        }

        TimeSpan deckTime = Stopwatch.GetElapsedTime(start);

        long slideAllocated = MeasureAllocations(export, presentation.Slides[0], output);
        long deckAllocated = 0;
        foreach (Slide slide in presentation.Slides)
        {
            deckAllocated += MeasureAllocations(export, slide, output);
        }

        return new PageExportResult(slideTime, slideBytes, deckTime, bytes, slideAllocated, deckAllocated);
    }

    // The nightly gate compares this number, so it must be the same in every run. The export runs on this thread only; the count of the whole process is not usable, because it jumps by
    // hundreds of megabytes in some runs of the server garbage collector. A collection would add to the count of the thread and may empty the shared array pool, so there is none, and the
    // first export of the slide fills the pool.
    private static long MeasureAllocations(Action<Slide, Stream> export, Slide slide, MemoryStream output)
    {
        bool isWithoutCollections = GC.TryStartNoGCRegion(NoCollectionBytes);
        try
        {
            output.SetLength(0);
            export(slide, output);
            output.SetLength(0);
            long before = GC.GetAllocatedBytesForCurrentThread();
            export(slide, output);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        finally
        {
            if (isWithoutCollections && GCSettings.LatencyMode == GCLatencyMode.NoGCRegion)
            {
                GC.EndNoGCRegion();
            }
        }
    }
}
