// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Manual layouts of the plot area, titles and the legend (table 5.8.3, T16.09.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-072")]
[Requirement("FR-CHM-125")]
[Requirement("FR-CHM-126")]
[Requirement("FR-CHM-127")]
public sealed class ManualLayoutRoundTripTests
{
    private const string Inner = "<c:layout><c:manualLayout><c:layoutTarget val=\"inner\"/><c:xMode val=\"edge\"/><c:yMode val=\"edge\"/><c:x val=\"0.1\"/><c:y val=\"0.2\"/><c:w val=\"0.5\"/><c:h val=\"0.6\"/></c:manualLayout></c:layout>";

    private static Chart Load(string plotArea = "", string title = "", string legend = "")
    {
        return new ChartDeck { Space = "<c:chart><c:title>" + title + "</c:title><c:plotArea>" + plotArea + "<c:pieChart/></c:plotArea><c:legend>" + legend + "</c:legend></c:chart>" }.LoadChart();
    }

    private static string Write(Chart chart)
    {
        return ChartWriting.Element(ChartWriting.Write(chart), "layout");
    }

    [TestMethod]
    [DataRow(Inner)]
    [DataRow("<c:layout><c:manualLayout><c:layoutTarget val=\"outer\"/><c:wMode val=\"factor\"/><c:hMode val=\"edge\"/><c:h val=\"-0.25\"/><c:extLst><c:ext uri=\"{a}\"/></c:extLst></c:manualLayout><c:extLst><c:ext uri=\"{b}\"/></c:extLst></c:layout>")]
    [DataRow("<c:layout><c:manualLayout/></c:layout>")]
    [DataRow("<c:layout/>")]
    [DataRow("<c:layout><c:extLst><c:ext uri=\"{b}\"/></c:extLst></c:layout>")]
    public void TheLayoutOfThePlotArea_ComesBack(string layout)
    {
        Assert.AreEqual(layout, Write(Load(layout)));
    }

    [TestMethod]
    public void TheMembers_AreRead()
    {
        Assert.AreEqual(
            new ManualLayout(LayoutTarget.Inner, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Factor, LayoutMode.Factor, 0.1, 0.2, 0.5, 0.6), Load(Inner).PlotArea.Layout);
        Assert.AreEqual(new ManualLayout(), Load("<c:layout><c:manualLayout/></c:layout>").PlotArea.Layout);
        Assert.IsNull(Load("<c:layout/>").PlotArea.Layout);
    }

    [TestMethod]
    public void TheTarget_IsKeptOutsideThePlotArea()
    {
        Chart chart = Load(title: Inner);
        Assert.AreEqual(LayoutTarget.Outer, chart.Title!.Layout!.Target);
        Assert.AreEqual(Inner, Write(chart));

        chart = Load(legend: Inner);
        Assert.AreEqual(0.5, chart.Legend!.Layout!.Width);
        Assert.AreEqual(Inner, Write(chart));
    }

    [TestMethod]
    public void AResetLayout_IsRemoved()
    {
        Chart chart = Load(Inner);
        chart.PlotArea.Layout = null;
        Assert.DoesNotContain("<c:layout", ChartWriting.Write(chart));
    }

    [TestMethod]
    public void AnEditedLayout_IsWritten()
    {
        Chart chart = Load();
        chart.Legend!.Layout = new ManualLayout(XMode: LayoutMode.Edge, X: 0.75, Y: 0);
        Assert.AreEqual("<c:layout><c:manualLayout><c:xMode val=\"edge\"/><c:x val=\"0.75\"/><c:y val=\"0\"/></c:manualLayout></c:layout>", Write(chart));
    }
}
