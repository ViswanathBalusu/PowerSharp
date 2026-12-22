// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The children that not all the axis elements have, and the rotation of the labels (table 5.7.2, T16.08.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-063")]
[Requirement("SR-CHM-064")]
[Requirement("FR-CHM-106")]
[Requirement("FR-CHM-107")]
[Requirement("FR-CHM-108")]
public sealed class AxisKindReadTests
{
    private static (ChartAxis Axis, string Codes) Read(string children, string element = "catAx")
    {
        ChartDeck deck = AxisReadTests.Deck(string.Empty, children, element);
        ChartAxis axis = deck.LoadChart().PlotArea.Axes[0];
        return (axis, deck.Codes);
    }

    [TestMethod]
    public void CategoryAxis()
    {
        (ChartAxis axis, string codes) = Read("<c:auto val=\"0\"/><c:lblAlgn val=\"r\"/><c:lblOffset val=\"50%\"/><c:tickLblSkip val=\"2\"/><c:tickMarkSkip val=\"3\"/><c:noMultiLvlLbl val=\"1\"/>");
        Assert.AreEqual((false, LabelAlignment.Right, 50, 2, 3, true, string.Empty), (axis.AutoCategoryKind, axis.LabelAlignment, axis.LabelOffset, axis.TickLabelSkip, axis.TickMarkSkip, axis.NoMultiLevelLabels, codes));
    }

    [TestMethod]
    public void DateAxis()
    {
        (ChartAxis axis, string codes) = Read("<c:auto/><c:lblOffset/><c:baseTimeUnit/><c:majorUnit val=\"2\"/><c:majorTimeUnit val=\"months\"/><c:minorUnit val=\"1\"/><c:minorTimeUnit val=\"years\"/>", "dateAx");
        Assert.AreEqual((true, 100, TimeUnit.Days, 2d, TimeUnit.Months, 1d, TimeUnit.Years, string.Empty), (axis.AutoCategoryKind, axis.LabelOffset, axis.BaseTimeUnit, axis.MajorUnit, axis.MajorTimeUnit, axis.MinorUnit, axis.MinorTimeUnit, codes));
    }

    [TestMethod]
    [DataRow("<c:lblOffset val=\"1001\"/>", 1000, null)]
    [DataRow("<c:lblOffset val=\"-1\"/>", 0, null)]
    [DataRow("<c:tickLblSkip val=\"0\"/>", 100, 1)]
    public void ValuesOutsideTheirRange_AreClamped(string child, int offset, int? skip)
    {
        (ChartAxis axis, string codes) = Read(child);
        Assert.AreEqual((offset, skip, "PS1602"), (axis.LabelOffset, axis.TickLabelSkip, codes));
    }

    [TestMethod]
    public void ChildrenOfAnotherKind_AreKept()
    {
        (ChartAxis axis, string codes) = Read("<c:majorUnit val=\"2\"/><c:crossBetween val=\"between\"/>");
        Assert.IsNull(axis.MajorUnit);
        Assert.HasCount(2, axis.Preserved);
        Assert.AreEqual(string.Empty, codes);
    }

    [TestMethod]
    [DataRow("", null, "")]
    [DataRow(" rot=\"-60000000\"", null, "")]
    [DataRow(" rot=\"-2700000\"", -45d, "")]
    [DataRow(" rot=\"5400000\"", 90d, "")]
    [DataRow(" rot=\"5400001\"", 90d, "PS1602")]
    [DataRow(" rot=\"-9000000\"", -90d, "PS1602")]
    public void Rotation(string attribute, double? degrees, string expected)
    {
        (ChartAxis axis, string codes) = Read("<c:txPr><a:bodyPr" + attribute + "/><a:p/></c:txPr>");
        Assert.AreEqual(degrees, axis.TickLabelRotation?.Degrees);
        Assert.AreEqual(expected, codes);
    }
}
