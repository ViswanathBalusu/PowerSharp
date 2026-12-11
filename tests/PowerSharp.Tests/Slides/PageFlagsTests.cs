// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Slides;

/// <summary>
/// Tests of the presentation settings and the page flags (T07.01.05, FR-DOM-003, FR-DOM-026, FR-DOM-027, FR-DOM-031,
/// FR-DOM-032, FR-DOM-040, FR-DOM-041, FR-DOM-055, SR-DOM-001, SR-DOM-021).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-003")]
[Requirement("FR-DOM-026")]
[Requirement("FR-DOM-027")]
[Requirement("FR-DOM-031")]
[Requirement("FR-DOM-040")]
[Requirement("FR-DOM-041")]
[Requirement("FR-DOM-055")]
public sealed class PageFlagsTests
{
    private static readonly string[] s_schemaTokens =
    [
        "title", "tx", "twoColTx", "tbl", "txAndChart", "chartAndTx", "dgm", "chart", "txAndClipArt", "clipArtAndTx",
        "titleOnly", "blank", "txAndObj", "objAndTx", "objOnly", "obj", "txAndMedia", "mediaAndTx", "objOverTx", "txOverObj",
        "txAndTwoObj", "twoObjAndTx", "twoObjOverTx", "fourObj", "vertTx", "clipArtAndVertTx", "vertTitleAndTx",
        "vertTitleAndTxOverChart", "twoObj", "objAndTwoObj", "twoObjAndObj", "cust", "secHead", "twoTxTwoObj", "objTx", "picTx",
    ];

    // ---- Fixtures ----

    /// <summary>A stand-in for the slide collection and first slide number of the presentation (T07.01.02, T07.01.04).</summary>
    private sealed class FakePositions : ISlidePositions
    {
        public List<Slide> Slides { get; } = [];

        public int FirstSlideNumber { get; set; } = 1;

        public int IndexOf(Slide slide)
        {
            return Slides.IndexOf(slide);
        }
    }

    private static (Presentation Presentation, TPage Page) AttachedPage<TPage>(Func<Presentation, TPage> create)
        where TPage : SlideBase
    {
        var presentation = new Presentation();
        var pages = new TestPageCollection<SlideBase>(presentation);
        TPage page = create(presentation);
        pages.Add(page);
        return (presentation, page);
    }

    private static (Presentation Presentation, PresentationSettings Settings) AttachedSettings()
    {
        var presentation = new Presentation();
        var settings = new PresentationSettings();
        settings.AttachTo(presentation);
        return (presentation, settings);
    }

