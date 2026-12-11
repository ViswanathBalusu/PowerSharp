// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Views;

/// <summary>
/// Tests of the view properties: defaults, the tokens of <c>ST_ViewType</c> and <c>ST_SplitterBarState</c>, the scale ratios
/// and the maintenance of the outline collapse list (T07.08.01, FR-DOM-240..244, FR-DOM-024, SR-DOM-090..094).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-240")]
[Requirement("FR-DOM-241")]
[Requirement("FR-DOM-242")]
[Requirement("FR-DOM-243")]
[Requirement("FR-DOM-244")]
public sealed class ViewPropertiesTests
{
    // ---- Fixtures ----

    private static Presentation NewDeck(out Slide[] slides)
    {
        var presentation = new Presentation();
        slides = [new Slide(presentation) { PageId = 256 }, new Slide(presentation) { PageId = 257 }, new Slide(presentation) { PageId = 258 }];
        foreach (Slide slide in slides)
        {
            presentation.Slides.AttachLast(slide);
        }

        return presentation;
    }

    // ---- The view properties of a presentation ----

    [TestMethod]
    public void ViewProperties_AreOwnedByThePresentationAndReadingThemChangesNothing()
    {
        var presentation = new Presentation();

        ViewProperties view = presentation.ViewProperties;

        Assert.AreSame(view, presentation.ViewProperties);
        Assert.AreSame(presentation, view.Presentation);
        Assert.IsNull(view.Parent);
        Assert.AreEqual(0L, presentation.Version);
        Assert.IsNull(typeof(Presentation).GetProperty(nameof(Presentation.ViewProperties))!.GetSetMethod(nonPublic: false));
    }

    [TestMethod]
    public void ViewProperties_DefaultsDeclareNothingAndEffectiveValuesAreTheSchemaDefaults()
    {
        ViewProperties view = new Presentation().ViewProperties;

        Assert.AreEqual(ViewType.NotDefined, view.LastView);
        Assert.AreEqual(ViewType.Slide, view.EffectiveLastView);
        Assert.IsNull(view.ShowComments);
        Assert.IsTrue(view.EffectiveShowComments);
        Assert.IsNull(view.Normal);
        Assert.IsNull(view.Slide);
        Assert.IsNull(view.Notes);
        Assert.IsNull(view.Outline);
        Assert.IsNull(view.NotesText);
        Assert.IsNull(view.Sorter);
        Assert.IsNull(view.GridSpacing);
    }

    [TestMethod]
    public void ViewProperties_SettersKeepDeclaredValuesAndReportOneMutationEach()
    {
        var presentation = new Presentation();
        ViewProperties view = presentation.ViewProperties;

        view.LastView = ViewType.Outline;
        view.ShowComments = false;
        view.GridSpacing = new Size2D(new Length(90_000), new Length(90_000));

        Assert.AreEqual(ViewType.Outline, view.LastView);
        Assert.AreEqual(ViewType.Outline, view.EffectiveLastView);
        Assert.AreEqual(false, view.ShowComments);
        Assert.IsFalse(view.EffectiveShowComments);
        Assert.AreEqual(new Size2D(new Length(90_000), new Length(90_000)), view.GridSpacing);
        Assert.AreEqual(3L, presentation.Version);
    }

    [TestMethod]
    public void ViewProperties_AssigningTheCurrentValueChangesNothing()
    {
        var presentation = new Presentation();
        ViewProperties view = presentation.ViewProperties;
        view.LastView = ViewType.Notes;
        view.ShowComments = true;
        long version = presentation.Version;

        view.LastView = ViewType.Notes;
        view.ShowComments = true;
        view.GridSpacing = null;

        Assert.AreEqual(version, presentation.Version);
        Assert.AreEqual(true, view.ShowComments);
        Assert.IsTrue(view.EffectiveShowComments);
    }

