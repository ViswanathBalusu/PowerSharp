// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The title of the chart and of its axes (table 5.8.1, T16.09.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-070")]
[Requirement("FR-CHM-120")]
[Requirement("FR-CHM-122")]
public sealed class ChartTitleRoundTripTests
{
    private const string Rich = "<c:tx><c:rich><a:bodyPr rot=\"0\"/><a:lstStyle/><a:p><a:r><a:t>Sales</a:t></a:r></a:p></c:rich></c:tx>";

    private static Chart Load(string title, string more = "")
    {
        return new ChartDeck { Space = "<c:chart>" + title + more + "<c:plotArea><c:barChart><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:tx><c:v>North</c:v></c:tx></c:ser>" + ChartDeck.AxisIds + "</c:barChart>" + ChartDeck.Axes + "</c:plotArea></c:chart>" }.LoadChart();
    }

    private static string Write(Chart chart)
    {
        return ChartWriting.Element(ChartWriting.Write(chart), "title");
    }

    [TestMethod]
    [DataRow("<c:title>" + Rich + "<c:layout/><c:overlay val=\"1\"/><c:spPr><a:noFill/></c:spPr><c:txPr><a:bodyPr/><a:lstStyle/><a:p/></c:txPr><c:extLst><c:ext uri=\"{a}\"/></c:extLst></c:title>", "Sales", true)]
    [DataRow("<c:title><c:tx><c:strRef><c:f>A1</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>Cell</c:v></c:pt></c:strCache></c:strRef></c:tx><c:overlay val=\"0\"/></c:title>", "Cell", false)]
    [DataRow("<c:title><c:overlay val=\"0\"/></c:title>", "North", false)]
    public void ATitle_ComesBack(string xml, string text, bool overlay)
    {
        Chart chart = Load(xml);
        Assert.AreEqual((text, overlay), (chart.GetEffectiveTitle(), chart.Title!.Overlay));
        Assert.AreEqual(xml, Write(chart));
    }

    [TestMethod]
    public void AnAbsentOverlay_IsTrueAndWritten()
    {
        Assert.AreEqual("<c:title><c:overlay val=\"1\"/></c:title>", Write(Load("<c:title/>")));
    }

    [TestMethod]
    public void ADeletedTitle_StaysDeleted()
    {
        Chart chart = Load(string.Empty, "<c:autoTitleDeleted val=\"1\"/>");
        Assert.IsNull(chart.GetEffectiveTitle());
        Assert.AreEqual("<c:autoTitleDeleted val=\"1\"/>", ChartWriting.Element(ChartWriting.Write(chart), "autoTitleDeleted"));
        Assert.DoesNotContain("<c:title", ChartWriting.Write(chart));
    }

    [TestMethod]
    public void AnEditedTitle_IsWritten()
    {
        Chart chart = Load("<c:title><c:tx><c:strRef><c:f>A1</c:f></c:strRef></c:tx><c:overlay val=\"0\"/></c:title>");
        _ = chart.SetTitle("New");
        Assert.AreEqual("<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr/></a:pPr><a:r><a:t>New</a:t></a:r></a:p></c:rich></c:tx><c:overlay val=\"0\"/></c:title>", Write(chart));

        chart.RemoveTitle();
        Assert.DoesNotContain("<c:title", ChartWriting.Write(chart));
    }

    [TestMethod]
    public void AnAxis_GetsATitle()
    {
        Chart chart = Load(string.Empty);
        _ = chart.PlotArea.Axes[1].SetTitle("Year");
        Assert.AreEqual("<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr/></a:pPr><a:r><a:t>Year</a:t></a:r></a:p></c:rich></c:tx><c:overlay val=\"0\"/></c:title>", Write(chart));
    }
}
