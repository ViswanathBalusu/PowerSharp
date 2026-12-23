// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;

namespace PowerSharp.Charts;

/// <summary>Makes the frames of new charts (FR-CHM-230, FR-CHM-231).</summary>
internal static class ChartFactory
{
    /// <summary>Gets the URI of the graphic data of a chart (SR-CHM-008).</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The URI.</returns>
    public static string GetGraphicDataUri(ChartKind kind)
    {
        return kind == ChartKind.Extended ? "http://schemas.microsoft.com/office/drawing/2014/chartex" : "http://schemas.openxmlformats.org/drawingml/2006/chart";
    }

    /// <summary>Makes a detached frame with a new chart: groups, axes, options, workbook and caches.</summary>
    /// <param name="type">The type.</param>
    /// <param name="data">The data, or <see langword="null"/> for the sample of the type.</param>
    /// <returns>The frame, without a place on the slide.</returns>
    public static ChartFrame Create(ChartType type, NewChartData? data)
    {
        ModelProperty.ThrowIfUndefined(type, nameof(type));
        if (ChartPresets.Find(type) is null)
        {
            throw new ArgumentException("A chart cannot be made with the type " + type + "; it has no series type of its own. Make the chart with one type and give a series another one.", nameof(type));
        }

        if (data is not null)
        {
            Check(type, data);
        }

        var chart = new Chart(ChartTypeDeriver.IsExtended(type) ? ChartKind.Extended : ChartKind.Classic);
        var frame = new ChartFrame(GetGraphicDataUri(chart.Kind), chart);
        ChartPresets.FillNew(chart, type, data ?? ChartSampleData.Get(type));
        return frame;
    }

    private static void Check(ChartType type, NewChartData data)
    {
        ChartTypeTraits traits = ChartTypes.GetTraits(type);
        ArgumentNullException.ThrowIfNull(data.Series, nameof(data));
        if (data.Series.Count < traits.MinSeries || data.Series.Count > traits.MaxSeries)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"A chart of the type {type} has from {traits.MinSeries} to {traits.MaxSeries} series, and the data has {data.Series.Count}."),
                nameof(data));
        }

        if (data.Series.Any(static series => series?.Name is null || series.Values is null))
        {
            throw new ArgumentException("Every series needs a name and values.", nameof(data));
        }

        if ((data.Levels is null ? 0 : 1) + (data.Dates is null ? 0 : 1) + (data.XValues is null ? 0 : 1) > 1)
        {
            throw new ArgumentException("The data can have levels, dates or X values, but only one of them.", nameof(data));
        }

        if (data.XValues is not null != traits.UsesXValues)
        {
            throw new ArgumentException(traits.UsesXValues ? "A chart of the type " + type + " needs X values." : "Only scatter and bubble charts have X values; give the type " + type + " levels or dates.", nameof(data));
        }

        if (data.Series.Any(series => series.Sizes is not null != traits.UsesBubbleSizes || (series.Sizes is { } sizes && sizes.Count != series.Values.Count)))
        {
            throw new ArgumentException(traits.UsesBubbleSizes ? "Every series of a bubble chart needs a size for each value." : "Only bubble charts have sizes of their own; the values are the sizes of a treemap or sunburst.", nameof(data));
        }

        if (type is ChartType.Treemap or ChartType.Sunburst or ChartType.RegionMap && data.Levels is null)
        {
            throw new ArgumentException("A chart of the type " + type + " needs categories.", nameof(data));
        }
    }
}
