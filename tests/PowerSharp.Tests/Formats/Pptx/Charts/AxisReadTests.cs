// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The children that the axis elements share (table 5.7.1, T16.08.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-060")]
[Requirement("SR-CHM-062")]
[Requirement("FR-CHM-100")]
public sealed class AxisReadTests
{
    private const string Rest = "<c:numFmt formatCode=\"0.0_x000A_\" sourceLinked=\"1\"/><c:majorTickMark val=\"out\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"low\"/><c:spPr><a:noFill/></c:spPr>";

    internal static ChartDeck Deck(string valueAxis, string categoryAxis = "", string category = "catAx")
    {
        return new ChartDeck
        {
            PlotArea = "<c:barChart>" + ChartDeck.AxisIds + "</c:barChart><c:" + category + "><c:axId val=\"1\"/>" + categoryAxis + "<c:crossAx val=\"2\"/></c:" + category + "><c:valAx><c:axId val=\"2\"/>" + valueAxis
                + "<c:crossAx val=\"1\"/></c:valAx>",
        };
    }

    [TestMethod]
    [DataRow("catAx", AxisKind.Category)]
    [DataRow("dateAx", AxisKind.Date)]
    [DataRow("serAx", AxisKind.Series)]
    [DataRow("valAx", AxisKind.Value)]
    public void SharedChildren_AreReadForEveryKind(string element, AxisKind kind)
    {
        var deck = new ChartDeck
        {
            PlotArea = "<c:pieChart/><c:" + element + "><c:axId val=\"7\"/><c:scaling/><c:delete val=\"0\"/><c:axPos val=\"r\"/><c:majorGridlines><c:spPr><a:ln w=\"12700\"/></c:spPr></c:majorGridlines><c:minorGridlines/>"
                + "<c:title><c:overlay val=\"1\"/></c:title>" + Rest + "<c:crossAx val=\"8\"/><c:crosses val=\"max\"/></c:" + element + "><c:valAx><c:axId val=\"8\"/><c:crossAx val=\"7\"/></c:valAx><c:catAx><c:axId val=\"9\"/><c:crossAx val=\"8\"/></c:catAx>",
        };
        ChartAxis axis = deck.LoadChart().PlotArea.Axes[0];

        Assert.AreEqual((kind, 7u, AxisPosition.Right, false), (axis.Kind, axis.Id, axis.Position, axis.IsDeleted));
        Assert.AreEqual(8u, axis.CrossAxis!.Id);
        Assert.IsNotNull(axis.MajorGridlines!.Format.Line);
        Assert.IsFalse(axis.MinorGridlines!.Format.IsDeclared);
        Assert.IsTrue(axis.Title!.Overlay);
        Assert.AreEqual(new AxisNumberFormat("0.0\n", true), axis.NumberFormat);
        Assert.AreEqual((TickMark.Outside, TickMark.None, TickLabelPosition.Low, AxisCrosses.Maximum), (axis.MajorTickMark, axis.MinorTickMark, axis.TickLabelPosition, axis.Crosses));
        Assert.IsTrue(axis.Format.IsDeclared);
        Assert.IsFalse(axis.HasPreserved);
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    public void AbsentChildren_HaveTheirDefaults()
    {
        ChartAxis axis = Deck(string.Empty).LoadChart().PlotArea.Axes[1];
        Assert.AreEqual(new AxisScaling(), axis.Scaling);
        Assert.AreEqual((false, TickMark.Cross, TickMark.Cross, TickLabelPosition.NextTo, AxisCrosses.AutoZero), (axis.IsDeleted, axis.MajorTickMark, axis.MinorTickMark, axis.TickLabelPosition, axis.Crosses));
        Assert.IsNull(axis.MajorGridlines);
        Assert.IsNull(axis.Title);
        Assert.IsNull(axis.NumberFormat);
        Assert.IsNull(axis.TickLabelRotation);
        Assert.IsNull(axis.CrossBetween);
    }

    [TestMethod]
    [DataRow("<c:numFmt sourceLinked=\"1\"/>", "PS1602", 1)]
    [DataRow("<c:numFmt formatCode=\"0\" sourceLinked=\"x\"/>", "PS1602", 0)]
    [DataRow("<c:majorTickMark val=\"x\"/>", "PS1602", 0)]
    [DataRow("<c:crosses val=\"min\"/><c:crossesAt val=\"4\"/>", "", 1)]
    public void WhatHasNoMember_IsReportedOrKept(string children, string codes, int kept)
    {
        ChartDeck deck = Deck(children);
        ChartAxis axis = deck.LoadChart().PlotArea.Axes[1];
        Assert.AreEqual(codes, deck.Codes);
        Assert.HasCount(kept, axis.Preserved);
    }

    [TestMethod]
    public void Roles_ComeFromTheGroups()
    {
        const string Axis = "<c:valAx><c:axId val=\"{0}\"/><c:axPos val=\"{1}\"/><c:crossAx val=\"{2}\"/></c:valAx>";
        var deck = new ChartDeck
        {
            PlotArea = "<c:scatterChart>" + ChartDeck.AxisIds + "</c:scatterChart>" + Axis.Replace("{0}", "1").Replace("{1}", "b").Replace("{2}", "2") + Axis.Replace("{0}", "2").Replace("{1}", "l").Replace("{2}", "1"),
        };
        PlotArea plotArea = deck.LoadChart().PlotArea;
        Assert.AreEqual((AxisRole.PrimaryCategory, AxisRole.PrimaryValue), (plotArea.Axes[0].Role, plotArea.Axes[1].Role));
    }

    [TestMethod]
    public void AnIdOfTwoAxes_IsReported()
    {
        ChartDeck deck = Deck(string.Empty);
        deck.PlotArea += "<c:valAx><c:axId val=\"2\"/><c:delete val=\"1\"/><c:crossAx val=\"1\"/></c:valAx>";
        PlotArea plotArea = deck.LoadChart().PlotArea;
        Assert.AreEqual("PS1604", deck.Codes);
        Assert.IsFalse(plotArea.Axes[0].CrossAxis!.IsDeleted);
    }
}
