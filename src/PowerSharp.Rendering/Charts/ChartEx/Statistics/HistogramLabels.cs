// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Rendering.Charts;

/// <summary>Names the bins of a histogram (T17.20.02, FR-CHR-127).</summary>
internal static class HistogramLabels
{
    // PowerPoint rounds the limits to so many digits, which hides what is lost to adding widths.
    private const int Digits = 10;

    /// <summary>Gets the names.</summary>
    /// <param name="bins">The bins.</param>
    /// <param name="closure">The end that belongs to a bin.</param>
    /// <param name="formatCode">The number format of the axis, or <see langword="null"/>.</param>
    internal static ImmutableArray<string> Get(HistogramBins bins, BinIntervalClosure closure, string? formatCode = null)
    {
        ArgumentNullException.ThrowIfNull(bins);
        var code = NumberFormatCode.Parse(formatCode ?? "General");
        int first = bins.Bins.Count > 0 && bins.Bins[0].Kind == HistogramBinKind.Underflow ? -1 : 0;
        int last = bins.Bins.Count > 0 && bins.Bins[^1].Kind == HistogramBinKind.Overflow ? -1 : bins.Bins.Count - 1;
        return [.. bins.Bins.Select((bin, i) => bin.Kind switch
        {
            HistogramBinKind.Underflow => "\u2264 " + Format(bin.End),
            HistogramBinKind.Overflow => "> " + Format(bin.Start),
            _ => (closure == BinIntervalClosure.Left || i == first ? "[" : "(") + Format(bin.Start) + ", " + Format(bin.End) + (closure == BinIntervalClosure.Right || i == last ? "]" : ")"),
        })];

        string Format(double value)
        {
            return NumberFormatter.Format(Round(value), code, NumberFormatContext.Default).Text;
        }
    }

    private static double Round(double value)
    {
        return double.Parse(value.ToString("E" + (Digits - 1).ToString(System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture);
    }
}
