// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Traversal;

/// <summary>
/// Tests of the enumerations of <see cref="PresentationTraversal"/>: what they visit, in which order, with which options and with
/// which owners in the item records (T34.05.01, FR-LOW-080, FR-LOW-081, FR-LOW-084). The deck of <see cref="Deck"/> has three slides
/// (the second is hidden), two masters with two and one layouts, groups nested two deep and, through the traversal sources, notes
/// slides for the first two slides.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-080")]
[Requirement("FR-LOW-081")]
[Requirement("FR-LOW-084")]
public sealed class TraversalOrderTests
{
    /// <summary>
    /// Slide 0: A, G1 [B, G2 [C], D], E. Slide 1 (hidden): F. Slide 2: H. Notes of slide 0: N0a, N0g [N0b]; of slide 1: N1.
    /// Master 0 (shape M0s) has layouts with LA and LB, master 1 (shape M1s) has a layout with LC.
    /// </summary>
    private sealed class Deck
    {
        internal Deck()
        {
            Presentation = TraversalDeck.NewPresentation();
            Master0 = TraversalDeck.AddMaster(Presentation, 2, "M0");
            Master1 = TraversalDeck.AddMaster(Presentation, 1, "M1");
            TraversalDeck.AddShape(Master0, "M0s");
            TraversalDeck.AddShape(Master1, "M1s");
            TraversalDeck.AddShape(Master0.Layouts[0], "LA");
            TraversalDeck.AddShape(Master0.Layouts[1], "LB");
            TraversalDeck.AddShape(Master1.Layouts[0], "LC");

            Slide0 = TraversalDeck.AddSlide(Presentation);
            Slide1 = TraversalDeck.AddSlide(Presentation, hidden: true);
            Slide2 = TraversalDeck.AddSlide(Presentation);
            TraversalDeck.AddShape(Slide0, "A");
            GroupShape group1 = TraversalDeck.AddGroup(Slide0, "G1");
            TraversalDeck.AddShape(group1.Shapes, "B");
            GroupShape group2 = TraversalDeck.AddGroup(group1.Shapes, "G2");
            TraversalDeck.AddShape(group2.Shapes, "C");
            TraversalDeck.AddShape(group1.Shapes, "D");
            TraversalDeck.AddShape(Slide0, "E");
            TraversalDeck.AddShape(Slide1, "F");
            TraversalDeck.AddShape(Slide2, "H");

            Notes0 = TraversalDeck.NewNotesSlide(Presentation, "notes0");
            TraversalDeck.AddShape(Notes0, "N0a");
            GroupShape notesGroup = TraversalDeck.AddGroup(Notes0, "N0g");
            TraversalDeck.AddShape(notesGroup.Shapes, "N0b");
            Notes1 = TraversalDeck.NewNotesSlide(Presentation, "notes1");
            TraversalDeck.AddShape(Notes1, "N1");
        }

        internal Presentation Presentation { get; }

        internal SlideMaster Master0 { get; }

        internal SlideMaster Master1 { get; }

        internal Slide Slide0 { get; }

        internal Slide Slide1 { get; }

        internal Slide Slide2 { get; }

        internal NotesSlide Notes0 { get; }

        internal NotesSlide Notes1 { get; }

        /// <summary>Gets the sources that know the notes slides and, optionally, text bodies.</summary>
        internal TraversalSources Sources(Func<Shape, IReadOnlyList<Paragraph>?>? paragraphsOf = null)
        {
            return new TraversalSources(
                slide => ReferenceEquals(slide, Slide0) ? Notes0 : ReferenceEquals(slide, Slide1) ? Notes1 : null,
                paragraphsOf ?? (static _ => null));
        }
    }

    private static string Names(IEnumerable<ShapeItem> items)
    {
        return string.Join(",", items.Select(static item => item.Shape.Name));
    }

