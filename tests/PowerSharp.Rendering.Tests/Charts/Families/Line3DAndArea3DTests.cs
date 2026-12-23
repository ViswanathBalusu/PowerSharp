// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Families;

/// <summary>T17.15.02 and RR-CHR-154.</summary>
[TestClass]
public sealed class Line3DAndArea3DTests
{
    [TestMethod]
    [DataRow("line", LineGrouping.Standard)]
    [DataRow("line", LineGrouping.Stacked)]
    [DataRow("area", LineGrouping.Standard)]
    [DataRow("area", LineGrouping.Stacked)]
    [DataRow("area", LineGrouping.PercentStacked)]
    public void Draw_Preset_IsTheCommittedList(string kind, LineGrouping grouping)
    {
        using var deck = new ChartTestDeck();
        ChartGroup group = kind == "line"
            ? FamilyTestChart.Add(deck, new LineChartGroup(is3D: true) { Grouping = grouping })
            : FamilyTestChart.Add(deck, new AreaChartGroup(is3D: true) { Grouping = grouping }, max: grouping == LineGrouping.PercentStacked ? 1 : 10, between: CrossBetween.MidpointOfCategory);
        _ = FamilyTestChart.AddSeries(group, 100, null, 4, 2, 5);
        _ = FamilyTestChart.AddSeries(group, 200, null, 3, 6, 4);
        View3D view = deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart.View3D;
        (view.RotationX, view.RotationY, view.RightAngleAxes) = (15, 20, false);

        FamilyTestChart.AssertSnapshot(deck, $"{kind}3d-{grouping}");
    }
}
