// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf;

/// <summary>
/// The spans and instruments of the PDF export (spec 27 FR-PDF-435, FR-ARC-085), on the shared source and meter of PowerSharp. Nothing is
/// recorded without a listener.
/// </summary>
internal static class PdfTelemetry
{
    /// <summary>The format token of the tags.</summary>
    public const string Format = "pdf";

    /// <summary>The tag of an <c>export page</c> span that counts the raster islands of the page.</summary>
    public const string IslandsTag = "powersharp.islands";

    /// <summary>The counter of exported pages.</summary>
    public const string PagesExportedName = "powersharp.export.pages";

    /// <summary>The counter of raster islands.</summary>
    public const string RasterIslandsName = "powersharp.export.raster_islands";

    /// <summary>The counter of embedded fonts.</summary>
    public const string FontsEmbeddedName = "powersharp.export.fonts_embedded";

    private static readonly Counter<long> s_pages = PowerSharpTelemetry.Meter.CreateCounter<long>(PagesExportedName, unit: "{page}", description: "Pages written by an exporter.");
    private static readonly Counter<long> s_islands = PowerSharpTelemetry.Meter.CreateCounter<long>(RasterIslandsName, unit: "{island}", description: "Parts of exported pages that are drawn as pixels.");
    private static readonly Counter<long> s_fonts = PowerSharpTelemetry.Meter.CreateCounter<long>(FontsEmbeddedName, unit: "{font}", description: "Fonts embedded in exported documents.");

    /// <summary>Starts the span of writing one page.</summary>
    /// <param name="pageIndex">The zero-based index of the page in the file.</param>
    /// <returns>The span, or <see langword="null"/> without a listener.</returns>
    public static Activity? StartPage(int pageIndex)
    {
        return PowerSharpTelemetry.StartExportPage(Format, pageIndex);
    }

    /// <summary>Counts a page that was written.</summary>
    /// <param name="activity">The span of the page.</param>
    /// <param name="timer">The timer that was started with the span.</param>
    /// <param name="islands">The raster islands of the page.</param>
    public static void PageWritten(Activity? activity, long timer, int islands)
    {
        PowerSharpTelemetry.RecordOperationDuration(PowerSharpTelemetry.SpanNames.ExportPage, timer, Format);
        _ = activity?.SetTag(IslandsTag, islands);
        Add(s_pages, 1);
        Add(s_islands, islands);
    }

    /// <summary>Counts what a finished document holds.</summary>
    /// <param name="bytes">The size of the file.</param>
    /// <param name="fonts">The embedded fonts.</param>
    public static void Finished(long bytes, int fonts)
    {
        PowerSharpTelemetry.AddBytesWritten(bytes, Format);
        Add(s_fonts, fonts);
    }

    private static void Add(Counter<long> counter, long count)
    {
        if (count > 0 && counter.Enabled)
        {
            counter.Add(count, new KeyValuePair<string, object?>(PowerSharpTelemetry.TagNames.Format, Format));
        }
    }
}
