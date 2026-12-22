// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Theme font references, spec 08 section 6.5 (T08.03.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-043")]
[Requirement("FR-THM-146")]
public sealed class ThemeFontResolverTests
{
    [TestMethod]
    [DataRow(ThemeFontRef.MajorLatin, "Head")]
    [DataRow(ThemeFontRef.MinorLatin, "Body")]
    [DataRow(ThemeFontRef.MajorEastAsian, "Head EA")]
    [DataRow(ThemeFontRef.MinorEastAsian, "Body EA")]
    [DataRow(ThemeFontRef.MajorComplexScript, "Head CS")]
    [DataRow(ThemeFontRef.MinorComplexScript, "Body CS")]
    public void EachToken_GivesItsSlot(ThemeFontRef reference, string expected)
    {
        var deck = new EffectiveThemeDeck();
        FontScheme fonts = deck.Master.Theme.Fonts;
        Fill(fonts.Major, "Head");
        Fill(fonts.Minor, "Body");

        Assert.AreEqual(expected, deck.Slide.GetEffectiveTheme().ResolveTypeface(reference, "Jpan"));
    }

    [TestMethod]
    [DataRow(ThemeFontRef.MajorEastAsian, "Jpan", "Mincho")]
    [DataRow(ThemeFontRef.MinorComplexScript, "arab", "Naskh")]
    [DataRow(ThemeFontRef.MinorEastAsian, "Viet", "Pseudo")]
    [DataRow(ThemeFontRef.MinorComplexScript, "Uigh", "Uighur")]
    [DataRow(ThemeFontRef.MinorEastAsian, "Hang", null)]
    [DataRow(ThemeFontRef.MinorEastAsian, null, null)]
    [DataRow(ThemeFontRef.MajorComplexScript, "Arab", null)]
    public void AnEmptySlot_TakesTheScriptFont(ThemeFontRef reference, string? script, string? expected)
    {
        var deck = new EffectiveThemeDeck();
        FontScheme fonts = deck.Master.Theme.Fonts;
        fonts.Major.SetScriptFont("Jpan", "Mincho");
        fonts.Minor.SetScriptFont("Arab", "Naskh");
        fonts.Minor.SetScriptFont("Viet", "Pseudo");
        fonts.Minor.SetScriptFont("Uigh", "Uighur");

        Assert.AreEqual(expected, deck.Slide.GetEffectiveTheme().ResolveTypeface(reference, script));
    }

    [TestMethod]
    [Requirement("FR-THM-044")]
    [DataRow(ThemeFontRef.MajorLatin)]
    [DataRow(ThemeFontRef.MinorLatin)]
    public void AMissingLatinTypeface_IsThatOfTheDefaultTheme_AndReported(ThemeFontRef reference)
    {
        var deck = new EffectiveThemeDeck();
        deck.Master.Theme.Fonts.Major.Latin = ThemeFont.Empty;
        deck.Master.Theme.Fonts.Minor.Latin = ThemeFont.Empty;

        Assert.AreEqual(BuiltInThemes.Default.Fonts.Minor.Latin.Typeface, deck.Slide.GetEffectiveTheme().ResolveTypeface(reference, null));
        Assert.IsTrue(deck.Sink.Diagnostics.Any(static d => d.Code.Value == "PS0805"));
    }

    private static void Fill(ThemeFontCollection collection, string name)
    {
        collection.Latin = new ThemeFont(name);
        collection.EastAsian = new ThemeFont(name + " EA");
        collection.ComplexScript = new ThemeFont(name + " CS");
        collection.SetScriptFont("Jpan", "Unused");
    }
}
