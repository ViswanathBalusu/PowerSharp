// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Tables;

namespace PowerSharp.Tests.Tables;

/// <summary>The 21 light styles.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-060")]
[Requirement("FR-TBL-061")]
public sealed class BuiltInLightStyleTests
{
    [TestMethod]
    [DataRow(BuiltInTableStyle.LightStyle1, PowerPointTableXml.LightStyle1)]
    [DataRow(BuiltInTableStyle.LightStyle3Accent1, PowerPointTableXml.LightStyle3Accent1)]
    public void Definitions_AreThoseOfPowerPoint(BuiltInTableStyle style, string expected)
    {
        TableStylesHarness.AssertSame(expected, BuiltInStyleXml.Of(style));
    }

    [TestMethod]
    public void AllStyles_UseThemeColorsOnly()
    {
        BuiltInTableStyle[] styles = BuiltInStyleXml.Family("Light");
        Assert.HasCount(21, styles);
        BuiltInStyleXml.AssertThemeColorsOnly(styles);
    }

    [TestMethod]
    [DataRow("LightStyle1")]
    [DataRow("LightStyle2")]
    [DataRow("LightStyle3")]
    public void AccentStyles_DifferOnlyInTheAccent(string family)
    {
        BuiltInStyleXml.AssertAccentsAlike(family);
    }
}
