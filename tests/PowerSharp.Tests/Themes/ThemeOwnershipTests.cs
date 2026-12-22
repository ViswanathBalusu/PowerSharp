// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>
/// Tests of theme ownership and theme overrides: the settable theme of the slide master, the notes master and the handout master
/// (stored as a clone), the nullable override of slides, layouts and notes slides, the independence of the three override components,
/// <c>IsEmpty</c>, <c>InitializeFromInherited</c> and <c>Clear</c>, and the rollback of each edit (T08.01.04, FR-THM-003, FR-THM-100 to
/// FR-THM-103, INV-THM-1).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-003")]
[Requirement("FR-THM-100")]
[Requirement("FR-THM-101")]
[Requirement("FR-THM-102")]
[Requirement("FR-THM-103")]
public sealed class ThemeOwnershipTests
{
    private static readonly Guid s_seed = new("5b1c9d2e-7a40-4c6f-9e83-2d0f6a1b8c47");
    private static readonly Guid s_familyId = new("a1b2c3d4-0000-4000-8000-000000000001");
    private static readonly Guid s_variantId = new("a1b2c3d4-0000-4000-8000-000000000002");

    private static readonly ColorSpec s_masterAccent = ColorSpec.FromSrgb(0xAA, 0x11, 0x22);
    private static readonly ColorSpec s_otherAccent = ColorSpec.FromSrgb(0x12, 0x34, 0x56);

    /// <summary>A presentation with a slide master, a layout on it, a notes master, a handout master and a notes slide.</summary>
    private sealed class Deck
    {
        public Deck()
        {
            Presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
            Master = new SlideMaster(Presentation);
            Presentation.PageIds.AssignNewId(Master);
            Presentation.Masters.AttachLast(Master);
            Layout = new SlideLayout(Presentation);
            Presentation.PageIds.AssignNewId(Layout);
            Master.Layouts.AttachLast(Layout);
            Slide = new Slide(Presentation);
            Presentation.PageIds.AssignNewId(Slide);
            Presentation.Slides.AttachLast(Slide);
            NotesMaster = new NotesMaster(Presentation);
            _ = Presentation.SetNotesMaster(NotesMaster);
            HandoutMaster = new HandoutMaster(Presentation);
            _ = Presentation.SetHandoutMaster(HandoutMaster);
            NotesSlide = new NotesSlide(Presentation);
        }

        public Presentation Presentation { get; }

        public SlideMaster Master { get; }

        public SlideLayout Layout { get; }

        public Slide Slide { get; }

        public NotesMaster NotesMaster { get; }

        public HandoutMaster HandoutMaster { get; }

        public NotesSlide NotesSlide { get; }

        /// <summary>The three kinds of master, each with the way to read and set its theme.</summary>
        public (string Name, SlideBase Page, Func<Theme> Get, Action<Theme> Set)[] Masters =>
        [
            ("SlideMaster", Master, () => Master.Theme, value => Master.Theme = value),
            ("NotesMaster", NotesMaster, () => NotesMaster.Theme, value => NotesMaster.Theme = value),
            ("HandoutMaster", HandoutMaster, () => HandoutMaster.Theme, value => HandoutMaster.Theme = value),
        ];
    }

    private static Theme NewTheme(string name, ColorSpec accent)
    {
        var theme = new Theme { Name = name };
        theme.Colors.Accent1 = accent;
        theme.Fonts.Major.Latin = new ThemeFont("Georgia");
        theme.Family = new ThemeFamily("Family", s_familyId, s_variantId);
        return theme;
    }

    // ---- Masters own their theme ----

    [TestMethod]
    public void EveryKindOfMaster_HasADefaultThemeItOwns_ThatIsTheSameInstanceOnEveryRead()
    {
        var deck = new Deck();

        foreach ((string name, SlideBase page, Func<Theme> get, _) in deck.Masters)
        {
            Theme theme = get();

            Assert.IsNotNull(theme, name);
            Assert.AreSame(theme, get(), name);
            Assert.AreSame(page, theme.Parent, name);
            Assert.AreSame(deck.Presentation, theme.Presentation, name);
            Assert.AreEqual(string.Empty, theme.Name, name);
        }
    }

