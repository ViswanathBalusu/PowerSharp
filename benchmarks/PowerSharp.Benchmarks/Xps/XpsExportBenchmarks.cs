// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.IO;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Xps;

namespace PowerSharp.Benchmarks.Xps;

/// <summary>
/// Times the XPS export of a deck and compares its size with the PDF export (T28.13.01, NFR-XPS-001: the 50-slide deck under 1.5 s;
/// NFR-XPS-003: at most 150 % of the PDF size).
/// </summary>
/// <remarks>The benchmark uses the public API only.</remarks>
public static class XpsExportBenchmarks
{
    /// <summary>The time that NFR-XPS-001 allows, in milliseconds.</summary>
    public const double TargetMilliseconds = 1500;

    /// <summary>The size that NFR-XPS-003 allows, as a multiple of the PDF size.</summary>
    public const double TargetSizeRatio = 1.5;

    /// <summary>Times the export with default options.</summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="warmup">The runs that are not timed.</param>
    /// <param name="iterations">The timed runs; the median of them is the result.</param>
    /// <returns>The median time and the sizes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="warmup"/> is negative or <paramref name="iterations"/> is below 1.</exception>
    public static XpsExportMeasurement Measure(Presentation presentation, int warmup = 2, int iterations = 7)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentOutOfRangeException.ThrowIfNegative(warmup);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        var options = new XpsExportOptions();
        for (int i = 0; i < warmup; i++)
        {
            _ = presentation.SaveAsXps(Stream.Null, options);
        }

        double[] times = new double[iterations];
        long bytes = 0;
        for (int i = 0; i < iterations; i++)
        {
            long start = Stopwatch.GetTimestamp();
            bytes = presentation.SaveAsXps(Stream.Null, options).Summary.BytesWritten;
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        Array.Sort(times);
        long pdf = presentation.SaveAsPdf(Stream.Null).Summary.BytesWritten;
        return new XpsExportMeasurement(times[iterations / 2], bytes, pdf);
    }
}

/// <summary>A result of <see cref="XpsExportBenchmarks.Measure"/>.</summary>
/// <param name="MedianMilliseconds">The median time of the export.</param>
/// <param name="XpsBytes">The size of the XPS package.</param>
/// <param name="PdfBytes">The size of the PDF of the same deck.</param>
public sealed record XpsExportMeasurement(double MedianMilliseconds, long XpsBytes, long PdfBytes);
