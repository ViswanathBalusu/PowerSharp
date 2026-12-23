// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Charts;

/// <summary>The settings of a funnel series.</summary>
public sealed class FunnelSettings : ExtendedSeriesSettings
{
    internal FunnelSettings()
    {
    }

    /// <inheritdoc/>
    public override ExtendedSeriesLayout Layout => ExtendedSeriesLayout.Funnel;

    /// <summary>Gets or sets the gap between the bars in percent of their width, or <see langword="null"/> for the automatic one. It is <see cref="ChartAxis.CategoryGapWidth"/> of the category axis.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    /// <exception cref="InvalidOperationException">The chart has no category axis.</exception>
    public int? GapWidth
    {
        get => FindAxis()?.CategoryGapWidth;
        set
        {
            ChartAxis axis = FindAxis() ?? throw new InvalidOperationException("The funnel has no category axis, which holds the gap width.");
            axis.CategoryGapWidth = value;
        }
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return new FunnelSettings();
    }

    private ChartAxis? FindAxis()
    {
        foreach (ChartAxis axis in SeriesOrNull?.GroupOrNull?.Axes ?? [])
        {
            if (axis.Kind == AxisKind.Category)
            {
                return axis;
            }
        }

        return null;
    }
}