    [TestMethod]
    public void ReadingTheDefaultTheme_IsNotAMutationOfThePresentation()
    {
        var deck = new Deck();
        long version = deck.Presentation.Version;

        foreach ((_, _, Func<Theme> get, _) in deck.Masters)
        {
            _ = get();
        }

        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    public void MastersOfOnePresentation_NeverShareADefaultTheme()
    {
        var deck = new Deck();
        var second = new SlideMaster(deck.Presentation);
        deck.Presentation.PageIds.AssignNewId(second);
        deck.Presentation.Masters.AttachLast(second);

        Theme[] themes = [deck.Master.Theme, second.Theme, deck.NotesMaster.Theme, deck.HandoutMaster.Theme];

        Assert.HasCount(4, themes.Distinct().ToArray());
    }

    [TestMethod]
    public void SettingTheTheme_StoresACloneThatTheMasterOwns()
    {
        var deck = new Deck();

        foreach ((string name, SlideBase page, Func<Theme> get, Action<Theme> set) in deck.Masters)
        {
            Theme source = NewTheme("Source " + name, s_masterAccent);

            set(source);
            Theme stored = get();

            Assert.AreNotSame(source, stored, name);
            Assert.AreSame(page, stored.Parent, name);
            Assert.IsNull(source.Parent, name);
            Assert.AreEqual("Source " + name, stored.Name, name);
            Assert.AreEqual(s_masterAccent, stored.Colors.Accent1, name);
            Assert.AreEqual("Georgia", stored.Fonts.Major.Latin.Typeface, name);
            Assert.AreEqual(new ThemeFamily("Family", s_familyId, s_variantId), stored.Family, name);
        }
    }

    [TestMethod]
    public void TheStoredTheme_AndTheValueThatWasSet_AreIndependent()
    {
        var deck = new Deck();

        foreach ((string name, _, Func<Theme> get, Action<Theme> set) in deck.Masters)
        {
            Theme source = NewTheme("Source", s_masterAccent);
            set(source);
            Theme stored = get();

            source.Colors.Accent1 = s_otherAccent;
            source.Name = "Changed source";
            Assert.AreEqual(s_masterAccent, stored.Colors.Accent1, name);
            Assert.AreEqual("Source", stored.Name, name);

            stored.Colors.Accent2 = s_otherAccent;
            stored.Fonts.Minor.Latin = new ThemeFont("Verdana");
            Assert.AreNotEqual(s_otherAccent, source.Colors.Accent2, name);
            Assert.AreNotEqual("Verdana", source.Fonts.Minor.Latin.Typeface, name);
        }
    }

    [TestMethod]
    public void SettingTheTheme_OfAnotherMaster_GivesEachMasterItsOwnCopy()
    {
        var deck = new Deck();
        var second = new SlideMaster(deck.Presentation);
        deck.Presentation.PageIds.AssignNewId(second);
        deck.Presentation.Masters.AttachLast(second);
        deck.Master.Theme = NewTheme("Shared", s_masterAccent);

        second.Theme = deck.Master.Theme;
        deck.NotesMaster.Theme = deck.Master.Theme;

        Assert.AreNotSame(deck.Master.Theme, second.Theme);
        Assert.AreNotSame(deck.Master.Theme, deck.NotesMaster.Theme);
        Assert.AreNotSame(second.Theme, deck.NotesMaster.Theme);
        Assert.AreSame(deck.Master, deck.Master.Theme.Parent);
        Assert.AreSame(second, second.Theme.Parent);
        Assert.AreSame(deck.NotesMaster, deck.NotesMaster.Theme.Parent);
        Assert.AreEqual(s_masterAccent, second.Theme.Colors.Accent1);

        second.Theme.Colors.Accent1 = s_otherAccent;
        Assert.AreEqual(s_masterAccent, deck.Master.Theme.Colors.Accent1);
        Assert.AreEqual(s_masterAccent, deck.NotesMaster.Theme.Colors.Accent1);
    }

    [TestMethod]
    public void SettingTheTheme_ReplacesTheOldOne_AndDetachesIt()
    {
        var deck = new Deck();

        foreach ((string name, _, Func<Theme> get, Action<Theme> set) in deck.Masters)
        {
            Theme before = get();

            set(NewTheme("Next", s_masterAccent));

            Assert.AreNotSame(before, get(), name);
            Assert.IsNull(before.Parent, name);
            Assert.IsNull(before.Presentation, name);
        }
    }

    [TestMethod]
    public void SettingTheTheme_ToTheThemeTheMasterHolds_ChangesNothing()
    {
        var deck = new Deck();

        foreach ((string name, _, Func<Theme> get, Action<Theme> set) in deck.Masters)
        {
            Theme held = get();
            long version = deck.Presentation.Version;

            set(held);

            Assert.AreSame(held, get(), name);
            Assert.AreEqual(version, deck.Presentation.Version, name);
        }
    }

    [TestMethod]
    public void SettingTheTheme_IsOneMutation_AndNullIsRefused()
    {
        var deck = new Deck();

        foreach ((string name, _, Func<Theme> get, Action<Theme> set) in deck.Masters)
        {
            _ = get();
            long version = deck.Presentation.Version;

            set(NewTheme("One", s_masterAccent));
            Assert.AreEqual(version + 1, deck.Presentation.Version, name);

            _ = Assert.ThrowsExactly<ArgumentNullException>(() => set(null!), name);
            Assert.AreEqual(version + 1, deck.Presentation.Version, name);
        }
    }

    [TestMethod]
    public void SettingTheTheme_OfAMasterThatIsNotInThePresentation_StillStoresAClone()
    {
        var deck = new Deck();
        var detached = new SlideMaster(deck.Presentation);
        Theme source = NewTheme("Detached", s_masterAccent);

        detached.Theme = source;

        Assert.AreNotSame(source, detached.Theme);
        Assert.AreSame(detached, detached.Theme.Parent);
        Assert.AreEqual("Detached", detached.Theme.Name);
    }

    [TestMethod]
    public void EditingTheStoredTheme_ClearsItsFamily_BecauseTheMasterOwnsTheTheme()
    {
        var deck = new Deck();
        deck.Master.Theme = NewTheme("Family theme", s_masterAccent);
        Assert.IsNotNull(deck.Master.Theme.Family);

        deck.Master.Theme.Colors.Accent3 = s_otherAccent;

        Assert.IsNull(deck.Master.Theme.Family);
    }

    [TestMethod]
    public void RollingBackTheSetOfATheme_RestoresTheThemeTheMasterHeld()
    {
        var deck = new Deck();

        foreach ((string name, _, Func<Theme> get, Action<Theme> set) in deck.Masters)
        {
            set(NewTheme("Before", s_masterAccent));
            Theme before = get();

            using (var transaction = DeckTransaction.Begin(deck.Presentation))
            {
                set(NewTheme("After", s_otherAccent));
                Assert.AreEqual("After", get().Name, name);
                Assert.IsTrue(transaction.IsReversible, name);
                transaction.Rollback();
            }

            Assert.AreSame(before, get(), name);
            Assert.AreEqual("Before", get().Name, name);
            Assert.AreEqual(s_masterAccent, get().Colors.Accent1, name);
            Assert.AreSame(deck.Presentation, before.Presentation, name);
        }
    }

    // ---- Overrides of slides, layouts and notes slides ----

    [TestMethod]
    public void SlidesLayoutsAndNotesSlides_HaveNoOverrideUntilOneIsSet()
    {
        var deck = new Deck();

        Assert.IsNull(deck.Slide.ThemeOverride);
        Assert.IsNull(deck.Layout.ThemeOverride);
        Assert.IsNull(deck.NotesSlide.ThemeOverride);
    }

    [TestMethod]
    public void AnOverride_BelongsToThePageItIsSetOn_UntilItIsReplacedOrRemoved()
    {
        var deck = new Deck();
        (SlideBase Page, Func<ThemeOverride?> Get, Action<ThemeOverride?> Set)[] pages =
        [
            (deck.Slide, () => deck.Slide.ThemeOverride, value => deck.Slide.ThemeOverride = value),
            (deck.Layout, () => deck.Layout.ThemeOverride, value => deck.Layout.ThemeOverride = value),
            (deck.NotesSlide, () => deck.NotesSlide.ThemeOverride, value => deck.NotesSlide.ThemeOverride = value),
        ];

        foreach ((SlideBase page, Func<ThemeOverride?> get, Action<ThemeOverride?> set) in pages)
        {
            string name = page.Kind.ToString();
            var first = new ThemeOverride();
            var second = new ThemeOverride();

            set(first);
            Assert.AreSame(first, get(), name);
            Assert.AreSame(page, first.Parent, name);

            set(second);
            Assert.AreSame(second, get(), name);
            Assert.AreSame(page, second.Parent, name);
            Assert.IsNull(first.Parent, name);

            set(null);
            Assert.IsNull(get(), name);
            Assert.IsNull(second.Parent, name);
        }
    }

    [TestMethod]
    public void AnOverride_CannotBelongToTwoPages()
    {
        var deck = new Deck();
        var shared = new ThemeOverride();
        deck.Layout.ThemeOverride = shared;

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => deck.Slide.ThemeOverride = shared);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => deck.NotesSlide.ThemeOverride = shared);

