// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes an axis: the shared children, then those of its kind (tables 5.7.1 to 5.7.3, SR-CHM-060 to SR-CHM-064).</summary>
internal static class AxisWriter
{
    private static readonly ChartSchema s_categoryAxis = CreateSchema("auto", "lblAlgn", "lblOffset", "tickLblSkip", "tickMarkSkip", "noMultiLvlLbl");
    private static readonly ChartSchema s_dateAxis = CreateSchema("auto", "lblOffset", "baseTimeUnit", "majorUnit", "majorTimeUnit", "minorUnit", "minorTimeUnit");
    private static readonly ChartSchema s_seriesAxis = CreateSchema("tickLblSkip", "tickMarkSkip");
    private static readonly ChartSchema s_valueAxis = CreateSchema("crossBetween", "majorUnit", "minorUnit", "dispUnits");
    private static readonly ChartSchema s_scaling = new("logBase", "orientation", "max", "min");
    private static readonly ChartSchema s_displayUnits = new("custUnit|builtInUnit", "dispUnitsLbl");

    /// <summary>Adds an axis.</summary>
    /// <param name="children">The children of <c>c:plotArea</c>.</param>
    /// <param name="axis">The axis.</param>
    public static void Add(ChartChildren children, ChartAxis axis)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(axis);
        ChartSchema schema = axis.Kind switch
        {
            AxisKind.Category => s_categoryAxis,
            AxisKind.Date => s_dateAxis,
            AxisKind.Series => s_seriesAxis,
            _ => s_valueAxis,
        };
        children.Element(AxisKindSwitch.GetElementName(axis.Kind), axis, schema, own =>
        {
            AddShared(own, axis);
            AddOwn(own, axis);
        });
    }

    private static void AddShared(ChartChildren children, ChartAxis axis)
    {
        children.Integer("axId", axis.Id);
        children.Inline("scaling", s_scaling, own =>
        {
            AddNumber(own, "logBase", axis.Scaling.LogBase);
            own.Token("orientation", axis.Scaling.Orientation, ChartSimpleTypes.AxisOrientations);
            AddNumber(own, "max", axis.Scaling.Maximum);
            AddNumber(own, "min", axis.Scaling.Minimum);
        });
        children.Boolean("delete", axis.IsDeleted);
        children.Token("axPos", axis.Position, ChartSimpleTypes.AxisPositions);
        ChartGroupWriter.AddLines(children, "majorGridlines", axis.MajorGridlines);
        ChartGroupWriter.AddLines(children, "minorGridlines", axis.MinorGridlines);
        ChartTitleMapper.Add(children, "title", axis.Title);
        if (axis.NumberFormat is { } format)
        {
            children.Inline("numFmt", ChartSchema.Empty, null, xml =>
            {
                xml.WriteAttribute("formatCode", OoxmlValues.EncodeXstring(format.FormatCode));
                xml.WriteAttribute("sourceLinked", ChartValueFormatter.Format(format.SourceLinked));
            });
        }

        if (axis.MajorTickMark != TickMark.Cross || children.WasRead("majorTickMark"))
        {
            children.Token("majorTickMark", axis.MajorTickMark, ChartSimpleTypes.TickMarks);
        }

        if (axis.MinorTickMark != TickMark.Cross || children.WasRead("minorTickMark"))
        {
            children.Token("minorTickMark", axis.MinorTickMark, ChartSimpleTypes.TickMarks);
        }

        if (axis.TickLabelPosition != TickLabelPosition.NextTo || children.WasRead("tickLblPos"))
        {
            children.Token("tickLblPos", axis.TickLabelPosition, ChartSimpleTypes.TickLabelPositions);
        }

        children.Format(axis.Format);
        ChartTextMapper.AddFormat(children, axis.TextFormat);
        if (axis.CrossAxisId is { } cross)
        {
            children.Integer("crossAx", cross);
        }

        if (axis.CrossesAt is { } crossesAt)
        {
            children.Double("crossesAt", crossesAt);
        }
        else
        {
            // Without a place, the crossing at a value is the automatic one.
            children.Token("crosses", axis.Crosses == AxisCrosses.Value ? AxisCrosses.AutoZero : axis.Crosses, ChartSimpleTypes.AxisCrossings);
        }
    }

    private static void AddOwn(ChartChildren children, ChartAxis axis)
    {
        switch (axis.Kind)
        {
            case AxisKind.Category:
                children.Boolean("auto", axis.AutoCategoryKind);
                if (axis.LabelAlignment != LabelAlignment.Center || children.WasRead("lblAlgn"))
                {
                    children.Token("lblAlgn", axis.LabelAlignment, ChartSimpleTypes.LabelAlignments);
                }

                children.DeclaredInteger("lblOffset", axis.LabelOffset, 100);
                AddSkips(children, axis);
                children.DeclaredBoolean("noMultiLvlLbl", axis.NoMultiLevelLabels, absent: false);
                break;
            case AxisKind.Date:
                children.Boolean("auto", axis.AutoCategoryKind);
                children.DeclaredInteger("lblOffset", axis.LabelOffset, 100);
                AddTimeUnit(children, "baseTimeUnit", axis.BaseTimeUnit);
                AddNumber(children, "majorUnit", axis.MajorUnit);
                AddTimeUnit(children, "majorTimeUnit", axis.MajorTimeUnit);
                AddNumber(children, "minorUnit", axis.MinorUnit);
                AddTimeUnit(children, "minorTimeUnit", axis.MinorTimeUnit);
                break;
            case AxisKind.Series:
                AddSkips(children, axis);
                break;
            default:
                if (axis.CrossBetween is { } crossBetween)
                {
                    children.Token("crossBetween", crossBetween, ChartSimpleTypes.CrossingPlaces);
                }

                AddNumber(children, "majorUnit", axis.MajorUnit);
                AddNumber(children, "minorUnit", axis.MinorUnit);
                AddDisplayUnits(children, axis.DisplayUnits);
                break;
        }
    }

    private static void AddDisplayUnits(ChartChildren children, DisplayUnits? units)
    {
        if (units is null)
        {
            return;
        }

        if (units.BuiltIn == BuiltInDisplayUnit.Percentage)
        {
            children.Writer.ThrowNotSupported("the display unit Percentage of an axis, which only extended charts have,", "SR-CHM-063");
        }

        children.Element("dispUnits", units, s_displayUnits, own =>
        {
            AddNumber(own, "custUnit", units.Custom);
            if (units.BuiltIn is { } builtIn)
            {
                own.Token("builtInUnit", builtIn, ChartSimpleTypes.DisplayUnits);
            }

            ChartTitleMapper.Add(own, "dispUnitsLbl", units.Label, hasOverlay: false);
        });
    }

    private static void AddSkips(ChartChildren children, ChartAxis axis)
    {
        AddNumber(children, "tickLblSkip", axis.TickLabelSkip);
        AddNumber(children, "tickMarkSkip", axis.TickMarkSkip);
    }

    private static void AddTimeUnit(ChartChildren children, string name, TimeUnit? unit)
    {
        if (unit is { } value)
        {
            children.Token(name, value, ChartSimpleTypes.TimeUnits);
        }
    }

    private static void AddNumber(ChartChildren children, string name, double? value)
    {
        if (value is { } number)
        {
            children.Double(name, number);
        }
    }

    private static ChartSchema CreateSchema(params string[] own)
    {
        string[] shared =
            ["axId", "scaling", "delete", "axPos", "majorGridlines", "minorGridlines", "title", "numFmt", "majorTickMark", "minorTickMark", "tickLblPos", "spPr", "txPr", "crossAx", "crosses|crossesAt"];
        return new ChartSchema([.. shared, .. own]);
    }
}
