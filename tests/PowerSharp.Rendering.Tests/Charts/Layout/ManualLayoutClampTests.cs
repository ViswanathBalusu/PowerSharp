// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Layout;

[TestClass]
public sealed class ManualLayoutClampTests
{
    // As measured in PowerPoint: a place before the chart and a size that cannot be make the layout automatic.
    [TestMethod]
    [DataRow(-0.1, 0.1, 0.5, 0.5)]
    [DataRow(0.1, -0.1, 0.5, 0.5)]
    [DataRow(0.1, 0.1, -0.5, 0.5)]
    [DataRow(0.1, 0.1, 0.5, 0.0)]
    [DataRow(0.1, 0.1, 1.2, 0.5)]
    [DataRow(double.NaN, 0.1, 0.5, 0.5)]
    [DataRow(0.1, double.PositiveInfinity, 0.5, 0.5)]
    [DataRow(0.1, 0.1, 0.5, double.NaN)]
    public void Evaluate_UnusableValues_AreIgnoredWithAReason(double x, double y, double width, double height)
    {
        ManualLayoutResult result = Evaluate(x, y, width, height);

        ChartTestDeck.AssertRect(result.Rect, 300, 80, 60, 40);
        Assert.IsFalse(result.IsApplied);
        StringAssert.Contains(result.Reason, "legend");
    }

    [TestMethod]
    [DataRow(0.8, 0.1, 200.0, 20.0)]
    [DataRow(0.1, 0.9, 40.0, 100.0)]
    [DataRow(3.0, 3.0, 200.0, 100.0)]
    public void Evaluate_OutOfTheChart_IsMovedInside(double x, double y, double left, double top)
    {
        ManualLayoutResult result = Evaluate(x, y, 0.5, 0.5);

        ChartTestDeck.AssertRect(result.Rect, left, top, 200, 100);
        Assert.IsTrue(result.IsApplied);
        Assert.IsNotNull(result.Reason);
    }

    [TestMethod]
    public void Evaluate_ExactlyTheChart_NeedsNoReason()
    {
        ManualLayoutResult result = Evaluate(0, 0, 1, 1.0000000001);

        ChartTestDeck.AssertRect(result.Rect, 0, 0, 400, 200);
        Assert.IsNull(result.Reason);
    }

    [TestMethod]
    public void Draw_UnusableLayout_IsReportedOnce()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        chart.ShowLegend(LegendPosition.Right).Layout = new ManualLayout(LayoutTarget.Outer, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Factor, LayoutMode.Factor, -0.5, 0.1, null, null);

        _ = deck.Build();

        deck.Sink.AssertCount("PS1704", 1);
        StringAssert.Contains(deck.Sink.Only("PS1704").Message, "legend");
    }

    // The model takes only finite values, but the evaluator does not rely on it.
    private static ManualLayoutResult Evaluate(double x, double y, double width, double height)
    {
        return ManualLayoutEvaluatorTests.Evaluate(new ManualLayout(LayoutTarget.Outer, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Factor, LayoutMode.Factor, x, y, width, height), ChartLayoutElement.Legend);
    }
}
