// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;
using PowerSharp.Rendering.Tests.Charts.Labels;

namespace PowerSharp.Rendering.Tests.Charts;

/// <summary>T17.22.02 (IR-CHR-001): the layout is that of the drawing.</summary>
[TestClass]
public sealed class GetActualLayoutTests
{
    private static BarChartGroup AddLabelledColumns(ChartTestDeck deck)
    {
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 1, null, 2, 5, 12), DataLabelPosition.OutsideEnd);
        _ = FamilyTestChart.AddSeries(group, 2, null, 3, 4, 1);
        return group;
    }

    private static string Text(ChartBox box)
    {
        return string.Join(' ', new[] { box.X, box.Y, box.Width, box.Height }.Select(static length => Math.Round(length.ToPoints(), 1).ToString("0.0", CultureInfo.InvariantCulture)));
    }

    [TestMethod]
    public void Boxes_AreThoseOfTheDrawing()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = AddLabelledColumns(deck);

        // "fill 010000 R x y width height"
        string[] drawn = [.. FamilyTestChart.List(deck.Build())
            .Where(static item => item.StartsWith("fill 01", StringComparison.Ordinal) || item.StartsWith("fill 02", StringComparison.Ordinal))
            .SelectMany(static item => item[(item.IndexOf(" R ", StringComparison.Ordinal) + 3)..].Split(" R "))
            .Select(static item => string.Join(' ', item.Split(' ').Select(static number => Math.Round(double.Parse(number, CultureInfo.InvariantCulture), 1).ToString("0.0", CultureInfo.InvariantCulture))))];
        ChartLayout layout = deck.GetLayout(group.Chart!);

        // The bar of 12 is drawn beyond the axis and cut by the clip of the plot area.
        string[] boxes = [.. layout.Series.SelectMany(static series => series.Points).Where(static point => !point.Clipped).Select(static point => Text(point.Bounds))];
        Assert.HasCount(5, boxes);
        CollectionAssert.IsSubsetOf(boxes, drawn);
    }

    [TestMethod]
    public void Frame_IsThatOfTheDrawing()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2, points: 30);
        _ = chart.SetTitle("Sales");
        _ = chart.ShowLegend(LegendPosition.Bottom);
        ChartFrameLayout? captured = null;
        _ = deck.Draw(chart, scene =>
        {
            ChartRenderInput input = ChartRenderInputBuilder.Build(chart);
            captured = ChartLayoutEngine.Layout(input, scene.Element.Size.Width, scene.Element.Size.Height, scene.Text, ChartRenderParameters.Default);
        });

        ChartLayout layout = deck.GetLayout(chart);

        Assert.AreEqual(Text(ChartLayoutBuilder.ToBox(captured!.PlotInner)), Text(layout.PlotAreaInner));
        Assert.AreEqual(Text(ChartLayoutBuilder.ToBox(captured.PlotOuter)), Text(layout.PlotAreaOuter));
        Assert.AreEqual(Text(ChartLayoutBuilder.ToBox(captured.Title!.Bounds)), Text(layout.Title!.Bounds));
        Assert.AreEqual(Text(ChartLayoutBuilder.ToBox(captured.Legend!.Bounds)), Text(layout.Legend!.Bounds));
        ChartTestDeck.AssertItems(
            string.Join('|', captured.PlacedAxes.SelectMany(static axis => axis.Labels).Select(static label => label.Text.Input.Text)),
            layout.Axes.SelectMany(static axis => axis.TickLabels).Select(static label => label.Text));
    }

    [TestMethod]
    public void Flags_LeaveOutOnlyTheirBoxes()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        _ = LabelTestChart.ShowValues(chart.Series[0], DataLabelPosition.OutsideEnd);

        ChartLayout all = deck.GetLayout(chart);
        ChartLayout noPoints = deck.GetLayout(chart, new ChartLayoutOptions { IncludePoints = false });
        ChartLayout noLabels = deck.GetLayout(chart, new ChartLayoutOptions { IncludeLabels = false });

        Assert.HasCount(3, all.Series[0].Points);
        Assert.HasCount(0, noPoints.Series[0].Points);
        Assert.AreEqual(all.Axes[0].TickLabels.Count, noPoints.Axes[0].TickLabels.Count);
        Assert.HasCount(3, noLabels.Series[0].Points);
        Assert.IsTrue(noLabels.Series[0].Points.All(static point => point.Label is null));
        Assert.IsTrue(noLabels.Axes.All(static axis => axis.TickLabels.Count == 0));
        foreach (ChartLayout layout in new[] { noPoints, noLabels })
        {
            Assert.AreEqual(all.PlotAreaInner, layout.PlotAreaInner);
            Assert.AreEqual(all.Axes[1].Scale, layout.Axes[1].Scale);
            Assert.AreEqual(all.Axes[1].BandBounds, layout.Axes[1].BandBounds);
        }

        Assert.AreEqual(all.Series[0].Points[1].Bounds, noLabels.Series[0].Points[1].Bounds);
    }

    [TestMethod]
    public void Options_RefuseNull()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new ChartLayoutOptions { Parameters = null! });
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new ChartLayoutOptions { Strings = null! });
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => ChartLayoutExtensions.GetActualLayout(null!));
    }

    [TestMethod]
    public void PublicMethod_LaysOutAChartWithoutAPresentation()
    {
        ChartFrame frame = ChartTestDeck.NewFrame();
        ChartTestDeck.FillColumns(frame.Chart);

        ChartLayout layout = frame.GetActualLayout();

        Assert.AreEqual(0, layout.ModelVersion);
        Assert.AreEqual(500, layout.ChartArea.Width.ToPoints());
        Assert.HasCount(3, layout.Series[0].Points);
    }
}
