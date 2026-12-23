// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Model;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The writers of the chart space, the style block and the chart element (T16.06.02).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-CHM-020")]
[Requirement("SR-CHM-021")]
[Requirement("SR-CHM-022")]
[Requirement("SR-CHM-023")]
[Requirement("SR-CHM-131")]
public sealed class ChartSpaceRoundTripTests
{
    private const string PlotArea = "<c:plotArea><c:pieChart><c:varyColors val=\"1\"/>" + ChartDeck.Series + "</c:pieChart></c:plotArea>";
    private const string PlainChart = "<c:chart><c:autoTitleDeleted val=\"1\"/>" + PlotArea + "<c:plotVisOnly val=\"1\"/><c:dispBlanksAs val=\"zero\"/><c:showDLblsOverMax val=\"1\"/></c:chart>";
    private const string Map = "<c:clrMapOvr bg1=\"dk1\" tx1=\"lt1\" bg2=\"dk2\" tx2=\"lt2\" accent1=\"accent2\" accent2=\"accent1\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>";

    private static Chart Read(string space)
    {
        return new ChartDeck { Space = space }.LoadChart();
    }

    private static string Written(Chart chart, string? workbook = null)
    {
        return ChartWriting.Element(ChartWriting.Write(chart, workbook), "chartSpace");
    }

    [TestMethod]
    [DataRow("<c:chart>" + PlotArea + "</c:chart>", "<c:date1904 val=\"0\"/><c:roundedCorners val=\"1\"/>" + PlainChart, DisplayName = "nothing but the plot area")]
    [DataRow("<c:date1904 val=\"1\"/><c:lang val=\"de-DE\"/><c:roundedCorners val=\"0\"/><c:style val=\"5\"/>" + Map
        + "<c:pivotSource><c:name>p</c:name><c:fmtId val=\"0\"/></c:pivotSource><c:protection><c:data val=\"1\"/></c:protection><c:chart><c:autoTitleDeleted val=\"1\"/><c:pivotFmts/>" + PlotArea
        + "<c:plotVisOnly val=\"0\"/><c:dispBlanksAs val=\"span\"/><c:showDLblsOverMax val=\"0\"/><c:extLst><c:ext uri=\"{1}\"/></c:extLst></c:chart><c:spPr><a:noFill/></c:spPr><c:printSettings><c:headerFooter/></c:printSettings><c:extLst><c:ext uri=\"{2}\"/></c:extLst>",
        "<c:date1904 val=\"1\"/><c:lang val=\"de-DE\"/><c:roundedCorners val=\"0\"/><c:style val=\"5\"/>" + Map
        + "<c:pivotSource><c:name>p</c:name><c:fmtId val=\"0\"/></c:pivotSource><c:protection><c:chartObject val=\"0\"/><c:data val=\"1\"/><c:formatting val=\"0\"/><c:selection val=\"0\"/><c:userInterface val=\"0\"/></c:protection><c:chart><c:autoTitleDeleted val=\"1\"/><c:pivotFmts/>" + PlotArea
        + "<c:plotVisOnly val=\"0\"/><c:dispBlanksAs val=\"span\"/><c:showDLblsOverMax val=\"0\"/><c:extLst><c:ext uri=\"{1}\"/></c:extLst></c:chart><c:spPr><a:noFill/></c:spPr><c:printSettings><c:headerFooter/></c:printSettings><c:extLst><c:ext uri=\"{2}\"/></c:extLst>",
        DisplayName = "everything")]
    public void ChartSpace_IsWrittenInTheOrderOfTheSchema(string space, string expected)
    {
        Assert.AreEqual("<c:chartSpace>" + expected + "</c:chartSpace>", Written(Read(space)));
    }

    [TestMethod]
    [DataRow("<c:style val=\"200\"/>", "<c:style val=\"200\"/>", DisplayName = "out of range")]
    [DataRow("<mc:AlternateContent><mc:Choice Requires=\"c14\" xmlns:c14=\"" + ChartDeck.C14 + "\"><c14:style val=\"140\"/></mc:Choice><mc:Fallback><c:style val=\"7\"/></mc:Fallback></mc:AlternateContent>", "[40]", DisplayName = "both forms, not equal")]
    [DataRow("<mc:AlternateContent><mc:Choice Requires=\"x\"><x:style/></mc:Choice><mc:Fallback><c:style val=\"9\"/></mc:Fallback></mc:AlternateContent>", "<mc:AlternateContent><mc:Choice Requires=\"x\"><x:style/></mc:Choice><mc:Fallback><c:style val=\"9\"/></mc:Fallback></mc:AlternateContent>", DisplayName = "a block of another namespace")]
    public void StyleBlock_IsWrittenAsItWasRead(string style, string expected)
    {
        string xml = Written(Read(style + "<c:chart>" + PlotArea + "</c:chart>"));
        Assert.AreEqual("<c:chartSpace><c:date1904 val=\"0\"/><c:roundedCorners val=\"1\"/>" + expected.Replace("[40]", ChartWriting.Style(40), System.StringComparison.Ordinal) + PlainChart + "</c:chartSpace>", xml);
    }

    [TestMethod]
    public void Edits_ChangeOnlyTheirElements()
    {
        Chart chart = Read("<c:roundedCorners val=\"0\"/><c:style val=\"200\"/><c:chart>" + PlotArea + "</c:chart><c:printSettings/>");
        chart.RoundedCorners = true;
        chart.Style = new ChartStyle(26);
        chart.EditingLanguage = "en-US";
        chart.ShowDataLabelsOverMaximum = true;
        chart.DisplayBlanksAs = BlanksDisplay.Zero;

        Assert.AreEqual("<c:chartSpace><c:date1904 val=\"0\"/><c:lang val=\"en-US\"/><c:roundedCorners val=\"1\"/><c:style val=\"26\"/>"
            + "<c:chart><c:autoTitleDeleted val=\"1\"/>" + PlotArea + "<c:plotVisOnly val=\"1\"/><c:dispBlanksAs val=\"zero\"/><c:showDLblsOverMax val=\"1\"/></c:chart><c:printSettings/></c:chartSpace>", Written(chart));
    }

    [TestMethod]
    public void StyleOfAChartWithoutOne_IsWrittenAfterAnEdit_AndANewChartHasBothForms()
    {
        Chart chart = Read("<c:chart>" + PlotArea + "</c:chart>");
        chart.Style = new ChartStyle(3);
        Assert.Contains("<c:roundedCorners val=\"1\"/><c:style val=\"3\"/><c:chart>", Written(chart));

        Chart added = ChartFixtures.NewChart();
        _ = added.AddGroup(new PieChartGroup(false), []);
        Assert.Contains(ChartWriting.Style(2), Written(added));
    }

    [TestMethod]
    [Requirement("SR-CHM-112")]
    public void ExternalData_IsWrittenExactlyWhenThereIsAWorkbook()
    {
        Chart chart = Read("<c:chart>" + PlotArea + "</c:chart>");
        Assert.DoesNotContain("externalData", ChartWriting.Write(chart));
        Assert.EndsWith("</c:chart><c:externalData r:id=\"rId4\"><c:autoUpdate val=\"0\"/></c:externalData></c:chartSpace>", Written(chart, "rId4"));
    }
}
