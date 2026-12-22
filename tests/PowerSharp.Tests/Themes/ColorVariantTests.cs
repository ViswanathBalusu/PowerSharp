// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Applying color variants (T08.05.02, FR-THM-084).</summary>
[TestClass]
[Requirement("FR-THM-084")]
public sealed class ColorVariantTests
{
    private static readonly ColorSpec s_accent = ColorSpec.FromSrgb(0x44, 0x55, 0x66);

    [TestMethod]
    public void AVariantWithAMap_SetsTheColorsAndTheMapOfTheOwningMaster()
    {
        var deck = new EffectiveThemeDeck();
        ExtraColorScheme variant = Variant(deck.Master.Theme, new ColorMap { Background1 = ThemeColorSlot.Dark1 });

        deck.Master.Theme.ApplyColorVariant(variant);

        Assert.AreEqual(s_accent, deck.Master.Theme.Colors.Accent1);
        Assert.AreEqual(ThemeColorSlot.Dark1, deck.Master.ColorMap.Background1);
        Assert.AreNotSame(variant.Map, deck.Master.ColorMap);
    }

    [TestMethod]
    public void AVariantWithAMap_SetsTheMapOfNotesAndHandoutMasters()
    {
        var deck = new EffectiveThemeDeck();
        var map = new ColorMap { Background1 = ThemeColorSlot.Dark2 };

        deck.NotesMaster.Theme.ApplyColorVariant(Variant(deck.NotesMaster.Theme, map));
        deck.HandoutMaster.Theme.ApplyColorVariant(Variant(deck.HandoutMaster.Theme, map));

        Assert.AreEqual(ThemeColorSlot.Dark2, deck.NotesMaster.ColorMap.Background1);
        Assert.AreEqual(ThemeColorSlot.Dark2, deck.HandoutMaster.ColorMap.Background1);
    }

    [TestMethod]
    public void AVariantWithoutAMap_LeavesTheMapOfTheMaster()
    {
        var deck = new EffectiveThemeDeck();
        ThemeColorSlot before = deck.Master.ColorMap.Background1;

        deck.Master.Theme.ApplyColorVariant(Variant(deck.Master.Theme, null));

        Assert.AreEqual(s_accent, deck.Master.Theme.Colors.Accent1);
        Assert.AreEqual(before, deck.Master.ColorMap.Background1);
    }

    [TestMethod]
    public void AThemeWithoutAMaster_TakesTheColorsOnly()
    {
        var theme = new Theme();

        theme.ApplyColorVariant(Variant(theme, new ColorMap { Background1 = ThemeColorSlot.Dark1 }));

        Assert.AreEqual(s_accent, theme.Colors.Accent1);
    }

    private static ExtraColorScheme Variant(Theme theme, ColorMap? map)
    {
        var colors = new ColorScheme { Name = "V" };
        colors.Accent1 = s_accent;
        return theme.ExtraColorSchemes.Add(colors, map);
    }
}
