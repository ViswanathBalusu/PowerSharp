// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// Reads <c>c:ser</c> (tables 5.4.4 and 5.4.5, SR-CHM-034). The children that the series type does not allow are kept.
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
        bool smooth = content.AbsentBoolean && kind is (ChartGroupKind.Line or ChartGroupKind.Stock or ChartGroupKind.Scatter);
        bool invert = content.AbsentBoolean && (isBar || isBubble);
        int explosion = 0;
        BarShape? shape = null;
        bool bubble3D = false;
        long points = 0;
        var pointFormats = new Dictionary<int, DataPointFormat>();
        content.ReadElement(series, name =>
        {
            switch (name)
            {
                case "idx":
                    if (content.ReadIndex(series) is { } index)
                    {
                        series.SetIndex(index);
                    }

                    return true;
                case "order":
                    if (content.ReadIndex(series) is { } order)
                    {
                        series.Order = order;
                    }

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
                    return SeriesWriter.Allows(kind, name) && ReadDetail(name);
            }
        });
        series.PointFormatList.Load(pointFormats.Values);
        content.UsePoints(points);
        series.LoadProperties(smooth, invert, explosion, shape, bubble3D);
        return series;

        // What several kinds of series have.
        bool ReadDetail(string name)
        {
            switch (name)
            {
                case "marker":
                    series.LoadMarker(MarkerMapper.Read(content));
                    return true;
                case "pictureOptions":
                    series.PictureOptions = PictureOptionsMapper.Read(content, series);
                    return true;
                case "dPt":
                    DataPointMapper.Read(content, pointFormats);
                    return true;
                case "dLbls":
                    series.LoadDataLabels(DataLabelReader.Read(content, kind, isSeries: true));
                    return true;
                case "trendline":
                    series.TrendlineList.AttachLastForRead(TrendlineMapper.Read(content));
                    return true;
                case "errBars":
                    points = Math.Max(points, ErrorBarsMapper.Read(content, series));
                    return true;
                default:
                    return false;
            }
        }

        void ReadValues(ChartValues values)
        {
            DataSourceReader.Read(content, values);
            points = Math.Max(points, (long)values.PointCount * Math.Max(1, values.LevelCount));
        }
    }
}
