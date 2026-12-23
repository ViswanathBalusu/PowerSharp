// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Axes written from the model (T16.08.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-060")]
[Requirement("SR-CHM-061")]
[Requirement("SR-CHM-062")]
[Requirement("SR-CHM-063")]
[Requirement("SR-CHM-131")]
public sealed class AxisRoundTripTests
{
    private const string Head = "<c:axId val=\"2\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"l\"/>";
    private const string Tail = "<c:crossAx val=\"1\"/><c:crosses val=\"autoZero\"/>";

    internal static Chart Load(string axis)
    {
        return new ChartDeck { PlotArea = "<c:barChart>" + ChartDeck.AxisIds + "</c:barChart>" + axis + "<c:catAx><c:axId val=\"1\"/><c:crossAx val=\"2\"/></c:catAx>" }.LoadChart();
    }

    internal static string Write(Chart chart, string element)
    {
        return ChartWriting.Element(ChartWriting.Write(chart), element);
    }

    private static string Text(string rotation)
    {
        return "<c:txPr><a:bodyPr" + rotation + "/><a:lstStyle/><a:p><a:pPr><a:defRPr/></a:pPr></a:p></c:txPr>";
    }

    [TestMethod]
    [DataRow("<c:valAx>" + Head + Tail + "</c:valAx>", "valAx", DisplayName = "minimal")]
    [DataRow("<c:valAx><c:axId val=\"2\"/><c:scaling><c:logBase val=\"10\"/><c:orientation val=\"maxMin\"/><c:max val=\"1000\"/><c:min val=\"0.1\"/><c:extLst><c:ext uri=\"{a}\"/></c:extLst></c:scaling><c:delete val=\"1\"/><c:axPos val=\"r\"/><c:majorGridlines><c:spPr><a:noFill/></c:spPr></c:majorGridlines><c:minorGridlines/><c:title><c:overlay val=\"0\"/></c:title><c:numFmt formatCode=\"0\" sourceLinked=\"0\"/><c:majorTickMark val=\"cross\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"nextTo\"/><c:spPr><a:noFill/></c:spPr><c:txPr><a:bodyPr rot=\"-60000000\" vert=\"horz\"/><a:lstStyle/><a:p><a:pPr><a:defRPr sz=\"900\"/></a:pPr><a:endParaRPr lang=\"en-US\"/></a:p></c:txPr><c:crossAx val=\"1\"/><c:crossesAt val=\"0.1\"/><c:crossBetween val=\"between\"/><c:majorUnit val=\"10\"/><c:minorUnit val=\"2\"/><c:dispUnits><c:custUnit val=\"12\"/><c:dispUnitsLbl><c:layout/><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>Dozens</a:t></a:r></a:p></c:rich></c:tx></c:dispUnitsLbl><c:extLst><c:ext uri=\"{b}\"/></c:extLst></c:dispUnits><c:extLst><c:ext uri=\"{c}\"/></c:extLst></c:valAx>", "valAx", DisplayName = "value")]
    [DataRow("<c:catAx>" + Head + Tail + "<c:auto val=\"0\"/><c:lblAlgn val=\"ctr\"/><c:lblOffset val=\"100\"/><c:tickLblSkip val=\"2\"/><c:tickMarkSkip val=\"3\"/><c:noMultiLvlLbl val=\"0\"/></c:catAx>", "catAx", DisplayName = "category")]
    [DataRow("<c:dateAx>" + Head + Tail + "<c:auto val=\"1\"/><c:lblOffset val=\"100\"/><c:baseTimeUnit val=\"days\"/><c:majorUnit val=\"2\"/><c:majorTimeUnit val=\"months\"/><c:minorUnit val=\"1\"/><c:minorTimeUnit val=\"years\"/></c:dateAx>", "dateAx", DisplayName = "date")]
    [DataRow("<c:serAx>" + Head + Tail + "<c:tickLblSkip val=\"2\"/><c:tickMarkSkip val=\"3\"/></c:serAx>", "serAx", DisplayName = "series")]
    [DataRow("<c:valAx>" + Head + "<c:crossAx val=\"1\"/><c:crosses val=\"min\"/><c:majorUnit val=\"0\"/><c:minorUnit val=\"3\"/></c:valAx>", "valAx", DisplayName = "an ignored unit")]
    public void AnAxis_ComesBack(string axis, string element)
    {
        Chart chart = Load(axis);
        chart.RoundedCorners = false;
        Assert.AreEqual(axis, Write(chart, element));
    }