    [TestMethod]
    public void ViewProperties_LastViewRejectsAValueThatIsNotAMember()
    {
        ViewProperties view = new Presentation().ViewProperties;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => view.LastView = (ViewType)99);
        Assert.AreEqual(ViewType.NotDefined, view.LastView);
    }

    [TestMethod]
    [DataRow(-1L, 0L)]
    [DataRow(0L, -1L)]
    [DataRow(27_273_042_316_901L, 0L)]
    [DataRow(0L, 27_273_042_316_901L)]
    public void ViewProperties_GridSpacingRejectsExtentsOutsideThePositiveCoordinateRange(long width, long height)
    {
        ViewProperties view = new Presentation().ViewProperties;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => view.GridSpacing = new Size2D(new Length(width), new Length(height)));
        Assert.IsNull(view.GridSpacing);
    }

    [TestMethod]
    public void ViewProperties_GridSpacingAcceptsTheLimits()
    {
        ViewProperties view = new Presentation().ViewProperties;

        view.GridSpacing = new Size2D(Length.Zero, Length.MaxCoordinate);

        Assert.AreEqual(new Size2D(Length.Zero, Length.MaxCoordinate), view.GridSpacing);
    }

    // ---- Tokens ----

    [TestMethod]
    public void ViewType_TokensMapOneToOneToTheEightSchemaValues()
    {
        string[] tokens = ["sldView", "sldMasterView", "notesView", "handoutView", "notesMasterView", "outlineView", "sldSorterView", "sldThumbnailView"];

        for (int i = 0; i < tokens.Length; i++)
        {
            var type = (ViewType)(i + 1);

            Assert.AreEqual(tokens[i], ViewTokens.ToToken(type));
            Assert.IsTrue(ViewTokens.TryParse(tokens[i], out ViewType parsed), tokens[i]);
            Assert.AreEqual(type, parsed);
        }

        Assert.AreEqual(8, Enum.GetValues<ViewType>().Length - 1);
    }

    [TestMethod]
    public void ViewType_NotDefinedWritesNoTokenAndUnknownTokensAreNotParsed()
    {
        Assert.IsNull(ViewTokens.ToToken(ViewType.NotDefined));
        Assert.IsFalse(ViewTokens.TryParse("SldView", out ViewType caseChanged));
        Assert.AreEqual(ViewType.NotDefined, caseChanged);
        Assert.IsFalse(ViewTokens.TryParse(string.Empty, out ViewType empty));
        Assert.AreEqual(ViewType.NotDefined, empty);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ViewTokens.ToToken((ViewType)99));
        Assert.ThrowsExactly<ArgumentNullException>(() => ViewTokens.TryParse(null!, out ViewType _));
    }

    [TestMethod]
    public void SplitterBarState_TokensMapOneToOneAndUnknownFallsBackToRestored()
    {
        Assert.AreEqual("minimized", ViewTokens.ToToken(SplitterBarState.Minimized));
        Assert.AreEqual("restored", ViewTokens.ToToken(SplitterBarState.Restored));
        Assert.AreEqual("maximized", ViewTokens.ToToken(SplitterBarState.Maximized));
        Assert.IsTrue(ViewTokens.TryParse("maximized", out SplitterBarState maximized));
        Assert.AreEqual(SplitterBarState.Maximized, maximized);
        Assert.IsFalse(ViewTokens.TryParse("Maximized", out SplitterBarState unknown));
        Assert.AreEqual(SplitterBarState.Restored, unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ViewTokens.ToToken((SplitterBarState)3));
    }

    // ---- Normal view ----

    [TestMethod]
    public void NormalView_DefaultsDeclareNothingAndEffectiveValuesAreTheSchemaDefaults()
    {
        var normal = new NormalViewProperties();

        Assert.IsNull(normal.ShowOutlineIcons);
        Assert.IsNull(normal.SnapVerticalSplitter);
        Assert.IsNull(normal.VerticalBarState);
        Assert.IsNull(normal.HorizontalBarState);
        Assert.IsNull(normal.PreferSingleView);
        Assert.IsNull(normal.RestoredLeft);
        Assert.IsNull(normal.RestoredTop);
        Assert.IsTrue(normal.EffectiveShowOutlineIcons);
        Assert.IsFalse(normal.EffectiveSnapVerticalSplitter);
        Assert.AreEqual(SplitterBarState.Restored, normal.EffectiveVerticalBarState);
        Assert.AreEqual(SplitterBarState.Restored, normal.EffectiveHorizontalBarState);
        Assert.IsFalse(normal.EffectivePreferSingleView);
    }

    [TestMethod]
    public void NormalView_SettersKeepDeclaredValuesIncludingDefaultOnes()
    {
        var presentation = new Presentation();
        var normal = new NormalViewProperties();
        presentation.ViewProperties.Normal = normal;
        long version = presentation.Version;

        normal.ShowOutlineIcons = true;
        normal.SnapVerticalSplitter = true;
        normal.VerticalBarState = SplitterBarState.Minimized;
        normal.HorizontalBarState = SplitterBarState.Restored;
        normal.PreferSingleView = true;
        normal.RestoredLeft = new RestoredRegion(Ratio.FromPercent(15.5));
        normal.RestoredTop = new RestoredRegion(new Ratio(75_000), false);

        Assert.AreEqual(true, normal.ShowOutlineIcons);
        Assert.IsTrue(normal.EffectiveSnapVerticalSplitter);
        Assert.AreEqual(SplitterBarState.Minimized, normal.EffectiveVerticalBarState);
        Assert.AreEqual(SplitterBarState.Restored, normal.HorizontalBarState);
        Assert.IsTrue(normal.EffectivePreferSingleView);
        Assert.AreEqual(15_500, normal.RestoredLeft!.Value.Size.Units);
        Assert.IsNull(normal.RestoredLeft.Value.AutoAdjust);
        Assert.IsTrue(normal.RestoredLeft.Value.EffectiveAutoAdjust);
        Assert.AreEqual(false, normal.RestoredTop!.Value.AutoAdjust);
        Assert.IsFalse(normal.RestoredTop.Value.EffectiveAutoAdjust);
        Assert.AreEqual(version + 7, presentation.Version);
    }

    [TestMethod]
    public void NormalView_BarStatesRejectValuesThatAreNotMembers()
    {
        var normal = new NormalViewProperties();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => normal.VerticalBarState = (SplitterBarState)7);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => normal.HorizontalBarState = (SplitterBarState)(-1));
        Assert.IsNull(normal.VerticalBarState);
        Assert.IsNull(normal.HorizontalBarState);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(100_001)]
    public void NormalView_RestoredRegionsRejectSizesOutsideZeroToOneHundredPercent(int units)
    {
        var normal = new NormalViewProperties();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => normal.RestoredLeft = new RestoredRegion(new Ratio(units)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => normal.RestoredTop = new RestoredRegion(new Ratio(units)));
        Assert.IsNull(normal.RestoredLeft);
        Assert.IsNull(normal.RestoredTop);
    }

    [TestMethod]
    public void NormalView_RestoredRegionsAcceptTheLimitsAndCanBeCleared()
    {
        var normal = new NormalViewProperties();

        normal.RestoredLeft = new RestoredRegion(Ratio.Zero);
        normal.RestoredTop = new RestoredRegion(Ratio.One);
        normal.RestoredLeft = null;

        Assert.IsNull(normal.RestoredLeft);
        Assert.AreEqual(Ratio.One, normal.RestoredTop!.Value.Size);
    }

    // ---- Slide and notes views ----

    [TestMethod]
    public void SlideView_DefaultsDeclareNothingAndEffectiveValuesAreTheSchemaDefaults()
    {
        var slideView = new CommonSlideViewProperties();

        Assert.IsNull(slideView.SnapToGrid);
        Assert.IsNull(slideView.SnapToObjects);
        Assert.IsNull(slideView.ShowGuides);
        Assert.IsTrue(slideView.EffectiveSnapToGrid);
        Assert.IsFalse(slideView.EffectiveSnapToObjects);
        Assert.IsFalse(slideView.EffectiveShowGuides);
    }

    [TestMethod]
    public void SlideView_SettersKeepDeclaredValues()
    {
        var presentation = new Presentation();
        var slideView = new CommonSlideViewProperties();
        presentation.ViewProperties.Slide = slideView;
        long version = presentation.Version;

        slideView.SnapToGrid = false;
        slideView.SnapToObjects = true;
        slideView.ShowGuides = true;
        slideView.SnapToGrid = false;

        Assert.IsFalse(slideView.EffectiveSnapToGrid);
        Assert.IsTrue(slideView.EffectiveSnapToObjects);
        Assert.IsTrue(slideView.EffectiveShowGuides);
        Assert.AreEqual(version + 3, presentation.Version);
    }

    // ---- Scale and origin ----

    [TestMethod]
    public void CommonView_DefaultsDeclareNothingAndEffectiveScaleIsOneToOne()
    {
        var slideView = new CommonSlideViewProperties();

        Assert.IsNull(slideView.VariableScale);
        Assert.IsNull(slideView.ScaleX);
        Assert.IsNull(slideView.ScaleY);
        Assert.IsNull(slideView.Origin);
        Assert.IsFalse(slideView.EffectiveVariableScale);
        Assert.AreEqual(new Rational(1, 1), slideView.EffectiveScaleX);
        Assert.AreEqual(new Rational(1, 1), slideView.EffectiveScaleY);
        Assert.AreEqual(Point2D.Zero, slideView.EffectiveOrigin);
    }

    [TestMethod]
    public void CommonView_ScaleRatiosAreKeptAsWritten()
    {
        var slideView = new CommonSlideViewProperties();

        slideView.ScaleX = new Rational(100, 100);
        slideView.ScaleY = new Rational(3, 4);

        Assert.AreEqual(new Rational(100, 100), slideView.ScaleX);
        Assert.AreNotEqual(new Rational(1, 1), slideView.ScaleX);
        Assert.IsTrue(slideView.EffectiveScaleX.ValueEquals(new Rational(1, 1)));
        Assert.AreEqual(0.75, slideView.EffectiveScaleY.ToDouble());
    }

    [TestMethod]
    public void CommonView_AScaleReadFromAFileIsKeptEvenWithAZeroDenominator()
    {
        var notesText = new NotesTextViewProperties();

        notesText.ScaleX = new Rational(5, 0);
        notesText.ScaleY = new Rational(-2, 3);

        Assert.AreEqual(new Rational(5, 0), notesText.ScaleX);
        Assert.AreEqual(new Rational(-2, 3), notesText.EffectiveScaleY);
    }

    [TestMethod]
    public void CommonView_OriginAndVariableScaleAreKeptForEveryViewKind()
    {
        var origin = new Point2D(new Length(-108), new Length(-72));
        CommonViewProperties[] views = [new CommonSlideViewProperties(), new OutlineViewProperties(), new NotesTextViewProperties(), new SorterViewProperties()];

        foreach (CommonViewProperties view in views)
        {
            view.Origin = origin;
            view.VariableScale = true;

            Assert.AreEqual(origin, view.EffectiveOrigin, view.GetType().Name);
            Assert.IsTrue(view.EffectiveVariableScale, view.GetType().Name);
        }
    }

    [TestMethod]
    public void SorterView_ShowFormattingDefaultsToTrue()
    {
        var sorter = new SorterViewProperties();

        Assert.IsNull(sorter.ShowFormatting);
        Assert.IsTrue(sorter.EffectiveShowFormatting);

        sorter.ShowFormatting = false;

        Assert.IsFalse(sorter.EffectiveShowFormatting);
    }

    // ---- Ownership of the view nodes ----

    [TestMethod]
    public void ViewNodes_AssignedToTheViewPropertiesAreOwnedByThemAndVersioned()
    {
        var presentation = new Presentation();
        ViewProperties view = presentation.ViewProperties;
        var normal = new NormalViewProperties();
        var slideView = new CommonSlideViewProperties();
        var notesView = new CommonSlideViewProperties();
        var outline = new OutlineViewProperties();
        var notesText = new NotesTextViewProperties();
        var sorter = new SorterViewProperties();

        view.Normal = normal;
        view.Slide = slideView;
        view.Notes = notesView;
        view.Outline = outline;
        view.NotesText = notesText;
        view.Sorter = sorter;

        Assert.AreEqual(6L, presentation.Version);
        foreach (ModelNode node in new ModelNode[] { normal, slideView, notesView, outline, notesText, sorter })
        {
            Assert.AreSame(view, node.Parent, node.GetType().Name);
            Assert.AreSame(presentation, node.Presentation, node.GetType().Name);
        }

        Assert.AreSame(normal, view.Normal);
        Assert.AreSame(slideView, view.Slide);
        Assert.AreSame(notesView, view.Notes);
    }

    [TestMethod]
    public void ViewNodes_ReplacingOrClearingDetachesTheOldNode()
    {
        var presentation = new Presentation();
        ViewProperties view = presentation.ViewProperties;
        var first = new SorterViewProperties();
        var second = new SorterViewProperties();
        view.Sorter = first;

        view.Sorter = second;

        Assert.IsNull(first.Parent);
        Assert.IsNull(first.Presentation);
        Assert.AreSame(view, second.Parent);

        view.Sorter = null;
        view.Sorter = null;

        Assert.IsNull(second.Parent);
        Assert.IsNull(view.Sorter);
        Assert.AreEqual(3L, presentation.Version);
    }

    [TestMethod]
    public void ViewNodes_ANodeCannotBeInTwoPlacesAtOnce()
    {
        var presentation = new Presentation();
        ViewProperties view = presentation.ViewProperties;
        var slideView = new CommonSlideViewProperties();
        view.Slide = slideView;
        long version = presentation.Version;

        Assert.ThrowsExactly<InvalidOperationException>(() => view.Notes = slideView);
        Assert.ThrowsExactly<InvalidOperationException>(() => new Presentation().ViewProperties.Slide = slideView);

        Assert.IsNull(view.Notes);
        Assert.AreSame(slideView, view.Slide);
        Assert.AreEqual(version, presentation.Version);
    }

    // ---- Outline collapse list ----

    [TestMethod]
    public void Outline_StartsWithAnEmptyCollapseList()
    {
        var outline = new OutlineViewProperties();

        Assert.AreEqual(0, outline.Entries.Count);
    }

    [TestMethod]
    public void Outline_SetCollapsedAddsAnEntryAtTheEndAndUpdatesItInPlace()
    {
        Presentation presentation = NewDeck(out Slide[] slides);
        var outline = new OutlineViewProperties();
        presentation.ViewProperties.Outline = outline;
        long version = presentation.Version;

        outline.SetCollapsed(slides[2], true);
        outline.SetCollapsed(slides[0], false);
        outline.SetCollapsed(slides[2], false);
        outline.SetCollapsed(slides[2], false);

        Assert.AreEqual(2, outline.Entries.Count);
        Assert.AreEqual(new OutlineSlideEntry(slides[2], false), outline.Entries[0]);
        Assert.AreEqual(new OutlineSlideEntry(slides[0], false), outline.Entries[1]);
        Assert.AreEqual(version + 3, presentation.Version);
    }

    [TestMethod]
    public void Outline_IsCollapsedIsFalseForASlideWithoutAnEntry()
    {
        Presentation presentation = NewDeck(out Slide[] slides);
        var outline = new OutlineViewProperties();
        presentation.ViewProperties.Outline = outline;

        outline.SetCollapsed(slides[0], true);

        Assert.IsTrue(outline.IsCollapsed(slides[0]));
        Assert.IsFalse(outline.IsCollapsed(slides[1]));
        Assert.ThrowsExactly<ArgumentNullException>(() => outline.IsCollapsed(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => outline.SetCollapsed(null!, true));
    }

    [TestMethod]
    public void Outline_SetCollapsedRefusesASlideOfAnotherPresentation()
    {
        Presentation presentation = NewDeck(out _);
        Presentation other = NewDeck(out Slide[] foreign);
        var outline = new OutlineViewProperties();
        presentation.ViewProperties.Outline = outline;
        long version = presentation.Version;

        Assert.ThrowsExactly<ArgumentException>(() => outline.SetCollapsed(foreign[0], true));
        Assert.ThrowsExactly<ArgumentException>(() => outline.SetCollapsed(new Slide(presentation) { PageId = 400 }, true));

        Assert.AreEqual(0, outline.Entries.Count);
        Assert.AreEqual(version, presentation.Version);
        Assert.AreSame(other, foreign[0].Presentation);
    }

    [TestMethod]
    public void Outline_RemovingASlideDropsItsEntryAndKeepsTheOthers()
    {
        Presentation presentation = NewDeck(out Slide[] slides);
        var outline = new OutlineViewProperties();
        presentation.ViewProperties.Outline = outline;
        outline.SetCollapsed(slides[0], true);
        outline.SetCollapsed(slides[1], false);
        outline.SetCollapsed(slides[2], true);
        long version = presentation.Version;

        presentation.Slides.DetachItem(slides[1]);

        Assert.AreEqual(2, outline.Entries.Count);
        Assert.AreEqual(new OutlineSlideEntry(slides[0], true), outline.Entries[0]);
        Assert.AreEqual(new OutlineSlideEntry(slides[2], true), outline.Entries[1]);
        Assert.AreEqual(version + 2, presentation.Version);
    }

    [TestMethod]
    public void Outline_RemovingASlideWithoutAnEntryRecordsOnlyTheRemoval()
    {
        Presentation presentation = NewDeck(out Slide[] slides);
        var outline = new OutlineViewProperties();
        presentation.ViewProperties.Outline = outline;
        outline.SetCollapsed(slides[0], true);
        long version = presentation.Version;

        presentation.Slides.DetachItem(slides[2]);

        Assert.AreEqual(1, outline.Entries.Count);
        Assert.AreEqual(version + 1, presentation.Version);
    }

    [TestMethod]
    public void Outline_RemovingEverySlideEmptiesTheCollapseList()
    {
        Presentation presentation = NewDeck(out Slide[] slides);
        var outline = new OutlineViewProperties();
        presentation.ViewProperties.Outline = outline;
        foreach (Slide slide in slides)
        {
            outline.SetCollapsed(slide, true);
        }

        presentation.Slides.DetachAll();

        Assert.AreEqual(0, outline.Entries.Count);
    }

    [TestMethod]
    public void Outline_MovingASlideKeepsItsEntry()
    {
        Presentation presentation = NewDeck(out Slide[] slides);
        var outline = new OutlineViewProperties();
        presentation.ViewProperties.Outline = outline;
        outline.SetCollapsed(slides[0], true);

        presentation.Slides.MoveItem(0, 2);

        Assert.IsTrue(outline.IsCollapsed(slides[0]));
        Assert.AreEqual(1, outline.Entries.Count);
    }

    [TestMethod]
    public void Outline_RemovingASlideWhenNoOutlineExistsIsHarmless()
    {
        Presentation presentation = NewDeck(out Slide[] slides);
        long version = presentation.Version;

        presentation.Slides.DetachItem(slides[0]);
        presentation.ViewProperties.Outline = new OutlineViewProperties();
        presentation.Slides.DetachItem(slides[1]);

        Assert.AreEqual(version + 3, presentation.Version);
        Assert.AreEqual(0, presentation.ViewProperties.Outline!.Entries.Count);
    }

    [TestMethod]
    public void Outline_RemoveAndClearEditTheListAndReportMutations()
    {
        Presentation presentation = NewDeck(out Slide[] slides);
        var outline = new OutlineViewProperties();
        presentation.ViewProperties.Outline = outline;
        outline.SetCollapsed(slides[0], true);
        outline.SetCollapsed(slides[1], true);
        long version = presentation.Version;

        Assert.IsTrue(outline.Remove(slides[0]));
        Assert.IsFalse(outline.Remove(slides[0]));
        Assert.AreEqual(version + 1, presentation.Version);

        outline.Clear();
        outline.Clear();

        Assert.AreEqual(0, outline.Entries.Count);
        Assert.AreEqual(version + 2, presentation.Version);
    }

    [TestMethod]
    public void Outline_DetachedPropertiesAcceptSlidesAndAreCheckedWhenAssigned()
    {
        Presentation presentation = NewDeck(out Slide[] slides);
        Presentation other = NewDeck(out Slide[] foreign);
        var outline = new OutlineViewProperties();
        outline.SetCollapsed(slides[0], true);
        outline.SetCollapsed(foreign[0], true);

        Assert.ThrowsExactly<ArgumentException>(() => presentation.ViewProperties.Outline = outline);
        Assert.IsNull(presentation.ViewProperties.Outline);
        Assert.IsNull(outline.Parent);

        Assert.IsTrue(outline.Remove(foreign[0]));
        presentation.ViewProperties.Outline = outline;

        Assert.AreSame(presentation.ViewProperties, outline.Parent);
        Assert.AreEqual(1, outline.Entries.Count);
        Assert.AreNotSame(presentation, other);
    }

    [TestMethod]
    public void Outline_ADetachedOutlineWithAStaleEntryIsRefusedWhenItIsAssignedAgain()
    {
        Presentation presentation = NewDeck(out Slide[] slides);
        var outline = new OutlineViewProperties();
        presentation.ViewProperties.Outline = outline;
        outline.SetCollapsed(slides[0], true);
        presentation.ViewProperties.Outline = null;
        presentation.Slides.DetachItem(slides[0]);

        Assert.ThrowsExactly<ArgumentException>(() => presentation.ViewProperties.Outline = outline);
        Assert.IsNull(presentation.ViewProperties.Outline);
    }
}
