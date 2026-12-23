// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>The settings of a waterfall series.</summary>
public sealed class WaterfallSettings : ExtendedSeriesSettings
{
    private bool _showConnectorLines = true;

    internal WaterfallSettings()
    {
    }

    /// <inheritdoc/>
    public override ExtendedSeriesLayout Layout => ExtendedSeriesLayout.Waterfall;

    /// <summary>Gets the indices of the points that are totals, in ascending order. <see cref="ChartDataPoint.IsSubtotal"/> tells the same of one point.</summary>
    public IReadOnlyList<int> Subtotals => [.. SeriesOrNull?.Subtotals ?? []];

    /// <summary>Gets or sets a value indicating whether lines connect the bars.</summary>
    public bool ShowConnectorLines
    {
        get => _showConnectorLines;
        set => ModelProperty.Set(this, ref _showConnectorLines, value);
    }

    /// <summary>Makes a point a total, or a change again.</summary>
    /// <param name="pointIndex">The index of the point.</param>
    /// <param name="isSubtotal">Whether the point is a total.</param>
    /// <exception cref="ArgumentOutOfRangeException">The series has no such point.</exception>
    /// <exception cref="InvalidOperationException">The settings are not part of a series.</exception>
    public void SetSubtotal(int pointIndex, bool isSubtotal)
    {
        ChartSeries series = SeriesOrNull ?? throw new InvalidOperationException("The settings are not part of a series.");
        series.Points[pointIndex].IsSubtotal = isSubtotal;
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return new WaterfallSettings { _showConnectorLines = _showConnectorLines };
    }
}
