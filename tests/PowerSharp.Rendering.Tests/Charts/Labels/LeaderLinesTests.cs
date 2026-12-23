// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.Labels;

/// <summary>T17.17.04: the lines to labels that were moved away, whose bend is 4.5 points before the box, as measured in PowerPoint 16.0 build 20625.</summary>
[TestClass]
public sealed class LeaderLinesTests
{
    [TestMethod]
    [DataRow("pie", null, true)]
    [DataRow("pie", false, false)]
    [DataRow("pie", true, true)]
    [DataRow("column", null, false)]
    [DataRow("column", false, false)]
    [DataRow("column", true, true)]
    public void Place_MovedLabel_HasALineWhenTheFileOrTheKindSaysSo(string kind, bool? flag, bool expected)
    {
        using var deck = new ChartTestDeck();
        ChartGroup group = kind == "pie" ? FamilyTestChart.AddRound(deck, new PieChartGroup(is3D: false)) : FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        DataLabelSettings labels = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 1, null, 5, 5), DataLabelPosition.OutsideEnd);
        labels.ShowLeaderLines = flag;
        DataLabel label = labels.GetOrCreateLabel(0);
        label.ShowValue = true;
        label.Layout = new ManualLayout(LayoutTarget.Outer, LayoutMode.Factor, LayoutMode.Factor, LayoutMode.Factor, LayoutMode.Factor, 0.1, 0.1, null, null);

        PlacedDataLabels placed = LabelTestChart.Place(deck, group);

        Assert.AreEqual(expected, placed.Labels[0].Leader is not null);
        Assert.IsNull(placed.Labels[1].Leader, "A label at its place has no line.");
    }

    [TestMethod]
    public void Create_BoxAtTheSide_BendsBeforeIt()
    {
        Vector2[] points = LeaderLines.Create(new ChartPlace(10, 20), new ChartRect(50, 60, 20, 10), 5)!.Points.ToArray();

        CollectionAssert.AreEqual(new Vector2[] { new(10, 20), new(45.5f, 65), new(50, 65) }, points);
    }

    [TestMethod]
    public void Create_BoxAbove_IsStraight()
    {
        Vector2[] points = LeaderLines.Create(new ChartPlace(55, 100), new ChartRect(50, 60, 20, 10), 5)!.Points.ToArray();

        CollectionAssert.AreEqual(new Vector2[] { new(55, 100), new(60, 70) }, points);
    }

    [TestMethod]
    public void Create_NearBox_IsNothing()
    {
        Assert.IsNull(LeaderLines.Create(new ChartPlace(55, 75), new ChartRect(50, 60, 20, 10), 5));
        Assert.IsNull(LeaderLines.Create(new ChartPlace(55, 65), new ChartRect(50, 60, 20, 10), 5));
    }
}
