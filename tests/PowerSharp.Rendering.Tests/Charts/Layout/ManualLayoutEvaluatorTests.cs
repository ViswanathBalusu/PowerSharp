// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Layout;

[TestClass]
public sealed class ManualLayoutEvaluatorTests
{
    private const LayoutMode F = LayoutMode.Factor;
    private const LayoutMode E = LayoutMode.Edge;

    private static readonly ChartRect s_chart = new(0, 0, 400, 200);
    private static readonly ChartRect s_automatic = new(300, 80, 60, 40);

    // The table of spec 17 section 6.2.2 for a legend: offsets count from the automatic place, edges from the corner of the chart.
    [TestMethod]
    [DataRow(E, E, F, F, 100.0, 20.0, 200.0, 100.0)]
    [DataRow(F, E, F, F, 200.0, 20.0, 200.0, 100.0)]
    [DataRow(E, F, F, F, 100.0, 100.0, 200.0, 100.0)]
    [DataRow(E, E, E, F, 100.0, 20.0, 100.0, 100.0)]
    [DataRow(E, E, F, E, 100.0, 20.0, 200.0, 80.0)]
    public void Evaluate_Legend_FollowsTheModes(LayoutMode x, LayoutMode y, LayoutMode width, LayoutMode height, double left, double top, double w, double h)
    {
        // Factors of a legend that is at 300 would leave the chart; it is moved inside, which the second row shows.
        ManualLayoutResult result = Evaluate(new ManualLayout(LayoutTarget.Outer, x, y, width, height, 0.25, 0.1, 0.5, 0.5), ChartLayoutElement.Legend);

        ChartTestDeck.AssertRect(result.Rect, left, top, w, h);
        Assert.IsTrue(result.IsApplied);
    }

    [TestMethod]
    [DataRow(0, true)]
    [DataRow(1, true)]
    [DataRow(2, false)]
    [DataRow(3, false)]
    [DataRow(4, false)]
    [DataRow(5, true)]
    [DataRow(6, true)]
    public void Evaluate_Size_IsUsedOnlyByElementsThatHaveOne(int element, bool usesSize)
    {
        ChartRect rect = Evaluate(new ManualLayout(LayoutTarget.Outer, F, F, F, F, -0.1, -0.1, 0.25, 0.25), (ChartLayoutElement)element).Rect;

        Assert.AreEqual(usesSize ? 100 : 60, rect.Width, 1e-6);
        Assert.AreEqual(usesSize ? 50 : 40, rect.Height, 1e-6);
    }

    [TestMethod]
    public void Evaluate_WithoutSize_KeepsTheAutomaticOne()
    {
        ChartTestDeck.AssertRect(Evaluate(new ManualLayout(LayoutTarget.Outer, E, E, F, F, 0.1, 0.1, null, null), ChartLayoutElement.Legend).Rect, 40, 20, 60, 40);
    }

    [TestMethod]
    public void Evaluate_Label_IsAnOffsetWhateverTheModeSays()
    {
        ChartTestDeck.AssertRect(Evaluate(new ManualLayout(LayoutTarget.Outer, E, E, F, F, -0.1, 0.1, null, null), ChartLayoutElement.DataLabel).Rect, 260, 100, 60, 40);
    }

    // Measured in PowerPoint: without a size the plot area takes the chart in that direction, and offsets count from the middle.
    [TestMethod]
    public void Evaluate_PlotArea_CountsFromTheMiddleOfTheChart()
    {
        ChartTestDeck.AssertRect(Evaluate(new ManualLayout(LayoutTarget.Outer, F, E, F, F, 0.1, 0.1, 0.5, null), ChartLayoutElement.PlotArea).Rect, 140, 0, 200, 200);
    }

    [TestMethod]
    public void Evaluate_NoLayout_IsAutomatic()
    {
        foreach (ManualLayout? layout in new[] { null, new ManualLayout(LayoutTarget.Outer, F, F, F, F, null, null, null, null) })
        {
            ManualLayoutResult result = Evaluate(layout, ChartLayoutElement.Legend);
            Assert.AreEqual(s_automatic, result.Rect);
            Assert.IsFalse(result.IsApplied);
            Assert.IsNull(result.Reason);
        }
    }

    internal static ManualLayoutResult Evaluate(ManualLayout? layout, ChartLayoutElement element)
    {
        return ManualLayoutEvaluator.Evaluate(layout, element, s_automatic, s_chart);
    }
}
