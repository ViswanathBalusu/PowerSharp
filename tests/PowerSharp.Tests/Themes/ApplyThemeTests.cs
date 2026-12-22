// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Applying a theme to masters (T08.06.03, FR-THM-162, FR-THM-164).</summary>
[TestClass]
[Requirement("FR-THM-162")]
[Requirement("FR-THM-164")]
public sealed class ApplyThemeTests
{
    private static readonly ColorSpec s_new = ColorSpec.FromSrgb(0x44, 0x55, 0x66);
    private static readonly ColorSpec s_variant = ColorSpec.FromSrgb(0x77, 0x88, 0x99);

    [TestMethod]
    public void ApplyTheme_KeepsDeclaredColorsAndMaps_AndChangesResolvedColors()
    {
        var deck = new EffectiveThemeDeck();
        deck.Master.ColorMap.Background1 = ThemeColorSlot.Dark2;

        deck.Presentation.ApplyTheme(Sample());

        Assert.AreEqual(s_new, deck.Slide.GetEffectiveTheme().Colors.Accent1);
        Assert.AreEqual(s_new, deck.Master.Theme.Colors.Accent1);
        Assert.AreEqual(ThemeColorSlot.Dark2, deck.Master.ColorMap.Background1);
        Assert.AreEqual(EffectiveThemeDeck.NotesAccent, deck.NotesMaster.Theme.Colors.Accent1);
        Assert.AreEqual(EffectiveThemeDeck.HandoutAccent, deck.HandoutMaster.Theme.Colors.Accent1);
    }

    [TestMethod]
    public void ApplyTheme_CopiesTheTheme()
    {
        var deck = new EffectiveThemeDeck();
        Theme theme = Sample();

        deck.Presentation.ApplyTheme(theme);
        theme.Colors.Accent1 = s_variant;

        Assert.AreEqual(s_new, deck.Master.Theme.Colors.Accent1);
        Assert.IsNull(theme.Parent);
    }

    [TestMethod]
    public void ApplyTheme_ChangesTheListedMastersOnly()
    {
        var deck = new EffectiveThemeDeck();

        deck.Presentation.ApplyTheme(Sample(), [deck.NotesMaster, deck.HandoutMaster]);

        Assert.AreEqual(s_new, deck.NotesMaster.Theme.Colors.Accent1);
        Assert.AreEqual(s_new, deck.HandoutMaster.Theme.Colors.Accent1);
        Assert.AreEqual(EffectiveThemeDeck.MasterAccent, deck.Master.Theme.Colors.Accent1);
    }

    [TestMethod]
    public void ApplyTheme_WithAVariant_AppliesItsColorsAndMap()
    {
        var deck = new EffectiveThemeDeck();

        deck.Presentation.ApplyTheme(Sample(), options: new ApplyThemeOptions { Variant = "Dark" });

        Assert.AreEqual(s_variant, deck.Master.Theme.Colors.Accent1);
        Assert.AreEqual(ThemeColorSlot.Dark1, deck.Master.ColorMap.Background1);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ApplyTheme_ClearsOverridesOnlyWhenAsked(bool clear)
    {
        var deck = new EffectiveThemeDeck();
        deck.Layout.ThemeOverride = new ThemeOverride();
        deck.Slide.ThemeOverride = new ThemeOverride();
        deck.Notes.ThemeOverride = new ThemeOverride();

        deck.Presentation.ApplyTheme(Sample(), options: new ApplyThemeOptions { ClearOverrides = clear });

        Assert.AreEqual(clear, deck.Layout.ThemeOverride is null);
        Assert.AreEqual(clear, deck.Slide.ThemeOverride is null);
        Assert.IsNotNull(deck.Notes.ThemeOverride);
    }

    [TestMethod]
    public void ApplyTheme_RejectsBadArguments_AndChangesNothing()
    {
        var deck = new EffectiveThemeDeck();
        var other = new EffectiveThemeDeck();

        Assert.ThrowsExactly<ArgumentException>(() => deck.Presentation.ApplyTheme(Sample(), [deck.Layout]));
        Assert.ThrowsExactly<ArgumentException>(() => deck.Presentation.ApplyTheme(Sample(), [deck.Master, other.Master]));
        Assert.ThrowsExactly<ArgumentException>(() => deck.Presentation.ApplyTheme(Sample(), options: new ApplyThemeOptions { Variant = "Nope" }));
        Assert.AreEqual(EffectiveThemeDeck.MasterAccent, deck.Master.Theme.Colors.Accent1);
    }

    internal static Theme Sample()
    {
        var theme = new Theme { Name = "New" };
        theme.Colors.Accent1 = s_new;
        var dark = new ColorScheme { Name = "Dark" };
        dark.Accent1 = s_variant;
        _ = theme.ExtraColorSchemes.Add(dark, new ColorMap { Background1 = ThemeColorSlot.Dark1 });
        return theme;
    }
}
