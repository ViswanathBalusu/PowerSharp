// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads and writes <c>c:errBars</c> (table 5.6.4, SR-CHM-056).</summary>
internal static class ErrorBarsMapper
{
    private static readonly ChartSchema s_bars = new("errDir", "errBarType", "errValType", "noEndCap", "plus", "minus", "val", "spPr");

    /// <summary>Reads the element that the reader is on into a series.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="series">The series.</param>
    /// <returns>The number of points of the longer custom dimension, which count as points of the series.</returns>
    public static long Read(ChartReadContext content, ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(series);
        string path = content.Reader.Path.ToString();
        var bars = new ErrorBars(ErrorBarDirection.Y) { NoEndCap = content.AbsentBoolean };
        ChartValues? plus = null;
        ChartValues? minus = null;
        content.ReadElement(bars, name =>
        {
            switch (name)
            {
                case "errDir":
                    bars.LoadDirection(content.ReadToken(bars, ChartSimpleTypes.ErrorBarDirections, ErrorBarDirection.Y));
                    return true;
                case "errBarType":
                    bars.Type = content.ReadToken(bars, ChartSimpleTypes.ErrorBarTypes, ErrorBarType.Both);
                    return true;
                case "errValType":
                    bars.ValueType = content.ReadToken(bars, ChartSimpleTypes.ErrorBarValueTypes, ErrorBarValueType.Fixed);
                    return true;
                case "noEndCap":
                    bars.NoEndCap = content.ReadBoolean(bars);
                    return true;
                case "plus":
                    plus = ReadValues(ChartDimension.ErrorPlus);
                    return true;
                case "minus":
                    minus = ReadValues(ChartDimension.ErrorMinus);
                    return true;
                case "val":
                    bars.Value = content.ReadAmount(bars);
                    return true;
                case "spPr":
                    return content.ReadFormat(bars.Format);
                default:
                    return false;
            }
        });
        bars.LoadCustomValues(plus, minus);
        if (series.FindErrorBars(bars.Direction) is null)
        {
            series.ErrorBarList.AttachLastForRead(bars);
        }
        else
        {
            // Nothing uses it, but a save writes it.
            content.Report(ChartDiagnostics.InvalidChartValue, path);
            series.RepeatedErrorBarList.AttachLastForRead(bars);
        }

        return Math.Max(plus?.PointCount ?? 0, minus?.PointCount ?? 0);

        ChartValues ReadValues(ChartDimension dimension)
        {
            var values = new ChartValues(dimension);
            DataSourceReader.Read(content, values);
            return values;
        }
    }

    /// <summary>Adds the elements of a series.</summary>
    /// <param name="children">The children of <c>c:ser</c>.</param>
    /// <param name="series">The series.</param>
    public static void Add(ChartChildren children, ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(series);
        foreach (ErrorBars bars in series.ErrorBarList.Concat(series.RepeatedErrorBarList))
        {
            children.Element("errBars", bars, s_bars, own => AddContent(own, bars, series.GroupOrNull?.Kind));
        }
    }

    private static void AddContent(ChartChildren children, ErrorBars bars, ChartGroupKind? kind)
    {
        if (children.WasRead("errDir") || bars.Direction == ErrorBarDirection.X || kind is ChartGroupKind.Area or ChartGroupKind.Area3D or ChartGroupKind.Scatter or ChartGroupKind.Bubble)
        {
            children.Token("errDir", bars.Direction, ChartSimpleTypes.ErrorBarDirections);
        }

        children.Token("errBarType", bars.Type, ChartSimpleTypes.ErrorBarTypes);
        children.Token("errValType", bars.ValueType, ChartSimpleTypes.ErrorBarValueTypes);
        children.Boolean("noEndCap", bars.NoEndCap);
        DataSourceWriter.Add(children, "plus", bars.Plus);
        DataSourceWriter.Add(children, "minus", bars.Minus);
        if (bars.ValueType is not (ErrorBarValueType.Custom or ErrorBarValueType.StandardError) || bars.Value != 0 || children.WasRead("val"))
        {
            children.Double("val", bars.Value);
        }

        children.Format(bars.Format);
    }
}
