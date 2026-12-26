// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using PowerSharp.Primitives.Fonts;

namespace PowerSharp.Rendering.Charts;

/// <summary>What <see cref="ChartLayoutExtensions.GetActualLayout"/> computes, and with what. The defaults are those of drawing.</summary>
public sealed record ChartLayoutOptions
{
    /// <summary>Gets the options that change nothing.</summary>
    public static ChartLayoutOptions Default { get; } = new();

    /// <summary>
    /// Gets the fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>). Give the ones that the chart is drawn with, else texts have other sizes. The same
    /// object should be used again, because its fonts are opened once.
    /// </summary>
    public FontOptions? Fonts { get; init; }

    /// <summary>Gets the parameters of the drawing.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public ChartRenderParameters Parameters
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Parameters));
    } = ChartRenderParameters.Default;

    /// <summary>Gets the texts that the file leaves to the program.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public ChartStrings Strings
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Strings));
    } = ChartStrings.Default;

    /// <summary>Gets the most content that is laid out, as <see cref="RenderOptions.ChartLimits"/> says it for a drawing.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public ChartRenderLimits Limits
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Limits));
    } = ChartRenderLimits.Default;

    /// <summary>Gets what the chart has that PowerPoint does not draw, as <see cref="RenderOptions.Charts"/> says it for a drawing.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public ChartRenderOptions Charts
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Charts));
    } = ChartRenderOptions.Default;

    /// <summary>Gets a value indicating whether the layout has the points, with their labels. The default is <see langword="true"/>; without them everything else is the same.</summary>
    public bool IncludePoints { get; init; } = true;

    /// <summary>Gets a value indicating whether the layout has the labels of axes and points. The default is <see langword="true"/>; without them everything else is the same.</summary>
    public bool IncludeLabels { get; init; } = true;

    /// <summary>Gets a value indicating whether the layout says why it is as it is (<see cref="ChartLayout.Trace"/>). The default is <see langword="false"/>; with the trace everything else is the same.</summary>
    public bool IncludeTrace { get; init; }
}
