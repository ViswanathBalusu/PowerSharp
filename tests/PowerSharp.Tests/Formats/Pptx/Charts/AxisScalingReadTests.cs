// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Scaling, crossing, units and display units of an axis (table 5.7.3, T16.08.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-061")]
[Requirement("SR-CHM-062")]
[Requirement("SR-CHM-063")]
[Requirement("FR-CHM-102")]
[Requirement("FR-CHM-105")]
public sealed class AxisScalingReadTests
{
    private static (ChartAxis Axis, string Codes) Read(string children)
    {
        ChartDeck deck = AxisReadTests.Deck(children);
        ChartAxis axis = deck.LoadChart().PlotArea.Axes[1];
        return (axis, deck.Codes);
    }

    [TestMethod]
    [DataRow("<c:logBase val=\"10\"/><c:orientation val=\"maxMin\"/><c:max val=\"1E3\"/><c:min val=\"-0.5\"/>", AxisOrientation.MaxMin, -0.5, 1000d, 10d, "")]
    [DataRow("<c:orientation/>", AxisOrientation.MinMax, null, null, null, "")]
    [DataRow("<c:logBase val=\"1.5\"/>", AxisOrientation.MinMax, null, null, 2d, "PS1602")]
    [DataRow("<c:logBase val=\"1001\"/>", AxisOrientation.MinMax, null, null, 1000d, "PS1602")]
    [DataRow("<c:max val=\"1\"/><c:min val=\"1\"/>", AxisOrientation.MinMax, 1d, 1d, null, "PS1602")]
    [DataRow("<c:max val=\"NaN\"/>", AxisOrientation.MinMax, null, null, null, "PS1602")]
    public void Scaling(string children, AxisOrientation orientation, double? minimum, double? maximum, double? logBase, string codes)
    {
        (ChartAxis axis, string reported) = Read("<c:scaling>" + children + "</c:scaling>");
        Assert.AreEqual(new AxisScaling(orientation, minimum, maximum, logBase), axis.Scaling);
        Assert.AreEqual(codes, reported);
    }

    [TestMethod]
    [DataRow("<c:crosses val=\"min\"/>", AxisCrosses.Minimum, null)]
    [DataRow("<c:crosses val=\"autoZero\"/>", AxisCrosses.AutoZero, null)]
    [DataRow("<c:crossesAt val=\"-2.5\"/>", AxisCrosses.Value, -2.5)]
    public void Crossing(string child, AxisCrosses crosses, double? at)
    {
        (ChartAxis axis, string codes) = Read(child);
        Assert.AreEqual((crosses, at, string.Empty), (axis.Crosses, axis.CrossesAt, codes));
    }

    [TestMethod]
    public void Units()
    {
        (ChartAxis axis, string codes) = Read("<c:crossBetween val=\"midCat\"/><c:majorUnit val=\"5\"/><c:minorUnit val=\"0.25\"/>");
        Assert.AreEqual((CrossBetween.MidpointOfCategory, 5d, 0.25, string.Empty), (axis.CrossBetween, axis.MajorUnit, axis.MinorUnit, codes));
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("-1")]
    [DataRow("x")]
    public void AUnitThatIsNotPositive_IsIgnoredAndKept(string value)
    {
        (ChartAxis axis, string codes) = Read("<c:majorUnit val=\"" + value + "\"/>");
        Assert.IsNull(axis.MajorUnit);
        Assert.AreEqual("PS1602", codes);
        Assert.HasCount(1, axis.Preserved);
    }

    [TestMethod]
    [DataRow("<c:builtInUnit val=\"tenMillions\"/>", BuiltInDisplayUnit.TenMillions, null, false)]
    [DataRow("<c:builtInUnit/><c:dispUnitsLbl/>", BuiltInDisplayUnit.Thousands, null, true)]
    [DataRow("<c:custUnit val=\"12\"/><c:dispUnitsLbl><c:layout/><c:spPr><a:noFill/></c:spPr></c:dispUnitsLbl>", null, 12d, true)]
    public void DisplayUnits(string children, BuiltInDisplayUnit? builtIn, double? custom, bool hasLabel)
    {
        (ChartAxis axis, string codes) = Read("<c:dispUnits>" + children + "</c:dispUnits>");
        DisplayUnits units = axis.DisplayUnits!;
        Assert.AreEqual((builtIn, custom, hasLabel, string.Empty), (units.BuiltIn, units.Custom, units.ShowLabel, codes));
        Assert.AreEqual(children.Contains("spPr"), units.Label?.Format.IsDeclared == true);
    }
}
