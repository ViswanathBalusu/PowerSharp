// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads the sixteen chart-group elements (tables 5.4.1 to 5.4.3, SR-CHM-031). A child that the schema does not allow in the element is kept and not mapped.</summary>
internal static class ChartGroupReader
{
    /// <summary>Makes the empty group of an element.</summary>
    /// <param name="name">The local name.</param>
    /// <returns>The group, or <see langword="null"/> when the element is no chart group.</returns>
    public static ChartGroup? Create(string name)
    {
        return name switch
        {
            "barChart" => new BarChartGroup(is3D: false),
            "bar3DChart" => new BarChartGroup(is3D: true),
            "lineChart" => new LineChartGroup(is3D: false),
            "line3DChart" => new LineChartGroup(is3D: true),
            "stockChart" => new StockChartGroup(),
            "areaChart" => new AreaChartGroup(is3D: false),
            "area3DChart" => new AreaChartGroup(is3D: true),
            "pieChart" => new PieChartGroup(is3D: false),
            "pie3DChart" => new PieChartGroup(is3D: true),
            "doughnutChart" => new DoughnutChartGroup(),
            "ofPieChart" => new OfPieChartGroup(),
            "radarChart" => new RadarChartGroup(),
            "scatterChart" => new ScatterChartGroup(),
            "surfaceChart" => new SurfaceChartGroup(is3D: false),
            "surface3DChart" => new SurfaceChartGroup(is3D: true),
            "bubbleChart" => new BubbleChartGroup(),
            _ => null,
        };
    }

