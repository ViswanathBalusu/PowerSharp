// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Traversal;

/// <summary>
/// Tests of the <c>ForEach…</c> methods of <see cref="PresentationTraversal"/> (T34.05.03, FR-LOW-083): they call the action with the
/// element and its zero-based index in its container, in the order and with the options of the enumerations, and with the mutation
/// rule of FR-LOW-082. The deck has three slides (the second hidden), two masters with two and one layouts, a group on the first
/// slide, and notes slides and text bodies that the tests hand to the traversal through its sources.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-083")]
public sealed class ForEachTests
{
    private sealed class Deck
    {
        internal Deck()
        {
            Presentation = TraversalDeck.NewPresentation();
            Master0 = TraversalDeck.AddMaster(Presentation, 2, "M0");
            Master1 = TraversalDeck.AddMaster(Presentation, 1, "M1");
            _ = TraversalDeck.AddShape(Master0, "m0");
            _ = TraversalDeck.AddShape(Master1, "m1");
            _ = TraversalDeck.AddShape(Master0.Layouts[1], "l1");
            _ = TraversalDeck.AddShape(Master1.Layouts[0], "l2");

            Slide0 = TraversalDeck.AddSlide(Presentation);
            Slide1 = TraversalDeck.AddSlide(Presentation, hidden: true);
            Slide2 = TraversalDeck.AddSlide(Presentation);
            A = TraversalDeck.AddShape(Slide0, "A");
            Group = TraversalDeck.AddGroup(Slide0, "G");
            _ = TraversalDeck.AddShape(Group.Shapes, "B");
            _ = TraversalDeck.AddShape(Group.Shapes, "C");
            _ = TraversalDeck.AddShape(Slide1, "F");
            _ = TraversalDeck.AddShape(Slide2, "H");

            Notes0 = TraversalDeck.NewNotesSlide(Presentation, "notes0");
            _ = TraversalDeck.AddShape(Notes0, "N0");

            First = Para("a1", "a2");
            Second = Para("b1");
            Body = [First, Second];
        }

        internal Presentation Presentation { get; }

        internal SlideMaster Master0 { get; }

        internal SlideMaster Master1 { get; }

        internal Slide Slide0 { get; }

        internal Slide Slide1 { get; }

        internal Slide Slide2 { get; }

        internal NotesSlide Notes0 { get; }

        internal AutoShape A { get; }

        internal GroupShape Group { get; }

        internal Paragraph First { get; }

        internal Paragraph Second { get; }

        internal List<Paragraph> Body { get; }

        internal TraversalSources Sources()
        {
            return new TraversalSources(
                slide => ReferenceEquals(slide, Slide0) ? Notes0 : null,
                shape => ReferenceEquals(shape, A) ? Body : null);
        }
    }

    private static Paragraph Para(params string[] runs)
    {
        var paragraph = new Paragraph();
        foreach (string text in runs)
        {
            _ = paragraph.AppendRun(text);
        }

        return paragraph;
    }

    private static string Join(IEnumerable<string> values)
    {
        return string.Join(",", values);
    }

    private static string Join(IEnumerable<int> values)
    {
        return string.Join(",", values.Select(static value => value.ToString(CultureInfo.InvariantCulture)));
    }

    // ---- Slides, masters, layouts ----

    [TestMethod]
    public void ForEachSlide_PassesEverySlideWithItsIndexInPresentationOrder()
    {
        var deck = new Deck();
        List<(Slide Slide, int Index)> calls = [];

        PresentationTraversal.ForEachSlide(deck.Presentation, (slide, index) => calls.Add((slide, index)));

        Assert.HasCount(3, calls);
        Assert.AreSame(deck.Slide0, calls[0].Slide);
        Assert.AreSame(deck.Slide1, calls[1].Slide);
        Assert.AreSame(deck.Slide2, calls[2].Slide);
        Assert.AreEqual("0,1,2", Join(calls.Select(static call => call.Index)));
    }

    [TestMethod]
    public void ForEachMaster_PassesEveryMasterWithItsIndex()
    {
        var deck = new Deck();
        List<(SlideMaster Master, int Index)> calls = [];

        PresentationTraversal.ForEachMaster(deck.Presentation, (master, index) => calls.Add((master, index)));

        Assert.HasCount(2, calls);
        Assert.AreSame(deck.Master0, calls[0].Master);
        Assert.AreSame(deck.Master1, calls[1].Master);
        Assert.AreEqual("0,1", Join(calls.Select(static call => call.Index)));
    }

