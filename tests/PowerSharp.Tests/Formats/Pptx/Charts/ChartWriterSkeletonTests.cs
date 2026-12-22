// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>What all the writers of a chart part share: the form of values, the declarations of the root, and the place of what the model has no member for (T16.06.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-131")]
[Requirement("SR-CHM-132")]
[Requirement("SR-CHM-133")]
[Requirement("SR-CHM-135")]
[Requirement("SR-CHM-137")]
[Requirement("FR-CHM-411")]
public sealed class ChartWriterSkeletonTests
{
    private const string Group = "<c:pieChart><c:varyColors val=\"1\"/>" + ChartDeck.Series + "</c:pieChart>";

    private static string RoundTrip(string plotArea)
    {
        return ChartWriting.Plain(XElement.Parse(ChartWriting.Write(new ChartDeck { PlotArea = plotArea }.LoadChart())));
    }

    [TestMethod]
    [DataRow(1.1000000000000001, "1.1")]
    [DataRow(0.1, "0.1")]
    [DataRow(-0.5, "-0.5")]
    [DataRow(100d, "100")]
    [DataRow(1e300, "1E+300")]
    [DataRow(5e-324, "5E-324")]
    public void Numbers_HaveTheShortestForm(double value, string expected)
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(string.Empty) { NumberFormat = { NumberDecimalSeparator = ",", NegativeSign = "~" } };
            Assert.AreEqual(expected, ChartValueFormatter.Format(value));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [TestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void NumbersThatAreNotFinite_AreRefused(double value)
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ChartValueFormatter.Format(value));
    }

    [TestMethod]
    public void OtherValues_HaveOneForm()
    {
        Assert.AreEqual("1 0 7 -7 col", string.Join(' ', ChartValueFormatter.Format(true), ChartValueFormatter.Format(false), ChartValueFormatter.Format(7L), ChartValueFormatter.Format(-7L),
            ChartValueFormatter.Format(BarDirection.Column, ChartSimpleTypes.BarDirections)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ChartValueFormatter.Format((BarDirection)99, ChartSimpleTypes.BarDirections));
    }

    [TestMethod]
    public void Root_DeclaresOnlyWhatIsUsed()
    {
        var plain = new ChartDeck { PlotArea = Group };
        string xml = ChartWriting.Write(plain.LoadChart());
        StringAssert.Contains(xml, "<c:chartSpace xmlns:c=\"" + ChartDeck.C + "\">");

        const string Style = "<mc:AlternateContent><mc:Choice Requires=\"c14\" xmlns:c14=\"" + ChartDeck.C14 + "\"><c14:style val=\"102\"/></mc:Choice><mc:Fallback><c:style val=\"2\"/></mc:Fallback></mc:AlternateContent>";
        var full = new ChartDeck { Space = Style + "<c:chart><c:plotArea>" + Group + "<c:spPr><a:noFill/></c:spPr></c:plotArea></c:chart>" };
        xml = ChartWriting.Write(full.LoadChart(), "rId3");
        StringAssert.Contains(xml, "<c:chartSpace xmlns:c=\"" + ChartDeck.C + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\" xmlns:mc=\"" + ChartDeck.Mc + "\">");
        StringAssert.Contains(xml, "<mc:Choice Requires=\"c14\" xmlns:c14=\"" + ChartDeck.C14 + "\">");
    }

    [TestMethod]
    [DataRow("<x:a/><c:pieChart><c:varyColors val=\"1\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/></c:ser></c:pieChart>", DisplayName = "in front of the first child")]
    [DataRow(Group + "<x:a/><x:b>text</x:b>", DisplayName = "behind the last child")]
    [DataRow("<c:pieChart x:kept=\"1\"><c:varyColors val=\"1\" x:kept=\"2\"/><x:a/><c:ser><c:idx val=\"0\"/><x:b/><c:order val=\"0\"/><x:c/></c:ser><x:d/></c:pieChart>", DisplayName = "attributes and gaps")]
    [DataRow("<c:pieChart><c:varyColors val=\"1\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/></c:ser><x:a/><c:ser><c:idx val=\"1\"/><c:order val=\"1\"/></c:ser><x:b/></c:pieChart>", DisplayName = "between repeated children")]
    [DataRow("<c:pieChart><c:varyColors val=\"1\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:extLst><c:ext uri=\"{B}\"><x:b/></c:ext><c:ext uri=\"{A}\"><x:a/></c:ext></c:extLst></c:ser><c:extLst><c:ext uri=\"{C}\"/></c:extLst></c:pieChart>", DisplayName = "extensions")]
    [DataRow("<c:pieChart><c:varyColors val=\"1\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:dPt><c:idx val=\"0\"/></c:dPt><c:dPt><c:idx val=\"1\"/></c:dPt></c:ser><c:firstSliceAng val=\"9\"><x:a/></c:firstSliceAng></c:pieChart>", DisplayName = "leaf with content, known elements")]
    [DataRow("<mc:AlternateContent><mc:Choice Requires=\"x\"><x:a/></mc:Choice><mc:Fallback>" + Group + "</mc:Fallback></mc:AlternateContent>", DisplayName = "a block around a group")]
    [DataRow("<c:pieChart><c:varyColors val=\"1\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><mc:AlternateContent><mc:Choice Requires=\"x\"><x:a/></mc:Choice><mc:Fallback><c:dLbls/></mc:Fallback></mc:AlternateContent></c:ser></c:pieChart>", DisplayName = "a block around a kept element")]
    public void KeptContent_GoesBackToItsPlace(string plotArea)
    {
        Assert.AreEqual(ChartWriting.Space(plotArea), RoundTrip(plotArea));
    }

    [TestMethod]
    public void Children_HaveTheOrderOfTheSchema_WhateverTheFileHad()
    {
        string read = "<c:spPr><a:noFill/></c:spPr><c:pieChart><c:firstSliceAng val=\"9\"/><c:ser><c:order val=\"0\"/><c:idx val=\"0\"/></c:ser><c:dLbls/><x:a/><c:varyColors val=\"0\"/></c:pieChart><c:layout/>";
        string written = "<c:layout/><c:pieChart><c:varyColors val=\"0\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/></c:ser><c:dLbls/><x:a/><c:firstSliceAng val=\"9\"/></c:pieChart><c:spPr><a:noFill/></c:spPr>";
        Assert.AreEqual(ChartWriting.Space(written), RoundTrip(read));
    }

    [TestMethod]
    public void OptionalChildren_AreWrittenWhenReadOrDeclared()
    {
        const string Head = "<c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:varyColors val=\"1\"/>";
        Chart chart = new ChartDeck { PlotArea = Head + "<c:gapWidth val=\"150\"/>" + ChartDeck.AxisIds + "</c:barChart>" + ChartDeck.Axes }.LoadChart();
        Assert.AreEqual(Head + "<c:gapWidth val=\"150\"/>" + ChartDeck.AxisIds + "</c:barChart>", ChartWriting.Element(ChartWriting.Write(chart), "barChart"));

        ((BarChartGroup)chart.PlotArea.Groups[0]).Overlap = -20;
        Assert.AreEqual(Head + "<c:gapWidth val=\"150\"/><c:overlap val=\"-20\"/>" + ChartDeck.AxisIds + "</c:barChart>", ChartWriting.Element(ChartWriting.Write(chart), "barChart"));
    }

    [TestMethod]
    public void Relationships_OfKeptContent_AreMapped()
    {
        var deck = new ChartDeck { Space = "<c:chart><c:plotArea>" + Group + "</c:plotArea></c:chart><c:userShapes r:id=\"rId5\"/>" };
        string xml = ChartWriting.Write(deck.LoadChart(), mapRelationship: static id => id == "rId5" ? "rId9" : null);
        Assert.AreEqual("<c:userShapes r:id=\"rId9\"/>", ChartWriting.Element(xml, "userShapes"));
    }

    [TestMethod]
    public void WhatHasNoWriterYet_IsRefused()
    {
        Chart chart = new ChartDeck { PlotArea = Group }.LoadChart();
        chart.View3D.RotationX = 30;
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => ChartWriting.Write(chart));
    }
}
