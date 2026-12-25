// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Tables;

namespace PowerSharp.Tests.Tables;

/// <summary>The 28 medium styles.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-060")]
[Requirement("FR-TBL-061")]
public sealed class BuiltInMediumStyleTests
{
    [TestMethod]
    [DataRow(BuiltInTableStyle.MediumStyle2Accent1, PowerPointTableXml.MediumStyle2Accent1)]
    [DataRow(BuiltInTableStyle.MediumStyle4, PowerPointTableXml.MediumStyle4)]
    public void Definitions_AreThoseOfPowerPoint(BuiltInTableStyle style, string expected)
    {
        TableStylesHarness.AssertSame(expected, BuiltInStyleXml.Of(style));
    }

    [TestMethod]
    public void AllStyles_UseThemeColorsOnly()
    {
        BuiltInTableStyle[] styles = BuiltInStyleXml.Family("Medium");
        Assert.HasCount(28, styles);
        BuiltInStyleXml.AssertThemeColorsOnly(styles);
    }

    [TestMethod]
    [DataRow("MediumStyle1")]
    [DataRow("MediumStyle2")]
    [DataRow("MediumStyle3")]
    [DataRow("MediumStyle4")]
    public void AccentStyles_DifferOnlyInTheAccent(string family)
    {
        BuiltInStyleXml.AssertAccentsAlike(family);
    }
}