    private static void AssertSequence(IEnumerable<int> actual, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static (FakePositions Positions, Slide[] Slides) ThreeSlides()
    {
        var presentation = new Presentation();
        var positions = new FakePositions();
        Slide[] slides = [new Slide(presentation), new Slide(presentation), new Slide(presentation)];
        foreach (Slide slide in slides)
        {
            positions.Slides.Add(slide);
            slide.Positions = positions;
        }

        return (positions, slides);
    }

    // ---- PresentationSettings: defaults ----

    [TestMethod]
    public void Settings_New_DeclareNothing()
    {
        var settings = new PresentationSettings();

        Assert.IsNull(settings.ServerZoom);
        Assert.IsNull(settings.ShowSpecialPlaceholdersOnTitleSlide);
        Assert.IsNull(settings.RightToLeft);
        Assert.IsNull(settings.RemovePersonalInfoOnSave);
        Assert.IsNull(settings.CompatibilityMode);
        Assert.IsNull(settings.StrictFirstAndLastChars);
        Assert.IsNull(settings.EmbedTrueTypeFonts);
        Assert.IsNull(settings.SaveSubsetFonts);
        Assert.IsNull(settings.AutoCompressPictures);
        Assert.IsNull(settings.BookmarkIdSeed);
    }

    [TestMethod]
    public void Settings_Undeclared_EffectiveValuesAreTheSchemaDefaults()
    {
        var settings = new PresentationSettings();

        Assert.AreEqual(Ratio.FromPercent(50), settings.EffectiveServerZoom);
        Assert.AreEqual(50_000, settings.EffectiveServerZoom.Units);
        Assert.IsTrue(settings.EffectiveShowSpecialPlaceholdersOnTitleSlide);
        Assert.IsFalse(settings.EffectiveRightToLeft);
        Assert.IsFalse(settings.EffectiveRemovePersonalInfoOnSave);
        Assert.IsFalse(settings.EffectiveCompatibilityMode);
        Assert.IsTrue(settings.EffectiveStrictFirstAndLastChars);
        Assert.IsFalse(settings.EffectiveEmbedTrueTypeFonts);
        Assert.IsFalse(settings.EffectiveSaveSubsetFonts);
        Assert.IsTrue(settings.EffectiveAutoCompressPictures);
        Assert.AreEqual(1u, settings.EffectiveBookmarkIdSeed);
    }

    [TestMethod]
    public void Settings_Declared_EffectiveValuesFollowAndDefaultsStayDeclared()
    {
        var settings = new PresentationSettings
        {
            ServerZoom = Ratio.FromPercent(75),
            ShowSpecialPlaceholdersOnTitleSlide = false,
            RightToLeft = true,
            RemovePersonalInfoOnSave = true,
            CompatibilityMode = true,
            StrictFirstAndLastChars = false,
            EmbedTrueTypeFonts = true,
            SaveSubsetFonts = true,
            AutoCompressPictures = false,
            BookmarkIdSeed = 42u,
        };

        Assert.AreEqual(Ratio.FromPercent(75), settings.EffectiveServerZoom);
        Assert.IsFalse(settings.EffectiveShowSpecialPlaceholdersOnTitleSlide);
        Assert.IsTrue(settings.EffectiveRightToLeft);
        Assert.IsTrue(settings.EffectiveRemovePersonalInfoOnSave);
        Assert.IsTrue(settings.EffectiveCompatibilityMode);
        Assert.IsFalse(settings.EffectiveStrictFirstAndLastChars);
        Assert.IsTrue(settings.EffectiveEmbedTrueTypeFonts);
        Assert.IsTrue(settings.EffectiveSaveSubsetFonts);
        Assert.IsFalse(settings.EffectiveAutoCompressPictures);
        Assert.AreEqual(42u, settings.EffectiveBookmarkIdSeed);

        // A value equal to the default is still a declared value (it round-trips as written).
        settings.ServerZoom = Ratio.FromPercent(50);
        settings.AutoCompressPictures = true;
        settings.BookmarkIdSeed = 1u;
        Assert.AreEqual(Ratio.FromPercent(50), settings.ServerZoom);
        Assert.AreEqual(true, settings.AutoCompressPictures);
        Assert.AreEqual(1u, settings.BookmarkIdSeed);
    }

    // ---- PresentationSettings: versions ----

    [TestMethod]
    public void Settings_EverySetter_IncrementsVersionOnce()
    {
        (Presentation presentation, PresentationSettings settings) = AttachedSettings();
        Action[] setters =
        [
            () => settings.ServerZoom = Ratio.FromPercent(10),
            () => settings.ShowSpecialPlaceholdersOnTitleSlide = false,
            () => settings.RightToLeft = true,
            () => settings.RemovePersonalInfoOnSave = true,
            () => settings.CompatibilityMode = true,
            () => settings.StrictFirstAndLastChars = false,
            () => settings.EmbedTrueTypeFonts = true,
            () => settings.SaveSubsetFonts = true,
            () => settings.AutoCompressPictures = false,
            () => settings.BookmarkIdSeed = 7u,
        ];

        foreach (Action setter in setters)
        {
            long before = presentation.Version;
            setter();
            Assert.AreEqual(before + 1, presentation.Version);
            long after = presentation.Version;
            setter();
            Assert.AreEqual(after, presentation.Version, "Assigning the current value must not record a change.");
        }
    }

    [TestMethod]
    public void Settings_ClearingADeclaredValue_IsAChange()
    {
        (Presentation presentation, PresentationSettings settings) = AttachedSettings();
        settings.RightToLeft = false;
        long before = presentation.Version;

        settings.RightToLeft = null;
        settings.RightToLeft = null;

        Assert.IsNull(settings.RightToLeft);
        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void Settings_Change_IsReportedAsAPropertyChangeOfTheSettings()
    {
        (Presentation presentation, PresentationSettings settings) = AttachedSettings();
        var changes = new List<PresentationChange>();
        presentation.VersionStamp.Changed += changes.Add;

        settings.CompatibilityMode = true;

        Assert.AreEqual(1, changes.Count);
        Assert.AreEqual(ChangeKind.Property, changes[0].Kind);
        Assert.AreSame(settings, changes[0].Node);
    }

    [TestMethod]
    public void Settings_SetWhileDetached_IsKeptWithoutVersion()
    {
        var settings = new PresentationSettings();

        settings.EmbedTrueTypeFonts = true;

        Assert.AreEqual(true, settings.EmbedTrueTypeFonts);
        Assert.IsNull(settings.Presentation);
    }

    [TestMethod]
    public void Settings_BookmarkIdSeed_AcceptsTheSchemaRangeOnly()
    {
        (Presentation presentation, PresentationSettings settings) = AttachedSettings();

        settings.BookmarkIdSeed = 1u;
        settings.BookmarkIdSeed = 2147483647u;
        Assert.AreEqual(2147483647u, settings.BookmarkIdSeed);
        long before = presentation.Version;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => settings.BookmarkIdSeed = 0u);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => settings.BookmarkIdSeed = 2147483648u);

        Assert.AreEqual(2147483647u, settings.BookmarkIdSeed);
        Assert.AreEqual(before, presentation.Version);
    }