        Assert.IsNull(deck.Slide.ThemeOverride);
        Assert.AreSame(shared, deck.Layout.ThemeOverride);
    }

    [TestMethod]
    public void SettingAnOverride_IsOneMutation_AndSettingTheSameOneChangesNothing()
    {
        var deck = new Deck();
        var themeOverride = new ThemeOverride();
        long version = deck.Presentation.Version;

        deck.Layout.ThemeOverride = themeOverride;
        Assert.AreEqual(version + 1, deck.Presentation.Version);

        deck.Layout.ThemeOverride = themeOverride;
        Assert.AreEqual(version + 1, deck.Presentation.Version);

        deck.Layout.ThemeOverride = null;
        Assert.AreEqual(version + 2, deck.Presentation.Version);
    }

    [TestMethod]
    public void RollingBackTheSetOfAnOverride_RestoresThePreviousOne()
    {
        var deck = new Deck();
        var before = new ThemeOverride { Colors = new ColorScheme { Name = "Before" } };
        deck.Layout.ThemeOverride = before;

        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            deck.Layout.ThemeOverride = new ThemeOverride();
            deck.Slide.ThemeOverride = new ThemeOverride();
            transaction.Rollback();
        }

        Assert.AreSame(before, deck.Layout.ThemeOverride);
        Assert.AreSame(deck.Layout, before.Parent);
        Assert.IsNull(deck.Slide.ThemeOverride);
    }

    // ---- Components of an override ----

    [TestMethod]
    public void ANewOverride_IsEmpty_AndHasNoComponents()
    {
        var themeOverride = new ThemeOverride();

        Assert.IsTrue(themeOverride.IsEmpty);
        Assert.IsNull(themeOverride.Colors);
        Assert.IsNull(themeOverride.Fonts);
        Assert.IsNull(themeOverride.Formats);
    }

    [TestMethod]
    public void TheThreeComponents_ArePresentOrNullIndependently()
    {
        var colors = new ColorScheme { Name = "C" };
        var fonts = new FontScheme { Name = "F" };
        var formats = new FormatScheme { Name = "M" };
        var themeOverride = new ThemeOverride();

        // Every combination of the three components: each one is exactly what was set, and IsEmpty is true only for none.
        for (int mask = 0; mask < 8; mask++)
        {
            themeOverride.Clear();
            themeOverride.Colors = (mask & 1) != 0 ? colors : null;
            themeOverride.Fonts = (mask & 2) != 0 ? fonts : null;
            themeOverride.Formats = (mask & 4) != 0 ? formats : null;

            Assert.AreSame((mask & 1) != 0 ? colors : null, themeOverride.Colors, "colors " + mask);
            Assert.AreSame((mask & 2) != 0 ? fonts : null, themeOverride.Fonts, "fonts " + mask);
            Assert.AreSame((mask & 4) != 0 ? formats : null, themeOverride.Formats, "formats " + mask);
            Assert.AreEqual(mask == 0, themeOverride.IsEmpty, "empty " + mask);
        }
    }

    [TestMethod]
    public void RemovingOneComponent_LeavesTheOthersAndIsEmptyOnlyWhenAllAreGone()
    {
        var colors = new ColorScheme();
        var fonts = new FontScheme();
        var themeOverride = new ThemeOverride { Colors = colors, Fonts = fonts };

        themeOverride.Colors = null;

        Assert.IsNull(themeOverride.Colors);
        Assert.AreSame(fonts, themeOverride.Fonts);
        Assert.IsNull(colors.Parent);
        Assert.AreSame(themeOverride, fonts.Parent);
        Assert.IsFalse(themeOverride.IsEmpty);

        themeOverride.Fonts = null;

        Assert.IsTrue(themeOverride.IsEmpty);
    }

    [TestMethod]
    public void AComponent_BelongsToTheOverrideThatHoldsIt()
    {
        var colors = new ColorScheme();
        var themeOverride = new ThemeOverride { Colors = colors };
        var other = new ThemeOverride();
        var theme = new Theme();

        Assert.AreSame(themeOverride, colors.Parent);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => other.Colors = colors);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => other.Colors = theme.Colors);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => other.Fonts = theme.Fonts);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => other.Formats = theme.Formats);
        Assert.IsTrue(other.IsEmpty);
        Assert.AreSame(themeOverride, colors.Parent);
    }

    [TestMethod]
    public void SettingAComponent_OfAnOverrideOnAPage_IsOneMutation_AndEditsInsideItAreRecorded()
    {
        var deck = new Deck();
        var themeOverride = new ThemeOverride();
        deck.Layout.ThemeOverride = themeOverride;
        long version = deck.Presentation.Version;

        themeOverride.Colors = new ColorScheme();
        Assert.AreEqual(version + 1, deck.Presentation.Version);

        themeOverride.Colors.Accent1 = s_otherAccent;
        Assert.AreEqual(version + 2, deck.Presentation.Version);
        Assert.AreEqual(s_otherAccent, deck.Layout.ThemeOverride!.Colors!.Accent1);
    }

    [TestMethod]
    public void Clear_RemovesEveryComponent_AsOneMutation_AndChangesNothingWhenEmpty()
    {
        var deck = new Deck();
        var themeOverride = new ThemeOverride { Colors = new ColorScheme(), Fonts = new FontScheme(), Formats = new FormatScheme() };
        deck.Slide.ThemeOverride = themeOverride;
        ColorScheme colors = themeOverride.Colors!;
        long version = deck.Presentation.Version;

        themeOverride.Clear();

        Assert.IsTrue(themeOverride.IsEmpty);
        Assert.IsNull(themeOverride.Colors);
        Assert.IsNull(themeOverride.Fonts);
        Assert.IsNull(themeOverride.Formats);
        Assert.IsNull(colors.Parent);
        Assert.AreEqual(version + 1, deck.Presentation.Version);
        Assert.AreSame(themeOverride, deck.Slide.ThemeOverride, "Clear empties the override and leaves it on the page.");

        themeOverride.Clear();

        Assert.AreEqual(version + 1, deck.Presentation.Version);
    }

    [TestMethod]
    public void RollingBackClear_RestoresTheSameComponents()
    {
        var deck = new Deck();
        var themeOverride = new ThemeOverride { Colors = new ColorScheme { Name = "C" }, Fonts = new FontScheme(), Formats = new FormatScheme() };
        deck.Layout.ThemeOverride = themeOverride;
        ColorScheme colors = themeOverride.Colors!;
        FontScheme fonts = themeOverride.Fonts!;
        FormatScheme formats = themeOverride.Formats!;

        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            themeOverride.Clear();
            Assert.IsTrue(themeOverride.IsEmpty);
            transaction.Rollback();
        }

        Assert.AreSame(colors, themeOverride.Colors);
        Assert.AreSame(fonts, themeOverride.Fonts);
        Assert.AreSame(formats, themeOverride.Formats);
        Assert.AreSame(themeOverride, colors.Parent);
        Assert.AreEqual("C", colors.Name);
    }

    // ---- InitializeFromInherited ----

    [TestMethod]
    public void InitializeFromInherited_OnALayout_CopiesTheSelectedComponentsOfTheMasterTheme()
    {
        var deck = new Deck();
        deck.Master.Theme = NewTheme("Master", s_masterAccent);
        deck.Master.Theme.Formats.Name = "Master formats";
        var themeOverride = new ThemeOverride();
        deck.Layout.ThemeOverride = themeOverride;

        themeOverride.InitializeFromInherited(ThemeComponents.Colors | ThemeComponents.Formats);

        Assert.IsNotNull(themeOverride.Colors);
        Assert.IsNull(themeOverride.Fonts);
        Assert.IsNotNull(themeOverride.Formats);
        Assert.AreEqual(s_masterAccent, themeOverride.Colors.Accent1);
        Assert.AreEqual("Master formats", themeOverride.Formats.Name);
        Assert.AreEqual(deck.Master.Theme.Formats.Entries(FormatStyleList.Fill)[0].Text, themeOverride.Formats.Entries(FormatStyleList.Fill)[0].Text);
        Assert.AreSame(themeOverride, themeOverride.Colors.Parent);
        Assert.AreNotSame(deck.Master.Theme.Colors, themeOverride.Colors);
        Assert.AreNotSame(deck.Master.Theme.Formats, themeOverride.Formats);
    }

    [TestMethod]
    public void InitializeFromInherited_CopiesAreIndependentOfTheMasterTheme()
    {
        var deck = new Deck();
        deck.Master.Theme = NewTheme("Master", s_masterAccent);
        var themeOverride = new ThemeOverride();
        deck.Layout.ThemeOverride = themeOverride;
        themeOverride.InitializeFromInherited(ThemeComponents.All);

        themeOverride.Colors!.Accent1 = s_otherAccent;
        themeOverride.Fonts!.Major.Latin = new ThemeFont("Courier New");
        deck.Master.Theme.Colors.Accent2 = s_otherAccent;
        deck.Master.Theme.Fonts.Minor.Latin = new ThemeFont("Verdana");

        Assert.AreEqual(s_masterAccent, deck.Master.Theme.Colors.Accent1);
        Assert.AreEqual("Georgia", deck.Master.Theme.Fonts.Major.Latin.Typeface);
        Assert.AreNotEqual(s_otherAccent, themeOverride.Colors.Accent2);
        Assert.AreNotEqual("Verdana", themeOverride.Fonts.Minor.Latin.Typeface);
        Assert.IsNotNull(themeOverride.Formats);
    }

    [TestMethod]
    public void InitializeFromInherited_ReplacesSelectedComponentsAndKeepsTheOthers()
    {
        var deck = new Deck();
        deck.Master.Theme = NewTheme("Master", s_masterAccent);
        var existingColors = new ColorScheme { Name = "Own colors" };
        var existingFonts = new FontScheme { Name = "Own fonts" };
        var themeOverride = new ThemeOverride { Colors = existingColors, Fonts = existingFonts };
        deck.Layout.ThemeOverride = themeOverride;

        themeOverride.InitializeFromInherited(ThemeComponents.Fonts | ThemeComponents.Formats);

        Assert.AreSame(existingColors, themeOverride.Colors, "An unselected component stays.");
        Assert.AreNotSame(existingFonts, themeOverride.Fonts);
        Assert.IsNull(existingFonts.Parent);
        Assert.AreEqual("Georgia", themeOverride.Fonts!.Major.Latin.Typeface);
        Assert.IsNotNull(themeOverride.Formats);
    }

    [TestMethod]
    public void InitializeFromInherited_IsOneMutation_AndNoneChangesNothing()
    {
        var deck = new Deck();
        var themeOverride = new ThemeOverride();
        deck.Layout.ThemeOverride = themeOverride;
        long version = deck.Presentation.Version;

        themeOverride.InitializeFromInherited(ThemeComponents.None);
        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.IsTrue(themeOverride.IsEmpty);

        themeOverride.InitializeFromInherited(ThemeComponents.All);
        Assert.AreEqual(version + 1, deck.Presentation.Version);
        Assert.IsFalse(themeOverride.IsEmpty);
    }

    [TestMethod]
    public void InitializeFromInherited_OnANotesSlide_CopiesTheThemeOfTheNotesMaster()
    {
        var deck = new Deck();
        deck.NotesMaster.Theme = NewTheme("Notes", s_otherAccent);
        deck.Master.Theme = NewTheme("Slides", s_masterAccent);
        var themeOverride = new ThemeOverride();
        deck.NotesSlide.ThemeOverride = themeOverride;

        themeOverride.InitializeFromInherited(ThemeComponents.Colors);

        Assert.AreEqual(s_otherAccent, themeOverride.Colors!.Accent1);
        Assert.IsNull(themeOverride.Fonts);
        Assert.IsNull(themeOverride.Formats);
    }

    [TestMethod]
    public void InitializeFromInherited_RefusesAnOverrideThatHasNothingToInheritFrom_AndChangesNothing()
    {
        var deck = new Deck();
        var detached = new ThemeOverride();
        var onSlide = new ThemeOverride();
        deck.Slide.ThemeOverride = onSlide;
        var orphanLayout = new SlideLayout(deck.Presentation);
        var onOrphanLayout = new ThemeOverride();
        orphanLayout.ThemeOverride = onOrphanLayout;

        // A slide's layout is not part of the model yet (T07.09.01), so a slide has nothing to inherit from.
        foreach (ThemeOverride themeOverride in new[] { detached, onSlide, onOrphanLayout })
        {
            _ = Assert.ThrowsExactly<InvalidOperationException>(() => themeOverride.InitializeFromInherited(ThemeComponents.All));
            Assert.IsTrue(themeOverride.IsEmpty);
        }

        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var notes = new NotesSlide(presentation);
        var onNotes = new ThemeOverride();
        notes.ThemeOverride = onNotes;
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => onNotes.InitializeFromInherited(ThemeComponents.Colors));
        Assert.IsTrue(onNotes.IsEmpty);
    }

    [TestMethod]
    public void InitializeFromInherited_RefusesUndefinedBits()
    {
        var deck = new Deck();
        var themeOverride = new ThemeOverride();
        deck.Layout.ThemeOverride = themeOverride;

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => themeOverride.InitializeFromInherited((ThemeComponents)8));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => themeOverride.InitializeFromInherited(ThemeComponents.Colors | (ThemeComponents)16));
        Assert.IsTrue(themeOverride.IsEmpty);
    }

    [TestMethod]
    public void RollingBackInitializeFromInherited_RestoresTheComponentsItReplaced()
    {
        var deck = new Deck();
        var existing = new ColorScheme { Name = "Own colors" };
        var themeOverride = new ThemeOverride { Colors = existing };
        deck.Layout.ThemeOverride = themeOverride;

        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            themeOverride.InitializeFromInherited(ThemeComponents.All);
            Assert.AreNotSame(existing, themeOverride.Colors);
            Assert.IsNotNull(themeOverride.Fonts);
            transaction.Rollback();
        }

        Assert.AreSame(existing, themeOverride.Colors);
        Assert.AreSame(themeOverride, existing.Parent);
        Assert.IsNull(themeOverride.Fonts);
        Assert.IsNull(themeOverride.Formats);
    }

    // ---- The theme a slide inherits ----

    [TestMethod]
    public void TheInheritedThemeOfASlide_TakesEachComponentFromTheLayoutOverrideOrElseTheMaster()
    {
        var master = new Theme { Name = "Master" };
        var layoutColors = new ColorScheme { Name = "Layout colors" };
        var layoutOverride = new ThemeOverride { Colors = layoutColors };

        var withLayout = new InheritedTheme(master, layoutOverride);
        var withoutLayout = new InheritedTheme(master, null);

        Assert.AreSame(layoutColors, withLayout.Colors);
        Assert.AreSame(master.Fonts, withLayout.Fonts);
        Assert.AreSame(master.Formats, withLayout.Formats);
        Assert.AreSame(master.Colors, withoutLayout.Colors);
        Assert.AreSame(master.Fonts, withoutLayout.Fonts);
        Assert.AreSame(master.Formats, withoutLayout.Formats);
    }

    [TestMethod]
    public void TheInheritedThemeOfALayout_IsTheThemeOfItsMaster_NotItsOwnOverride()
    {
        var deck = new Deck();
        deck.Master.Theme = NewTheme("Master", s_masterAccent);
        var themeOverride = new ThemeOverride { Colors = new ColorScheme { Name = "Own" } };
        deck.Layout.ThemeOverride = themeOverride;

        InheritedTheme inherited = PageThemeOverride.FindInherited(themeOverride);

        Assert.AreSame(deck.Master.Theme, inherited.Master);
        Assert.IsNull(inherited.LayoutOverride);
        Assert.AreSame(deck.Master.Theme.Colors, inherited.Colors);
    }
}
