// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Localization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Localization.Rtl;

/// <summary>Columns, merged cells and borders of mirrored tables, and the axes of mirrored charts (T40.21.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-143")]
public sealed class TableChartMirrorTests
{
    [TestMethod]
    public void TheColumns_GetTheOppositeOrder()
    {
        Table table = NewTable(["A", "B", "C"], ["1", "2", "3"]);
        using Presentation deck = table.FindAncestor<Slide>()!.Presentation!;
        table.Columns[0].Width = Length.FromPoints(50);
        table.Options = table.Options with { FirstColumn = true, LastColumn = false };

        deck.MirrorForRtl();

        Assert.AreEqual("C B A|3 2 1", Texts(table));
        Assert.AreEqual(Length.FromPoints(50), table.Columns[2].Width);
        Assert.IsFalse(table.Options.FirstColumn);
        Assert.IsTrue(table.Options.LastColumn);
        Assert.IsFalse(table.Options.RightToLeft);
    }

    // Columns can be wider than the frame says; the drawing goes by the columns.
    [TestMethod]
    public void TheRightEdgeOfTheColumns_IsTheNewLeftEdge()
    {
        Table table = NewTable(["A", "B"]);
        using Presentation deck = table.FindAncestor<Slide>()!.Presentation!;
        table.Columns[0].Width += Length.FromPoints(100);
        Length right = table.GetEffectiveFrame().Value.Offset.X + table.Columns[0].Width + table.Columns[1].Width;

        deck.MirrorForRtl();

        Assert.AreEqual(deck.SlideSize.Width - right, table.GetEffectiveFrame().Value.Offset.X);
    }

    [TestMethod]
    public void AMergedArea_KeepsItsContentAndGoesToTheOtherSide()
    {
        Table table = NewTable(["A", "", "C"], ["", "", "3"], ["4", "5", "6"]);
        using Presentation deck = table.FindAncestor<Slide>()!.Presentation!;
        _ = table.MergeCells(new TableRange(0, 0, 2, 2));

        deck.MirrorForRtl();

        TableRange area = Assert.ContainsSingle(MergeMap.Build(table).Areas);
        Assert.AreEqual(new TableRange(0, 1, 2, 2), area);
        Assert.AreEqual("A", table[0, 1].TextBody!.GetPlainText());
        Assert.AreEqual("C", table[0, 0].TextBody!.GetPlainText());
        Assert.AreEqual("6 5 4", Texts(table).Split('|')[2]);
    }

    [TestMethod]
    public void BordersAndMargins_ChangeSides()
    {
        Table table = NewTable(["A", "B"]);
        using Presentation deck = table.FindAncestor<Slide>()!.Presentation!;
        var line = new LineProperties { Width = Length.FromPoints(3) };
        table[0, 0].Format.BorderLeft = line;
        table[0, 0].Format.MarginLeft = Length.FromPoints(20);

        deck.MirrorForRtl();

        Assert.IsNull(table[0, 1].Format.BorderLeft);
        Assert.AreEqual(Length.FromPoints(3), table[0, 1].Format.BorderRight!.Width);
        Assert.AreEqual(Length.FromPoints(20), table[0, 1].Format.MarginRight);
        Assert.IsNull(table[0, 1].Format.MarginLeft);
    }