    // ---- Slide: Hidden ----

    [TestMethod]
    public void Hidden_Default_IsFalseAndSetIncrementsVersionOnce()
    {
        (Presentation presentation, Slide slide) = AttachedPage(static p => new Slide(p));
        Assert.IsFalse(slide.Hidden);
        long before = presentation.Version;

        slide.Hidden = true;
        slide.Hidden = true;

        Assert.IsTrue(slide.Hidden);
        Assert.AreEqual(before + 1, presentation.Version);

        slide.Hidden = false;

        Assert.IsFalse(slide.Hidden);
        Assert.AreEqual(before + 2, presentation.Version);
    }

    // ---- Slide: Index and Number ----

    [TestMethod]
    public void IndexAndNumber_NotInTheSlideList_AreMinusOne()
    {
        var slide = new Slide(new Presentation());

        Assert.AreEqual(-1, slide.Index);
        Assert.AreEqual(-1, slide.Number);

        slide.Positions = new FakePositions();

        Assert.AreEqual(-1, slide.Index);
        Assert.AreEqual(-1, slide.Number);
    }

    [TestMethod]
    public void Number_IsFirstSlideNumberPlusIndex()
    {
        (_, Slide[] slides) = ThreeSlides();

        AssertSequence(slides.Select(static s => s.Index), 0, 1, 2);
        AssertSequence(slides.Select(static s => s.Number), 1, 2, 3);
    }

    [TestMethod]
    public void Number_HiddenSlides_KeepTheirNumberAndPosition()
    {
        (_, Slide[] slides) = ThreeSlides();

        slides[1].Hidden = true;

        AssertSequence(slides.Select(static s => s.Index), 0, 1, 2);
        AssertSequence(slides.Select(static s => s.Number), 1, 2, 3);
    }

    [TestMethod]
    [DataRow(0, new[] { 0, 1, 2 })]
    [DataRow(1, new[] { 1, 2, 3 })]
    [DataRow(5, new[] { 5, 6, 7 })]
    [DataRow(9999, new[] { 9999, 10000, 10001 })]
    public void Number_FollowsFirstSlideNumberChanges(int first, int[] expected)
    {
        (FakePositions positions, Slide[] slides) = ThreeSlides();

        positions.FirstSlideNumber = first;

        CollectionAssert.AreEqual(expected, slides.Select(static s => s.Number).ToArray());
    }

    [TestMethod]
    public void IndexAndNumber_FollowMovesAndRemovals()
    {
        (FakePositions positions, Slide[] slides) = ThreeSlides();
        positions.FirstSlideNumber = 3;

        positions.Slides.Remove(slides[0]);
        positions.Slides.Add(slides[0]);

        Assert.AreEqual(0, slides[1].Index);
        Assert.AreEqual(3, slides[1].Number);
        Assert.AreEqual(2, slides[0].Index);
        Assert.AreEqual(5, slides[0].Number);

        positions.Slides.Remove(slides[2]);

        Assert.AreEqual(-1, slides[2].Index);
        Assert.AreEqual(-1, slides[2].Number);
        Assert.AreEqual(4, slides[0].Number);
    }

    [TestMethod]
    public void IndexAndNumber_AreDerivedAndNeverRecordAChange()
    {
        (Presentation presentation, Slide slide) = AttachedPage(static p => new Slide(p));
        slide.Positions = new FakePositions { Slides = { slide } };
        long before = presentation.Version;

        _ = slide.Index;
        _ = slide.Number;

        Assert.AreEqual(before, presentation.Version);
        Assert.IsNull(typeof(Slide).GetProperty(nameof(Slide.Index))!.GetSetMethod(nonPublic: true));
        Assert.IsNull(typeof(Slide).GetProperty(nameof(Slide.Number))!.GetSetMethod(nonPublic: true));
    }

