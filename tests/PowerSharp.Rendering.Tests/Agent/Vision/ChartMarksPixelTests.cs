// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>
/// The marks of the parts of charts are where the parts are drawn (T17.24.07). A slide is drawn twice, with the part in one color and in another, so that the pixels
/// that differ are those of the part and of nothing else.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-CHR-036")]
public sealed class ChartMarksPixelTests
{
    // Two pixels are a point: the edge of a line and of a smoothed shape is part of the picture, but not of the box.
    private const int Slack = 3;

    [TestMethod]
    [DataRow(ChartType.ClusteredColumn, true)]
    [DataRow(ChartType.StackedColumn, true)]
    [DataRow(ChartType.ClusteredBar, true)]
    [DataRow(ChartType.PercentStackedBar, true)]
    [DataRow(ChartType.ClusteredColumn3D, false)]
    [DataRow(ChartType.ClusteredCylinder, false)]
    [DataRow(ChartType.LineWithMarkers, true)]
    [DataRow(ChartType.StackedLineWithMarkers, true)]
    [DataRow(ChartType.RadarWithMarkers, true)]
    [DataRow(ChartType.ScatterWithMarkers, true)]
    [DataRow(ChartType.Bubble, false)] // It is cut at the edge of the plot area.
    [DataRow(ChartType.Pie, true)]
    [DataRow(ChartType.ExplodedPie, true)]
    [DataRow(ChartType.Pie3D, false)]
    [DataRow(ChartType.PieOfPie, true)]
    [DataRow(ChartType.Doughnut, true)]
    public void PixelsOfAPoint_AreInItsMark(ChartType type, bool isFlat)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Chart chart = AddChart(scene, type);

        // The legend of a pie has the colors of the points.
        chart.HideLegend();
        ChartSeries series = chart.Series[0];
        bool hasMarkers = type is ChartType.LineWithMarkers or ChartType.StackedLineWithMarkers or ChartType.RadarWithMarkers or ChartType.ScatterWithMarkers;
        ChartElementFormat format = hasMarkers ? series.GetOrCreatePointFormat(1).GetOrCreateMarker().Format : series.GetOrCreatePointFormat(1).Format;
        format.Line = new LineProperties(fill: Fill.None);

        AssertInMark(scene, chart, "/series:0/point:1", color => format.Fill = color, fillsMark: isFlat);
    }

    [TestMethod]
    [DataRow("/title")]
    [DataRow("/legend")]
    [DataRow("/plotArea")]
    [DataRow("/axis:value/title")]
    public void PixelsOfAnElement_AreInItsMark(string part)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Chart chart = AddChart(scene, ChartType.ClusteredColumn);
        ChartAxis value = chart.PlotArea.Axes.Single(static axis => axis.Kind == AxisKind.Value);
        ChartTitle name = value.SetTitle("Units");

        Action<Fill> paint = part switch
        {
            "/title" => color => chart.Title!.Format.Fill = color,
            "/legend" => color => chart.Legend!.Format.Fill = color,
            "/plotArea" => color => chart.PlotArea.Format.Fill = color,
            _ => color => name.Format.Fill = color,
        };

        AssertInMark(scene, chart, part, paint, fillsMark: true);
    }

    // Labels need a font with outlines, which is a corpus file.
    [TestMethod]
    [DataRow("/axis:category", AxisKind.Category)]
    [DataRow("/axis:value", AxisKind.Value)]
    public void PixelsOfTheLabels_AreInTheMarkOfTheAxis(string part, AxisKind kind)
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        Chart chart = AddChart(scene, ChartType.ClusteredColumn);
        ChartAxis axis = chart.PlotArea.Axes.Single(item => item.Kind == kind);

        AssertInMark(scene, chart, part, color => axis.TextFormat.DefaultRun.Fill = color, fillsMark: false);
    }

    private static Chart AddChart(TestSceneEnvironment scene, ChartType type)
    {
        double?[]? sizes = type == ChartType.Bubble ? [3, 5, 4] : null;
        NewChartSeries[] series = [new NewChartSeries("North", [3, 4, 2], sizes), new NewChartSeries("South", [2, 3, 5], sizes)];
        series = type is ChartType.Pie or ChartType.ExplodedPie or ChartType.Pie3D or ChartType.PieOfPie or ChartType.Bubble ? series[..1] : series;
        NewChartData data = type is ChartType.ScatterWithMarkers or ChartType.Bubble ? new NewChartData(series) { XValues = [1, 2, 3] } : new NewChartData(["a", "b", "c"], series);
        Chart chart = scene.Presentation.Slides[0].Shapes.Shapes.AddChart(type, TestSceneEnvironment.Box(100, 50, 600, 400), data).Chart;
        _ = chart.SetTitle("Sales");
        _ = chart.ShowLegend(LegendPosition.Right);
        return chart;
    }

    private static void AssertInMark(TestSceneEnvironment scene, Chart chart, string part, Action<Fill> paint, bool fillsMark)
    {
        paint(ChartTestDeck.Solid(255));
        VisionImage red = Render(scene, isMarked: false);
        paint(Fill.Solid(Primitives.Colors.ColorSpec.FromSrgb(0, 0, 255)));
        VisionImage blue = Render(scene, isMarked: false);
        string prefix = ElementRef.Of(chart).ToString();
        PixelBounds mark = Render(scene, isMarked: true).Marks.Entries.Single(entry => entry.Ref.ToString() == prefix + part).Bounds;

        (int left, int top, int right, int bottom) = GetDifference(red, blue);

        string place = $"drawn {left},{top}-{right},{bottom}, marked {mark.X},{mark.Y}-{mark.X + mark.Width},{mark.Y + mark.Height}";
        Assert.IsTrue(left <= right, part + " is not drawn");
        Assert.IsTrue(left >= mark.X - Slack && top >= mark.Y - Slack && right <= mark.X + mark.Width + Slack && bottom <= mark.Y + mark.Height + Slack, place);
        if (fillsMark)
        {
            Assert.IsTrue(left <= mark.X + Slack && top <= mark.Y + Slack && right >= mark.X + mark.Width - Slack && bottom >= mark.Y + mark.Height - Slack, place);
        }
    }

    private static VisionImage Render(TestSceneEnvironment scene, bool isMarked)
    {
        return scene.Render(new VisionRenderOptions { MarkScope = MarkScope.ChartElements, Marks = isMarked, MaxLongEdge = 1920, MaxPixels = 4_000_000 });
    }

    private static (int Left, int Top, int Right, int Bottom) GetDifference(VisionImage first, VisionImage second)
    {
        using var a = RasterImage.Decode(first.Data.Span);
        using var b = RasterImage.Decode(second.Data.Span);
        int size = a.GetRowSpan(0).Length / first.Width;
        (int left, int top, int right, int bottom) = (int.MaxValue, int.MaxValue, -1, -1);
        for (int y = 0; y < first.Height; y++)
        {
            ReadOnlySpan<byte> row = a.GetRowSpan(y);
            ReadOnlySpan<byte> other = b.GetRowSpan(y);
            int start = row.CommonPrefixLength(other);
            if (start == row.Length)
            {
                continue;
            }

            int end = row.Length - 1;
            while (row[end] == other[end])
            {
                end--;
            }

            (left, right) = (Math.Min(left, start / size), Math.Max(right, end / size));
            (top, bottom) = (Math.Min(top, y), y);
        }

        return (left, top, right, bottom);
    }
}
