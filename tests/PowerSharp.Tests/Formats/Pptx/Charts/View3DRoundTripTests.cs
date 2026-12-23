// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The 3D view, the walls and the floor (tables 5.3.3 and 5.3.4, T16.12.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-024")]
[Requirement("FR-CHM-182")]
[Requirement("FR-CHM-183")]
public sealed class View3DRoundTripTests
{
    private static ChartDeck Deck(string xml)
    {
        return new ChartDeck { Space = "<c:chart>" + xml + "<c:plotArea><c:bar3DChart>" + ChartDeck.Series + ChartDeck.AxisIds + "</c:bar3DChart>" + ChartDeck.Axes + "</c:plotArea></c:chart>" };
    }

    [TestMethod]
    public void TheView_ComesBack()
    {
        const string Xml = "<c:view3D><c:rotX val=\"-15\"/><c:hPercent val=\"60\"/><c:rotY val=\"20\"/><c:depthPercent val=\"110\"/><c:rAngAx val=\"0\"/><c:perspective val=\"40\"/><c:extLst><c:ext uri=\"{a}\"/></c:extLst></c:view3D>";
        ChartDeck deck = Deck(Xml);
        Chart chart = deck.LoadChart();
        View3D view = chart.View3D;
        Assert.AreEqual((-15, 60, 20, 110, false, 40), (view.RotationX, view.HeightPercent, view.RotationY, view.DepthPercent, view.RightAngleAxes, view.Perspective));
        Assert.AreEqual(Xml, ChartDetails.Write(chart, "view3D"));
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    [DataRow("<c:rotX val=\"95\"/>", "<c:rotX val=\"90\"/>", "PS1602")]
    [DataRow("<c:rotY val=\"-1\"/>", "<c:rotY val=\"0\"/>", "PS1602")]
    [DataRow("<c:hPercent val=\"3\"/>", "<c:hPercent val=\"5\"/>", "PS1602")]
    [DataRow("<c:depthPercent val=\"2001%\"/>", "<c:depthPercent val=\"2000\"/>", "PS1602")]
    [DataRow("<c:perspective val=\"241\"/>", "<c:perspective val=\"240\"/>", "PS1602")]
    [DataRow("<c:hPercent val=\"150%\"/>", "<c:hPercent val=\"150\"/>", "")]
    [DataRow("<c:perspective/>", "<c:perspective val=\"30\"/>", "")]
    [DataRow("<c:depthPercent/>", "<c:depthPercent val=\"100\"/>", "")]
    [DataRow("<c:rAngAx/>", "<c:rAngAx val=\"1\"/>", "")]
    public void Values(string xml, string expected, string codes)
    {
        ChartDeck deck = Deck("<c:view3D>" + xml + "</c:view3D>");
        Assert.AreEqual("<c:view3D>" + expected + "</c:view3D>", ChartDetails.Write(deck.LoadChart(), "view3D"));
        Assert.AreEqual(codes, deck.Codes);
    }

    [TestMethod]
    [DataRow("", false)]
    [DataRow("<c:view3D/>", true)]
    [DataRow("<c:view3D><c:depthPercent val=\"100\"/></c:view3D>", true)]
    public void AnEmptyView_IsNotAMissingOne(string xml, bool isDeclared)
    {
        Chart chart = Deck(xml).LoadChart();

        Assert.AreEqual(isDeclared, chart.View3D.IsDeclared);
        Chart copy = new ChartCloner().Clone(chart);
        Assert.AreEqual(isDeclared, copy.View3D.IsDeclared);
        Assert.AreEqual(isDeclared, ChartWriting.Write(chart).Contains("view3D", System.StringComparison.Ordinal));
    }

    [TestMethod]
    public void AViewWithoutMembers_IsDeclaredWhenOneIsSet()
    {
        Chart chart = Deck(string.Empty).LoadChart();

        chart.View3D.RightAngleAxes = false;
        Assert.IsTrue(chart.View3D.IsDeclared);
        chart.View3D.RightAngleAxes = null;
        Assert.IsFalse(chart.View3D.IsDeclared);
    }

    [TestMethod]
    [DataRow("floor")]
    [DataRow("sideWall")]
    [DataRow("backWall")]
    public void Surfaces_ComeBack(string name)
    {
        string xml = "<c:" + name + "><c:thickness val=\"10\"/>" + ChartDetails.Fill + "<c:pictureOptions><c:pictureFormat val=\"stretch\"/></c:pictureOptions></c:" + name + ">";
        Chart chart = Deck(xml.Replace("\"10\"", "\"10%\"", System.StringComparison.Ordinal)).LoadChart();
        ChartSurface surface = name switch
        {
            "floor" => chart.Floor,
            "sideWall" => chart.SideWall,
            _ => chart.BackWall,
        };
        Assert.AreEqual(10, surface.Thickness);
        Assert.IsTrue(surface.Format.IsDeclared && surface.PictureOptions is not null);
        Assert.AreEqual(xml, ChartDetails.Write(chart, name));
    }

    [TestMethod]
    public void AFlatChart_GetsNone()
    {
        string xml = ChartWriting.Write(new ChartDeck().LoadChart());
        Assert.DoesNotContain("view3D", xml);
        Assert.DoesNotContain("floor", xml);
        Assert.DoesNotContain("Wall", xml);
    }

    [TestMethod]
    public void AFlatChart_KeepsThoseOfTheFile()
    {
        const string Xml = "<c:view3D/><c:floor/><c:sideWall><c:thickness val=\"0\"/></c:sideWall>";
        ChartDeck deck = new() { Space = "<c:chart>" + Xml + "<c:plotArea><c:barChart>" + ChartDeck.Series + ChartDeck.AxisIds + "</c:barChart>" + ChartDeck.Axes + "</c:plotArea></c:chart>" };
        Assert.Contains(Xml, ChartDetails.Write(deck.LoadChart(), "chart"));
    }

    [TestMethod]
    public void ADeclaredMember_IsWritten()
    {
        Chart chart = Deck(string.Empty).LoadChart();
        chart.View3D.RotationX = 25;
        chart.Floor.Thickness = 3;
        Assert.AreEqual("<c:view3D><c:rotX val=\"25\"/></c:view3D>", ChartDetails.Write(chart, "view3D"));
        Assert.AreEqual("<c:floor><c:thickness val=\"3\"/></c:floor>", ChartDetails.Write(chart, "floor"));
    }
}