    private static string Indexes(IEnumerable<int> indexes)
    {
        return string.Join(",", indexes.Select(static index => index.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    private static string Join(IEnumerable<ShapeItem> items, Func<ShapeItem, string> select)
    {
        return string.Join(",", items.Select(select));
    }

    // ---- Slides, masters, layouts ----

    [TestMethod]
    public void Slides_AreInPresentationOrderWithIndexes()
    {
        var deck = new Deck();

        List<SlideItem> items = [.. PresentationTraversal.Slides(deck.Presentation)];

        Assert.HasCount(3, items);
        Assert.AreSame(deck.Slide0, items[0].Slide);
        Assert.AreSame(deck.Slide1, items[1].Slide);
        Assert.AreSame(deck.Slide2, items[2].Slide);
        Assert.AreEqual("0,1,2", Indexes(items.Select(static item => item.Index)));
    }

    [TestMethod]
    public void Masters_AreInOrderWithIndexes()
    {
        var deck = new Deck();

        List<PageItem<SlideMaster>> items = [.. PresentationTraversal.Masters(deck.Presentation)];

        Assert.HasCount(2, items);
        Assert.AreSame(deck.Master0, items[0].Page);
        Assert.AreSame(deck.Master1, items[1].Page);
        Assert.AreEqual("0,1", Indexes(items.Select(static item => item.Index)));
    }

    [TestMethod]
    public void Layouts_AreInMasterOrderWithTheIndexInTheirMaster()
    {
        var deck = new Deck();

        List<PageItem<SlideLayout>> items = [.. PresentationTraversal.Layouts(deck.Presentation)];

        Assert.HasCount(3, items);
        Assert.AreSame(deck.Master0.Layouts[0], items[0].Page);
        Assert.AreSame(deck.Master0.Layouts[1], items[1].Page);
        Assert.AreSame(deck.Master1.Layouts[0], items[2].Page);
        Assert.AreEqual("0,1,0", Indexes(items.Select(static item => item.Index)));
        Assert.AreSame(deck.Master1, items[2].Page.Master);
    }

    [TestMethod]
    public void SlidesMastersLayouts_OfAnEmptyPresentation_AreEmpty()
    {
        Presentation presentation = TraversalDeck.NewPresentation();

        Assert.IsEmpty(PresentationTraversal.Slides(presentation).ToList());
        Assert.IsEmpty(PresentationTraversal.Masters(presentation).ToList());
        Assert.IsEmpty(PresentationTraversal.Layouts(presentation).ToList());
        Assert.IsEmpty(PresentationTraversal.Shapes(presentation, new TraversalOptions(true, true, true)).ToList());
    }

    // ---- Shapes: z-order and groups ----

    [TestMethod]
    public void Shapes_DefaultOptions_AreSlideShapesInZOrderWithGroupsDepthFirst()
    {
        var deck = new Deck();

        List<ShapeItem> items = [.. PresentationTraversal.Shapes(deck.Presentation)];

        Assert.AreEqual("A,G1,B,G2,C,D,E,F,H", Names(items));
    }

    [TestMethod]
    public void Shapes_ItemsCarryTheirPageAndTheIndexInTheirContainer()
    {
        var deck = new Deck();

        List<ShapeItem> items = [.. PresentationTraversal.Shapes(deck.Presentation)];

        Assert.AreEqual("A:0,G1:1,B:0,G2:1,C:0,D:2,E:2,F:0,H:0", Join(items, static item => item.Shape.Name + ":" + item.Index));
        Assert.IsTrue(items.Take(7).All(item => ReferenceEquals(item.Page, deck.Slide0)), "Shapes of groups belong to the page, not to the group.");
        Assert.AreSame(deck.Slide1, items[7].Page);
        Assert.AreSame(deck.Slide2, items[8].Page);
    }

    [TestMethod]
    public void Shapes_WithoutGroupRecursion_VisitGroupsButNotTheirChildren()
    {
        var deck = new Deck();

        List<ShapeItem> items = [.. PresentationTraversal.Shapes(deck.Presentation, new TraversalOptions(RecurseGroups: false))];

        Assert.AreEqual("A,G1,E,F,H", Names(items));
        Assert.AreEqual("0,1,2,0,0", Join(items, static item => item.Index.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    [TestMethod]
    public void Shapes_WithoutHiddenSlides_SkipTheHiddenSlide()
    {
        var deck = new Deck();

        List<ShapeItem> items = [.. PresentationTraversal.Shapes(deck.Presentation, new TraversalOptions(IncludeHiddenSlides: false))];

        Assert.AreEqual("A,G1,B,G2,C,D,E,H", Names(items));
    }

    [TestMethod]
    public void Shapes_NullOptions_EqualTheDefaults()
    {
        var deck = new Deck();

        Assert.AreEqual(
            Names(PresentationTraversal.Shapes(deck.Presentation, new TraversalOptions())),
            Names(PresentationTraversal.Shapes(deck.Presentation, null)));
    }

    // ---- Shapes: notes, layouts, masters ----

    [TestMethod]
    public void Shapes_WithNotes_PutEachNotesSlideDirectlyAfterItsSlide()
    {
        var deck = new Deck();

        List<ShapeItem> items = [.. PresentationTraversal.ShapesWith(deck.Presentation, new TraversalOptions(IncludeNotes: true), deck.Sources())];

        Assert.AreEqual("A,G1,B,G2,C,D,E,N0a,N0g,N0b,F,N1,H", Names(items));
        Assert.AreSame(deck.Notes0, items[7].Page);
        Assert.AreSame(deck.Notes0, items[9].Page);
        Assert.AreEqual(0, items[9].Index, "N0b is the first child of its group.");
        Assert.AreSame(deck.Slide1, items[10].Page);
        Assert.AreSame(deck.Notes1, items[11].Page);
        Assert.AreSame(deck.Slide2, items[12].Page);
    }

    [TestMethod]
    public void Shapes_WithNotesAndWithoutHiddenSlides_SkipTheNotesOfTheHiddenSlide()
    {
        var deck = new Deck();

        var options = new TraversalOptions(IncludeNotes: true, IncludeHiddenSlides: false);
        List<ShapeItem> items = [.. PresentationTraversal.ShapesWith(deck.Presentation, options, deck.Sources())];

        Assert.AreEqual("A,G1,B,G2,C,D,E,N0a,N0g,N0b,H", Names(items));
    }

    [TestMethod]
    public void Shapes_WithNotesButNoNotesSlideAvailable_AddNothing()
    {
        var deck = new Deck();

        List<ShapeItem> items = [.. PresentationTraversal.Shapes(deck.Presentation, new TraversalOptions(IncludeNotes: true))];

        Assert.AreEqual("A,G1,B,G2,C,D,E,F,H", Names(items));
    }

    [TestMethod]
    public void TheNotesOfTheModel_FollowTheirSlide_WithTheirText()
    {
        using var presentation = Presentation.Create();
        for (int i = 1; i <= 2; i++)
        {
            Slide slide = presentation.Slides.Add(presentation.Layouts.First(static layout => layout.LayoutType == SlideLayoutType.Blank));
            _ = slide.EnsureNotes();
            slide.Notes!.Text = "Notes " + i;
        }

        var options = new TraversalOptions(IncludeNotes: true);

        SlideBase[] pages = [.. PresentationTraversal.Shapes(presentation, options).Select(static item => item.Page).Distinct()];
        string[] texts = [.. PresentationTraversal.Runs(presentation, options).Select(static item => item.Run.Text)];

        CollectionAssert.IsSubsetOf(new SlideBase[] { presentation.Slides[0].Notes!, presentation.Slides[1].Notes! }, pages);
        CollectionAssert.AreEqual((string[])["Notes 1", "Notes 2"], texts);
        Assert.IsEmpty(PresentationTraversal.Runs(presentation));
    }

    [TestMethod]
    public void Shapes_WithLayouts_FollowAllSlidesInMasterOrder()
    {
        var deck = new Deck();

        List<ShapeItem> items = [.. PresentationTraversal.Shapes(deck.Presentation, new TraversalOptions(IncludeLayouts: true))];

        Assert.AreEqual("A,G1,B,G2,C,D,E,F,H,LA,LB,LC", Names(items));
        Assert.AreSame(deck.Master0.Layouts[0], items[9].Page);
        Assert.AreSame(deck.Master0.Layouts[1], items[10].Page);
        Assert.AreSame(deck.Master1.Layouts[0], items[11].Page);
    }

    [TestMethod]
    public void Shapes_WithMasters_FollowAllSlides()
    {
        var deck = new Deck();

        List<ShapeItem> items = [.. PresentationTraversal.Shapes(deck.Presentation, new TraversalOptions(IncludeMasters: true))];

        Assert.AreEqual("A,G1,B,G2,C,D,E,F,H,M0s,M1s", Names(items));
        Assert.AreSame(deck.Master0, items[9].Page);
        Assert.AreSame(deck.Master1, items[10].Page);
    }

    [TestMethod]
    public void Shapes_WithEverything_AreSlidesWithNotesThenLayoutsThenMasters()
    {
        var deck = new Deck();

        var options = new TraversalOptions(IncludeNotes: true, IncludeLayouts: true, IncludeMasters: true);
        List<ShapeItem> items = [.. PresentationTraversal.ShapesWith(deck.Presentation, options, deck.Sources())];

        Assert.AreEqual("A,G1,B,G2,C,D,E,N0a,N0g,N0b,F,N1,H,LA,LB,LC,M0s,M1s", Names(items));
    }

    [TestMethod]
    public void Shapes_WithEverythingAndNoGroupRecursion_VisitOnlyTheTopLevelOfEveryPage()
    {
        var deck = new Deck();

        var options = new TraversalOptions(true, true, true, RecurseGroups: false, IncludeHiddenSlides: false);
        List<ShapeItem> items = [.. PresentationTraversal.ShapesWith(deck.Presentation, options, deck.Sources())];

        Assert.AreEqual("A,G1,E,N0a,N0g,H,LA,LB,LC,M0s,M1s", Names(items));
    }

    // ---- Shapes of one page ----

    [TestMethod]
    public void ShapesOfPage_AreInZOrderWithGroupsDepthFirst()
    {
        var deck = new Deck();

        List<ShapeItem> items = [.. PresentationTraversal.Shapes(deck.Slide0)];

        Assert.AreEqual("A,G1,B,G2,C,D,E", Names(items));
        Assert.IsTrue(items.All(item => ReferenceEquals(item.Page, deck.Slide0)));
    }

    [TestMethod]
    public void ShapesOfPage_WithoutGroupRecursion_AreTheTopLevel()
    {
        var deck = new Deck();

        Assert.AreEqual("A,G1,E", Names(PresentationTraversal.Shapes(deck.Slide0, new TraversalOptions(RecurseGroups: false))));
    }

    [TestMethod]
    public void ShapesOfPage_IgnoreTheOptionsThatAddOtherPages()
    {
        var deck = new Deck();

        var options = new TraversalOptions(IncludeNotes: true, IncludeLayouts: true, IncludeMasters: true, IncludeHiddenSlides: false);

        Assert.AreEqual("F", Names(PresentationTraversal.Shapes(deck.Slide1, options)), "A hidden slide is still the page that was asked for.");
        Assert.AreEqual("N0a,N0g,N0b", Names(PresentationTraversal.Shapes(deck.Notes0, options)));
        Assert.AreEqual("LB", Names(PresentationTraversal.Shapes(deck.Master0.Layouts[1], options)));
        Assert.AreEqual("M1s", Names(PresentationTraversal.Shapes(deck.Master1, options)));
    }

    [TestMethod]
    public void ShapesOfPage_WithoutShapes_AreEmpty()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);

        Assert.IsEmpty(PresentationTraversal.Shapes(slide).ToList());
    }

    [TestMethod]
    public void ShapesOfPage_EmptyGroupsAreVisitedAndLeaveTheOrderAlone()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        TraversalDeck.AddGroup(slide, "empty");
        TraversalDeck.AddShape(slide, "after");

        Assert.AreEqual("empty,after", Names(PresentationTraversal.Shapes(slide)));
    }

    [TestMethod]
    public void ShapesOfPage_DeeplyNestedGroups_AreWalkedWithoutDeepRecursion()
    {
        const int Depth = 1_000;
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        GroupShape current = TraversalDeck.AddGroup(slide, "g0");
        for (int level = 1; level < Depth; level++)
        {
            current = TraversalDeck.AddGroup(current.Shapes, "g" + level.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        TraversalDeck.AddShape(current.Shapes, "leaf");
        TraversalDeck.AddShape(slide, "last");

        List<ShapeItem> items = [.. PresentationTraversal.Shapes(slide)];

        Assert.HasCount(Depth + 2, items);
        Assert.AreEqual("g0", items[0].Shape.Name);
        Assert.AreEqual("leaf", items[Depth].Shape.Name);
        Assert.AreEqual("last", items[Depth + 1].Shape.Name);
        Assert.AreEqual(1, items[Depth + 1].Index);
    }

    // ---- Paragraphs and runs ----

    private static Paragraph NewParagraph(string first, string second)
    {
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun(first);
        _ = paragraph.AppendLineBreak();
        _ = paragraph.AppendField(FieldType.SlideNumber);
        _ = paragraph.AppendRun(second);
        return paragraph;
    }

    [TestMethod]
    public void Paragraphs_FollowTheShapesAndTheTextBodyOrder()
    {
        var deck = new Deck();
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = new()
        {
            ["A"] = [NewParagraph("a1", "a2"), new Paragraph()],
            ["C"] = [NewParagraph("c1", "c2")],
            ["N0b"] = [NewParagraph("n1", "n2")],
            ["LB"] = [NewParagraph("l1", "l2")],
            ["M1s"] = [new Paragraph()],
        };
        TraversalSources sources = deck.Sources(shape => bodies.GetValueOrDefault(shape.Name));

        var options = new TraversalOptions(IncludeNotes: true, IncludeLayouts: true, IncludeMasters: true);
        List<ParagraphItem> items = [.. PresentationTraversal.ParagraphsWith(deck.Presentation, options, sources)];

        Assert.AreEqual(
            "A:0,A:1,C:0,N0b:0,LB:0,M1s:0",
            string.Join(",", items.Select(static item => item.Shape.Name + ":" + item.Index.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        Assert.AreSame(bodies["A"][1], items[1].Paragraph);
        Assert.AreSame(deck.Slide0, items[0].Page);
        Assert.AreSame(deck.Slide0, items[2].Page, "A group child's page is the slide.");
        Assert.AreSame(deck.Notes0, items[3].Page);
        Assert.AreSame(deck.Master0.Layouts[1], items[4].Page);
        Assert.AreSame(deck.Master1, items[5].Page);
    }

    [TestMethod]
    public void Runs_AreInParagraphOrderAndIndexTheInlineItems()
    {
        var deck = new Deck();
        Paragraph first = NewParagraph("a1", "a2");
        Paragraph second = NewParagraph("b1", "b2");
        Dictionary<string, IReadOnlyList<Paragraph>> bodies = new()
        {
            ["A"] = [first, new Paragraph(), second],
        };
        TraversalSources sources = deck.Sources(shape => bodies.GetValueOrDefault(shape.Name));

        List<RunItem> items = [.. PresentationTraversal.RunsWith(deck.Presentation, new TraversalOptions(), sources)];

        Assert.AreEqual(
            "a1,a2,b1,b2",
            string.Join(",", items.Select(static item => item.Run.Text)),
            "Line breaks and fields are not runs.");
        Assert.AreEqual("0,3,0,3", Indexes(items.Select(static item => item.Index)));
        Assert.IsTrue(items.All(item => ReferenceEquals(item.Paragraph.Items[item.Index], item.Run)));
        Assert.AreSame(first, items[0].Paragraph);
        Assert.AreSame(second, items[3].Paragraph);
        Assert.IsTrue(items.All(item => item.Shape.Name == "A" && ReferenceEquals(item.Page, deck.Slide0)));
    }

    [TestMethod]
    public void ParagraphsAndRuns_OfADeckWhoseShapesHaveNoTextBody_AreEmpty()
    {
        var deck = new Deck();
        var everything = new TraversalOptions(true, true, true);

        Assert.IsEmpty(PresentationTraversal.Paragraphs(deck.Presentation, everything).ToList());
        Assert.IsEmpty(PresentationTraversal.Runs(deck.Presentation, everything).ToList());
    }

    // ---- Arguments, laziness, repeatability ----

    [TestMethod]
    public void Enumerations_NullArguments_ThrowWhenCalled()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.Slides(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.Masters(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.Layouts(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.Shapes((Presentation)null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.Shapes((SlideBase)null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.Paragraphs(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.Runs(null!));
    }

    [TestMethod]
    public void Enumerations_AreLazy_ReadingTheModelWhenEnumerated()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        IEnumerable<ShapeItem> shapes = PresentationTraversal.Shapes(presentation);
        IEnumerable<SlideItem> slides = PresentationTraversal.Slides(presentation);

        TraversalDeck.AddShape(slide, "late");
        _ = TraversalDeck.AddSlide(presentation);

        Assert.AreEqual("late", Names(shapes));
        Assert.HasCount(2, slides.ToList());
    }

    [TestMethod]
    public void Enumerations_AreRepeatable()
    {
        var deck = new Deck();
        var options = new TraversalOptions(true, true, true);

        string first = Names(PresentationTraversal.ShapesWith(deck.Presentation, options, deck.Sources()));
        string second = Names(PresentationTraversal.ShapesWith(deck.Presentation, options, deck.Sources()));

        Assert.AreEqual(first, second);
    }

    [TestMethod]
    public void Shapes_ARemovedShapeDuringEnumeration_DoesNotThrow()
    {
        // The full snapshot rules of FR-LOW-082 belong to T34.05.02; here the enumeration only has to survive a caller's edit.
        var deck = new Deck();
        List<string> seen = [];

        foreach (ShapeItem item in PresentationTraversal.Shapes(deck.Slide0))
        {
            seen.Add(item.Shape.Name);
            if (item.Shape.Name == "A")
            {
                Assert.IsTrue(deck.Slide0.Shapes.Shapes.Remove(item.Shape));
            }
        }

        Assert.AreEqual("A", seen[0]);
        Assert.AreEqual("G1,E", string.Join(",", deck.Slide0.Shapes.Shapes.Select(static shape => shape.Name)));
    }
}