    // ---- ShowMasterShapes and ShowMasterPlaceholderAnimations (slides, layouts, notes slides) ----

    [TestMethod]
    public void ShowMasterFlags_Slide_DefaultTrueAndSetIncrementsVersionOnce()
    {
        (Presentation presentation, Slide slide) = AttachedPage(static p => new Slide(p));

        AssertFlagsBehave(presentation, slide, static s => s.ShowMasterShapes, static (s, v) => s.ShowMasterShapes = v);
        AssertFlagsBehave(
            presentation,
            slide,
            static s => s.ShowMasterPlaceholderAnimations,
            static (s, v) => s.ShowMasterPlaceholderAnimations = v);
    }

    [TestMethod]
    public void ShowMasterFlags_Layout_DefaultTrueAndSetIncrementsVersionOnce()
    {
        (Presentation presentation, SlideLayout layout) = AttachedPage(static p => new SlideLayout(p));

        AssertFlagsBehave(presentation, layout, static s => s.ShowMasterShapes, static (s, v) => s.ShowMasterShapes = v);
        AssertFlagsBehave(
            presentation,
            layout,
            static s => s.ShowMasterPlaceholderAnimations,
            static (s, v) => s.ShowMasterPlaceholderAnimations = v);
    }

    [TestMethod]
    public void ShowMasterFlags_NotesSlide_DefaultTrueAndSetIncrementsVersionOnce()
    {
        (Presentation presentation, NotesSlide notes) = AttachedPage(static p => new NotesSlide(p));

        AssertFlagsBehave(presentation, notes, static s => s.ShowMasterShapes, static (s, v) => s.ShowMasterShapes = v);
        AssertFlagsBehave(
            presentation,
            notes,
            static s => s.ShowMasterPlaceholderAnimations,
            static (s, v) => s.ShowMasterPlaceholderAnimations = v);
    }

    [TestMethod]
    public void ShowMasterFlags_AreIndependentOfEachOtherAndOfHidden()
    {
        (_, Slide slide) = AttachedPage(static p => new Slide(p));

        slide.ShowMasterShapes = false;

        Assert.IsTrue(slide.ShowMasterPlaceholderAnimations);
        Assert.IsFalse(slide.Hidden);

        slide.Hidden = true;

        Assert.IsFalse(slide.ShowMasterShapes);
        Assert.IsTrue(slide.ShowMasterPlaceholderAnimations);
    }

    [TestMethod]
    public void ShowMasterFlags_MastersHaveNone()
    {
        Assert.IsNull(typeof(SlideMaster).GetProperty(nameof(Slide.ShowMasterShapes)));
        Assert.IsNull(typeof(NotesMaster).GetProperty(nameof(Slide.ShowMasterShapes)));
        Assert.IsNull(typeof(HandoutMaster).GetProperty(nameof(Slide.ShowMasterShapes)));
    }

    private static void AssertFlagsBehave<TPage>(
        Presentation presentation,
        TPage page,
        Func<TPage, bool> getter,
        Action<TPage, bool> setter)
        where TPage : SlideBase
    {
        Assert.IsTrue(getter(page), page.GetType().Name + " default");
        long before = presentation.Version;

        setter(page, true);
        Assert.AreEqual(before, presentation.Version, "Assigning the default must not record a change.");

        setter(page, false);
        setter(page, false);
        Assert.IsFalse(getter(page));
        Assert.AreEqual(before + 1, presentation.Version);

        setter(page, true);
        Assert.IsTrue(getter(page));
        Assert.AreEqual(before + 2, presentation.Version);
    }

    // ---- Layout: LayoutType ----

    [TestMethod]
    public void LayoutType_New_IsCustomWithTheCustToken()
    {
        var layout = new SlideLayout(new Presentation());

        Assert.AreEqual(SlideLayoutType.Custom, layout.LayoutType);
        Assert.AreEqual("cust", layout.LayoutTypeToken);
    }

