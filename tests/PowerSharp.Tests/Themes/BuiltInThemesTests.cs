// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Tests of the built-in themes (T08.07.03, FR-THM-185).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-185")]
public sealed class BuiltInThemesTests
{
    [TestMethod]
    public void Default_IsTheThemeNamedPowerSharp_WithADarkVariant()
    {
        Theme theme = BuiltInThemes.Default;

        Assert.AreEqual("PowerSharp", theme.Name);
        Assert.IsNull(theme.Parent);
        Assert.AreEqual(ThemeColorSlot.Dark1, theme.ExtraColorSchemes.Single().Map!.Background1);
        Assert.AreEqual(3, theme.Formats.FillStyles.Count);
    }

    [TestMethod]
    public void EveryName_GivesItsTheme()
    {
        Assert.AreEqual("PowerSharp", BuiltInThemes.Names[0]);
        foreach (string name in BuiltInThemes.Names)
        {
            Assert.AreEqual(name, BuiltInThemes.Get(name).Name);
        }
    }

    [TestMethod]
    public void EveryCall_GivesACopyOfItsOwn()
    {
        Theme edited = BuiltInThemes.Default;
        ColorSpec accent = edited.Colors.Accent1;
        edited.Name = "Changed";
        edited.Colors.Accent1 = ColorSpec.FromSrgb(1, 2, 3);
        edited.ExtraColorSchemes[0].Colors.Name = "Changed";
        edited.Fonts.Minor.Latin = new ThemeFont("Changed");

        foreach (Theme other in (Theme[])[BuiltInThemes.Default, BuiltInThemes.Get("PowerSharp")])
        {
            Assert.AreEqual("PowerSharp", other.Name);
            Assert.AreEqual(accent, other.Colors.Accent1);
            Assert.AreNotEqual("Changed", other.ExtraColorSchemes[0].Name);
            Assert.AreNotEqual("Changed", other.Fonts.Minor.Latin.Typeface);
        }
    }

    [TestMethod]
    [DataRow("powersharp")]
    [DataRow("Other")]
    [DataRow("")]
    public void AnUnknownName_ThrowsAndListsTheNames(string name)
    {
        ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(() => BuiltInThemes.Get(name));

        Assert.AreEqual("name", thrown.ParamName);
        foreach (string known in BuiltInThemes.Names)
        {
            StringAssert.Contains(thrown.Message, known, StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void ANullName_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => BuiltInThemes.Get(null!));
    }
}
