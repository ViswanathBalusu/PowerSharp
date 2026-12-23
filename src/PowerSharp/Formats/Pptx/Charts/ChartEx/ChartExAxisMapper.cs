// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts.ChartEx;

/// <summary>Reads and writes <c>cx:axis</c> (table 5.11.5, SR-CHM-105).</summary>
internal static class ChartExAxisMapper
{
    private static readonly ChartSchema s_axis = new(
        "catScaling|valScaling", "title", "units", "majorGridlines", "minorGridlines", "majorTickMarks", "minorTickMarks", "tickLabels", "numFmt", "spPr", "txPr");

    private static readonly ChartSchema s_units = new("unitsLabel");

    private static readonly ImmutableArray<(string Token, BuiltInDisplayUnit Value)> s_displayUnits = [.. ChartSimpleTypes.DisplayUnits, ("percentage", BuiltInDisplayUnit.Percentage)];

    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="plotArea">The plot area, which gets the axis.</param>
    /// <returns><see langword="false"/> when the axis has no ID of its own, so that it is kept as it is.</returns>
    public static bool Read(ChartReadContext content, PlotArea plotArea)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(plotArea);
        if (ChartExAttributes.ReadUnsigned(content, "id") is not { } id || plotArea.FindAxis(id) is not null)
        {
            content.Report(ChartDiagnostics.InvalidChartValue);
            return false;
        }

