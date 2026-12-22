// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// Reads <c>c:ser</c> (tables 5.4.4 and 5.4.5, SR-CHM-034). The points, the labels, the trendlines and the error bars are kept until their mappers exist (S16.10, S16.11), as are the children
/// that the series type does not allow.
/// </summary>
internal static class SeriesReader
{
    /// <summary>The index and the order of a series without a valid one, which <see cref="SeriesIndexRepair"/> replaces.</summary>
    internal const int Missing = -1;

    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="kind">The kind of the group.</param>
    /// <returns>The detached series.</returns>
    public static ChartSeries Read(ChartReadContext content, ChartGroupKind kind)
    {
        ArgumentNullException.ThrowIfNull(content);
        bool isBar = kind is ChartGroupKind.Bar or ChartGroupKind.Bar3D;
        bool isBubble = kind == ChartGroupKind.Bubble;
        bool hasXyValues = isBubble || kind == ChartGroupKind.Scatter;
        var series = new ChartSeries(Missing, Missing, hasXyValues);
        bool smooth = false;
        bool invert = false;
        int explosion = 0;
        BarShape? shape = null;
        bool bubble3D = false;
        long points = 0;
        content.ReadElement(series, name =>
        {
            switch (name)
            {
                case "idx":
                    series.SetIndex(content.ReadIndex(series) ?? Missing);
                    return true;
                case "order":
                    series.Order = content.ReadIndex(series) ?? Missing;
                    return true;
                case "tx":
                    ChartTextSourceReader.Read(content, series.Name);
                    return true;
                case "cat" when !hasXyValues:
                case "xVal" when hasXyValues:
                    ReadValues(series.Categories);
                    return true;
                case "val" when !hasXyValues:
                case "yVal" when hasXyValues:
                    ReadValues(series.Values);
                    return true;
                case "bubbleSize" when isBubble:
                    ReadValues(series.GetOrCreateDimension(ChartDimension.BubbleSizes));
                    return true;
                case "spPr":
                    return content.ReadFormat(series.Format);
                case "invertIfNegative" when isBar || isBubble:
                    invert = content.ReadBoolean(series);
                    return true;
                case "explosion" when kind is ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.Doughnut or ChartGroupKind.OfPie:
                    explosion = content.ReadIndex(series) ?? 0;
                    return true;
                case "smooth" when kind is ChartGroupKind.Line or ChartGroupKind.Line3D or ChartGroupKind.Stock or ChartGroupKind.Scatter:
                    smooth = content.ReadBoolean(series);
                    return true;
                case "shape" when isBar:
                    shape = content.ReadToken(series, ChartSimpleTypes.BarShapes, BarShape.Box);
                    return true;
                case "bubble3D" when isBubble:
                    bubble3D = content.ReadBoolean(series);
                    return true;
                default:
                    return false;
            }
        });
        content.UsePoints(points);
        series.LoadProperties(smooth, invert, explosion, shape, bubble3D);
        return series;

        void ReadValues(ChartValues values)
        {
            DataSourceReader.Read(content, values);
            points = Math.Max(points, (long)values.PointCount * Math.Max(1, values.LevelCount));
        }
    }
}
