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
    public static PdfBenchmarkResult Run(int slides = 50, int warmUps = 2, int iterations = 3)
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

        (TimeSpan deckTime, long deckBytes) = Time(deck, plain, warmUps, iterations);
        (TimeSpan sequential, _) = Time(twice, plain, warmUps, iterations);
        (TimeSpan parallel, _) = Time(twice, Options(degree: 4), warmUps, iterations);
        (TimeSpan secure, long secureBytes) = Time(deck, encrypted, warmUps, iterations);
        return new PdfBenchmarkResult(deckTime, deckBytes, sequential, parallel, secure, secureBytes, Allocations(one, plain));
    }

    /// <summary>Measures the export of the slide of ideographs.</summary>
    /// <param name="fonts">The fonts, which hold a CJK font; <see langword="null"/> for those of the computer.</param>
    /// <param name="warmUps">The exports before the first measured one.</param>
    /// <param name="iterations">The timed exports.</param>
    /// <returns>The values.</returns>
    public static PdfCjkResult RunCjk(FontOptions? fonts = null, int warmUps = 2, int iterations = 3)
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

        (TimeSpan time, long bytes) = Time(presentation, options, warmUps, iterations);
        return new PdfCjkResult(time, bytes);
    }

    private static PdfExportOptions Options(int degree)
    {
        var options = new PdfExportOptions();
        return options with { Runtime = options.Runtime with { MaxDegreeOfParallelism = degree } };
    }

    private static (TimeSpan Median, long Bytes) Time(Presentation presentation, PdfExportOptions options, int warmUps, int iterations)
    {
        using var output = new MemoryStream();
        for (int i = 0; i < warmUps; i++)
        {
            output.SetLength(0);
            _ = presentation.SaveAsPdf(output, options);
        }

        var times = new TimeSpan[iterations];
        for (int i = 0; i < times.Length; i++)
        {
            output.SetLength(0);
            long start = Stopwatch.GetTimestamp();
            _ = presentation.SaveAsPdf(output, options);
            times[i] = Stopwatch.GetElapsedTime(start);
        }

        Array.Sort(times);
        return (times[times.Length / 2], output.Length);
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
