// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// What charts have that PowerPoint does not draw (spec 17 sections 6.15, 6.18 and 6.19). The defaults change nothing that is seen. Exports take the options from
/// <see cref="RenderOptions.Charts"/>.
/// </summary>
public sealed record ChartRenderOptions
{
    /// <summary>Gets the options that draw charts as PowerPoint does.</summary>
    public static ChartRenderOptions Default { get; } = new();

    /// <summary>Gets what tagged output has for people who do not see the chart.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public ChartAccessibilityOptions Accessibility
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Accessibility));
    } = ChartAccessibilityOptions.Default;

    /// <summary>Gets a value indicating whether series and points differ by pattern, dash and symbol as well as by color. The colors and the deck stay as they are. The default is <see langword="false"/>.</summary>
    /// <remarks>
    /// The first series of the legend has no pattern, a solid line and circles; there are eight of each, which then start again. The keys of the legend, the data table and the labels look the same. Pictures, the
    /// bands of a surface and the regions of a map, whose colors are a scale, have no pattern.
    /// </remarks>
    public bool ColorVisionSafe { get; init; }

    /// <summary>
    /// Gets a value indicating whether data labels that cover each other or a text of the chart are moved to a free place, with a line to their point when that is far. The labels of pies, which PowerPoint
    /// moves itself, and those that the file moves stay. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// A label takes the first free place among the other positions of its kind and up to four steps to its sides; without one it stays, and the layout says that it is covered.
    /// <see cref="ChartLayout.Trace"/> has every move.
    /// </remarks>
    public bool ResolveLabelCollisions { get; init; }
}
