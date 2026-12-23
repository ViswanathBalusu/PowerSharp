// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Agent.Lint.Charts.ChartLintDeck;

namespace PowerSharp.Rendering.Tests.Agent.Lint.Charts;
/// <summary>PSL1705 (T17.25.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-175")]
[Requirement("FR-CHR-176")]
public sealed class SeriesColorDistinctnessRuleTests
{
    private static Chart AddColored(ChartTestDeck deck, params uint[] colors)
    {
        Chart chart = deck.AddColumns(series: colors.Length);
        for (int i = 0; i < colors.Length; i++)
        {
            chart.Series[i].Format.Fill = Fill.Solid(Rgb(colors[i]));
        }

        return chart;
    }

    private static ColorSpec Rgb(uint color)
    {
        return ColorSpec.FromSrgb((byte)(color >> 16), (byte)(color >> 8), (byte)color);
    }

    [TestMethod]
    public void DifferentColors_AreNotReported()
    {
        using var deck = new ChartTestDeck();
        _ = AddColored(deck, 0x0B4F8A, 0xF2A900, 0x8ECBF0);
        _ = AddColored(deck, 0x0B4F8A);

        Assert.IsEmpty(Find(deck, "PSL1705"));
    }

    [TestMethod]
    public void SimilarColors_AreReported_AndGetAnAccent()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddColored(deck, 0x203040, 0xE0C020, 0x223244);

        LintFinding finding = Single(deck, "PSL1705");

        Assert.AreEqual("/series:2", PartOf(finding.Ref));
        StringAssert.EndsWith(finding.Values.Single(static value => value.Name == "other").Text, "/series:0");
        Assert.AreEqual(1, NumberOf(finding, "pairs"));
        Assert.IsLessThan(10, NumberOf(finding, "difference"));
        Assert.AreEqual("setSeriesFormat", Apply(deck, finding));
        Assert.AreEqual(ColorKind.Scheme, ((SolidFill)chart.Series[2].Format.Fill!).Color.Kind);
        Assert.IsEmpty(Find(deck, "PSL1705"));
    }

    // Red and green of the same lightness are apart for most people, and not for those without the cones for long or medium waves.
    [TestMethod]
    public void ColorsThatOnlyADeficiencyMixes_AreReported()
    {
        using var deck = new ChartTestDeck();
        _ = AddColored(deck, 0xB05A46, 0x7D7A3C);

        LintFinding finding = Single(deck, "PSL1705", ("minSimulatedDifference", 20));

        Assert.IsGreaterThan(20, NumberOf(finding, "difference"));
        Assert.IsLessThan(20, NumberOf(finding, "simulated"));
        Assert.AreEqual("setSeriesFormat", Apply(deck, finding));
        Assert.IsEmpty(Find(deck, "PSL1705", ("minSimulatedDifference", 20)));
    }

    [TestMethod]
    public void LinesOfOneColor_AreRecoloredAsLines()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        LineChartGroup group = ChartTestDeck.AddGroup(chart, new LineChartGroup(is3D: false), 1, 2);
        _ = ChartTestDeck.AddAxis(chart, 1, AxisKind.Category, 2, AxisPosition.Bottom);
        _ = ChartTestDeck.AddAxis(chart, 2, AxisKind.Value, 1, AxisPosition.Left);
        for (int i = 0; i < 2; i++)
        {
            ChartTestDeck.AddSeries(group, i, "S", 1 + i, 2, 3).Format.Line = new LineProperties { Fill = Fill.Solid(Rgb(0x404040)) };
        }

        LintFinding finding = Single(deck, "PSL1705");

        Assert.AreEqual(0, NumberOf(finding, "difference"));
        Assert.AreEqual("setSeriesFormat", Apply(deck, finding));
        Assert.IsNull(chart.Series[1].Format.Fill);
        Assert.IsEmpty(Find(deck, "PSL1705"));
    }

    [TestMethod]
    public void PointsOfAPie_AreComparedWithEachOther()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart(300, 200);
        PieChartGroup group = ChartTestDeck.AddGroup(chart, new PieChartGroup(is3D: false));
        ChartSeries series = ChartTestDeck.AddSeries(group, 0, "S", 3, 2, 1);
        foreach (int point in new[] { 0, 2 })
        {
            series.GetOrCreatePointFormat(point).Format.Fill = Fill.Solid(Rgb(0x112233));
        }

        LintFinding finding = Single(deck, "PSL1705");

        Assert.AreEqual("/series:0/point:2", PartOf(finding.Ref));
        Assert.AreEqual("setPointFormat", Apply(deck, finding));
        Assert.IsEmpty(Find(deck, "PSL1705"));
    }

    [TestMethod]
    public void MoreSeriesThanAccents_GetAPalette()
    {
        using var deck = new ChartTestDeck();
        _ = AddColored(deck, [.. Enumerable.Repeat(0x305070u, 8)]);

        LintFinding finding = Single(deck, "PSL1705");

        Assert.AreEqual(28, NumberOf(finding, "pairs"));
        Assert.AreEqual("setChartStyle", Apply(deck, finding));
        LintFinding[] after = Find(deck, "PSL1705");
        Assert.IsTrue(after.Length == 0 || NumberOf(after[0], "pairs") < 28);
    }
}
