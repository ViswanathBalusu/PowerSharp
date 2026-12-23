// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes the chart-group elements (SR-CHM-031 to SR-CHM-033, SR-CHM-131). The counterpart of <see cref="ChartGroupReader"/>.</summary>
internal static class ChartGroupWriter
{
    private const int DefaultGap = 150;

    private static readonly ChartSchema s_bar = new("barDir", "grouping", "varyColors", "ser", "dLbls", "gapWidth", "overlap", "serLines", "axId");
    private static readonly ChartSchema s_bar3D = new("barDir", "grouping", "varyColors", "ser", "dLbls", "gapWidth", "gapDepth", "shape", "axId");
    private static readonly ChartSchema s_line = new("grouping", "varyColors", "ser", "dLbls", "dropLines", "hiLowLines", "upDownBars", "marker", "smooth", "axId");
    private static readonly ChartSchema s_line3D = new("grouping", "varyColors", "ser", "dLbls", "dropLines", "gapDepth", "axId");
    private static readonly ChartSchema s_stock = new("ser", "dLbls", "dropLines", "hiLowLines", "upDownBars", "axId");
    private static readonly ChartSchema s_area = new("grouping", "varyColors", "ser", "dLbls", "dropLines", "axId");
    private static readonly ChartSchema s_area3D = new("grouping", "varyColors", "ser", "dLbls", "dropLines", "gapDepth", "axId");
    private static readonly ChartSchema s_pie = new("varyColors", "ser", "dLbls", "firstSliceAng");
    private static readonly ChartSchema s_pie3D = new("varyColors", "ser", "dLbls");
    private static readonly ChartSchema s_doughnut = new("varyColors", "ser", "dLbls", "firstSliceAng", "holeSize");
    private static readonly ChartSchema s_ofPie = new("ofPieType", "varyColors", "ser", "dLbls", "gapWidth", "splitType", "splitPos", "custSplit", "secondPieSize", "serLines");
    private static readonly ChartSchema s_radar = new("radarStyle", "varyColors", "ser", "dLbls", "axId");
    private static readonly ChartSchema s_scatter = new("scatterStyle", "varyColors", "ser", "dLbls", "axId");
    private static readonly ChartSchema s_surface = new("wireframe", "ser", "bandFmts", "axId");
    private static readonly ChartSchema s_bubble = new("varyColors", "ser", "dLbls", "bubble3D", "bubbleScale", "showNegBubbles", "sizeRepresents", "axId");

    private static readonly ChartSchema s_format = new("spPr");
    private static readonly ChartSchema s_upDownBars = new("gapWidth", "upBars", "downBars");
    private static readonly ChartSchema s_customSplit = new("secondPiePt");
    private static readonly ChartSchema s_bandFormats = new("bandFmt");
    private static readonly ChartSchema s_band = new("idx", "spPr");

