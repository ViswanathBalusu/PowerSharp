// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts;

/// <summary>Values that arithmetic cannot take (T17.26.02, spec 17 section 8.3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-186")]
public sealed class HostileValuesTests
{
    public static IEnumerable<object[]> Kinds => Enum.GetValues<ChartType>().Where(static type => type is not (ChartType.Combination or ChartType.Unknown)).Select(static type => new object[] { type });

    [TestMethod]
    public void ValuesThatAreTooLarge_AreCountedAndNotDrawn()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        _ = ChartTestDeck.AddSeries(chart.PlotArea.Groups[0], 1, "B", 1, 2e307, double.NaN, double.PositiveInfinity, -double.MaxValue, 5);

        ChartLayout layout = deck.GetLayout(chart);

        ChartTestDeck.AssertItems("False|True|True|True|True|False", layout.Series[1].Points.Select(static point => point.NotPlotted));
        Assert.AreEqual(6, layout.Axes.Single(static axis => axis.Role == AxisRole.PrimaryValue).Scale.Maximum);
        Assert.AreEqual("PS1710", layout.Notes.Single(static note => note.Kind == ChartLayoutNoteKind.ValuesSkipped).Code);
        _ = deck.Build();
        deck.Sink.AssertCodes("PS1710");
    }

    [TestMethod]
    [DataRow(1e307, -1e307)]
    [DataRow(1e307, 9.999999e306)]
    [DataRow(double.Epsilon, -double.Epsilon)]
    [DataRow(1e-300, 2e-300)]
    [DataRow(1e15, 1000000000000001d)]
    public void ExtremeRanges_HaveAFiniteScaleAroundTheValues(double first, double second)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 0);
        ChartGroup group = chart.PlotArea.Groups[0];
        _ = ChartTestDeck.AddSeries(group, 0, "A", first, second);

        AxisScale scale = deck.GetLayout(chart).Axes.Single(static axis => axis.Role == AxisRole.PrimaryValue).Scale;

        Assert.IsTrue(double.IsFinite(scale.Minimum) && double.IsFinite(scale.Maximum) && double.IsFinite(scale.MajorUnit) && scale.MajorUnit > 0, scale.ToString());
        Assert.IsLessThanOrEqualTo(Math.Min(first, second), scale.Minimum);
        Assert.IsGreaterThanOrEqualTo(Math.Max(first, second), scale.Maximum);
    }

    // Every kind draws hostile values without an exception, and with finite boxes in reach of the chart.
    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void EveryKind_DrawsHostileValues(ChartType type)
    {
        using var deck = new ChartTestDeck();
        NewChartData sample = ChartSampleData.Get(type);
        NewChartData data = sample with
        {
            Series = [.. sample.Series.Select(static (series, index) => series with { Values = GetHostile(series.Values.Count, index), Sizes = series.Sizes is null ? null : GetHostile(series.Values.Count, index + 1) })],
            XValues = sample.XValues is null ? null : [.. GetHostile(sample.XValues.Count, 3).Select(static value => value ?? 0)],
        };
        ChartFrame frame = deck.Slide.Shapes.Shapes.AddChart(type, Tests.Text.FitTestDeck.Bounds(100, 50, 400, 300), data);

        ChartLayout layout = deck.GetLayout(frame.Chart);
        _ = deck.Build();

        foreach (DataPointLayout point in layout.Series.SelectMany(static series => series.Points))
        {
            Assert.IsInRange(-1000, 1000, point.Bounds.X.ToPoints(), $"{point}");
            Assert.IsInRange(-1000, 1000, point.Bounds.Bottom.ToPoints(), $"{point}");
        }
    }

    private static double?[] GetHostile(int count, int first)
    {
        double?[] values = [1e307, -1e307, null, double.Epsilon, 0, 3, -1e300, 5, 1e-300];
        return [.. Enumerable.Range(first, count).Select(i => values[i % values.Length])];
    }
}