    [TestMethod]
    public void SlideLayoutType_HasThe36SchemaMembersPlusUnknownInSchemaOrder()
    {
        SlideLayoutType[] members = Enum.GetValues<SlideLayoutType>();

        Assert.AreEqual(37, members.Length);
        for (int i = 0; i < members.Length; i++)
        {
            Assert.AreEqual(i, (int)members[i]);
        }

        Assert.AreEqual(SlideLayoutType.Unknown, members[36]);
        Assert.AreEqual(36, s_schemaTokens.Length);
        Assert.AreEqual(36, s_schemaTokens.Distinct(StringComparer.Ordinal).Count());
    }

    [TestMethod]
    public void LayoutType_EverySchemaMember_MapsToItsTokenAndBack()
    {
        for (int i = 0; i < s_schemaTokens.Length; i++)
        {
            var type = (SlideLayoutType)i;
            Assert.AreEqual(s_schemaTokens[i], SlideLayoutTypeTokens.ToToken(type), type.ToString());
            Assert.AreEqual(type, SlideLayoutTypeTokens.Parse(s_schemaTokens[i]), s_schemaTokens[i]);
        }
    }

    [TestMethod]
    public void LayoutType_Set_UpdatesTokenAndIncrementsVersionOnce()
    {
        (Presentation presentation, SlideLayout layout) = AttachedPage(static p => new SlideLayout(p));
        long before = presentation.Version;

        layout.LayoutType = SlideLayoutType.TwoTextAndTwoObjects;
        layout.LayoutType = SlideLayoutType.TwoTextAndTwoObjects;

        Assert.AreEqual(SlideLayoutType.TwoTextAndTwoObjects, layout.LayoutType);
        Assert.AreEqual("twoTxTwoObj", layout.LayoutTypeToken);
        Assert.AreEqual(before + 1, presentation.Version);

        layout.LayoutType = SlideLayoutType.Custom;

        Assert.AreEqual("cust", layout.LayoutTypeToken);
        Assert.AreEqual(before + 2, presentation.Version);
    }

