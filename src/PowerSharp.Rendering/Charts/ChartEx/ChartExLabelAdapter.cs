// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Charts;

/// <summary>What the label of something in an extended chart is made of: a bin, a node, or a number of a box.</summary>
/// <param name="Point">The number that the label gets, which the drawing knows its place by.</param>
/// <param name="Content">What it says.</param>
/// <param name="Position">Where it is.</param>
internal sealed record ChartExLabelMark(int Point, DataLabelMark Content, DataLabelPosition? Position)
{
    /// <summary>Gets a value indicating whether the file has a position that the layout does not know (PS1704).</summary>
    internal bool HasInvalidPosition { get; init; }

    /// <summary>Gets the color of a text without one of its own, or <see langword="null"/> for the usual one.</summary>
    internal ColorSpec? TextColor { get; init; }

    internal TextAlignment Alignment { get; init; } = TextAlignment.Center;
}

/// <summary>Finds the positions and the colors of the labels of extended charts (T17.21.06, SR-CHR-053), as measured in PowerPoint 16.0 build 20625.</summary>
internal static class ChartExLabelAdapter
{
    // The usual text stays as long as it has this contrast to what is behind it.
    private const double MinContrast = 4.5;

    private static readonly ColorSpec s_white = ColorSpec.FromSrgb(255, 255, 255);

    /// <summary>Gets the position of a label.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="series">The settings of the series.</param>
    /// <param name="own">The settings of the label, or <see langword="null"/>.</param>
    /// <returns>The position, <see langword="null"/> where the layout has only one, and whether the file asks for one that the layout does not know.</returns>
    internal static (DataLabelPosition? Position, bool IsInvalid) GetPosition(ExtendedChartLayout layout, DataLabelSettings? series, DataLabel? own)
    {
        DataLabelPosition? declared = own?.Position ?? series?.Position;
        if (layout is not (ExtendedChartLayout.Histogram or ExtendedChartLayout.Pareto or ExtendedChartLayout.Waterfall))
        {
            // The place is fixed. A file may name it; what else it asks for is not followed.
            DataLabelPosition? home = layout switch
            {
                ExtendedChartLayout.Treemap => DataLabelPosition.InsideEnd,
                ExtendedChartLayout.Sunburst or ExtendedChartLayout.Funnel => DataLabelPosition.Center,
                ExtendedChartLayout.BoxWhisker => DataLabelPosition.Right,
                _ => declared,
            };
            return (null, declared is not null && declared != home);
        }

        return declared is null or DataLabelPosition.Center or DataLabelPosition.InsideBase or DataLabelPosition.InsideEnd or DataLabelPosition.OutsideEnd
            ? (declared ?? DataLabelPosition.OutsideEnd, false)
            : (DataLabelPosition.OutsideEnd, true);
    }

    /// <summary>Gets the color of a text on a shape when the usual one would be hard to read, or <see langword="null"/>.</summary>
    internal static ColorSpec? GetTextColor(ChartAppearance appearance, Fill? behind)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        return appearance.Theme is { } theme && behind is SolidFill { Color: { } fill }
            && ColorMetrics.ContrastRatio(theme.Resolve(appearance.TextColor(ChartTextRole.DataLabel)), theme.Resolve(fill)) < MinContrast ? s_white : null;
    }
}