    [TestMethod]
    public void ForEachLayout_PassesEveryLayoutInMasterOrderWithItsIndexInItsMaster()
    {
        var deck = new Deck();
        List<(SlideLayout Layout, int Index)> calls = [];

        PresentationTraversal.ForEachLayout(deck.Presentation, (layout, index) => calls.Add((layout, index)));

        Assert.HasCount(3, calls);
        Assert.AreSame(deck.Master0.Layouts[0], calls[0].Layout);
        Assert.AreSame(deck.Master0.Layouts[1], calls[1].Layout);
        Assert.AreSame(deck.Master1.Layouts[0], calls[2].Layout);
        Assert.AreEqual("0,1,0", Join(calls.Select(static call => call.Index)));
    }

    [TestMethod]
    public void ForEach_OnAPresentationWithoutPagesNeverCallsTheAction()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        int calls = 0;

        PresentationTraversal.ForEachSlide(presentation, (_, _) => calls++);
        PresentationTraversal.ForEachMaster(presentation, (_, _) => calls++);
        PresentationTraversal.ForEachLayout(presentation, (_, _) => calls++);
        PresentationTraversal.ForEachShape(presentation, _ => calls++, new TraversalOptions(true, true, true));
        PresentationTraversal.ForEachParagraph(presentation, _ => calls++, new TraversalOptions(true, true, true));
        PresentationTraversal.ForEachRun(presentation, _ => calls++, new TraversalOptions(true, true, true));

