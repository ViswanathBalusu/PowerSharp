// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Model;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The extensions of Office 2016 in chart parts, and the chart option of the presentation (T16.11.07).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-CHM-084")]
[Requirement("FR-CHM-044")]
[Requirement("SR-DOM-105")]
public sealed class C16ExtensionTests
{
    private const string Id = "<c:ext uri=\"" + ChartExtensionUris.UniqueId + "\"><c16:uniqueId val=\"{00000003-3B2E-4F6C-9E0B-5C2D7A1F8E44}\"/></c:ext>";
    private const string R2 = "http://schemas.microsoft.com/office/drawing/2015/06/chart";

    [TestMethod]
    public void TheUniqueId_IsReadAndWritten_AndKeptOnPoints()
    {
        const string Point = "<c:dPt><c:idx val=\"1\"/><c:extLst>" + Id + "</c:extLst></c:dPt>";
        const string Series = "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>" + Point + "<c:extLst>" + Id + "</c:extLst></c:ser>";
        Chart chart = new ChartDeck { PlotArea = "<c:barChart xmlns:c16=\"" + ChartExNamespaces.C16 + "\">" + Series + "</c:barChart>" }.LoadChart();
        Assert.AreEqual("{00000003-3B2E-4F6C-9E0B-5C2D7A1F8E44}", chart.Series[0].UniqueId);
        Assert.AreEqual(Series, ChartWriting.Element(ChartWriting.Write(chart), "ser").Replace("<c:invertIfNegative val=\"0\"/>", string.Empty, StringComparison.Ordinal));
    }

    [TestMethod]
    public void ANewSeries_GetsAnIdThatDependsOnItsPlace_AndAReadOneWithoutGetsNone()
    {
        Chart read = new ChartDeck { PlotArea = "<c:barChart>" + ChartDeck.Series + "</c:barChart>" }.LoadChart();
        Assert.IsFalse(ChartWriting.Write(read).Contains("uniqueId", StringComparison.Ordinal));

        Chart chart = ChartFixtures.NewChart();
        ChartGroup group = chart.AddGroup(new BarChartGroup(false));
        _ = group.AddSeries(0);
        _ = group.AddSeries(4);
        string xml = ChartWriting.Write(chart);
        Assert.AreEqual(xml, ChartWriting.Write(chart));
        string[] ids = [.. System.Xml.Linq.XElement.Parse(xml).Descendants().Where(static element => element.Name.LocalName == "uniqueId").Select(static element => (string)element.Attribute("val")!)];
        Assert.HasCount(2, ids.Distinct());
        foreach (string id in ids)
        {
            Assert.AreEqual(id, Guid.ParseExact(id, "B").ToString("B").ToUpper(CultureInfo.InvariantCulture));
        }

        Assert.IsNull(group.Series[0].UniqueId);
    }

    [TestMethod]
    [DataRow(" val=\"1\"", true)]
    [DataRow(" val=\"0\"", false)]
    [DataRow("", false)]
    public void TheDisplayOfNotAvailable_IsReadAndWritten(string attribute, bool expected)
    {
        Chart chart = LoadDisplay(Display(attribute));
        Assert.AreEqual(expected, chart.DisplayNotAvailableAsBlank);
        Assert.AreEqual(Display(attribute), ChartWriting.Element(ChartWriting.Write(chart), "ext"));

        chart.DisplayNotAvailableAsBlank = !expected;
        string xml = ChartWriting.Write(chart);
        Assert.AreEqual(Display(expected ? " val=\"0\"" : " val=\"1\""), ChartWriting.Element(xml, "ext"));
        Assert.AreEqual(2, xml.Split("dispNaAsBlank").Length);

        chart.DisplayNotAvailableAsBlank = null;
        Assert.IsFalse(ChartWriting.Write(chart).Contains("dataDisplayOptions16", StringComparison.Ordinal));
    }

    [TestMethod]
    public void NewDisplay_IsWritten()
    {
        Chart chart = new ChartDeck().LoadChart();
        Assert.IsNull(chart.DisplayNotAvailableAsBlank);
        chart.DisplayNotAvailableAsBlank = true;
        Assert.AreEqual(Display(" val=\"1\""), ChartWriting.Element(ChartWriting.Write(chart), "ext"));
    }

    [TestMethod]
    [DataRow("<c:ext uri=\"" + ChartExtensionUris.PivotOptions16 + "\"><c16:pivotOptions16><c16:showExpandCollapseFieldButtons val=\"1\"/></c16:pivotOptions16></c:ext>")]
    [DataRow("<c:ext uri=\"{3}\"><q:any xmlns:q=\"" + R2 + "\"><q:child a=\"1\"/></q:any></c:ext>")]
    public void OtherContent_IsPreserved(string extension)
    {
        Chart chart = new ChartDeck { Space = "<c:chart><c:plotArea><c:barChart/></c:plotArea></c:chart><c:extLst xmlns:c16=\"" + ChartExNamespaces.C16 + "\">" + extension + "</c:extLst>" }.LoadChart();
        Assert.AreEqual(
            extension.Replace(" xmlns:q=\"" + R2 + "\"", string.Empty, StringComparison.Ordinal).Replace("q:", "x:", StringComparison.Ordinal),
            ChartWriting.Element(ChartWriting.Write(chart), "ext"));
    }

    [TestMethod]
    public void TheOptionOfThePresentation_SurvivesASave()
    {
        Presentation presentation = new ChartDeck().Load();
        Assert.IsFalse(presentation.ChartPropertiesFollowDataPoint);
        presentation.ChartPropertiesFollowDataPoint = true;
        byte[] saved = ChartDeck.Save(presentation);
        StringAssert.Contains(
            ChartDeck.Text(saved, "ppt/presProps.xml"),
            "<p:ext uri=\"{FD5EFAAD-0ECE-453E-9831-46B23BE46B34}\"><p15:chartTrackingRefBased val=\"1\" /></p:ext>",
            StringComparison.Ordinal);

        Presentation again = PageRoundTrip.Load(saved);
        Assert.IsTrue(again.ChartPropertiesFollowDataPoint);
        again.ChartPropertiesFollowDataPoint = false;
        StringAssert.Contains(ChartDeck.Text(ChartDeck.Save(again), "ppt/presProps.xml"), "chartTrackingRefBased", StringComparison.Ordinal);
        Assert.IsFalse(PageRoundTrip.Load(ChartDeck.Save(again)).ChartPropertiesFollowDataPoint);
    }

    private static string Display(string attribute)
    {
        return "<c:ext uri=\"" + ChartExtensionUris.DataDisplayOptions + "\"><c16r3:dataDisplayOptions16><c16r3:dispNaAsBlank" + attribute + "/></c16r3:dataDisplayOptions16></c:ext>";
    }

    private static Chart LoadDisplay(string extension)
    {
        return new ChartDeck { Space = "<c:chart><c:plotArea><c:barChart/></c:plotArea><c:extLst xmlns:c16r3=\"" + ChartExNamespaces.C16R3 + "\">" + extension + "</c:extLst></c:chart>" }.LoadChart();
    }
}
