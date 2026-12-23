// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Charts;

/// <summary>A view of one point of a series (spec 16 section 3.7). It holds nothing itself, so two views of a point show the same.</summary>
public sealed class ChartDataPoint
{
    internal ChartDataPoint(ChartSeries series, int index)
    {
        Series = series;
        Index = index;
    }

    /// <summary>Gets the series.</summary>
    public ChartSeries Series { get; }

    /// <summary>Gets the index of the point.</summary>
    public int Index { get; }

    /// <summary>Gets the value, or the Y value of a scatter or bubble series.</summary>
    public ChartValue Value => Series.Values.GetOrBlank(Index);

    /// <summary>Gets the category, or the X value of a scatter or bubble series.</summary>
    public ChartValue Category => Series.Categories.GetOrBlank(Index);

    /// <summary>Gets the size of the bubble, or <see langword="null"/> for a series without sizes.</summary>
    public ChartValue? BubbleSize => Series.BubbleSizes?.GetOrBlank(Index);

    /// <summary>Gets the size in a treemap or sunburst, or <see langword="null"/> for another series.</summary>
    public ChartValue? Size => Series.Sizes?.GetOrBlank(Index);

    /// <summary>Gets the format that the point declares, or <see langword="null"/> when it looks like the series.</summary>
    public DataPointFormat? Format => Series.PointFormatList.Find(Index);

    /// <summary>Gets the data label that the point declares, or <see langword="null"/> when that of the series applies.</summary>
    public DataLabel? Label => Series.DataLabels?.LabelList.Find(Index);

    /// <summary>Gets or sets a value indicating whether the point of a waterfall is a subtotal (FR-CHM-093).</summary>
    /// <exception cref="System.InvalidOperationException">The point is set, and the series is no waterfall.</exception>
    public bool IsSubtotal
    {
        get => Series.Subtotals.Contains(Index);
        set
        {
            if (Series.GroupOrNull is not ExtendedChartGroup { Layout: ExtendedChartLayout.Waterfall })
            {
                throw new System.InvalidOperationException("Only the points of a waterfall series can be subtotals; this one belongs to a " + (Series.GroupOrNull?.DiagnosticName ?? "detached series") + ".");
            }

            if (value != IsSubtotal)
            {
                Series.Subtotals = value ? Series.Subtotals.Add(Index) : Series.Subtotals.Remove(Index);
            }
        }
    }

    /// <summary>Gets the formats and labels of the ancestors of a point of a treemap or sunburst, by level.</summary>
    public IReadOnlyList<HierarchyLevelFormat> Levels
    {
        get
        {
            List<HierarchyLevelFormat> levels = [];
            foreach (HierarchyLevelFormat format in Series.HierarchyFormats.ToList())
            {
                HierarchyNodes nodes = Series.Categories.Content.Nodes;
                if (format.PointIndex == Index || (nodes.GetStart(Index, format.Level) is { } start && start == nodes.GetStart(format.PointIndex, format.Level)))
                {
                    levels.Add(format);
                }
            }

            levels.Sort(static (left, right) => left.Level.CompareTo(right.Level));
            return levels.AsReadOnly();
        }
    }

    /// <summary>Gets the custom amount of the error bar away from zero at the point.</summary>
    /// <param name="direction">The direction.</param>
    /// <returns>The amount, or <see langword="null"/> when the series has no custom amounts in the direction.</returns>
    public ChartValue? ErrorPlus(ErrorBarDirection direction)
    {
        return Series.FindErrorBars(direction)?.Plus?.GetOrBlank(Index);
    }

    /// <summary>Gets the custom amount of the error bar towards zero at the point.</summary>
    /// <param name="direction">The direction.</param>
    /// <returns>The amount, or <see langword="null"/> when the series has no custom amounts in the direction.</returns>
    public ChartValue? ErrorMinus(ErrorBarDirection direction)
    {
        return Series.FindErrorBars(direction)?.Minus?.GetOrBlank(Index);
    }

    /// <summary>
    /// Gets the color that the chart style gives the point: one of its own in the pie family and in a chart whose only series varies its colors, otherwise that of the series (FR-CHM-095). An inverted negative value has the
    /// inverted fill of the series, which is white unless the series declares one.
    /// </summary>
    /// <returns>A color that <see cref="EffectiveChart.Theme"/> resolves.</returns>
    public ColorSpec GetAutomaticColor()
    {
        return AutomaticColorResolver.IsInverted(Series, Index)
            ? Series.InvertedFillColor ?? AutomaticChartFormatting.InvertedFill
            : AutomaticColorResolver.PointColor(ChartAppearance.Of(Series.ChartOrNull), Series, Index);
    }

    /// <summary>Gets the format of the point, adding one when it has none.</summary>
    /// <returns>The format.</returns>
    public DataPointFormat GetOrCreateFormat()
    {
        return Series.GetOrCreatePointFormat(Index);
    }

    /// <summary>Gets the data label of the point, adding one when it has none.</summary>
    /// <returns>The label.</returns>
    public DataLabel GetOrCreateLabel()
    {
        return Series.GetOrCreateDataLabels().GetOrCreateLabel(Index);
    }
}
