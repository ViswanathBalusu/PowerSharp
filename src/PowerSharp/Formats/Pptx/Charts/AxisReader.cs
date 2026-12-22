// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads <c>c:catAx</c>, <c>c:dateAx</c>, <c>c:serAx</c> and <c>c:valAx</c>: the children that they share (table 5.7.1, SR-CHM-060). <see cref="AxisKindReader"/> reads the others.</summary>
internal static class AxisReader
{
    /// <summary>Reads an axis.</summary>
    /// <param name="content">The context of the part, on the start tag.</param>
    /// <param name="kind">The kind that the element has.</param>
    /// <returns>The axis. <see cref="AxisReferenceResolver"/> checks its references when the whole plot area is read.</returns>
    public static ChartAxis Read(ChartReadContext content, AxisKind kind)
    {
        ArgumentNullException.ThrowIfNull(content);
        var axis = new ChartAxis(0, kind);
        bool hasCrossing = false;
        content.ReadElement(axis, name =>
        {
            switch (name)
            {
                case "axId":
                    axis.LoadId(content.ReadUnsigned(axis) ?? 0);
                    return true;
                case "scaling":
                    axis.LoadScaling(AxisScalingReader.Read(content, axis));
                    return true;
                case "delete":
                    axis.IsDeleted = content.ReadBoolean(axis);
                    return true;
                case "axPos":
                    axis.Position = content.ReadToken(axis, ChartSimpleTypes.AxisPositions, axis.Position);
                    return true;
                case "majorGridlines":
                    axis.LoadGridlines(content.ReadLines(), axis.MinorGridlines);
                    return true;
                case "minorGridlines":
                    axis.LoadGridlines(axis.MajorGridlines, content.ReadLines());
                    return true;
                case "title":
                    axis.LoadTitle(ChartTitleMapper.Read(content));
                    return true;
                case "numFmt":
                    return ReadNumberFormat(content, axis);
                case "majorTickMark":
                    axis.MajorTickMark = content.ReadToken(axis, ChartSimpleTypes.TickMarks, TickMark.Cross);
                    return true;
                case "minorTickMark":
                    axis.MinorTickMark = content.ReadToken(axis, ChartSimpleTypes.TickMarks, TickMark.Cross);
                    return true;
                case "tickLblPos":
                    axis.TickLabelPosition = content.ReadToken(axis, ChartSimpleTypes.TickLabelPositions, TickLabelPosition.NextTo);
                    return true;
                case "spPr":
                    return content.ReadFormat(axis.Format);
                case "txPr":
                    AxisKindReader.ReadTextFormat(content, axis);
                    return true;
                case "crossAx":
                    axis.CrossAxisId = content.ReadUnsigned(axis);
                    return true;
                case "crosses" or "crossesAt" when !hasCrossing:
                    hasCrossing = AxisScalingReader.ReadCrossing(content, axis, name);
                    return hasCrossing;
                default:
                    return AxisKindReader.Read(content, axis, name);
            }
        });
        return axis;
    }

    // Without its required code the element says nothing, and is kept.
    private static bool ReadNumberFormat(ChartReadContext content, ChartAxis axis)
    {
        if (content.Reader.GetAttribute("formatCode") is not { } code)
        {
            content.Report(ChartDiagnostics.InvalidChartValue);
            return false;
        }

        bool? isLinked = content.Reader.GetAttribute("sourceLinked") is { } text ? ChartSimpleTypes.ParseBoolean(text) : false;
        if (isLinked is null)
        {
            content.Report(ChartDiagnostics.InvalidChartValue);
        }

        axis.NumberFormat = new AxisNumberFormat(OoxmlValues.DecodeXstring(code).Value, isLinked ?? false);
        content.ReadInto(axis, isKnownAttribute: static (namespaceUri, name) => namespaceUri.Length == 0 && name is "formatCode" or "sourceLinked");
        return true;
    }
}
