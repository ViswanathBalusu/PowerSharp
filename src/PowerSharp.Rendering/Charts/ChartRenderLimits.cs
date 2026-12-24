// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// The most content of one chart that is drawn (T17.26.01, spec 17 section 8.2). What is above a limit is left out, which is reported once for each chart (PS1707). A
/// <see cref="ChartSnapshotService"/> fails instead.
/// </summary>
public sealed record ChartRenderLimits
{
    /// <summary>Gets the default limits.</summary>
    public static ChartRenderLimits Default { get; } = new();
    /// <summary>Gets the most points of all series; the later ones are not drawn. The default is 1,048,576.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not positive.</exception>
    public int MaxPlottedPointsPerChart
    {
        get;
        init => field = Positive(value, nameof(MaxPlottedPointsPerChart));
    } = 1_048_576;

    /// <summary>Gets the most series; the later ones are not drawn. The default is 4,096.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not positive.</exception>
    public int MaxSeriesPerChart
    {
        get;
        init => field = Positive(value, nameof(MaxSeriesPerChart));
    } = 4_096;

    /// <summary>Gets the most cells of a surface or contour chart. A larger one is drawn from every second, third or later series and category. The default is 1,000,000; a 3D surface, whose cells are shapes, has at most 40,000.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not positive.</exception>
    public int MaxSurfaceCells
    {
        get;
        init => field = Positive(value, nameof(MaxSurfaceCells));
    } = 1_000_000;

    /// <summary>Gets the most nodes of a treemap or sunburst; the later ones of the data are not drawn. The default is 100,000.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not positive.</exception>
    public int MaxHierarchyNodes
    {
        get;
        init => field = Positive(value, nameof(MaxHierarchyNodes));
    } = 100_000;

    /// <summary>Gets the most levels of a treemap or sunburst; the lowest levels are part of the last one that is kept. The default is 64.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not positive.</exception>
    public int MaxHierarchyDepth
    {
        get;
        init => field = Positive(value, nameof(MaxHierarchyDepth));
    } = 64;

    /// <summary>Gets the most bins of a histogram; with more of them, the bins are wider (PS1712). The default is 10,000.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not positive.</exception>
    public int MaxHistogramBins
    {
        get;
        init => field = Positive(value, nameof(MaxHistogramBins));
    } = 10_000;

    /// <summary>Gets the most data labels; the later ones are not drawn. The default is 100,000.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not positive.</exception>
    public int MaxDataLabels
    {
        get;
        init => field = Positive(value, nameof(MaxDataLabels));
    } = 100_000;

    /// <summary>Gets the most entries of the legend; the later ones are left out. The default is 10,000.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not positive.</exception>
    public int MaxLegendEntries
    {
        get;
        init => field = Positive(value, nameof(MaxLegendEntries));
    } = 10_000;

    /// <summary>Gets the most UTF-16 code units of a text; a longer one ends with an ellipsis. The default is 2,048.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not positive.</exception>
    public int MaxLabelTextLength
    {
        get;
        init => field = Positive(value, nameof(MaxLabelTextLength));
    } = 2_048;

    /// <summary>Gets the most points that a trendline is drawn through. The default is 2,000.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not positive.</exception>
    public int MaxTrendlineSamples
    {
        get;
        init => field = Positive(value, nameof(MaxTrendlineSamples));
    } = 2_000;

    // The outlines of all countries in the detail of a map service have fewer points.
    internal int MaxMapPoints { get; init; } = 1_000_000;

    // A table with more columns has no room for their texts.
    internal int MaxDataTableColumns { get; init; } = 256;

    private static int Positive(int value, string name)
    {
        return value > 0 ? value : throw new ArgumentOutOfRangeException(name, value, "The limit must be positive.");
    }
}

/// <summary>A limit that cut a chart.</summary>
/// <param name="Name">The name of the property of <see cref="ChartRenderLimits"/>.</param>
/// <param name="Value">Its value.</param>
/// <param name="Actual">How many the chart has. Data labels count also where they have no text, and of the nodes of a hierarchy at least so many are left out.</param>
internal readonly record struct ChartLimitHit(string Name, long Value, long Actual);
