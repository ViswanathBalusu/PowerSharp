// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.IO;
using System.Runtime;
using System.Text;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.Export.Pdf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Security;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Benchmarks.Pdf;

/// <summary>The times, sizes and allocations of the PDF export. A time of an export after warm-up is the median of several.</summary>
/// <param name="Deck">The time of the 50-slide deck on one thread (NFR-PDF-001).</param>
/// <param name="DeckBytes">The size of its file.</param>
/// <param name="Sequential100">The time of the 100-slide deck with a degree of parallelism of 1 (NFR-PDF-004).</param>
/// <param name="Parallel100">The time of the same deck with a degree of parallelism of 4.</param>
/// <param name="Encrypted">The time of the 50-slide deck with AES-256 encryption (NFR-PDF-007).</param>
/// <param name="EncryptedBytes">The size of the encrypted file.</param>
/// <param name="SlideAllocated">The bytes that the export of a one-slide deck allocates on its thread, pictures included (NFR-PDF-006).</param>
public readonly record struct PdfBenchmarkResult(
    TimeSpan Deck,
    long DeckBytes,
    TimeSpan Sequential100,
    TimeSpan Parallel100,
    TimeSpan Encrypted,
    long EncryptedBytes,
    long SlideAllocated);

/// <summary>The export of a slide with 3,000 different ideographs, which the subsetting of a CJK font dominates (NFR-PDF-005).</summary>
/// <param name="Export">The time of the export.</param>
/// <param name="Bytes">The size of the file.</param>
public readonly record struct PdfCjkResult(TimeSpan Export, long Bytes);

/// <summary>The benchmarks of the PDF export (T27.25.01, spec 27 TR-PDF-028). They use the public API only.</summary>
public static class PdfExportBenchmarks
{
    /// <summary>The different ideographs of <see cref="RunCjk"/>.</summary>
    public const int Ideographs = 3000;

    private const long NoCollectionBytes = 128L * 1024 * 1024;

    /// <summary>Measures the export of decks of <see cref="BenchmarkDeck"/>.</summary>
    /// <param name="slides">The slides of the deck; the deck of the parallel times has twice as many.</param>
    /// <param name="warmUps">The exports before the first measured one.</param>
    /// <param name="iterations">The timed exports of each value.</param>
    /// <returns>The values.</returns>
    public static PdfBenchmarkResult Run(int slides = 50, int warmUps = 5, int iterations = 9)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(warmUps);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        using Presentation deck = BenchmarkDeck.Create(slides, seed: 1);
        using Presentation twice = BenchmarkDeck.Create(slides * 2, seed: 1);
        using Presentation one = BenchmarkDeck.Create(1, seed: 1);
        using var password = SecretValue.FromChars("benchmark");

        // The random bytes are fixed, so that the size of the encrypted file is the same in every run.
        PdfExportOptions plain = Options(degree: 1);
        PdfExportOptions encrypted = plain with { Encryption = new PdfEncryptionOptions { UserPassword = password, OwnerPassword = password, Random = static buffer => buffer.Clear() } };

        // The kinds take turns, so that they share what the load of the computer and the compiler of the runtime do: the first kind would otherwise pay for the compilation of all.
        (Presentation Deck, PdfExportOptions Options)[] kinds = [(deck, plain), (twice, plain), (twice, Options(degree: 4)), (deck, encrypted)];
        (TimeSpan Median, long Bytes)[] results = Time(kinds, warmUps, iterations);
        ((TimeSpan deckTime, long deckBytes), (TimeSpan sequential, _), (TimeSpan parallel, _), (TimeSpan secure, long secureBytes)) = (results[0], results[1], results[2], results[3]);
        return new PdfBenchmarkResult(deckTime, deckBytes, sequential, parallel, secure, secureBytes, Allocations(one, plain));
    }

    /// <summary>Measures the export of the slide of ideographs.</summary>
    /// <param name="fonts">The fonts, which hold a CJK font; <see langword="null"/> for those of the computer.</param>
    /// <param name="warmUps">The exports before the first measured one.</param>
    /// <param name="iterations">The timed exports.</param>
    /// <returns>The values.</returns>
    public static PdfCjkResult RunCjk(FontOptions? fonts = null, int warmUps = 5, int iterations = 9)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        var text = new StringBuilder(Ideographs);
        for (int i = 0; i < Ideographs; i++)
        {
            _ = text.Append((char)('\u4E00' + i));
        }

        _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(20), Length.FromPoints(20), Length.FromPoints(900), Length.FromPoints(500)), text.ToString());
        PdfExportOptions options = Options(degree: 1);
        if (fonts is not null)
        {
            options = options with { Rendering = options.Rendering with { Fonts = fonts } };
        }

        (TimeSpan time, long bytes) = Time([(presentation, options)], warmUps, iterations)[0];
        return new PdfCjkResult(time, bytes);
    }

    private static PdfExportOptions Options(int degree)
    {
        var options = new PdfExportOptions();
        return options with { Runtime = options.Runtime with { MaxDegreeOfParallelism = degree } };
    }

    private static (TimeSpan Median, long Bytes)[] Time((Presentation Deck, PdfExportOptions Options)[] kinds, int warmUps, int iterations)
    {
        using var output = new MemoryStream();
        var times = new TimeSpan[kinds.Length][];
        var results = new (TimeSpan Median, long Bytes)[kinds.Length];
        for (int kind = 0; kind < kinds.Length; kind++)
        {
            times[kind] = new TimeSpan[iterations];
        }

        for (int i = -warmUps; i < iterations; i++)
        {
            for (int kind = 0; kind < kinds.Length; kind++)
            {
                output.SetLength(0);
                long start = Stopwatch.GetTimestamp();
                _ = kinds[kind].Deck.SaveAsPdf(output, kinds[kind].Options);
                if (i >= 0)
                {
                    times[kind][i] = Stopwatch.GetElapsedTime(start);
                    results[kind].Bytes = output.Length;
                }
            }
        }

        for (int kind = 0; kind < kinds.Length; kind++)
        {
            Array.Sort(times[kind]);
            results[kind].Median = times[kind][iterations / 2];
        }

        return results;
    }

    // As for the SVG export: without a collection, on the thread of the export, after an export that filled the pools.
    private static long Allocations(Presentation presentation, PdfExportOptions options)
    {
        using var output = new MemoryStream();
        bool isWithoutCollections = GC.TryStartNoGCRegion(NoCollectionBytes);
        try
        {
            _ = presentation.SaveAsPdf(output, options);
            output.SetLength(0);
            long before = GC.GetAllocatedBytesForCurrentThread();
            _ = presentation.SaveAsPdf(output, options);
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
