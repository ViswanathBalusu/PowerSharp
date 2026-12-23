// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Charts.Axes;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

[TestClass]
public sealed class AxisEmitterTests
{
    // Marks of 3 and 2.25 pt, a third and a quarter of the ascent of 9 pt: two categories on 200 pt, whose slots begin at 0, 100 and 200 and have their middle at 50 and 150.
    [TestMethod]
    [DataRow(TickMark.Outside, TickMark.None, "0 150 200 150|0 150 0 153|100 150 100 153|200 150 200 153")]
    [DataRow(TickMark.Inside, TickMark.None, "0 150 200 150|0 147 0 150|100 147 100 150|200 147 200 150")]
    [DataRow(TickMark.Cross, TickMark.None, "0 150 200 150|0 147 0 153|100 147 100 153|200 147 200 153")]
    [DataRow(TickMark.None, TickMark.Outside, "0 150 200 150|50 150 50 152.25|150 150 150 152.25")]
    [DataRow(TickMark.None, TickMark.None, "0 150 200 150")]
    public void GetLines_TickMarks_AreAtTheSlots(TickMark major, TickMark minor, string expected)
    {
        ChartTestDeck.AssertItems(expected, Lines(NewAxis(axis => axis with { MajorMark = major, MinorMark = minor })));
    }

    [TestMethod]
    public void GetLines_AxisAbove_HasItsOutsideAbove()
    {
        ChartPlacedAxis axis = NewAxis(static axis => axis with { MajorMark = TickMark.Outside }) with { Line = 50, IsFar = true };

        ChartTestDeck.AssertItems("0 50 200 50|0 50 0 47|100 50 100 47|200 50 200 47", Lines(axis));
    }

    [TestMethod]
    public void GetLines_MarkSkip_LeavesMarksOut()
    {
        ChartTestDeck.AssertItems("0 150 200 150|0 150 0 153|200 150 200 153", Lines(NewAxis(static axis => axis with { MajorMark = TickMark.Outside, MarkSkip = 2 })));
    }

    [TestMethod]
    public void GetLines_Dividers_GoAwayFromTheAxis()
    {
        ChartTestDeck.AssertItems("0 150 200 150|100 150 100 170", Lines(NewAxis(static axis => axis) with { Dividers = [new AxisDivider(100, 20)] }));
    }

    // Minor gridlines before major ones, the category axis before the value axis, then the axes.
    [TestMethod]
    public void Draw_Gridlines_FollowTheOrder()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        AddGridlines(chart);

        ScenePage page = deck.Build();

        // The width of the lines tells which they are.
        float[] widths = [.. page.DisplayList.Commands.ToArray()
            .Where(static command => command.Opcode == Opcode.StrokePath)
            .Select(command => page.DisplayList.Resources.Strokes[command.AsStrokePath().Stroke].Width)];
        // The theme has thin lines of 0.7 points.
        ChartTestDeck.AssertItems("1|2|3|4|0.7|0.7", widths);
    }

    [TestMethod]
    public void Draw_DeletedAxis_KeepsItsGridlines()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        AddGridlines(chart);
        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            axis.IsDeleted = true;
        }

        ScenePage page = deck.Build();

        Assert.AreEqual(4, page.DisplayList.Commands.ToArray().Count(static command => command.Opcode == Opcode.StrokePath));
        Assert.IsEmpty(ChartTestDeck.Texts(page));
    }

    [TestMethod]
    public void Draw_ColumnsWithEverything_IsTheCommittedList()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        AddGridlines(chart);
        SetMarks(chart);

        TestSceneEnvironment.AssertSnapshot(deck.Build(), "columns");
    }

    [TestMethod]
    public void Draw_ScatterWithEverything_IsTheCommittedList()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        ScatterChartGroup group = ChartTestDeck.AddGroup(chart, new ScatterChartGroup(), 1, 2);
        _ = ChartTestDeck.AddAxis(chart, 1, AxisKind.Value, 2, AxisPosition.Bottom);
        _ = ChartTestDeck.AddAxis(chart, 2, AxisKind.Value, 1, AxisPosition.Left);
        ChartSeries series = ChartTestDeck.AddSeries(group, 0, "A", 1, 4, 2);
        series.XValues.SetContent(ChartTestDeck.Numbers(1, 2, 3));
        AddGridlines(chart);
        SetMarks(chart);

        TestSceneEnvironment.AssertSnapshot(deck.Build(), "scatter");
    }

    private static void SetMarks(Chart chart)
    {
        (chart.PlotArea.Axes[0].MajorTickMark, chart.PlotArea.Axes[0].MinorTickMark) = (TickMark.Cross, TickMark.Inside);
        (chart.PlotArea.Axes[1].MajorTickMark, chart.PlotArea.Axes[1].MinorTickMark) = (TickMark.Outside, TickMark.Cross);
    }

    private static void AddGridlines(Chart chart)
    {
        int width = 0;
        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            axis.SetGridlines(major: true, minor: true);
            axis.MinorGridlines!.Format.Line = new LineProperties(width: Primitives.Length.FromPoints(++width));
            axis.MajorGridlines!.Format.Line = new LineProperties(width: Primitives.Length.FromPoints(++width));
        }
    }

    private static ChartPlacedAxis NewAxis(Func<ChartAxisInput, ChartAxisInput> change)
    {
        var axis = new ChartAxisInput
        {
            Role = AxisRole.PrimaryCategory,
            Kind = AxisKind.Category,
            Position = AxisPosition.Bottom,
            IsDeleted = false,
            Options = AxisScaleOptions.Automatic,
            Text = ChartTestDeck.Style(),
            Style = ChartElementStyle.None,
        };
        var mapper = new AxisPositionMapper(new ResolvedAxis(AxisRole.PrimaryCategory, null, 2, false), 200, CrossBetween.Between, false, new DateSerialCalendar(false));
        return new ChartPlacedAxis(change(axis), mapper, 150, false, new TickLabelLine(AxisPosition.Bottom, 150), [], []);
    }

    private static IEnumerable<string> Lines(ChartPlacedAxis axis)
    {
        Graphics.Paths.Path path = AxisEmitter.GetLines(axis, new ChartRect(0, 50, 200, 100), new ChartLayoutParameters(), 9);
        System.Numerics.Vector2[] points = [.. path.Points.ToArray().Select(static point => new System.Numerics.Vector2(point.X, point.Y))];
        for (int i = 0; i < points.Length; i += 2)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"{points[i].X:0.##} {points[i].Y:0.##} {points[i + 1].X:0.##} {points[i + 1].Y:0.##}");
        }
    }
}
