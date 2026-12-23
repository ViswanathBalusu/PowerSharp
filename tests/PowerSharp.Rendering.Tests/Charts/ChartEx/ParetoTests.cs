// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-130")]
[Requirement("RR-CHR-232")]
public sealed class ParetoTests
{
    private static Chart Add(ChartTestDeck deck)
    {
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Pareto, [1, 4, 2, 3], ExtendedTestChart.Level("a,b,c,d"));
        ((ParetoSettings)chart.Series[0].Extended!).Binning!.Mode = HistogramBinMode.ByCategory;
        return chart;
    }

    [TestMethod]
    public void Adapt_Columns_AreSortedAndTheLineAddsThemUp()
    {
        using var deck = new ChartTestDeck();

        ChartRenderInput input = ChartRenderInputBuilder.Build(Add(deck));

        Assert.HasCount(2, input.Groups);
        ChartTestDeck.AssertItems("4|3|2|1", input.Groups[0].Series[0].Values.ToArray());
        ChartTestDeck.AssertItems("b|d|c|a", input.Categories);
        double[] shares = input.Groups[1].Series[0].Values.ToArray();
        double[] expected = [0.4, 0.7, 0.9, 1];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], shares[i], 1e-12);
        }
    }

    [TestMethod]
    public void Layout_Line_EndsAtTheTopOfItsAxis()
    {
        using var deck = new ChartTestDeck();
        Chart chart = Add(deck);
        ChartAxis percent = chart.PlotArea.Axes.Single(static axis => axis.Role == AxisRole.SecondaryValue);
        percent.IsDeleted = false;

        ChartFamilyContext context = ExtendedTestChart.NewContext(deck, chart, group: 1);

        Assert.AreEqual((0.0, 1.0), (context.Layout.Axes!.SecondaryValue!.Scale!.Minimum, context.Layout.Axes.SecondaryValue.Scale!.Maximum));
        var line = (Graphics.Paths.Path)context.Group.Renderer!.Layout(context)!;
        System.Numerics.Vector2[] points = line.Points.ToArray();
        ChartRect plot = context.Layout.PlotInner;
        double[] expected = [0.4, 0.7, 0.9, 1];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(plot.X + (plot.Width * (i + 0.5) / 4), points[i].X, 0.01);
            Assert.AreEqual(plot.Bottom - (plot.Height * expected[i]), points[i].Y, 0.01);
        }
    }

    [TestMethod]
    public void Role_AxesOfAPareto_AreTheColumnsAndTheLine()
    {
        using var deck = new ChartTestDeck();

        ChartTestDeck.AssertItems("PrimaryCategory|PrimaryValue|SecondaryValue", Add(deck).PlotArea.Axes.Select(static axis => axis.Role));
    }

    [TestMethod]
    public void Layout_Columns_HaveNoGaps()
    {
        using var deck = new ChartTestDeck();
        Chart chart = Add(deck);
        chart.PlotArea.Axes.Single(static axis => axis.Role == AxisRole.PrimaryValue).Scaling = new AxisScaling(Minimum: 0, Maximum: 4);

        ImmutableArray<PlottedBars> bars = ExtendedTestChart.LayOut<ImmutableArray<PlottedBars>>(deck, chart);

        ChartTestDeck.AssertItems("50 30 100 240|150 90 100 180|250 150 100 120|350 210 100 60", bars[0].Bars.Select(static bar => ExtendedTestChart.Text(bar.Bounds)));
    }
}
