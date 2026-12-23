// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Tests.Charts.Data;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts.Styles;

[TestClass]
public sealed class DefaultStylePartTests
{
    private static string Relationships(byte[] package)
    {
        string chart = ChartDeck.Parts(package, "ppt/charts/").Split(' ').Single(static name => name.StartsWith("chart", StringComparison.Ordinal));
        return string.Join(' ', XElement.Parse(ChartDeck.Text(package, "ppt/charts/_rels/" + chart + ".rels")).Elements()
            .Select(static item => (string)item.Attribute("Id")! + "=" + ((string)item.Attribute("Type")!).Split('/')[^1]));
    }

    [TestMethod]
    public void ANewColumnChartHasTheStyleThenTheColorsThenTheWorkbook()
    {
        Chart chart = DataCharts.Small();

        byte[] saved = ChartDeck.Save(chart.Presentation!);

        Assert.AreEqual("rId1=chartStyle rId2=chartColorStyle rId3=package", Relationships(saved));
        Chart reloaded = DataCharts.Reload(chart);
        Assert.AreEqual(1, reloaded.StylePart!.Id);
        Assert.AreEqual(31, reloaded.StylePart.Entries.Count);
        Assert.AreEqual(ColorStyleMethod.Cycle, reloaded.ColorStylePart!.Method);
        Assert.AreEqual(6, reloaded.ColorStylePart.Colors.Count);
        Assert.AreEqual(9, reloaded.ColorStylePart.Variations.Count);
    }

    [TestMethod]
    public void WithTheOptionOffANewChartHasNoStyleParts()
    {
        Chart chart = DataCharts.Small();

        byte[] saved = ChartDeck.Save(chart.Presentation!, new SaveOptions { Charts = new ChartSaveOptions { WriteStyleParts = false } });

        Assert.AreEqual("rId1=package", Relationships(saved));
    }
}