    /// <summary>Gets the local name of the element of a group.</summary>
    /// <param name="kind">The kind of a classic group.</param>
    /// <returns>The name.</returns>
    public static string GetElementName(ChartGroupKind kind)
    {
        return kind switch
        {
            ChartGroupKind.Bar => "barChart",
            ChartGroupKind.Bar3D => "bar3DChart",
            ChartGroupKind.Line => "lineChart",
            ChartGroupKind.Line3D => "line3DChart",
            ChartGroupKind.Stock => "stockChart",
            ChartGroupKind.Area => "areaChart",
            ChartGroupKind.Area3D => "area3DChart",
            ChartGroupKind.Pie => "pieChart",
            ChartGroupKind.Pie3D => "pie3DChart",
            ChartGroupKind.Doughnut => "doughnutChart",
            ChartGroupKind.OfPie => "ofPieChart",
            ChartGroupKind.Radar => "radarChart",
            ChartGroupKind.Scatter => "scatterChart",
            ChartGroupKind.Surface => "surfaceChart",
            ChartGroupKind.Surface3D => "surface3DChart",
            ChartGroupKind.Bubble => "bubbleChart",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "An extended chart has no chart group element."),
        };
    }

    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="group">The detached group of the element.</param>
    public static void Read(ChartReadContext content, ChartGroup group)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(group);
        ImmutableArray<uint>.Builder axisIds = ImmutableArray.CreateBuilder<uint>();
        content.GroupKind = group.Kind;
        bool hasAxes = ChartKindCapabilities.GetAxisCount(group.Kind).Maximum > 0;
        if (group is BubbleChartGroup bubbles)
        {
            bubbles.ShowNegativeBubbles = content.AbsentBoolean;
        }
        else if (group is DoughnutChartGroup doughnut)
        {
            doughnut.LoadWithoutHole();
        }

        content.ReadElement(group, name =>
        {
            switch (name)
            {
                case "ser":
                    if (!content.AddSeries())
                    {
                        // The model is dropped, so nothing is lost here.
                        return true;
                    }

                    group.SeriesList.AttachLastForRead(SeriesReader.Read(content, group.Kind));
                    return true;
                case "varyColors" when group.Kind is not (ChartGroupKind.Stock or ChartGroupKind.Surface or ChartGroupKind.Surface3D):
                    group.VaryColors = content.ReadBoolean(group);
                    return true;
                case "dLbls" when group.Kind is not (ChartGroupKind.Surface or ChartGroupKind.Surface3D):
                    group.LoadDataLabels(DataLabelReader.Read(content, group.Kind, isSeries: false));
                    return true;
                case "axId" when hasAxes:
                    axisIds.Add(content.ReadUnsigned(group) ?? 0);
                    return true;
                default:
                    return ReadOwn(content, group, name);
            }
        });
        content.GroupKind = null;
        group.AxisIds = axisIds.ToImmutable();
        if (group.Kind == ChartGroupKind.Stock && group.Series.Count is < 3 or > 4)
        {
            content.Report(ChartDiagnostics.InvalidChartValue);
        }
    }

    private static bool ReadOwn(ChartReadContext content, ChartGroup group, string name)
    {
        return group switch
        {
            BarChartGroup bar => ReadBar(content, bar, name),
            LineChartGroup line => ReadLine(content, line, name),
            StockChartGroup stock => ReadStock(content, stock, name),
            AreaChartGroup area => ReadArea(content, area, name),
            PieChartGroup { Is3D: false } pie when name == "firstSliceAng" => Do(() => pie.FirstSliceAngle = content.ReadInteger(pie, 0, 0, 360)),
            DoughnutChartGroup doughnut => ReadDoughnut(content, doughnut, name),
            OfPieChartGroup ofPie => ReadOfPie(content, ofPie, name),
            RadarChartGroup radar when name == "radarStyle" => Do(() => radar.Style = content.ReadToken(radar, ChartSimpleTypes.RadarStyles, RadarStyle.Standard)),
            ScatterChartGroup scatter when name == "scatterStyle" => Do(() => scatter.Style = content.ReadToken(scatter, ChartSimpleTypes.ScatterStyles, ScatterStyle.Marker)),
            SurfaceChartGroup surface => ReadSurface(content, surface, name),
            BubbleChartGroup bubble => ReadBubble(content, bubble, name),
            _ => false,
        };
    }

    private static bool ReadBar(ChartReadContext content, BarChartGroup group, string name)
    {
        switch (name)
        {
            case "barDir":
                group.Direction = content.ReadToken(group, ChartSimpleTypes.BarDirections, BarDirection.Column);
                return true;
            case "grouping":
                group.LoadGrouping(content.ReadToken(group, ChartSimpleTypes.BarGroupings, BarGrouping.Clustered));
                return true;
            case "gapWidth":
                group.GapWidth = ReadGap(content, group);
                return true;
            case "overlap" when !group.Is3D:
                group.Overlap = content.ReadInteger(group, 0, -100, 100, allowsPercent: true);
                return true;
            case "serLines" when !group.Is3D:
                // The schema allows several; Office uses the first.
                return group.SeriesLines is null && Do(() => group.LoadSeriesLines(content.ReadLines()));
            case "gapDepth" when group.Is3D:
                group.GapDepth = ReadGap(content, group);
                return true;
            case "shape" when group.Is3D:
                group.Shape = content.ReadToken(group, ChartSimpleTypes.BarShapes, BarShape.Box);
                return true;
            default:
                return false;
        }
    }

    private static bool ReadLine(ChartReadContext content, LineChartGroup group, string name)
    {
        switch (name)
        {
            case "grouping":
                group.Grouping = content.ReadToken(group, ChartSimpleTypes.LineGroupings, LineGrouping.Standard);
                return true;
            case "dropLines":
                group.LoadDropLines(content.ReadLines());
                return true;
            case "hiLowLines" when !group.Is3D:
                group.LoadHighLowLines(content.ReadLines());
                return true;
            case "upDownBars" when !group.Is3D:
                group.LoadUpDownBars(ReadUpDownBars(content));
                return true;
            case "marker" when !group.Is3D:
                group.ShowMarkers = content.ReadBoolean(group);
                return true;
            case "gapDepth" when group.Is3D:
                group.GapDepth = ReadGap(content, group);
                return true;
            default:
                return false;
        }
    }

    private static bool ReadStock(ChartReadContext content, StockChartGroup group, string name)
    {
        switch (name)
        {
            case "dropLines":
                group.LoadDropLines(content.ReadLines());
                return true;
            case "hiLowLines":
                group.LoadHighLowLines(content.ReadLines());
                return true;
            case "upDownBars":
                group.LoadUpDownBars(ReadUpDownBars(content));
                return true;
            default:
                return false;
        }
    }

    private static bool ReadArea(ChartReadContext content, AreaChartGroup group, string name)
    {
        switch (name)
        {
            case "grouping":
                group.Grouping = content.ReadToken(group, ChartSimpleTypes.LineGroupings, LineGrouping.Standard);
                return true;
            case "dropLines":
                group.LoadDropLines(content.ReadLines());
                return true;
            case "gapDepth" when group.Is3D:
                group.GapDepth = ReadGap(content, group);
                return true;
            default:
                return false;
        }
    }

    private static bool ReadDoughnut(ChartReadContext content, DoughnutChartGroup group, string name)
    {
        switch (name)
        {
            case "firstSliceAng":
                group.FirstSliceAngle = content.ReadInteger(group, 0, 0, 360);
                return true;
            case "holeSize":
                group.HoleSize = content.ReadInteger(group, 10, 1, 90, allowsPercent: true);
                return true;
            default:
                return false;
        }
    }

    private static bool ReadOfPie(ChartReadContext content, OfPieChartGroup group, string name)
    {
        switch (name)
        {
            case "ofPieType":
                group.OfPieType = content.ReadToken(group, ChartSimpleTypes.OfPieTypes, OfPieType.Pie);
                return true;
            case "gapWidth":
                group.GapWidth = ReadGap(content, group);
                return true;
            case "splitType":
                group.SplitType = content.ReadToken(group, ChartSimpleTypes.SplitTypes, OfPieSplitType.Auto);
                return true;
            case "splitPos":
                group.SplitPosition = content.ReadDouble(group);
                return true;
            case "custSplit":
                ReadCustomSplit(content, group);
                return true;
            case "secondPieSize":
                group.SecondPieSize = content.ReadInteger(group, 75, 5, 200, allowsPercent: true);
                return true;
            case "serLines":
                return group.SeriesLines is null && Do(() => group.LoadSeriesLines(content.ReadLines()));
            default:
                return false;
        }
    }

    private static void ReadCustomSplit(ChartReadContext content, OfPieChartGroup group)
    {
        var points = new SortedSet<int>();
        content.ReadInto(group, name =>
        {
            if (name != "secondPiePt")
            {
                return false;
            }

            string path = content.Reader.Path.ToString();
            if (content.ReadIndex(group) is { } index && !points.Add(index))
            {
                content.Report(ChartDiagnostics.InvalidChartValue, path);
            }

            return true;
        });
        group.LoadCustomSplitPoints(points);
    }

    private static bool ReadSurface(ChartReadContext content, SurfaceChartGroup group, string name)
    {
        switch (name)
        {
            case "wireframe":
                group.Wireframe = content.ReadBoolean(group);
                return true;
            case "bandFmts":
                content.ReadInto(group, child =>
                {
                    if (child != "bandFmt")
                    {
                        return false;
                    }

                    ReadBand(content, group);
                    return true;
                });
                return true;
            default:
                return false;
        }
    }

    private static void ReadBand(ChartReadContext content, SurfaceChartGroup group)
    {
        string path = content.Reader.Path.ToString();
        var band = new BandFormat(0);
        content.ReadElement(band, name =>
        {
            switch (name)
            {
                case "idx":
                    band.LoadIndex(content.ReadIndex(band) ?? 0);
                    return true;
                case "spPr":
                    return content.ReadFormat(band.Format);
                default:
                    return false;
            }
        });
        if (!group.Bands.Add(band))
        {
            content.Report(ChartDiagnostics.InvalidChartValue, path);
        }
    }

    private static bool ReadBubble(ChartReadContext content, BubbleChartGroup group, string name)
    {
        switch (name)
        {
            case "bubble3D":
                group.Bubble3D = content.ReadBoolean(group);
                return true;
            case "bubbleScale":
                group.BubbleScale = content.ReadInteger(group, 100, 0, 300, allowsPercent: true);
                return true;
            case "showNegBubbles":
                group.ShowNegativeBubbles = content.ReadBoolean(group);
                return true;
            case "sizeRepresents":
                group.SizeRepresents = content.ReadToken(group, ChartSimpleTypes.BubbleSizes, BubbleSizeRepresents.Area);
                return true;
            default:
                return false;
        }
    }

    private static UpDownBars ReadUpDownBars(ChartReadContext content)
    {
        var bars = new UpDownBars();
        content.ReadElement(bars, name =>
        {
            switch (name)
            {
                case "gapWidth":
                    bars.GapWidth = ReadGap(content, bars);
                    return true;
                case "upBars":
                    ReadBars(bars.UpBars);
                    return true;
                case "downBars":
                    ReadBars(bars.DownBars);
                    return true;
                default:
                    return false;
            }
        });
        return bars;

        // CT_UpDownBar has the format as its only child.
        void ReadBars(ChartElementFormat format)
        {
            content.ReadElement(format, name => name == "spPr" && content.ReadFormat(format));
        }
    }

    private static int ReadGap(ChartReadContext content, ChartElement owner)
    {
        return content.ReadInteger(owner, 150, 0, 500, allowsPercent: true);
    }

    private static bool Do(Action read)
    {
        read();
        return true;
    }
}
