// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts.Styles;

[TestClass]
public sealed class ChartStyleApplierTests
{
    private static ColorSpec FillOf(ChartElementFormat format)
    {
        return format.Shape.Fill is GradientFill gradient ? gradient.Stops[0].Color : ((SolidFill)format.Shape.Fill!).Color;
    }

    private static string ChartXml(Chart chart)
    {
        byte[] saved = ChartDeck.Save(chart.Presentation!);
        return ChartDeck.Text(saved, "ppt/charts/" + ChartDeck.Parts(saved, "ppt/charts/").Split(' ').Single(static name => name.StartsWith("chart", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow(2, "Accent1", "Accent2")]
    [DataRow(10, "Accent1", "Accent2")]
    [DataRow(26, "Accent1", "Accent2")]
    public void TheColorfulColumnGivesTheSeriesTheAccents(int number, string first, string second)
    {
        Chart chart = StyleCharts.Series(2);

        chart.ApplyStyle(new ChartStyle(number));

        Assert.AreEqual(number, chart.Style.Number);
        Assert.AreEqual(Enum.Parse<SchemeColor>(first), FillOf(chart.Series[0].Format).Scheme);
        Assert.AreEqual(Enum.Parse<SchemeColor>(second), FillOf(chart.Series[1].Format).Scheme);
    }

    [TestMethod]
    [DataRow(1, SchemeColor.Text1)]
    [DataRow(48, SchemeColor.Accent6)]
    public void TheOtherColumnsAreShadesOfOneColor(int number, SchemeColor color)
    {
        Chart chart = StyleCharts.Series(2);

        chart.ApplyStyle(new ChartStyle(number));

        ColorSpec[] fills = [FillOf(chart.Series[0].Format), FillOf(chart.Series[1].Format)];
        Assert.IsTrue(fills.All(fill => fill.Kind == ColorKind.Scheme && fill.Scheme == color));
        Assert.AreNotEqual(fills[0], fills[1]);
    }

    [TestMethod]
    [DataRow(ChartType.Line)]
    [DataRow(ChartType.Pie)]
    [DataRow(ChartType.ClusteredColumn)]
    public void ApplyingIsDeterministicAndLooksAsTheStyleDraws(ChartType type)
    {
        Chart first = StyleCharts.Series(1, type);
        Chart second = StyleCharts.Series(1, type);

        first.ApplyStyle(new ChartStyle(10));
        second.ApplyStyle(new ChartStyle(10));

        Assert.AreEqual(ChartXml(first), ChartXml(second));
        if (type == ChartType.Line)
        {
            Assert.IsNotNull(first.Series[0].Format.Shape.Line);
        }
        else if (type == ChartType.Pie)
        {
            Assert.AreNotEqual(FillOf(first.Series[0].GetOrCreatePointFormat(0).Format), FillOf(first.Series[0].GetOrCreatePointFormat(1).Format));
        }
    }

    [TestMethod]
    public void OverridesStayOnlyWhenTheyAreKept()
    {
        Chart chart = StyleCharts.Series(2);
        var red = ColorSpec.FromSrgb(255, 0, 0);
        chart.Series[0].Format.Shape.Fill = new SolidFill(red);

        chart.ApplyStyle(new ChartStyle(2), keepOverrides: true);
        ColorSpec kept = FillOf(chart.Series[0].Format);
        chart.ApplyStyle(new ChartStyle(2));

        Assert.AreEqual(red, kept);
        Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Accent1), FillOf(chart.Series[0].Format));
    }

    [TestMethod]
    public void UndoTakesAStyleBackInOneStep()
    {
        Chart chart = StyleCharts.Series(2);
        string before = ChartXml(chart);

        chart.ApplyStyle(new ChartStyle(26));
        chart.Presentation!.History!.Undo();

        Assert.AreEqual(2, chart.Style.Number);
        Assert.AreEqual(before, ChartXml(chart));
    }

    [TestMethod]
    public void AnUnknownPaletteIsRefused()
    {
        Chart chart = StyleCharts.Series(2);
        string before = ChartXml(chart);

        _ = Assert.ThrowsExactly<ArgumentException>(() => chart.ApplyStyle(new ChartStyle(26), "Rainbow"));

        Assert.AreEqual(before, ChartXml(chart));
    }

    [TestMethod]
    public void ANewChartDeclaresTheColorsOfItsStyle()
    {
        Chart chart = StyleCharts.Series(2);

        Assert.AreEqual(SchemeColor.Accent1, FillOf(chart.Series[0].Format).Scheme);
        Assert.AreEqual(SchemeColor.Accent2, FillOf(chart.Series[1].Format).Scheme);
    }
}
