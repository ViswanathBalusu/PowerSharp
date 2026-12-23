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
    /// <remarks>This version does not draw the difference yet: the value has no effect.</remarks>
    public bool ColorVisionSafe { get; init; }

    /// <summary>
    /// Gets a value indicating whether data labels that cover each other are moved to a free place, with a line to their point when that is far. The labels of pies, which PowerPoint moves
    /// itself, stay. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>This version does not move the labels yet: the value has no effect.</remarks>
    public bool ResolveLabelCollisions { get; init; }
}