    [TestMethod]
    public void TheFlag_LeavesTheColumnsAndTurnsTheDrawing()
    {
        Table table = NewTable(["A", "B"]);
        using Presentation deck = table.FindAncestor<Slide>()!.Presentation!;

        deck.MirrorForRtl(new RtlMirrorOptions { UseTableRtlFlag = true });

        Assert.AreEqual("A B", Texts(table));
        Assert.IsTrue(table.Options.RightToLeft);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ATableThatRunsFromRightToLeft_Stays(bool useFlag)
    {
        Table table = NewTable(["A", "B"]);
        using Presentation deck = table.FindAncestor<Slide>()!.Presentation!;
        table.Options = table.Options with { RightToLeft = true };

        deck.MirrorForRtl(new RtlMirrorOptions { UseTableRtlFlag = useFlag });

        Assert.AreEqual("A B", Texts(table));
        Assert.IsTrue(table.Options.RightToLeft);
    }

    [TestMethod]
    [DataRow(ChartType.ClusteredColumn)]
    [DataRow(ChartType.Line)]
    [DataRow(ChartType.Area)]
    public void AChartWithCategoriesAtTheBottom_RunsThemFromTheRight(ChartType type)
    {
        Chart chart = NewChart(type);
        using Presentation deck = chart.FindAncestor<Slide>()!.Presentation!;

        deck.MirrorForRtl();

        ChartAxis categories = Axis(chart, AxisKind.Category);
        ChartAxis values = Axis(chart, AxisKind.Value);
        Assert.AreEqual(AxisOrientation.MaxMin, categories.Scaling.Orientation);
        Assert.AreEqual(AxisOrientation.MinMax, values.Scaling.Orientation);
        Assert.AreEqual(AxisPosition.Right, values.Position);
        Assert.AreEqual(AxisPosition.Bottom, categories.Position);
    }

    [TestMethod]
    public void AChartWithHorizontalBars_GrowsFromTheRight()
    {
        Chart chart = NewChart(ChartType.ClusteredBar);
        using Presentation deck = chart.FindAncestor<Slide>()!.Presentation!;

        deck.MirrorForRtl();

        ChartAxis categories = Axis(chart, AxisKind.Category);
        Assert.AreEqual(AxisOrientation.MaxMin, Axis(chart, AxisKind.Value).Scaling.Orientation);
        Assert.AreEqual(AxisOrientation.MinMax, categories.Scaling.Orientation);
        Assert.AreEqual(AxisPosition.Right, categories.Position);
    }

    [TestMethod]
    [DataRow(ChartType.Pie)]
    [DataRow(ChartType.Doughnut)]
    [DataRow(ChartType.Radar)]
    public void AChartWithoutAHorizontalAxisOfCategories_Stays(ChartType type)
    {
        Chart chart = NewChart(type);
        using Presentation deck = chart.FindAncestor<Slide>()!.Presentation!;
        (AxisOrientation, AxisPosition)[] before = Axes(chart);

        deck.MirrorForRtl();

        CollectionAssert.AreEqual(before, Axes(chart));

        static (AxisOrientation, AxisPosition)[] Axes(Chart chart)
        {
            return [.. chart.PlotArea.Axes.Select(static axis => (axis.Scaling.Orientation, axis.Position))];
        }
    }

    [TestMethod]
    public void AMirroredDeck_IsTheSameAfterSaveAndLoad()
    {
        Chart chart = NewChart(ChartType.ClusteredColumn);
        Slide slide = chart.FindAncestor<Slide>()!;
        using Presentation deck = slide.Presentation!;
        Table table = slide.Shapes.Shapes.AddTableFromData([["A", "", "C"], ["1", "2", "3"]], RtlDecks.Points(100, 300, 400, 80));
        _ = table.MergeCells(new TableRange(0, 0, 1, 2));
        deck.MirrorForRtl();

        using var stream = new System.IO.MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx);
        stream.Position = 0;
        using var loaded = Presentation.Load(stream);

        Table read = loaded.Slides[0].Shapes.Descendants().OfType<Table>().Single();
        Assert.AreEqual(new TableRange(0, 1, 1, 2), Assert.ContainsSingle(MergeMap.Build(read).Areas));
        Assert.AreEqual("3 2 1", Texts(read).Split('|')[1]);
        Chart second = loaded.Slides[0].Shapes.Descendants().OfType<ChartFrame>().Single().Chart;
        Assert.AreEqual(AxisOrientation.MaxMin, Axis(second, AxisKind.Category).Scaling.Orientation);
        Assert.AreEqual(AxisPosition.Right, Axis(second, AxisKind.Value).Position);
    }

    private static ChartAxis Axis(Chart chart, AxisKind kind)
    {
        return chart.PlotArea.Axes.Single(axis => axis.Kind == kind);
    }

    private static Chart NewChart(ChartType type)
    {
        return RtlDecks.NewSlide().Shapes.Shapes.AddChart(type, RtlDecks.Points(100, 50, 400, 200)).Chart;
    }

    private static Table NewTable(params string[][] rows)
    {
        return RtlDecks.NewSlide().Shapes.Shapes.AddTableFromData(rows, RtlDecks.Points(100, 50, 400, 40));
    }

    private static string Texts(Table table)
    {
        return string.Join('|', table.Rows.Select(static row => string.Join(' ', row.Cells.Select(static cell => cell.TextBody?.GetPlainText() ?? ""))));
    }
}
