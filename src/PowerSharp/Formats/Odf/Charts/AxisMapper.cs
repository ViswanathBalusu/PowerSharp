// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;

namespace PowerSharp.Formats.Odf.Charts;

/// <summary>Maps the axes of a chart (FR-ODP-274).</summary>
internal static class AxisMapper
{
    /// <summary>Gets the axis of the model for an axis of the document.</summary>
    /// <param name="node">The <c>chart:axis</c>.</param>
    /// <param name="plotArea">The plot area with its groups.</param>
    /// <returns>The axis, or <see langword="null"/> when no series is on such an axis.</returns>
    public static ChartAxis? Find(OdfChartNode node, PlotArea plotArea)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(plotArea);
        bool isSecondary = node.Get("name")?.StartsWith("secondary", StringComparison.Ordinal) == true;
        return node.Get("dimension") switch
        {
            "x" => plotArea.GetAxis(isSecondary ? AxisRole.SecondaryCategory : AxisRole.PrimaryCategory),
            "y" => plotArea.GetAxis(isSecondary ? AxisRole.SecondaryValue : AxisRole.PrimaryValue),
            "z" => plotArea.GetAxis(AxisRole.Series),
            _ => null,
        };
    }

    /// <summary>Maps an axis.</summary>
    /// <param name="node">The <c>chart:axis</c>.</param>
    /// <param name="axis">The axis.</param>
    /// <param name="hasDates">Whether the categories of the axis are dates.</param>
    public static void Map(OdfChartNode node, ChartAxis axis, bool hasDates)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(axis);
        OdfChartStyle style = node.GetStyle();
        axis.IsDeleted = style.GetFlag("visible") == false;
        axis.SetGridlines(major: false, minor: false);
        foreach (OdfChartNode grid in node.FindAll("grid"))
        {
            bool isMinor = grid.Get("class") == "minor";
            axis.SetGridlines(axis.MajorGridlines is not null || !isMinor, axis.MinorGridlines is not null || isMinor);
            ChartFormattingMapper.ApplyLine(grid.GetStyle(), (isMinor ? axis.MinorGridlines : axis.MajorGridlines)!.Format);
        }

        if (axis.Kind == AxisKind.Category && hasDates)
        {
            axis.SetCategoryKind(AxisKind.Date);
        }

        MapScale(style, axis);
        MapLabels(style, axis);
        MapCrossing(style, axis);
        axis.MajorTickMark = MapTicks(style, "major", axis.MajorTickMark);
        axis.MinorTickMark = MapTicks(style, "minor", axis.MinorTickMark);
        ChartFormattingMapper.ApplyLine(style, axis.Format);
        style.ApplyText(axis.TextFormat);
        if (node.Find("title") is { } title && title.TakeText() is { } text)
        {
            ChartTitle target = axis.SetTitle(string.Empty);
            ChartLayoutMapper.MapTitle(title, text, target, null);
        }
    }

    /// <summary>Gets the angle of the model for an angle of ODF, which turns the other way.</summary>
    /// <param name="degrees">The angle from 0 to less than 360.</param>
    /// <returns>The degrees from more than -180 to 180.</returns>
    public static double ToClockwise(double degrees)
    {
        double angle = degrees > 180 ? 360 - degrees : -degrees;
        return angle == -180 ? 180 : angle;
    }

    private static void MapScale(OdfChartStyle style, ChartAxis axis)
    {
        bool isValue = axis.Kind == AxisKind.Value;
        double? minimum = isValue || axis.Kind == AxisKind.Date ? style.GetNumber("minimum") : null;
        double? maximum = isValue || axis.Kind == AxisKind.Date ? style.GetNumber("maximum") : null;
        double? logarithm = isValue && style.GetFlag("logarithmic") == true ? 10 : null;
        if (minimum >= maximum)
        {
            OdfValueSupport.ReportInvalid(style.Part.Scope, "chart:maximum", style.Location);
            maximum = null;
        }

        axis.Scaling = new AxisScaling(style.GetFlag("reverse-direction") == true ? AxisOrientation.MaxMin : AxisOrientation.MinMax, minimum, maximum, logarithm);
        if (!isValue || style.GetNumber("interval-major") is not { } major || major <= 0)
        {
            return;
        }

        axis.MajorUnit = major;
        if (logarithm is null && style.GetInteger("interval-minor-divisor") is { } divisor && divisor > 1)
        {
            axis.MinorUnit = major / divisor;
        }
    }

    private static void MapLabels(OdfChartStyle style, ChartAxis axis)
    {
        switch (style.GetFlag("display-label"))
        {
            case false:
                axis.TickLabelPosition = TickLabelPosition.None;
                break;
            default:
                axis.TickLabelPosition = style.Get("axis-label-position") switch
                {
                    "outside-start" => TickLabelPosition.Low,
                    "outside-end" => TickLabelPosition.High,
                    _ => TickLabelPosition.NextTo,
                };
                if (style.Get("axis-label-position") == "near-axis-other-side")
                {
                    Report(style, "axisLabelPosition");
                }

                break;
        }

        if (style.GetDegrees(OdfNamespace.Style, "rotation-angle") is { } degrees)
        {
            double angle = ToClockwise(degrees);
            if (Math.Abs(angle) > 90)
            {
                Report(style, "axisLabelAngle");
            }
            else
            {
                axis.TickLabelRotation = Angle.FromDegrees(angle);
            }
        }

        if (style.GetNumberFormat() is { } code)
        {
            axis.NumberFormat = new AxisNumberFormat(code, style.GetFlag("link-data-style-to-source") ?? false);
        }
    }

    // The position is where this axis crosses the other one, as c:crosses says too.
    private static void MapCrossing(OdfChartStyle style, ChartAxis axis)
    {
        string? position = style.Get("axis-position");
        switch (position)
        {
            case "start":
                axis.Crosses = AxisCrosses.Minimum;
                break;
            case "end":
                axis.Crosses = AxisCrosses.Maximum;
                break;
            default:
                double? value = position is null ? null : style.GetNumber("axis-position");
                if (value is { } at && at != 0)
                {
                    axis.CrossesAt = at;
                }
                else if (value is not null)
                {
                    axis.Crosses = AxisCrosses.AutoZero;
                }

                break;
        }

        // The origin of a value axis is where older files let the other axis cross.
        if (axis.Kind == AxisKind.Value && style.GetNumber("origin") is { } origin && origin != 0 && axis.CrossAxis is { } cross && cross.Crosses == AxisCrosses.AutoZero)
        {
            cross.CrossesAt = origin;
        }
    }

    private static TickMark MapTicks(OdfChartStyle style, string size, TickMark automatic)
    {
        bool? inner = style.GetFlag("tick-marks-" + size + "-inner");
        bool? outer = style.GetFlag("tick-marks-" + size + "-outer");
        return (inner, outer) switch
        {
            (null, null) => automatic,
            (true, true) => TickMark.Cross,
            (true, _) => TickMark.Inside,
            (_, true) => TickMark.Outside,
            _ => TickMark.None,
        };
    }

    private static void Report(OdfChartStyle style, string feature)
    {
        style.Part.Document.Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, style.Location, deduplicationKey: "odf.chart." + feature);
    }
}
