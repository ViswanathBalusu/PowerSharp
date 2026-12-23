// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.Labels;

/// <summary>T17.17.02: best fit.</summary>
[TestClass]
public sealed class PieLabelResolverTests
{
    // Of 30 slices only the two that lie flat, at 90 and 270 degrees, have room for a box: 12 degrees are 17 points high where the box ends.
    [TestMethod]
    [DataRow(3, 3)]
    [DataRow(12, 12)]
    [DataRow(30, 2)]
    public void Place_ManySlices_NoneCoversAnother(int count, int inside)
    {
        using var deck = new ChartTestDeck();
        PieChartGroup group = FamilyTestChart.AddRound(deck, new PieChartGroup(is3D: false));
        ChartSeries series = FamilyTestChart.AddSeries(group, 1, null, [.. Enumerable.Repeat((double?)1, count)]);
        LabelTestChart.ShowValues(series, DataLabelPosition.BestFit).ShowCategoryName = count == 30;

        PlacedDataLabels labels = LabelTestChart.Place(deck, group);

        Assert.HasCount(count, labels.Labels);
        Assert.IsEmpty(labels.FindOverlaps());
        Assert.AreEqual(inside, labels.Labels.Count(static label => Distance(label.Bounds) < 120));
        var chart = new ChartRect(0, 0, 500, 300);
        Assert.IsTrue(labels.Labels.All(label => label.Bounds.X >= chart.X && label.Bounds.Y >= chart.Y && label.Bounds.Right <= chart.Right && label.Bounds.Bottom <= chart.Bottom));
    }

    [TestMethod]
    public void PlaceInside_BoxLargerThanTheSlice_IsNothing()
    {
        var narrow = new PieSlice(0, 250, 150, 0, 120, 0, 0.1);
        var wide = new PieSlice(0, 250, 150, 0, 120, 0, 1.5);

        Assert.IsNull(PieLabelResolver.PlaceInside(narrow, 40, 15));
        ChartRect box = PieLabelResolver.PlaceInside(wide, 40, 15)!.Value;

        // The farthest corner is as far as the measured share of the radius.
        double farthest = Math.Sqrt(Math.Pow(box.Right - 250, 2) + Math.Pow(box.Bottom - 150, 2));
        Assert.AreEqual(120 * 26.0 / 27, farthest, 1e-6);
    }

    [TestMethod]
    public void FindOverlaps_Columns_AreFoundAndNotMoved()
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = FamilyTestChart.Add(deck, new LineChartGroup(is3D: false));
        for (int i = 0; i < 2; i++)
        {
            _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, null, 1, 5, 2 + (4 * i)));
        }

        FamilyTestChart.HideMarkers(group);
        PlacedDataLabels labels = LabelTestChart.Place(deck, group);

        Assert.AreEqual("5@155.5,142.5|2@355.5,214.5|5@155.5,142.5|6@355.5,118.5", LabelTestChart.List(labels));
        ChartTestDeck.AssertItems("(0, 2)", labels.FindOverlaps());
    }

    private static double Distance(ChartRect box)
    {
        return Math.Sqrt(Math.Pow(box.CenterX - 250, 2) + Math.Pow(box.CenterY - 150, 2));
    }
}
