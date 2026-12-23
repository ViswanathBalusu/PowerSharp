// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-425")]
public sealed class ChartRefTests
{
    private static Presentation Deck()
    {
        return ChartOps.Load(ChartOps.Package(prepare: static chart =>
        {
            _ = chart.SetTitle("Sales");
            _ = chart.ShowLegend();
            _ = chart.Series[0].AddTrendline(TrendlineType.Linear);
            _ = chart.PlotArea.ShowDataTable();
        }));
    }

    [TestMethod]
    [DataRow("/chart/series:0")]
    [DataRow("/chart/series:1/point:1")]
    [DataRow("/chart/axis:category")]
    [DataRow("/chart/axis:value")]
    [DataRow("/chart/title")]
    [DataRow("/chart/legend")]
    [DataRow("/chart/plotArea")]
    [DataRow("/chart/dataTable")]
    [DataRow("/chart/series:0/trendline:0")]
    public void RefOfAPart_ResolvesAndIsWrittenBack(string path)
    {
        using Presentation deck = Deck();
        string text = ElementRef.Of(ChartDeck.FrameOf(deck)).ToString() + path;

        RefResolution resolution = ElementRef.Parse(text).Resolve(deck);

        Assert.IsTrue(resolution.Succeeded, text);
        Assert.AreEqual(text, ElementRef.Of((dynamic)resolution.Node!).ToString());
    }

    [TestMethod]
    [DataRow("/chart/series:5")]
    [DataRow("/chart/series:0/point:9")]
    [DataRow("/chart/axis:secondaryValue")]
    [DataRow("/chart/series:0/trendline:3")]
    public void RefOfAPartThatIsNotThere_DoesNotResolve(string path)
    {
        using Presentation deck = Deck();
        string text = ElementRef.Of(ChartDeck.FrameOf(deck)).ToString() + path;

        Assert.IsFalse(ElementRef.Parse(text).Resolve(deck).Succeeded, text);
    }
}
