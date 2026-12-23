// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Tests.Charts.Data;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts.Styles;

[TestClass]
public sealed class ChartStyleModelTests
{
    [TestMethod]
    public void ANewChartHasNoStylePartModel()
    {
        Chart chart = DataCharts.Small();

        Assert.IsNull(chart.StylePart);
        Assert.IsNull(chart.ColorStylePart);
    }

    [TestMethod]
    public void ACopyOfAChartHasItsOwnStyleParts()
    {
        Chart chart = StyleDecks.With(StyleDecks.Style, StyleDecks.Colors).LoadChart();

        Chart copy = DataCharts.Copy(chart).Chart;
        copy.StylePart!.Id = 5;

        Assert.AreEqual(201, chart.StylePart!.Id);
        Assert.AreEqual(201, chart.StylePart.Id);
        Assert.AreSame(copy, copy.ColorStylePart!.Chart);
    }
}
