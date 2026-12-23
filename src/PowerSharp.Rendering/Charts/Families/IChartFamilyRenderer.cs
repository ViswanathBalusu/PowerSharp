// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>The form of the inner plot area that a chart kind draws in.</summary>
internal enum ChartPlotShape
{
    /// <summary>All of the area between the axes.</summary>
    Rectangle = 0,

    /// <summary>The largest square in the middle.</summary>
    Square = 1,

    /// <summary>The largest square in the middle that leaves space for the category labels around it.</summary>
    Web = 2,

    /// <summary>All of the outer plot area; the kind has no axes.</summary>
    Whole = 3,

    /// <summary>The area in which a box is seen in perspective, with its axes on the edges.</summary>
    Space = 4,
}

/// <summary>What a chart kind gets to lay out one group.</summary>
/// <param name="Input">The chart.</param>
/// <param name="Group">The group.</param>
/// <param name="Layout">The frame of the drawing; its inner plot area is final when <see cref="IChartFamilyRenderer.Layout"/> is called.</param>
/// <param name="Parameters">The tuning parameters.</param>
/// <param name="Text">Measures text.</param>
internal sealed record ChartFamilyContext(ChartRenderInput Input, PlottedGroup Group, ChartFrameLayout Layout, ChartRenderParameters Parameters, ChartTextMeasurer Text)
{
    /// <summary>Gets the recorder of decisions, or <see langword="null"/> when nobody asks for them.</summary>
    internal ChartLayoutTrace? Trace { get; init; }
}

/// <summary>
/// Draws one chart kind (spec 17 section 3.3, IR-CHR-005). There is one class per kind in a file of its own, and <see cref="ChartFamilyTable"/> lists them
/// all: implementing a kind changes nothing outside of its class. An instance has no state and is used by all threads.
/// </summary>
internal interface IChartFamilyRenderer
{
    /// <summary>Gets a value indicating whether the kind can be drawn. A chart with another kind shows its stored picture, or its frame only.</summary>
    bool IsAvailable { get; }

    ChartPlotShape PlotShape { get; }

    /// <summary>Gets a value indicating whether the kind clips its series itself, because something of them leaves the plot area, for example markers.</summary>
    bool ClipsItself { get; }

    /// <summary>Copies what the kind needs of a group beyond <see cref="PlottedGroup"/>, for example a gap width. The model must not be kept.</summary>
    object? TakeGroup(ChartGroup group);

    /// <summary>Copies what the kind needs of a series beyond <see cref="PlottedSeries"/>.</summary>
    object? TakeSeries(ChartSeries series);

    /// <summary>Gets the space that the kind keeps free inside the inner plot area, for example around a 3D scene.</summary>
    ChartInsets Measure(ChartFamilyContext context);

    /// <summary>Computes the geometry of a group. The result is handed to <see cref="Emit"/>.</summary>
    object? Layout(ChartFamilyContext context);

    /// <summary>Tells where the points are, for labels, trendlines and error bars, or <see langword="null"/> when nothing is drawn.</summary>
    ChartPointLocator? Locate(ChartFamilyContext context);

    /// <summary>Draws what a group has for one step of the drawing order; most steps draw nothing.</summary>
    /// <param name="scene">Where to draw. During <see cref="ChartDrawStep.Series"/>, <see cref="ChartDrawStep.SeriesLines"/> and <see cref="ChartDrawStep.Analysis"/> everything is clipped to the inner plot area, except the series of a kind with <see cref="ClipsItself"/>.</param>
    /// <param name="group">The group.</param>
    /// <param name="geometry">The result of <see cref="Layout"/>.</param>
    /// <param name="step">The step.</param>
    void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step);
}

/// <summary>A chart kind that cannot be drawn yet. A class that draws its kind overrides <see cref="IsAvailable"/> and the methods that it needs.</summary>
internal abstract class ChartFamilyRenderer : IChartFamilyRenderer
{
    /// <inheritdoc/>
    public virtual bool IsAvailable => false;

    /// <inheritdoc/>
    public virtual ChartPlotShape PlotShape => ChartPlotShape.Rectangle;

    /// <inheritdoc/>
    public virtual bool ClipsItself => false;

    /// <inheritdoc/>
    public virtual object? TakeGroup(ChartGroup group)
    {
        return null;
    }

    /// <inheritdoc/>
    public virtual object? TakeSeries(ChartSeries series)
    {
        return null;
    }

    /// <inheritdoc/>
    public virtual ChartInsets Measure(ChartFamilyContext context)
    {
        return default;
    }

    /// <inheritdoc/>
    public virtual object? Layout(ChartFamilyContext context)
    {
        return null;
    }

    /// <inheritdoc/>
    public virtual ChartPointLocator? Locate(ChartFamilyContext context)
    {
        return null;
    }

    /// <inheritdoc/>
    public virtual void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
    }
}