    [TestMethod]
    public void LayoutType_SetCustomWhenCustom_DoesNotIncrementVersion()
    {
        (Presentation presentation, SlideLayout layout) = AttachedPage(static p => new SlideLayout(p));
        long before = presentation.Version;

        layout.LayoutType = SlideLayoutType.Custom;

        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void LayoutType_FromToken_ChoosesTheMemberForEverySchemaToken()
    {
        var layout = new SlideLayout(new Presentation());

        for (int i = 0; i < s_schemaTokens.Length; i++)
        {
            layout.SetLayoutTypeFromToken(s_schemaTokens[i]);

            Assert.AreEqual((SlideLayoutType)i, layout.LayoutType, s_schemaTokens[i]);
            Assert.AreEqual(s_schemaTokens[i], layout.LayoutTypeToken);
        }
    }

    [TestMethod]
    [DataRow("fancy")]
    [DataRow("Title")]
    [DataRow("CUST")]
    [DataRow("")]
    [DataRow(" title")]
    [DataRow("x:custom")]
    public void LayoutType_UnknownToken_IsUnknownAndKeepsItsSpelling(string token)
    {
        (Presentation presentation, SlideLayout layout) = AttachedPage(static p => new SlideLayout(p));
        long before = presentation.Version;

        layout.SetLayoutTypeFromToken(token);

        Assert.AreEqual(SlideLayoutType.Unknown, layout.LayoutType);
        Assert.AreEqual(token, layout.LayoutTypeToken);
        Assert.AreEqual(before + 1, presentation.Version);

        layout.SetLayoutTypeFromToken(token);
        layout.LayoutType = SlideLayoutType.Unknown;

        Assert.AreEqual(token, layout.LayoutTypeToken);
        Assert.AreEqual(before + 1, presentation.Version, "The same token must not record a second change.");
    }

    [TestMethod]
    public void LayoutType_UnknownToken_ChangingTheSpellingIsAChange()
    {
        (Presentation presentation, SlideLayout layout) = AttachedPage(static p => new SlideLayout(p));
        layout.SetLayoutTypeFromToken("fancy");
        long before = presentation.Version;

        layout.SetLayoutTypeFromToken("Fancy");

        Assert.AreEqual("Fancy", layout.LayoutTypeToken);
        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void LayoutType_AssigningAKnownTypeReplacesAnUnknownToken()
    {
        var layout = new SlideLayout(new Presentation());
        layout.SetLayoutTypeFromToken("fancy");

        layout.LayoutType = SlideLayoutType.Blank;

        Assert.AreEqual(SlideLayoutType.Blank, layout.LayoutType);
        Assert.AreEqual("blank", layout.LayoutTypeToken);
    }

    [TestMethod]
    public void LayoutType_SettingAKnownTokenOverAnUnknownOne_IsAChange()
    {
        (Presentation presentation, SlideLayout layout) = AttachedPage(static p => new SlideLayout(p));
        layout.SetLayoutTypeFromToken("fancy");
        long before = presentation.Version;

        layout.SetLayoutTypeFromToken("cust");

        Assert.AreEqual(SlideLayoutType.Custom, layout.LayoutType);
        Assert.AreEqual("cust", layout.LayoutTypeToken);
        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void LayoutType_AssigningUnknownOverAKnownType_Throws()
    {
        (Presentation presentation, SlideLayout layout) = AttachedPage(static p => new SlideLayout(p));
        layout.LayoutType = SlideLayoutType.Title;
        long before = presentation.Version;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.LayoutType = SlideLayoutType.Unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.LayoutType = (SlideLayoutType)99);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.LayoutType = (SlideLayoutType)(-1));

        Assert.AreEqual(SlideLayoutType.Title, layout.LayoutType);
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void LayoutType_NullToken_Throws()
    {
        var layout = new SlideLayout(new Presentation());

        Assert.ThrowsExactly<ArgumentNullException>(() => layout.SetLayoutTypeFromToken(null!));
    }

    // ---- Layout: MatchingName, Preserve, UserDrawn ----

    [TestMethod]
    public void MatchingName_DefaultNull_SetOrdinalAndIncrementsVersionOnce()
    {
        (Presentation presentation, SlideLayout layout) = AttachedPage(static p => new SlideLayout(p));
        Assert.IsNull(layout.MatchingName);
        long before = presentation.Version;

        layout.MatchingName = "Title Slide";
        layout.MatchingName = "Title Slide";
        Assert.AreEqual("Title Slide", layout.MatchingName);
        Assert.AreEqual(before + 1, presentation.Version);

        layout.MatchingName = "title slide";
        Assert.AreEqual(before + 2, presentation.Version);

        layout.MatchingName = string.Empty;
        Assert.AreEqual(string.Empty, layout.MatchingName);
        layout.MatchingName = null;
        Assert.IsNull(layout.MatchingName);
        Assert.AreEqual(before + 4, presentation.Version);
    }

    [TestMethod]
    public void LayoutPreserveAndUserDrawn_DefaultFalse_SetIncrementsVersionOnce()
    {
        (Presentation presentation, SlideLayout layout) = AttachedPage(static p => new SlideLayout(p));
        Assert.IsFalse(layout.Preserve);
        Assert.IsFalse(layout.UserDrawn);
        long before = presentation.Version;

        layout.Preserve = true;
        layout.Preserve = true;
        Assert.IsTrue(layout.Preserve);
        Assert.IsFalse(layout.UserDrawn);
        Assert.AreEqual(before + 1, presentation.Version);

        layout.UserDrawn = true;
        layout.UserDrawn = true;
        Assert.IsTrue(layout.UserDrawn);
        Assert.AreEqual(before + 2, presentation.Version);

        layout.Preserve = false;
        layout.UserDrawn = false;
        Assert.IsFalse(layout.Preserve);
        Assert.IsFalse(layout.UserDrawn);
        Assert.AreEqual(before + 4, presentation.Version);
    }

    // ---- Master: Preserve ----

    [TestMethod]
    public void MasterPreserve_DefaultFalse_SetIncrementsVersionOnce()
    {
        (Presentation presentation, SlideMaster master) = AttachedPage(static p => new SlideMaster(p));
        Assert.IsFalse(master.Preserve);
        long before = presentation.Version;

        master.Preserve = true;
        master.Preserve = true;

        Assert.IsTrue(master.Preserve);
        Assert.AreEqual(before + 1, presentation.Version);

        master.Preserve = false;

        Assert.IsFalse(master.Preserve);
        Assert.AreEqual(before + 2, presentation.Version);
    }

    // ---- Names (FR-DOM-032) ----

    [TestMethod]
    public void Names_NeedNotBeUnique()
    {
        var presentation = new Presentation();
        var pages = new TestPageCollection<SlideBase>(presentation);
        var first = new Slide(presentation);
        var second = new Slide(presentation);
        pages.Add(first);
        pages.Add(second);

        first.Name = "Same";
        second.Name = "Same";

        Assert.AreEqual("Same", first.Name);
        Assert.AreEqual("Same", second.Name);
    }
}