        var axis = new ChartAxis(id, AxisKind.Category)
        {
            IsHidden = ChartExAttributes.ReadBoolean(content, "hidden") ?? false,
            MajorTickMark = TickMark.None,
            MinorTickMark = TickMark.None,
            TickLabelPosition = TickLabelPosition.None,
        };
        ChartLines? major = null;
        ChartLines? minor = null;
        bool hasScaling = false;
        content.ReadElement(
            axis,
            name =>
            {
                switch (name)
                {
                    case "catScaling" when !hasScaling:
                        hasScaling = true;
                        ReadCategoryScaling(content, axis);
                        return true;
                    case "valScaling" when !hasScaling:
                        hasScaling = true;
                        ReadValueScaling(content, axis);
                        return true;
                    case "title":
                        axis.LoadTitle(ChartExTextElementsMapper.ReadTitle(content));
                        return true;
                    case "units":
                        return ReadUnits(content, axis);
                    case "majorGridlines":
                        major = content.ReadLines();
                        return true;
                    case "minorGridlines":
                        minor = content.ReadLines();
                        return true;
                    case "majorTickMarks":
                        axis.MajorTickMark = ReadTickMark(content, axis);
                        return true;
                    case "minorTickMarks":
                        axis.MinorTickMark = ReadTickMark(content, axis);
                        return true;
                    case "tickLabels":
                        axis.TickLabelPosition = TickLabelPosition.NextTo;
                        return content.ReadEmpty(axis);
                    case "numFmt":
                        axis.NumberFormat = ChartNumberFormatMapper.Read(content, axis);
                        return axis.NumberFormat is not null;
                    case "spPr":
                        return content.ReadFormat(axis.Format);
                    case "txPr":
                        return ChartTextMapper.ReadFormat(content, axis.TextFormat);
                    default:
                        return false;
                }
            },
            static (namespaceUri, name) => namespaceUri.Length == 0 && name is "id" or "hidden");
        axis.LoadGridlines(major, minor);
        plotArea.AxisList.AttachLastForRead(axis);
        return true;
    }

    /// <summary>Adds the element.</summary>
    /// <param name="children">The children of <c>cx:plotArea</c>.</param>
    /// <param name="axis">The axis.</param>
    public static void Add(ChartChildren children, ChartAxis axis)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(axis);
        children.Element("axis", axis, s_axis, own => AddChildren(own, axis), xml =>
        {
            xml.WriteAttribute("id", ChartExAttributes.Format(axis.Id));
            ChartExAttributes.Write(xml, axis, "hidden", ChartValueFormatter.Format(axis.IsHidden), !axis.IsHidden);
        });
    }

    private static void AddChildren(ChartChildren own, ChartAxis axis)
    {
        if (axis.Kind == AxisKind.Value)
        {
            KeptChartContent? kept = own.FindKept("valScaling");
            own.Inline("valScaling", ChartSchema.Empty, null, xml =>
            {
                ChartExAttributes.WriteNumber(xml, kept, "max", axis.Scaling.Maximum);
                ChartExAttributes.WriteNumber(xml, kept, "min", axis.Scaling.Minimum);
                ChartExAttributes.WriteNumber(xml, kept, "majorUnit", axis.MajorUnit);
                ChartExAttributes.WriteNumber(xml, kept, "minorUnit", axis.MinorUnit);
            });
        }
        else
        {
            KeptChartContent? kept = own.FindKept("catScaling");
            own.Inline("catScaling", ChartSchema.Empty, null, xml =>
            {
                if (kept?.Text is { } text && ToPercent(text) == axis.CategoryGapWidth)
                {
                    xml.WriteAttribute("gapWidth", text);
                }
                else
                {
                    ChartExAttributes.WriteNumber(xml, kept, "gapWidth", axis.CategoryGapWidth / 100d);
                }
            });
        }

        ChartExTextElementsMapper.AddTitle(own, "title", axis.Title, isAxis: true);
        AddUnits(own, axis.DisplayUnits);
        ChartGroupWriter.AddLines(own, "majorGridlines", axis.MajorGridlines);
        ChartGroupWriter.AddLines(own, "minorGridlines", axis.MinorGridlines);
        AddTickMark(own, "majorTickMarks", axis.MajorTickMark);
        AddTickMark(own, "minorTickMarks", axis.MinorTickMark);
        if (axis.TickLabelPosition != TickLabelPosition.None)
        {
            own.Inline("tickLabels", ChartSchema.Empty, null);
        }

        ChartNumberFormatMapper.Add(own, axis.NumberFormat);
        own.Format(axis.Format);
        ChartExTextElementsMapper.AddFormat(own, axis.TextFormat);
    }

    // The file has a ratio and the model a percentage.
    private static void ReadCategoryScaling(ChartReadContext content, ChartAxis axis)
    {
        axis.LoadKind(AxisKind.Category);
        string? text = content.Reader.GetAttribute("gapWidth");
        if (ChartExAttributes.ReadNumber(content, "gapWidth") is not null)
        {
            axis.CategoryGapWidth = ToPercent(text!);
            if (axis.CategoryGapWidth is null)
            {
                content.Report(ChartDiagnostics.InvalidChartValue);
            }
        }

        content.ReadInto(axis, isKnownAttribute: static (namespaceUri, name) => namespaceUri.Length == 0 && name == "gapWidth", isAlwaysKept: true);
        axis.KeptChildren["catScaling"].Text = text;
    }

    private static int? ToPercent(string ratio)
    {
        return ChartSimpleTypes.ParseDouble(ratio) is >= 0 and < int.MaxValue / 100 and { } number ? (int)Math.Round(number * 100, MidpointRounding.AwayFromZero) : null;
    }

    private static void ReadValueScaling(ChartReadContext content, ChartAxis axis)
    {
        axis.LoadKind(AxisKind.Value);
        var scaling = new AxisScaling(Minimum: ChartExAttributes.ReadNumber(content, "min"), Maximum: ChartExAttributes.ReadNumber(content, "max"));
        if (scaling.AreBoundsValid)
        {
            axis.LoadScaling(scaling);
        }
        else
        {
            content.Report(ChartDiagnostics.InvalidChartValue);
        }

        axis.MajorUnit = ReadUnit(content, "majorUnit");
        axis.MinorUnit = ReadUnit(content, "minorUnit");
        content.ReadInto(axis, isKnownAttribute: static (namespaceUri, name) => namespaceUri.Length == 0 && name is "min" or "max" or "majorUnit" or "minorUnit");
    }

    private static double? ReadUnit(ChartReadContext content, string name)
    {
        double? unit = ChartExAttributes.ReadNumber(content, name);
        if (unit <= 0)
        {
            content.Report(ChartDiagnostics.InvalidChartValue);
            return null;
        }

        return unit;
    }

    private static bool ReadUnits(ChartReadContext content, ChartAxis axis)
    {
        if (axis.Kind != AxisKind.Value || ChartExAttributes.ReadToken(content, "unit", s_displayUnits) is not { } unit)
        {
            return false;
        }

        ChartTitle? label = null;
        var units = new DisplayUnits(unit, showLabel: false);
        content.ReadElement(
            units,
            name =>
            {
                if (name != "unitsLabel")
                {
                    return false;
                }

                label = ChartExTextElementsMapper.ReadTitle(content);
                return true;
            },
            static (namespaceUri, name) => namespaceUri.Length == 0 && name == "unit");
        units.Load(unit, null, label);
        axis.DisplayUnits = units;
        return true;
    }

    private static void AddUnits(ChartChildren children, DisplayUnits? units)
    {
        if (units is null)
        {
            return;
        }

        if (units.BuiltIn is not { } unit)
        {
            children.Writer.ThrowNotSupported("a display unit that is a number, which only classic charts have,", "SR-CHM-105");
            return;
        }

        children.Element(
            "units",
            units,
            s_units,
            own => ChartExTextElementsMapper.AddTitle(own, "unitsLabel", units.Label, isAxis: true),
            xml => xml.WriteAttribute("unit", ChartValueFormatter.Format(unit, s_displayUnits)));
    }

    private static TickMark ReadTickMark(ChartReadContext content, ChartAxis axis)
    {
        TickMark mark = ChartExAttributes.ReadToken(content, "type", ChartSimpleTypes.TickMarks) ?? TickMark.None;
        content.ReadInto(axis, isKnownAttribute: static (namespaceUri, name) => namespaceUri.Length == 0 && name == "type");
        return mark;
    }

    private static void AddTickMark(ChartChildren children, string name, TickMark mark)
    {
        if (mark != TickMark.None || children.WasRead(name))
        {
            children.Inline(name, ChartSchema.Empty, null, xml => xml.WriteAttribute("type", ChartValueFormatter.Format(mark, ChartSimpleTypes.TickMarks)));
        }
    }
}
