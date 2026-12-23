// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Charts;

public sealed partial class Chart
{
    private ChartStylePart? _stylePart;
    private ChartColorStylePart? _colorStylePart;

    /// <summary>Gets the chart style part, or <see langword="null"/> when the chart has none that can be read.</summary>
    public ChartStylePart? StylePart => _stylePart;

    /// <summary>Gets the color style part, or <see langword="null"/> when the chart has none that can be read.</summary>
    public ChartColorStylePart? ColorStylePart => _colorStylePart;

    /// <summary>
    /// Applies a numbered style (FR-CHM-202, FR-CHM-204): the fill and line of the areas, axes, lines, series and points and the text color are declared as the style draws them, in one change.
    /// </summary>
    /// <param name="style">The style.</param>
    /// <param name="palette">A name of <see cref="ChartPalettes.Names"/> for the colors of series and points, or <see langword="null"/> for those of the style.</param>
    /// <param name="keepOverrides">Whether fills and lines that are declared already stay.</param>
    /// <exception cref="ArgumentException">There is no palette of the name.</exception>
    public void ApplyStyle(ChartStyle style, string? palette = null, bool keepOverrides = false)
    {
        ChartStyleApplier.Apply(this, style, palette, keepOverrides);
    }

    internal void LoadStyleParts(ChartStylePart? style, ChartColorStylePart? colors)
    {
        _stylePart = style is null ? null : Adopt(style);
        _colorStylePart = colors is null ? null : Adopt(colors);
    }

    private void CopyStyleParts(ChartCloner cloner, Chart copy)
    {
        copy._stylePart = cloner.Child(copy, _stylePart);
        copy._colorStylePart = cloner.Child(copy, _colorStylePart);
    }
}
