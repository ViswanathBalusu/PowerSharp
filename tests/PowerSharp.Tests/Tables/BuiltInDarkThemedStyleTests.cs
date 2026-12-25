// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Tables;

namespace PowerSharp.Tests.Tables;

/// <summary>The 11 dark, 12 themed and 2 plain styles.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-060")]
[Requirement("FR-TBL-061")]
public sealed class BuiltInDarkThemedStyleTests
{
    [TestMethod]
    [DataRow(BuiltInTableStyle.DarkStyle1Accent1, PowerPointTableXml.DarkStyle1Accent1)]
    [DataRow(BuiltInTableStyle.DarkStyle2Accent1Accent2, PowerPointTableXml.DarkStyle2Accent1Accent2)]
    [DataRow(BuiltInTableStyle.ThemedStyle1Accent1, PowerPointTableXml.ThemedStyle1Accent1)]
    [DataRow(BuiltInTableStyle.NoStyleNoGrid, PowerPointTableXml.NoStyleNoGrid)]
    public void Definitions_AreThoseOfPowerPoint(BuiltInTableStyle style, string expected)
    {
        TableStylesHarness.AssertSame(expected, BuiltInStyleXml.Of(style));
    }

    [TestMethod]
    [DataRow("Dark", 11)]
    [DataRow("Themed", 12)]
    [DataRow("NoStyle", 2)]
    public void AllStyles_UseThemeColorsOnly(string family, int count)
    {
        BuiltInTableStyle[] styles = BuiltInStyleXml.Family(family);
        Assert.HasCount(count, styles);
        BuiltInStyleXml.AssertThemeColorsOnly(styles);
    }

    [TestMethod]
    [DataRow("DarkStyle1")]
    [DataRow("ThemedStyle1")]
    [DataRow("ThemedStyle2")]
    public void AccentStyles_DifferOnlyInTheAccent(string family)
    {
        BuiltInStyleXml.AssertAccentsAlike(family);
    }

    [TestMethod]
    public void ThemedStyles_UseTheStyleMatrix()
    {
        XElement style = BuiltInStyleXml.Of(BuiltInTableStyle.ThemedStyle2Accent3);
        Assert.IsTrue(style.Descendants().Any(static element => element.Name.LocalName == "fillRef"));
    }
}
