// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads and writes <c>c:trendline</c> with its label (table 5.6.3, SR-CHM-055).</summary>
internal static class TrendlineMapper
{
    private static readonly ChartSchema s_trendline =
        new("name", "spPr", "trendlineType", "order", "period", "forward", "backward", "intercept", "dispRSqr", "dispEq", "trendlineLbl");

    private static readonly ChartSchema s_label = new("layout", "tx", "numFmt", "spPr", "txPr");

    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <returns>The detached trendline.</returns>
    public static Trendline Read(ChartReadContext content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var trendline = new Trendline(TrendlineType.Linear) { DisplayRSquared = content.AbsentBoolean, DisplayEquation = content.AbsentBoolean };
        content.ReadElement(trendline, name =>
        {
            switch (name)
            {
                case "name":
                    trendline.Name = content.ReadString(trendline);
                    return true;
                case "spPr":
                    return content.ReadFormat(trendline.Format);
                case "trendlineType":
                    trendline.Type = content.ReadToken(trendline, ChartSimpleTypes.TrendlineTypes, TrendlineType.Linear);
                    return true;
                case "order":
                    trendline.Order = content.ReadInteger(trendline, 2, 2, 6);
                    return true;
                case "period":
                    trendline.Period = content.ReadInteger(trendline, 2, 2, 255);
                    return true;
                case "forward":
                    trendline.Forward = content.ReadAmount(trendline);
                    return true;
                case "backward":
                    trendline.Backward = content.ReadAmount(trendline);
                    return true;
                case "intercept":
                    trendline.Intercept = content.ReadDouble(trendline);
                    return true;
                case "dispRSqr":
                    trendline.DisplayRSquared = content.ReadBoolean(trendline);
                    return true;
                case "dispEq":
                    trendline.DisplayEquation = content.ReadBoolean(trendline);
                    return true;
                case "trendlineLbl":
                    trendline.LoadLabel(ReadLabel(content));
                    return true;
                default:
                    return false;
            }
        });
        return trendline;
    }

    /// <summary>Adds the elements of a series.</summary>
    /// <param name="children">The children of <c>c:ser</c>.</param>
    /// <param name="series">The series.</param>
    public static void Add(ChartChildren children, ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(series);
        foreach (Trendline trendline in series.TrendlineList)
        {
            children.Element("trendline", trendline, s_trendline, own => AddContent(own, trendline));
        }
    }

    private static void AddContent(ChartChildren children, Trendline trendline)
    {
        if (trendline.Name is { } name)
        {
            children.Content("name", name);
        }

        children.Format(trendline.Format);
        children.Token("trendlineType", trendline.Type, ChartSimpleTypes.TrendlineTypes);
        if (trendline.Type == TrendlineType.Polynomial || children.WasRead("order"))
        {
            children.Integer("order", trendline.Order);
        }

        if (trendline.Type == TrendlineType.MovingAverage || children.WasRead("period"))
        {
            children.Integer("period", trendline.Period);
        }

        if (trendline.Forward != 0 || children.WasRead("forward"))
        {
            children.Double("forward", trendline.Forward);
        }

        if (trendline.Backward != 0 || children.WasRead("backward"))
        {
            children.Double("backward", trendline.Backward);
        }

        if (trendline.Intercept is { } intercept)
        {
            children.Double("intercept", intercept);
        }

        children.Boolean("dispRSqr", trendline.DisplayRSquared);
        children.Boolean("dispEq", trendline.DisplayEquation);
        if (trendline.Label is { } label)
        {
            children.Element("trendlineLbl", label, s_label, own =>
            {
                ManualLayoutMapper.Add(own, label.Layout);
                ChartTextMapper.AddText(own, label.Text);
                ChartNumberFormatMapper.Add(own, label.NumberFormat);
                own.Format(label.Format);
                ChartTextMapper.AddFormat(own, label.TextFormat);
            });
        }
    }

    private static TrendlineLabel ReadLabel(ChartReadContext content)
    {
        var label = new TrendlineLabel();
        content.ReadElement(label, name =>
        {
            switch (name)
            {
                case "layout":
                    label.Layout = ManualLayoutMapper.Read(content, label);
                    return true;
                case "tx":
                    ChartTextSourceReader.Read(content, label.EnsureText());
                    return true;
                case "numFmt":
                    label.NumberFormat = ChartNumberFormatMapper.Read(content, label);
                    return label.NumberFormat is not null;
                case "spPr":
                    return content.ReadFormat(label.Format);
                case "txPr":
                    return ChartTextMapper.ReadFormat(content, label.TextFormat);
                default:
                    return false;
            }
        });
        return label;
    }
}