    [TestMethod]
    public void WhatIsAlwaysWritten_IsAdded()
    {
        Chart chart = Load("<c:valAx><c:axId val=\"2\"/><c:crossAx val=\"1\"/></c:valAx>");
        Assert.AreEqual("<c:valAx>" + Head.Replace("\"l\"", "\"b\"").Replace("<c:delete val=\"0\"/>", "<c:delete val=\"1\"/>") + Tail + "</c:valAx>", Write(chart, "valAx"));
        Assert.EndsWith("<c:auto val=\"1\"/><c:noMultiLvlLbl val=\"1\"/></c:catAx>", Write(chart, "catAx"));
    }

    [TestMethod]
    public void EditedMembers_AreWritten()
    {
        Chart chart = Load("<c:valAx>" + Head + "<c:crossAx val=\"1\"/><c:crosses val=\"min\"/></c:valAx>");
        ChartAxis axis = chart.PlotArea.Axes[0];
        axis.Scaling = new AxisScaling(Minimum: 1.5, Maximum: 20);
        axis.MajorUnit = 5;
        axis.CrossesAt = 3;
        axis.MajorTickMark = TickMark.Outside;
        axis.NumberFormat = new AxisNumberFormat("0%", false);
        axis.DisplayUnits = new DisplayUnits(BuiltInDisplayUnit.Millions, showLabel: true);
        axis.SetGridlines(major: true, minor: false);
        Assert.AreEqual(
            "<c:valAx><c:axId val=\"2\"/><c:scaling><c:orientation val=\"minMax\"/><c:max val=\"20\"/><c:min val=\"1.5\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"l\"/><c:majorGridlines/><c:numFmt formatCode=\"0%\" sourceLinked=\"0\"/>"
                + "<c:majorTickMark val=\"out\"/><c:crossAx val=\"1\"/><c:crossesAt val=\"3\"/><c:majorUnit val=\"5\"/><c:dispUnits><c:builtInUnit val=\"millions\"/><c:dispUnitsLbl/></c:dispUnits></c:valAx>",
            Write(chart, "valAx"));

        axis.Crosses = AxisCrosses.Maximum;
        axis.DisplayUnits = null;
        axis.SetGridlines(major: false, minor: false);
        axis.Scaling = new AxisScaling();
        axis.MajorUnit = null;
        axis.NumberFormat = null;
        axis.MajorTickMark = TickMark.Cross;
        Assert.AreEqual("<c:valAx>" + Head + "<c:crossAx val=\"1\"/><c:crosses val=\"max\"/></c:valAx>", Write(chart, "valAx"));
    }

    [TestMethod]
    [DataRow("", DisplayName = "no rotation")]
    [DataRow(" rot=\"-60000000\"", DisplayName = "the automatic rotation of Office")]
    public void AnAutomaticRotation_KeepsItsForm(string rotation)
    {
        Chart chart = Load("<c:valAx>" + Head + Text(rotation) + Tail + "</c:valAx>");
        ChartAxis axis = chart.PlotArea.Axes[0];
        axis.TickLabelRotation = null;
        Assert.AreEqual("<c:valAx>" + Head + Text(rotation) + Tail + "</c:valAx>", Write(chart, "valAx"));

        axis.TickLabelRotation = Angle.FromDegrees(-45);
        Assert.AreEqual("<c:valAx>" + Head + Text(" rot=\"-2700000\"") + Tail + "</c:valAx>", Write(chart, "valAx"));

        axis.TickLabelRotation = null;
        Assert.AreEqual("<c:valAx>" + Head + Text(" rot=\"-60000000\"") + Tail + "</c:valAx>", Write(chart, "valAx"));
    }

    [TestMethod]
    public void ANewTextFormat_HasTheAutomaticRotation()
    {
        Chart chart = Load("<c:valAx>" + Head + Tail + "</c:valAx>");
        ChartAxis axis = chart.PlotArea.Axes[0];
        Assert.IsNull(axis.TickLabelRotation);
        Assert.DoesNotContain("txPr", Write(chart, "valAx"));

        axis.TextFormat.DefaultRun.Bold = true;
        Assert.Contains("<c:txPr><a:bodyPr rot=\"-60000000\"/><a:lstStyle/><a:p><a:pPr><a:defRPr b=\"1\"/></a:pPr></a:p></c:txPr>", Write(chart, "valAx"));
    }
}
