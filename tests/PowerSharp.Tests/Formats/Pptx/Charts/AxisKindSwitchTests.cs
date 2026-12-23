// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>A category axis that becomes a date axis, and back (T16.08.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-064")]
[Requirement("FR-CHM-107")]
public sealed class AxisKindSwitchTests
{
    private const string Shared = "<c:axId val=\"2\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:numFmt formatCode=\"General\" sourceLinked=\"1\"/><c:crossAx val=\"1\"/><c:crosses val=\"autoZero\"/><c:auto val=\"0\"/>";
    private const string Category = "<c:catAx>" + Shared + "<c:lblAlgn val=\"ctr\"/><c:lblOffset val=\"80\"/><c:tickLblSkip val=\"2\"/><c:tickMarkSkip val=\"3\"/><c:noMultiLvlLbl val=\"0\"/><x:a/><c:extLst><c:ext uri=\"{a}\"/></c:extLst></c:catAx>";
    private const string Date = "<c:dateAx>" + Shared + "<c:lblOffset val=\"80\"/><c:baseTimeUnit val=\"months\"/><c:majorUnit val=\"2\"/><c:majorTimeUnit val=\"years\"/></c:dateAx>";

    private static Chart Load(string axis)
    {
        return new ChartDeck { PlotArea = "<c:barChart><c:axId val=\"2\"/><c:axId val=\"1\"/></c:barChart>" + axis + "<c:valAx><c:axId val=\"1\"/><c:crossAx val=\"2\"/></c:valAx>" }.LoadChart();
    }

    [TestMethod]
    public void ACategoryAxis_BecomesADateAxisAndComesBack()
    {
        Chart chart = Load(Category);
        ChartAxis axis = chart.PlotArea.Axes[0];
        axis.SetCategoryKind(AxisKind.Date);
        Assert.AreEqual("<c:dateAx>" + Shared + "<c:lblOffset val=\"80\"/><x:a/><c:extLst><c:ext uri=\"{a}\"/></c:extLst></c:dateAx>", AxisRoundTripTests.Write(chart, "dateAx"));

        axis.SetCategoryKind(AxisKind.Category);
        Assert.AreEqual(Category, AxisRoundTripTests.Write(chart, "catAx"));
    }

    [TestMethod]
    public void ADateAxis_BecomesACategoryAxisAndComesBack()
    {
        Chart chart = Load(Date);
        ChartAxis axis = chart.PlotArea.Axes[0];
        axis.SetCategoryKind(AxisKind.Category);
        Assert.AreEqual("<c:catAx>" + Shared + "<c:lblOffset val=\"80\"/><c:noMultiLvlLbl val=\"0\"/></c:catAx>", AxisRoundTripTests.Write(chart, "catAx"));

        axis.SetCategoryKind(AxisKind.Date);
        Assert.AreEqual(Date, AxisRoundTripTests.Write(chart, "dateAx"));
    }
}