    /// <summary>Adds a chart group.</summary>
    /// <param name="children">The children of <c>c:plotArea</c>.</param>
    /// <param name="group">The group.</param>
    public static void Add(ChartChildren children, ChartGroup group)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(group);
        children.Element(ChartGroupReader.GetElementName(group.Kind), group, GetSchema(group.Kind), own => AddContent(own, group));
    }

    /// <summary>Adds the element of drop lines, high-low lines, series lines or gridlines.</summary>
    /// <param name="children">The children of the element that has them.</param>
    /// <param name="name">The local name.</param>
    /// <param name="lines">The lines, or <see langword="null"/>.</param>
    public static void AddLines(ChartChildren children, string name, ChartLines? lines)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (lines is not null)
        {
            children.Element(name, lines, s_format, own => own.Format(lines.Format));
        }
    }

    private static ChartSchema GetSchema(ChartGroupKind kind)
    {
        return kind switch
        {
            ChartGroupKind.Bar => s_bar,
            ChartGroupKind.Bar3D => s_bar3D,
            ChartGroupKind.Line => s_line,
            ChartGroupKind.Line3D => s_line3D,
            ChartGroupKind.Stock => s_stock,
            ChartGroupKind.Area => s_area,
            ChartGroupKind.Area3D => s_area3D,
            ChartGroupKind.Pie => s_pie,
            ChartGroupKind.Pie3D => s_pie3D,
            ChartGroupKind.Doughnut => s_doughnut,
            ChartGroupKind.OfPie => s_ofPie,
            ChartGroupKind.Radar => s_radar,
            ChartGroupKind.Scatter => s_scatter,
            ChartGroupKind.Surface or ChartGroupKind.Surface3D => s_surface,
            _ => s_bubble,
        };
    }

    private static void AddContent(ChartChildren children, ChartGroup group)
    {
        if (group.Kind is not (ChartGroupKind.Stock or ChartGroupKind.Surface or ChartGroupKind.Surface3D))
        {
            children.Boolean("varyColors", group.VariesColors);
        }

        foreach (ChartSeries series in group.SeriesList)
        {
            // Those that a filter hides are in the extensions of the group.
            if (!series.IsFiltered)
            {
                SeriesWriter.Add(children, series, group.Kind);
            }
        }

        ChartElementWriters.DataLabels(children, group.DataLabels);
        AddOwn(children, group);
        foreach (uint id in group.AxisIds)
        {
            children.Integer("axId", id);
        }
    }

    private static void AddOwn(ChartChildren children, ChartGroup group)
    {
        switch (group)
        {
            case BarChartGroup bar:
                children.Token("barDir", bar.Direction, ChartSimpleTypes.BarDirections);
                children.Token("grouping", bar.Grouping, ChartSimpleTypes.BarGroupings);
                children.DeclaredInteger("gapWidth", bar.GapWidth, DefaultGap);
                if (bar.Is3D)
                {
                    children.DeclaredInteger("gapDepth", bar.GapDepth, DefaultGap);
                    AddDeclared(children, "shape", bar.Shape, BarShape.Box, ChartSimpleTypes.BarShapes);
                }
                else
                {
                    children.DeclaredInteger("overlap", bar.Overlap, 0);
                    AddLines(children, "serLines", bar.SeriesLines);
                }

                break;
            case LineChartGroup line:
                children.Token("grouping", line.Grouping, ChartSimpleTypes.LineGroupings);
                AddLines(children, "dropLines", line.DropLines);
                if (line.Is3D)
                {
                    children.DeclaredInteger("gapDepth", line.GapDepth, DefaultGap);
                }
                else
                {
                    AddLines(children, "hiLowLines", line.HighLowLines);
                    AddUpDownBars(children, line.UpDownBars);
                    children.Boolean("marker", line.ShowMarkers);
                }

                break;
            case StockChartGroup stock:
                AddLines(children, "dropLines", stock.DropLines);
                AddLines(children, "hiLowLines", stock.HighLowLines);
                AddUpDownBars(children, stock.UpDownBars);
                break;
            case AreaChartGroup area:
                children.Token("grouping", area.Grouping, ChartSimpleTypes.LineGroupings);
                AddLines(children, "dropLines", area.DropLines);
                if (area.Is3D)
                {
                    children.DeclaredInteger("gapDepth", area.GapDepth, DefaultGap);
                }

                break;
            case PieChartGroup { Is3D: false } pie:
                children.DeclaredInteger("firstSliceAng", pie.FirstSliceAngle, 0);
                break;
            case DoughnutChartGroup doughnut:
                children.DeclaredInteger("firstSliceAng", doughnut.FirstSliceAngle, 0);
                children.DeclaredInteger("holeSize", doughnut.HoleSize, 10);
                break;
            case OfPieChartGroup ofPie:
                AddOfPie(children, ofPie);
                break;
            case RadarChartGroup radar:
                children.Token("radarStyle", radar.Style, ChartSimpleTypes.RadarStyles);
                break;
            case ScatterChartGroup scatter:
                children.Token("scatterStyle", scatter.Style, ChartSimpleTypes.ScatterStyles);
                break;
            case SurfaceChartGroup surface:
                AddSurface(children, surface);
                break;
            case BubbleChartGroup bubble:
                // PowerPoint does not open a file with this element, so only a file that had it keeps it; the series say it otherwise.
                if (children.WasRead("bubble3D"))
                {
                    children.Boolean("bubble3D", bubble.Bubble3D);
                }

                children.DeclaredInteger("bubbleScale", bubble.BubbleScale, 100);
                children.Boolean("showNegBubbles", bubble.ShowNegativeBubbles);
                AddDeclared(children, "sizeRepresents", bubble.SizeRepresents, BubbleSizeRepresents.Area, ChartSimpleTypes.BubbleSizes);
                break;
            default:
                break;
        }
    }

    private static void AddOfPie(ChartChildren children, OfPieChartGroup group)
    {
        children.Token("ofPieType", group.OfPieType, ChartSimpleTypes.OfPieTypes);
        children.DeclaredInteger("gapWidth", group.GapWidth, DefaultGap);
        AddDeclared(children, "splitType", group.SplitType, OfPieSplitType.Auto, ChartSimpleTypes.SplitTypes);
        if (group.SplitPosition is { } position)
        {
            children.Double("splitPos", position);
        }

        IReadOnlyList<int> points = group.CustomSplitPoints;
        if (points.Count > 0 || children.WasRead("custSplit"))
        {
            children.Inline("custSplit", s_customSplit, own =>
            {
                foreach (int point in points)
                {
                    own.Integer("secondPiePt", point);
                }
            });
        }

        children.DeclaredInteger("secondPieSize", group.SecondPieSize, 75);
        AddLines(children, "serLines", group.SeriesLines);
    }

    private static void AddSurface(ChartChildren children, SurfaceChartGroup group)
    {
        children.DeclaredBoolean("wireframe", group.Wireframe, absent: false);

        // An empty bandFmt is content of the file too, so a list that was read has all its bands.
        bool wasRead = children.WasRead("bandFmts");
        IReadOnlyList<BandFormat> bands = wasRead ? group.Bands.All : group.BandFormats;
        if (wasRead || bands.Count > 0)
        {
            children.Inline("bandFmts", s_bandFormats, own =>
            {
                foreach (BandFormat band in bands)
                {
                    own.Element("bandFmt", band, s_band, content =>
                    {
                        content.Integer("idx", band.Index);
                        content.Format(band.Format);
                    });
                }
            });
        }
    }

    private static void AddUpDownBars(ChartChildren children, UpDownBars? bars)
    {
        if (bars is null)
        {
            return;
        }

        children.Element("upDownBars", bars, s_upDownBars, own =>
        {
            own.DeclaredInteger("gapWidth", bars.GapWidth, DefaultGap);

            // Bars that were not read are shown; an element without them draws none.
            bool isNew = bars.ReadChildren.IsEmpty;
            AddBars(own, "upBars", bars.UpBars, isNew);
            AddBars(own, "downBars", bars.DownBars, isNew);
        });
    }

    // The format is the node of the element itself, whose only child is c:spPr.
    private static void AddBars(ChartChildren children, string name, ChartElementFormat format, bool isNew)
    {
        if (isNew || format.IsDeclared || children.WasRead(name))
        {
            children.Element(name, format, s_format, own =>
            {
                if (!format.Shape.IsEmpty || own.WasRead("spPr"))
                {
                    own.Format(format);
                }
            });
        }
    }

    private static void AddDeclared<T>(ChartChildren children, string name, T value, T absent, System.Collections.Immutable.ImmutableArray<(string Token, T Value)> tokens)
        where T : struct, Enum
    {
        if (!value.Equals(absent) || children.WasRead(name))
        {
            children.Token(name, value, tokens);
        }
    }
}
