// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Tests of the composition of effective themes (T08.02.03, FR-THM-104, FR-THM-122, FR-THM-126, IR-THM-003); the levels are those of spec 08 sections 6.1 and 6.2.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-104")]
[Requirement("FR-THM-122")]
[Requirement("FR-THM-126")]
[Requirement("IR-THM-003")]
public sealed class EffectiveThemeComposerTests
{
    private static readonly ColorSpec s_layoutAccent = ColorSpec.FromSrgb(0x01, 0x02, 0x03);
    private static readonly ColorSpec s_slideAccent = ColorSpec.FromSrgb(0x04, 0x05, 0x06);

    [TestMethod]
    public void WithoutOverrides_EveryComponentComesFromTheMaster()
    {
        var deck = new EffectiveThemeDeck();

        foreach (SlideBase page in deck.Pages)
        {
            EffectiveTheme theme = page.GetEffectiveTheme();
            Assert.AreEqual(SourceLevel.Master, theme.ColorsSource, page.Kind.ToString());
            Assert.AreEqual(SourceLevel.Master, theme.FontsSource);
            Assert.AreEqual(SourceLevel.Master, theme.FormatsSource);
            Assert.AreEqual(SourceLevel.Master, theme.ColorMapSource);
            ColorSpec expected = page is NotesSlide or NotesMaster ? EffectiveThemeDeck.NotesAccent
                : page is HandoutMaster ? EffectiveThemeDeck.HandoutAccent : EffectiveThemeDeck.MasterAccent;
            Assert.AreEqual(expected, theme.Colors.Accent1, page.Kind.ToString());
        }
    }

    [TestMethod]
    public void LayoutOverride_AppliesToTheLayoutAndItsSlides()
    {
        var deck = new EffectiveThemeDeck();
        deck.Layout.ThemeOverride = Override(s_layoutAccent, "LayoutFonts");
        deck.Layout.ColorMapOverride = ColorMap.Inverted;

        foreach (SlideBase page in new SlideBase[] { deck.Slide, deck.Layout })
        {
            EffectiveTheme theme = page.GetEffectiveTheme();
            Assert.AreEqual(SourceLevel.Layout, theme.ColorsSource);
            Assert.AreEqual(s_layoutAccent, theme.Colors.Accent1);
            Assert.AreEqual(SourceLevel.Layout, theme.FontsSource);
            Assert.AreEqual("LayoutFonts", theme.Fonts.Name);
            Assert.AreEqual(SourceLevel.Master, theme.FormatsSource, "The override has no formats.");
            Assert.AreEqual(SourceLevel.Layout, theme.ColorMapSource);
            Assert.AreEqual(ThemeColorSlot.Dark1, theme.ColorMap.Background1);
        }

        Assert.AreEqual(SourceLevel.Master, deck.Master.GetEffectiveTheme().ColorsSource);
    }

    [TestMethod]
    public void SlideOverride_WinsOverTheLayout_ComponentByComponent()
    {
        var deck = new EffectiveThemeDeck();
        deck.Layout.ThemeOverride = Override(s_layoutAccent, "LayoutFonts");
        deck.Layout.ColorMapOverride = ColorMap.Inverted;
        deck.Slide.ThemeOverride = new ThemeOverride { Colors = Scheme(s_slideAccent), Formats = new FormatScheme { Name = "SlideFormats" } };
        deck.Slide.ColorMapOverride = ColorMap.Default;

        EffectiveTheme theme = deck.Slide.GetEffectiveTheme();

        Assert.AreEqual((SourceLevel.Declared, s_slideAccent), (theme.ColorsSource, theme.Colors.Accent1));
        Assert.AreEqual((SourceLevel.Layout, "LayoutFonts"), (theme.FontsSource, theme.Fonts.Name));
        Assert.AreEqual((SourceLevel.Declared, "SlideFormats"), (theme.FormatsSource, theme.Formats.Name));
        Assert.AreEqual((SourceLevel.Declared, ThemeColorSlot.Light1), (theme.ColorMapSource, theme.ColorMap.Background1));
    }

    [TestMethod]
    public void NotesSlide_UsesItsOwnOverridesOverTheNotesMaster()
    {
        var deck = new EffectiveThemeDeck();
        deck.NotesMaster.ColorMap = ColorMap.Inverted;
        deck.Notes.ThemeOverride = new ThemeOverride { Colors = Scheme(s_slideAccent) };

        EffectiveTheme theme = deck.Notes.GetEffectiveTheme();

        Assert.AreEqual((SourceLevel.Declared, s_slideAccent), (theme.ColorsSource, theme.Colors.Accent1));
        Assert.AreEqual((SourceLevel.Master, ThemeColorSlot.Dark1), (theme.ColorMapSource, theme.ColorMap.Background1));

        deck.Notes.ColorMapOverride = ColorMap.Default;
        Assert.AreEqual(SourceLevel.Declared, deck.Notes.GetEffectiveTheme().ColorMapSource);
    }

    [TestMethod]
    public void Result_IsCachedUntilThePresentationChanges()
    {
        var deck = new EffectiveThemeDeck();
        EffectiveTheme first = deck.Slide.GetEffectiveTheme();

        Assert.AreSame(first, deck.Slide.GetEffectiveTheme());

        deck.Master.Theme.Colors.Accent1 = s_slideAccent;
        EffectiveTheme second = deck.Slide.GetEffectiveTheme();
        Assert.AreNotSame(first, second);
        Assert.AreEqual(s_slideAccent, second.Colors.Accent1);
        Assert.AreEqual(EffectiveThemeDeck.MasterAccent, first.Colors.Accent1, "A snapshot does not follow the model.");

        deck.Master.ColorMap.Background1 = ThemeColorSlot.Accent2;
        Assert.AreEqual(ThemeColorSlot.Accent2, deck.Slide.GetEffectiveTheme().ColorMap.Background1);
    }

    [TestMethod]
    public void ChangingWhatASnapshotReturns_ChangesNothing()
    {
        var deck = new EffectiveThemeDeck();
        EffectiveTheme theme = deck.Slide.GetEffectiveTheme();
        long version = deck.Presentation.Version;

        theme.Colors.Accent1 = s_slideAccent;
        theme.ColorMap.Background1 = ThemeColorSlot.Accent6;
        theme.MasterTheme.Colors.Accent1 = s_slideAccent;
        theme.Fonts.Name = "changed";

        Assert.AreEqual(EffectiveThemeDeck.MasterAccent, theme.Colors.Accent1);
        Assert.AreEqual(ThemeColorSlot.Light1, theme.ColorMap.Background1);
        Assert.AreEqual(EffectiveThemeDeck.MasterAccent, deck.Master.Theme.Colors.Accent1);
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    public void PageWithoutAMaster_GetsTheThemeAndMapOfANewMaster()
    {
        EffectiveTheme theme = new Slide(Presentation.Create()).GetEffectiveTheme();

        Assert.AreEqual(new ColorScheme().Accent1, theme.Colors.Accent1);
        Assert.AreEqual(ThemeColorSlot.Light1, theme.ColorMap.Background1);
    }

    private static ColorScheme Scheme(ColorSpec accent1)
    {
        return new ColorScheme { Accent1 = accent1 };
    }

    private static ThemeOverride Override(ColorSpec accent1, string fonts)
    {
        return new ThemeOverride { Colors = Scheme(accent1), Fonts = new FontScheme { Name = fonts } };
    }
}
