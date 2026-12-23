// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of the operations on theme colors, fonts, format styles and overrides (T08.08.03 and T08.08.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-402")]
[Requirement("FR-THM-201")]
public sealed class ThemeComponentOperationTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ColorsAndFonts_AreAsTheTypedCalls()
    {
        _ = Same(
            """{ "op": "setThemeColors", "colors": { "accent1": "#123456", "followedHyperlink": "#654321" }, "name": "Mine" }""",
            static deck =>
            {
                ColorScheme colors = deck.Masters[0].Theme.Colors;
                colors[ThemeColorSlot.Accent1] = ColorSpec.FromHex("123456");
                colors[ThemeColorSlot.FollowedHyperlink] = ColorSpec.FromHex("654321");
                colors.Name = "Mine";
            });
        _ = Same(
            """{ "op": "setThemeFonts", "major": { "latin": "Georgia", "scripts": { "Jpan": "Meiryo" } }, "minor": { "latin": "Verdana", "eastAsian": "Meiryo" } }""",
            static deck =>
            {
                FontScheme fonts = deck.Masters[0].Theme.Fonts;
                fonts.Major.Latin = new ThemeFont("Georgia");
                fonts.Major.SetScriptFont("Jpan", "Meiryo");
                fonts.Minor.Latin = new ThemeFont("Verdana");
                fonts.Minor.EastAsian = new ThemeFont("Meiryo");
            });
        _ = Error("""{ "op": "setThemeColors", "colors": { "accent1": "accent2" } }""", "PSA0803", "/accent1");
        _ = Error("""{ "op": "setThemeColors", "colors": { "accent1": "#12" } }""", "PSA0803", "/accent1");
        _ = Error("""{ "op": "setThemeFonts", "minor": { "scripts": { "Japanese": "Meiryo" } } }""", "PSA0804", "/scripts");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void FormatStyle_ReplacesOneEntry()
    {
        _ = Same(
            """{ "op": "setThemeFormatStyle", "list": "fill", "index": 2, "value": "#123456" }""",
            static deck => deck.Masters[0].Theme.Formats.SetFillStyle(1, new PowerSharp.Formatting.SolidFill(ColorSpec.FromHex("123456"))));
        _ = Error("""{ "op": "setThemeFormatStyle", "list": "line", "index": 9, "value": { "width": "2pt" } }""", "PSA0805", "/index");
        _ = Error("""{ "op": "setThemeFormatStyle", "list": "fill", "index": 1, "value": "inherit" }""", "PSA3805", "/value");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Override_ChangesInheritsAndClears()
    {
        (Presentation deck, _) = PartOps.Apply("""
            { "op": "setThemeOverride", "target": "@B", "colors": { "accent1": "#123456" }, "fonts": { "minor": { "latin": "Verdana" } } },
            { "op": "setThemeOverride", "target": "@B", "fonts": "inherit" },
            { "op": "setThemeOverride", "target": "@C", "colors": { "accent1": "#123456" } },
            { "op": "clearThemeOverride", "target": "@C" }
            """);
        using (deck)
        {
            ThemeOverride made = deck.Slides[1].ThemeOverride!;
            Assert.AreEqual(ColorSpec.FromHex("123456"), made.Colors![ThemeColorSlot.Accent1]);
            Assert.AreEqual(deck.Masters[0].Theme.Colors[ThemeColorSlot.Accent2], made.Colors[ThemeColorSlot.Accent2]);
            Assert.IsNull(made.Fonts);
            Assert.IsNull(deck.Slides[2].ThemeOverride);
        }

        _ = Error("""{ "op": "setThemeOverride", "target": "@M", "colors": { "accent1": "#123456" } }""", "PSA0808", "/target");
        _ = Error("""{ "op": "clearThemeOverride", "target": "@M" }""", "PSA0808", "/target");
    }
}