        Assert.AreEqual(0, calls);
    }

    // ---- Shapes ----

    [TestMethod]
    public void ForEachShape_VisitsTheShapesOfTheEnumerationWithTheirPageAndIndex()
    {
        var deck = new Deck();
        List<ShapeItem> calls = [];

        PresentationTraversal.ForEachShape(deck.Presentation, calls.Add);

        Assert.AreEqual("A,G,B,C,F,H", Join(calls.Select(static item => item.Shape.Name)));
        Assert.AreEqual("0,1,0,1,0,0", Join(calls.Select(static item => item.Index)));
        Assert.AreSame(deck.Slide0, calls[2].Page);
        CollectionAssert.AreEqual(PresentationTraversal.Shapes(deck.Presentation).ToList(), calls);
    }

    [TestMethod]
    public void ForEachShape_HonoursTheOptions()
    {
        var deck = new Deck();
        List<string> names = [];

        PresentationTraversal.ForEachShape(
            deck.Presentation,
            item => names.Add(item.Shape.Name),
            new TraversalOptions(IncludeLayouts: true, IncludeMasters: true, RecurseGroups: false, IncludeHiddenSlides: false));

        Assert.AreEqual("A,G,H,l1,l2,m0,m1", Join(names));
    }

    [TestMethod]
    public void ForEachShape_WithoutOptionsUsesTheDefaults()
    {
        var deck = new Deck();
        List<ShapeItem> withNull = [];
        List<ShapeItem> withDefaults = [];

        PresentationTraversal.ForEachShape(deck.Presentation, withNull.Add, null);
        PresentationTraversal.ForEachShape(deck.Presentation, withDefaults.Add, new TraversalOptions());

        CollectionAssert.AreEqual(withDefaults, withNull);
        Assert.HasCount(6, withNull);
    }

    // ---- Paragraphs and runs ----

    [TestMethod]
    public void ForEachParagraphAndForEachRun_OnAPresentationWhoseShapesHaveNoTextBodyYet_NeverCallTheAction()
    {
        var deck = new Deck();
        int calls = 0;

        PresentationTraversal.ForEachParagraph(deck.Presentation, _ => calls++);
        PresentationTraversal.ForEachRun(deck.Presentation, _ => calls++);

        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    public void ForEachShapeParagraphAndRun_UseTheOrderOfTheEnumerationsWithNotesAndTextBodies()
    {
        var deck = new Deck();
        TraversalSources sources = deck.Sources();
        var options = new TraversalOptions(IncludeNotes: true);
        List<ShapeItem> shapes = [];
        List<ParagraphItem> paragraphs = [];
        List<RunItem> runs = [];

        PresentationTraversal.ForEachShapeWith(deck.Presentation, shapes.Add, options, sources);
        PresentationTraversal.ForEachParagraphWith(deck.Presentation, paragraphs.Add, options, sources);
        PresentationTraversal.ForEachRunWith(deck.Presentation, runs.Add, options, sources);

        Assert.AreEqual("A,G,B,C,N0,F,H", Join(shapes.Select(static item => item.Shape.Name)));
        Assert.HasCount(2, paragraphs);
        Assert.AreSame(deck.First, paragraphs[0].Paragraph);
        Assert.AreSame(deck.Second, paragraphs[1].Paragraph);
        Assert.AreEqual("0,1", Join(paragraphs.Select(static item => item.Index)));
        Assert.AreSame(deck.A, paragraphs[1].Shape);
        Assert.AreSame(deck.Slide0, paragraphs[1].Page);
        Assert.AreEqual("a1,a2,b1", Join(runs.Select(static item => item.Run.Text)));
        Assert.AreEqual("0,1,0", Join(runs.Select(static item => item.Index)));
        Assert.IsTrue(runs.All(static item => ReferenceEquals(item.Paragraph.Items[item.Index], item.Run)));
        CollectionAssert.AreEqual(PresentationTraversal.RunsWith(deck.Presentation, options, sources).ToList(), runs);
    }

    // ---- The action ----

    [TestMethod]
    public void ForEach_AnExceptionOfTheActionReachesTheCallerUnchangedAndEndsTheLoop()
    {
        var deck = new Deck();
        int slides = 0;
        int shapes = 0;

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => PresentationTraversal.ForEachSlide(
            deck.Presentation,
            (_, _) =>
            {
                slides++;
                throw new InvalidOperationException("stop");
            }));
        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => PresentationTraversal.ForEachShape(
            deck.Presentation,
            item =>
            {
                shapes++;
                if (item.Shape.Name == "B")
                {
                    throw new InvalidOperationException("enough");
                }
            }));

        Assert.AreEqual(1, slides);
        Assert.AreEqual(3, shapes);
        Assert.AreEqual("enough", error.Message);
    }

    [TestMethod]
    public void ForEach_ArgumentsAreCheckedBeforeAnythingIsCalled()
    {
        var deck = new Deck();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.ForEachSlide(null!, (_, _) => { }));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.ForEachSlide(deck.Presentation, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.ForEachMaster(null!, (_, _) => { }));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.ForEachMaster(deck.Presentation, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.ForEachLayout(null!, (_, _) => { }));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.ForEachLayout(deck.Presentation, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.ForEachShape(null!, _ => { }));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.ForEachShape(deck.Presentation, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.ForEachParagraph(null!, _ => { }));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.ForEachParagraph(deck.Presentation, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.ForEachRun(null!, _ => { }));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationTraversal.ForEachRun(deck.Presentation, null!));
    }

    // ---- Mutation by the action (FR-LOW-082) ----

    [TestMethod]
    public void ForEachSlide_AnActionThatRemovesAndInsertsSlidesNeverThrowsAndFollowsTheSnapshotRule()
    {
        var deck = new Deck();
        List<Slide> seen = [];
        List<int> indexes = [];

        PresentationTraversal.ForEachSlide(
            deck.Presentation,
            (slide, index) =>
            {
                seen.Add(slide);
                indexes.Add(index);
                if (index == 0)
                {
                    TraversalDeck.Remove(deck.Presentation.Slides, deck.Slide1);
                    _ = TraversalDeck.InsertSlide(deck.Presentation, 0);
                }
            });

        Assert.HasCount(2, seen);
        Assert.AreSame(deck.Slide0, seen[0]);
        Assert.AreSame(deck.Slide2, seen[1]);
        Assert.AreEqual("0,2", Join(indexes), "Slide2 is at index 2: Slide1 left and a new slide came in front.");
    }

    [TestMethod]
    public void ForEachShape_AnActionThatRemovesTheShapesOfTheSlideLeavesNothingToVisitOfIt()
    {
        var deck = new Deck();
        List<string> names = [];

        PresentationTraversal.ForEachShape(
            deck.Presentation,
            item =>
            {
                names.Add(item.Shape.Name);
                if (item.Shape == deck.A)
                {
                    deck.Slide0.Shapes.Shapes.Clear();
                }
            });

        Assert.AreEqual("A,F,H", Join(names));
    }

    [TestMethod]
    public void ForEachRun_AnActionThatRemovesAParagraphSkipsItsRuns()
    {
        var deck = new Deck();
        List<string> texts = [];

        PresentationTraversal.ForEachRunWith(
            deck.Presentation,
            item =>
            {
                texts.Add(item.Run.Text);
                if (item.Run.Text == "a1")
                {
                    _ = deck.Body.Remove(deck.Second);
                }
            },
            new TraversalOptions(),
            deck.Sources());

        Assert.AreEqual("a1,a2", Join(texts));
    }

    [TestMethod]
    public void ForEach_RepeatedCallsOnTheSamePresentationGiveTheSameCalls()
    {
        var deck = new Deck();
        List<string> first = [];
        List<string> second = [];

        PresentationTraversal.ForEachShape(deck.Presentation, item => first.Add(item.Shape.Name + item.Index), new TraversalOptions(true, true, true));
        PresentationTraversal.ForEachShape(deck.Presentation, item => second.Add(item.Shape.Name + item.Index), new TraversalOptions(true, true, true));

        Assert.AreEqual(Join(first), Join(second));
    }
}
