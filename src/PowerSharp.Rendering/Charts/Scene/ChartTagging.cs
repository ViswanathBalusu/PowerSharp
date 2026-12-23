// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// The rules for what a chart gives to the structure of the page and what it leaves out (T17.02.04, RR-CHR-007 to RR-CHR-009).
/// </summary>
/// <remarks>
/// A chart is one element of the page: the structure tagger of the scene puts the one <c>Figure</c> with the alternative text around it, or an artifact when
/// it is decorative, and the link emitter of the scene marks its frame. So nothing in a chart opens a tag, and its texts belong to the figure.
/// </remarks>
internal static class ChartTagging
{
    /// <summary>Gets a value indicating whether tagged output takes the description of a chart from its summary (FR-CHR-195).</summary>
    internal static bool NeedsAltText(ChartFrame frame, ChartRenderOptions options)
    {
        return options.Accessibility.UseSummaryAltText && !frame.IsDecorative && string.IsNullOrWhiteSpace(frame.AltText);
    }

    /// <summary>Gets a value indicating whether an axis has a line, labels or a title. A deleted one still scales its series.</summary>
    internal static bool IsDrawn(ChartAxisInput axis)
    {
        return !axis.IsDeleted;
    }

    /// <summary>Gets a value indicating whether a text has something to draw.</summary>
    internal static bool IsDrawn(ChartTextInput text)
    {
        return text.Text.AsSpanTrimmed().Length > 0;
    }

    /// <summary>Gets a value indicating whether formatting has something to draw.</summary>
    internal static bool IsDrawn(ChartElementStyle style)
    {
        return !style.IsEmpty;
    }

    /// <summary>Gets a value indicating whether the chart draws anything with a picture, which is all that <see cref="ChartVectorGuard"/> allows to be one.</summary>
    internal static bool HasPictures(ChartRenderInput input)
    {
        return Has(input, static style => style.Fill is PictureFill || style.Line?.Fill is PictureFill);
    }

    /// <summary>Gets a value indicating whether an element of the chart has effects.</summary>
    internal static bool HasEffects(ChartRenderInput input)
    {
        return Has(input, static style => style.Effects is EffectList { IsEmpty: false } or EffectDag);
    }

    private static bool Has(ChartRenderInput input, System.Func<ChartElementStyle, bool> test)
    {
        return test(input.ChartArea)
            || test(input.PlotArea)
            || (input.Title is { } title && test(title.Style))
            || (input.Legend is { } legend && test(legend.Style))
            || (input.DataTable is { } table && test(table.Style))
            || input.Axes.Any(axis => test(axis.Style) || (axis.Title is { } text && test(text.Style)))
            || input.Groups.SelectMany(static group => group.Series).Any(series =>
                test(series.Style) || (series.Marker is { } marker && test(marker.Style)) || series.Points.Values.Any(point => test(point.Style) || (point.Marker is { } own && test(own.Style)))
                || (series.Labels is { } labels && labels.Labels.Any(label => test(label.Style) || (label.Key is { } key && test(key.Style))))
                || (series.Labels?.LeaderLines is { } leaders && test(leaders))
                || series.Trendlines.Any(line => test(line.Style) || (line.Label is { } text && test(text.Style)))
                || series.ErrorBars.Any(bars => test(bars.Style)));
    }

    private static System.ReadOnlySpan<char> AsSpanTrimmed(this string text)
    {
        return System.MemoryExtensions.Trim(System.MemoryExtensions.AsSpan(text));
    }
}
