// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Primitives;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads the children that not all the axis elements have (table 5.7.2, SR-CHM-064), and the text format, whose rotation has a range on an axis (SR-CHM-063).</summary>
internal static class AxisKindReader
{
    private static readonly Angle s_quarter = Angle.FromDegrees(90);

    /// <summary>Reads a child.</summary>
    /// <param name="content">The context of the part, on the start tag.</param>
    /// <param name="axis">The axis.</param>
    /// <param name="name">The local name.</param>
    /// <returns><see langword="false"/> for a child that the kind of the axis does not have, and for a value that has to be ignored; both are kept.</returns>
    public static bool Read(ChartReadContext content, ChartAxis axis, string name)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(axis);
        if (!AxisKindSwitch.Has(axis.Kind, name))
        {
            return false;
        }

        switch (name)
        {
            case "auto":
                axis.AutoCategoryKind = content.ReadBoolean(axis);
                return true;
            case "lblAlgn":
                axis.LabelAlignment = content.ReadToken(axis, ChartSimpleTypes.LabelAlignments, LabelAlignment.Center);
                return true;
            case "lblOffset":
                axis.LabelOffset = content.ReadInteger(axis, 100, 0, 1000, allowsPercent: true);
                return true;
            case "tickLblSkip":
                axis.TickLabelSkip = content.ReadInteger(axis, 1, 1, int.MaxValue);
                return true;
            case "tickMarkSkip":
                axis.TickMarkSkip = content.ReadInteger(axis, 1, 1, int.MaxValue);
                return true;
            case "noMultiLvlLbl":
                axis.NoMultiLevelLabels = content.ReadBoolean(axis);
                return true;
            case "baseTimeUnit":
                axis.BaseTimeUnit = ReadTimeUnit(content, axis);
                return true;
            case "majorTimeUnit":
                axis.MajorTimeUnit = ReadTimeUnit(content, axis);
                return true;
            case "minorTimeUnit":
                axis.MinorTimeUnit = ReadTimeUnit(content, axis);
                return true;
            case "majorUnit":
                axis.MajorUnit = AxisScalingReader.ReadPositive(content, axis);
                return axis.MajorUnit is not null;
            case "minorUnit":
                axis.MinorUnit = AxisScalingReader.ReadPositive(content, axis);
                return axis.MinorUnit is not null;
            case "crossBetween":
                axis.CrossBetween = content.ReadToken(axis, ChartSimpleTypes.CrossingPlaces, CrossBetween.Between);
                return true;
            case "dispUnits":
                axis.DisplayUnits = AxisScalingReader.ReadDisplayUnits(content);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Reads <c>c:txPr</c>. The value -60000000, which Office writes for an automatic rotation, stays as it is, and <see cref="ChartAxis.TickLabelRotation"/> gives <see langword="null"/> for it.</summary>
    /// <param name="content">The context of the part, on the start tag.</param>
    /// <param name="axis">The axis.</param>
    public static void ReadTextFormat(ChartReadContext content, ChartAxis axis)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(axis);
        _ = ChartTextMapper.ReadFormat(content, axis.TextFormat);
        if (axis.TickLabelRotation is { } rotation && (rotation < -s_quarter || rotation > s_quarter))
        {
            axis.TickLabelRotation = rotation < Angle.Zero ? -s_quarter : s_quarter;
            content.Report(ChartDiagnostics.InvalidChartValue);
        }
    }

    private static TimeUnit ReadTimeUnit(ChartReadContext content, ChartAxis axis)
    {
        return content.ReadToken(axis, ChartSimpleTypes.TimeUnits, TimeUnit.Days);
    }
}
