// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Formats;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.Refs;

/// <summary>
/// Stability of ID-based element refs (T38.01.06, FR-AIX-002, FR-AIX-003): a ref made of page and shape IDs keeps resolving to the
/// same element across inserts, deletes, moves, edits and save and load of everything else, a deleted element's ref never reaches
/// another element, and a file with duplicate shape IDs resolves each ID to one shape once the reader has repaired it.
/// </summary>
/// <remarks>
/// <para>
/// The PPTX reader and writer are stubs in this build (E21 and E09 are open), so save and load go through
/// <see cref="DeckTextFormat"/>, a reader and writer that persist exactly what a ref depends on: the IDs of the pages and shapes,
/// the shape names, the nesting of groups and the paragraphs of text. It hands the model over the way a reader does (file IDs set
/// before a shape is attached, page IDs reserved before pages are attached) and repairs duplicate shape IDs by the algorithm of
/// spec 09 section 6.14, which the PPTX reader will implement as T09.07.02; that task also reports the PS0902 warning, which this
/// test format cannot, so the PS0902 report is not asserted here.
/// </para>
/// <para>
/// Expected refs are written out from the IDs the fixtures hand out and from the repair rule of the spec, not read back from the
/// code under test.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-002")]
[Requirement("FR-AIX-003")]
public sealed class RefStabilityTests
{
    private static readonly FormatTable s_table = new([DeckTextFormat.Instance], [DeckTextFormat.Instance]);

    // ---- Fixtures ----

    /// <summary>The deck of the tests: one master with a layout, three slides, and shapes with names that are unique per page.</summary>
    private sealed class Deck
    {
        public required Presentation Presentation { get; init; }

        public required SlideMaster Master { get; init; }

        public required SlideLayout Layout { get; init; }

        public required Slide First { get; init; }

        public required Slide Second { get; init; }

        public required Slide Third { get; init; }

        public required TextShape Title { get; init; }

        public required GroupShape Outer { get; init; }

        public required TextShape InOuter { get; init; }

        public required GroupShape Inner { get; init; }

        public required TextShape InInner { get; init; }

        public required TextShape Last { get; init; }

        public required TextShape OnSecond { get; init; }

        public required TextShape OnThird { get; init; }
    }

    private static Deck BuildDeck()
    {
        Presentation presentation = NewPresentation();
        (SlideMaster master, SlideLayout layout) = AddMasterAndLayout(presentation);
        _ = AddText(master, "Master text", "master body");
        _ = AddText(layout, "Layout text", "layout body");
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        Slide third = AddSlide(presentation);

        TextShape title = AddText(first, "S1 title", "Title", "Subtitle");
        var outer = new GroupShape();
        first.Shapes.Shapes.Add(outer);
        outer.Shapes.Add(NewText("S1 in outer", "outer one", "outer two"));
        var inner = new GroupShape();
        outer.Shapes.Add(inner);
        TextShape inInner = NewText("S1 in inner", "deep");
        inner.Shapes.Add(inInner);
        inner.Shapes.Add(NewText("S1 inner sibling", "sibling"));
        TextShape last = AddText(first, "S1 last", "closing");
        TextShape onSecond = AddText(second, "S2 body", "second slide");
        _ = AddText(second, "S2 note", "aside");
        TextShape onThird = AddText(third, "S3 body", "third slide");

        return new Deck
        {
            Presentation = presentation,
            Master = master,
            Layout = layout,
            First = first,
            Second = second,
            Third = third,
            Title = title,
            Outer = outer,
            InOuter = (TextShape)outer.Shapes[0],
            Inner = inner,
            InInner = inInner,
            Last = last,
            OnSecond = onSecond,
            OnThird = onThird,
        };
    }

    private static TextShape NewText(string name, params string[] paragraphs)
    {
        var shape = new TextShape { Name = name };
        FillText(shape, paragraphs);
        return shape;
    }

    private static TextShape AddText(SlideBase page, string name, params string[] paragraphs)
    {
        TextShape shape = AddTextShape(page, name);
        FillText(shape, paragraphs);
        return shape;
    }

    private static void FillText(TextShape shape, string[] paragraphs)
    {
        TextBody body = shape.EnsureTextBody();
        for (int i = 0; i < paragraphs.Length; i++)
        {
            if (i == 0)
            {
                _ = body.Paragraphs[0].AppendRun(paragraphs[0]);
            }
            else
            {
                _ = body.AddParagraph(paragraphs[i]);
            }
        }
    }

    private static Slide InsertSlide(Presentation presentation, int index, string name)
    {
        var slide = new Slide(presentation);
        _ = presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachAt(index, slide);
        _ = AddText(slide, name, name + " text");
        return slide;
    }

    private static string SlideScope(Slide slide)
    {
        return "slide:" + Id(slide.Id);
    }

    // ---- What is tracked ----

    /// <summary>A node with its ref and a description that does not depend on object identity.</summary>
    private sealed record Tracked(ElementRef Ref, object Node, string Description);

    private static List<Tracked> TrackAll(Presentation presentation)
    {
        var tracked = new List<Tracked>();
        Track(tracked, presentation);
        foreach (SlideMaster master in presentation.Masters)
        {
            Track(tracked, master);
            TrackPage(tracked, master);
            foreach (SlideLayout layout in master.Layouts)
            {
                Track(tracked, layout);
                TrackPage(tracked, layout);
            }
        }

        foreach (Slide slide in presentation.Slides)
        {
            Track(tracked, slide);
            TrackPage(tracked, slide);
        }

        return tracked;
    }

    private static void TrackPage(List<Tracked> tracked, SlideBase page)
    {
        foreach (Shape shape in page.Shapes.Descendants())
        {
            Track(tracked, shape);
            if (shape is TextShape { TextBody: { } body })
            {
                Track(tracked, body);
                foreach (Paragraph paragraph in body.Paragraphs)
                {
                    Track(tracked, paragraph);
                    foreach (InlineItem item in paragraph.Items)
                    {
                        Track(tracked, item);
                    }
                }
            }
        }
    }

    private static void Track(List<Tracked> tracked, object node)
    {
        tracked.Add(new Tracked(ElementRef.Of(node), node, Describe(node)));
    }

    private static string Describe(object node)
    {
        return node switch
        {
            Presentation => "deck",
            Slide slide => "slide " + Id(slide.Id),
            SlideLayout layout => "layout " + Id(layout.Id),
            SlideMaster master => "master " + Id(master.Id),
            TextShape shape => "text shape '" + shape.Name + "'",
            GroupShape group => "group '" + group.Name + "'",
            TextBody => "text body",
            Paragraph paragraph => "paragraph '" + string.Concat(paragraph.Items.OfType<Run>().Select(static run => run.Text)) + "'",
            Run run => "run '" + run.Text + "'",
            _ => node.GetType().Name,
        };
    }

    /// <summary>Asserts that every tracked ref still resolves to the very same node and is still the canonical ref of it.</summary>
    private static void AssertSameNodes(Presentation presentation, IEnumerable<Tracked> tracked)
    {
        foreach (Tracked item in tracked)
        {
            RefResolution resolution = item.Ref.Resolve(presentation);
            Assert.IsTrue(resolution.Succeeded, item.Ref + " (" + item.Description + "): " + resolution.Error?.Message);
            Assert.AreSame(item.Node, resolution.Node, item.Ref.ToString());
            Assert.AreEqual(item.Ref, ElementRef.Of(item.Node), item.Description);
            Assert.AreEqual(item.Ref, ElementRef.Parse(item.Ref.ToString()), item.Description);
        }
    }

    /// <summary>Asserts that every tracked ref resolves in the other presentation to a node that describes the same element.</summary>
    private static void AssertSameElements(Presentation loaded, IEnumerable<Tracked> tracked)
    {
        foreach (Tracked item in tracked)
        {
            RefResolution resolution = item.Ref.Resolve(loaded);
            Assert.IsTrue(resolution.Succeeded, item.Ref + " (" + item.Description + "): " + resolution.Error?.Message);
            Assert.AreEqual(item.Description, Describe(resolution.Node), item.Ref.ToString());
            Assert.AreEqual(item.Ref, ElementRef.Of(resolution.Node), item.Description);
        }
    }

    private static RefError Unresolved(Presentation presentation, ElementRef reference)
    {
        RefResolution resolution = reference.Resolve(presentation);
        Assert.IsFalse(resolution.Succeeded, reference + " resolved to " + resolution.Node);
        Assert.IsNotNull(resolution.Error);
        return resolution.Error;
    }

    private static byte[] Save(Presentation presentation)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx, null, s_table);
        return stream.ToArray();
    }

    private static Presentation Load(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return Presentation.Load(stream, new LoadOptions { Format = DocumentFormat.Pptx }, s_table);
    }

    // ---- Inserts ----

    [TestMethod]
    public void InsertingSlides_AtTheFrontAndInTheMiddle_KeepsEveryRefValid()
    {
        Deck deck = BuildDeck();
        List<Tracked> before = TrackAll(deck.Presentation);
        string secondRef = SlideScope(deck.Second);

        Slide atFront = InsertSlide(deck.Presentation, 0, "Inserted first");
        Slide inMiddle = InsertSlide(deck.Presentation, 2, "Inserted middle");

        AssertSameNodes(deck.Presentation, before);
        Assert.AreEqual(secondRef, ElementRef.Of(deck.Second).ToString());
        Assert.AreEqual(2, deck.Presentation.Slides.IndexOf(inMiddle));
        Assert.AreEqual(0, deck.Presentation.Slides.IndexOf(atFront));
        Assert.AreEqual(3, deck.Presentation.Slides.IndexOf(deck.Second), "The second slide moved to position 3; its ref did not change.");
        Assert.AreNotEqual(ElementRef.Of(atFront), ElementRef.Of(inMiddle));
        Assert.IsFalse(before.Any(item => item.Ref.Equals(ElementRef.Of(atFront)) || item.Ref.Equals(ElementRef.Of(inMiddle))), "New slides get IDs nobody had.");
    }

    [TestMethod]
    public void InsertingShapes_BehindInFrontAndInsideGroups_KeepsEveryRefValid()
    {
        Deck deck = BuildDeck();
        List<Tracked> before = TrackAll(deck.Presentation);

        deck.First.Shapes.Shapes.Insert(0, NewText("Behind everything", "back"));
        deck.First.Shapes.Shapes.Add(NewText("In front of everything", "front"));
        deck.Outer.Shapes.Insert(0, NewText("First in outer", "x"));
        deck.Inner.Shapes.Insert(1, NewText("Between the inner shapes", "y"));
        deck.Layout.Shapes.Shapes.Insert(0, NewText("Behind on layout", "z"));
        deck.Master.Shapes.Shapes.Add(NewText("On master", "w"));

        AssertSameNodes(deck.Presentation, before);
        var knownIds = before.Select(static item => item.Ref).ToHashSet();
        foreach (Shape added in new[] { deck.First.Shapes.Shapes[0], deck.First.Shapes.Shapes[^1], deck.Outer.Shapes[0], deck.Inner.Shapes[1] })
        {
            Assert.DoesNotContain(ElementRef.Of(added), knownIds, "The new shape " + added.Name + " reuses a ref.");
        }

        Assert.AreEqual(1, deck.First.Shapes.Shapes.IndexOf(deck.Title), "The title is now second in z-order; its ref is unchanged.");
    }

    // ---- Deletes ----

    [TestMethod]
    public void DeletingOtherSlides_KeepsTheRefsOfTheRest_AndTheDeletedRefsFailAtTheDeck()
    {
        Deck deck = BuildDeck();
        List<Tracked> before = TrackAll(deck.Presentation);
        Assert.IsTrue(deck.Presentation.Slides.DetachItem(deck.First));
        ElementRef deletedRef = before.First(item => ReferenceEquals(item.Node, deck.First)).Ref;
        var deletedParts = before.Where(item => item.Ref.ToString().StartsWith(deletedRef + "/", StringComparison.Ordinal)).ToList();
        Assert.IsNotEmpty(deletedParts);

        AssertSameNodes(deck.Presentation, before.Where(item => !ReferenceEquals(item.Node, deck.First) && !deletedParts.Contains(item)));

        RefError error = Unresolved(deck.Presentation, deletedRef);
        Assert.AreEqual(RefErrorReason.NotFound, error.Reason);
        Assert.AreEqual(-1, error.StepIndex);
        Assert.AreEqual("deck", error.NearestAncestor.ToString());
        foreach (Tracked part in deletedParts)
        {
            RefError partError = Unresolved(deck.Presentation, part.Ref);
            Assert.AreEqual(RefErrorReason.NotFound, partError.Reason, part.Ref.ToString());
            Assert.AreEqual("deck", partError.NearestAncestor.ToString(), part.Ref.ToString());
        }
    }

    [TestMethod]
    public void DeletingOtherShapes_KeepsTheRefsOfTheRest_AndTheDeletedRefsFailAtTheirPage()
    {
        Deck deck = BuildDeck();
        List<Tracked> before = TrackAll(deck.Presentation);
        string page = SlideScope(deck.First);
        var titleRef = ElementRef.Of(deck.Title);
        var inInnerRef = ElementRef.Of(deck.InInner);
        var lastRef = ElementRef.Of(deck.Last);
        var titleParts = before.Where(item => item.Ref.ToString().StartsWith(titleRef + "/", StringComparison.Ordinal)).ToList();

        Assert.IsTrue(deck.First.Shapes.Shapes.Remove(deck.Title));
        Assert.IsTrue(deck.Inner.Shapes.Remove(deck.InInner));
        deck.First.Shapes.Shapes.RemoveAt(deck.First.Shapes.Shapes.IndexOf(deck.Last));

        AssertSameNodes(
            deck.Presentation,
            before.Where(item => !ReferenceEquals(item.Node, deck.Title)
                && !ReferenceEquals(item.Node, deck.InInner)
                && !ReferenceEquals(item.Node, deck.Last)
                && !titleParts.Contains(item)
                && !item.Ref.ToString().StartsWith(inInnerRef + "/", StringComparison.Ordinal)
                && !item.Ref.ToString().StartsWith(lastRef + "/", StringComparison.Ordinal)));
        foreach (ElementRef gone in new[] { titleRef, inInnerRef, lastRef })
        {
            RefError error = Unresolved(deck.Presentation, gone);
            Assert.AreEqual(RefErrorReason.NotFound, error.Reason, gone.ToString());
            Assert.AreEqual(0, error.StepIndex, gone.ToString());
            Assert.AreEqual(page, error.NearestAncestor.ToString(), gone.ToString());
        }

        foreach (Tracked part in titleParts)
        {
            Assert.AreEqual(page, Unresolved(deck.Presentation, part.Ref).NearestAncestor.ToString(), part.Ref.ToString());
        }
    }

    [TestMethod]
    public void IDsOfDeletedElements_AreNeverReused_SoAnOldRefNeverReachesANewElement()
    {
        Deck deck = BuildDeck();
        var lastShape = ElementRef.Of(deck.Last);
        var lastSlide = ElementRef.Of(deck.Third);
        uint lastShapeId = deck.Last.Id;
        uint lastSlideId = deck.Third.Id;
        Assert.IsTrue(deck.First.Shapes.Shapes.Remove(deck.Last));
        Assert.IsTrue(deck.Presentation.Slides.DetachItem(deck.Third));

        TextShape replacement = AddText(deck.First, "Replacement", "new");
        Slide newSlide = InsertSlide(deck.Presentation, deck.Presentation.Slides.Count, "Replacement slide");

        Assert.IsGreaterThan(lastShapeId, replacement.Id, "A new shape takes an ID above everything the tree used.");
        Assert.IsGreaterThan(lastSlideId, newSlide.Id, "A new slide takes an ID above everything the presentation used.");
        Assert.AreEqual(SlideScope(deck.First) + "/shape:" + Id(replacement.Id), ElementRef.Of(replacement).ToString());
        Assert.AreEqual(RefErrorReason.NotFound, Unresolved(deck.Presentation, lastShape).Reason);
        Assert.AreEqual(RefErrorReason.NotFound, Unresolved(deck.Presentation, lastSlide).Reason);
        Assert.AreEqual("deck", Unresolved(deck.Presentation, lastSlide).NearestAncestor.ToString());
    }

    // ---- Moves ----

    [TestMethod]
    public void ReorderingSlides_KeepsTheSlideRefs_WhilePositionAliasesFollowThePosition()
    {
        Deck deck = BuildDeck();
        List<Tracked> before = TrackAll(deck.Presentation);

        Assert.IsTrue(deck.Presentation.Slides.MoveItem(2, 0));
        Assert.IsTrue(deck.Presentation.Slides.MoveItem(1, 2));

        AssertSameNodes(deck.Presentation, before);
        Assert.AreSame(deck.Third, deck.Presentation.Slides[0]);
        Assert.AreSame(deck.Second, deck.Presentation.Slides[1]);
        Assert.AreSame(deck.First, deck.Presentation.Slides[2]);
        RefAliasResult alias = RefAliases.Normalize(deck.Presentation, "slide#1");
        Assert.IsTrue(alias.Succeeded, alias.Message);
        Assert.AreEqual(SlideScope(deck.Third), alias.Ref.ToString(), "The alias is positional, so it now names the moved slide; the canonical ref stays ID-based.");
    }

    [TestMethod]
    public void ChangingTheZOrder_AndMovingShapesBetweenGroupsInOneTree_KeepsTheirRefs()
    {
        Deck deck = BuildDeck();
        List<Tracked> before = TrackAll(deck.Presentation);
        var sibling = (TextShape)deck.Inner.Shapes[1];

        deck.First.Shapes.Shapes.Move(deck.First.Shapes.Shapes.IndexOf(deck.Title), deck.First.Shapes.Shapes.Count - 1);
        deck.Outer.Shapes.Move(0, 1);
        Assert.IsTrue(deck.Inner.Shapes.Remove(sibling));
        deck.Outer.Shapes.Add(sibling);
        Assert.IsTrue(deck.First.Shapes.Shapes.Remove(deck.Last));
        deck.Inner.Shapes.Add(deck.Last);

        AssertSameNodes(deck.Presentation, before);
        string page = SlideScope(deck.First);
        Assert.AreEqual(page + "/shape:" + Id(sibling.Id), ElementRef.Of(sibling).ToString(), "A shape keeps the same canonical ref wherever it sits in the tree.");
        Assert.AreSame(deck.Outer, sibling.ParentGroup);
        Assert.AreSame(deck.Inner, deck.Last.ParentGroup);
    }

    [TestMethod]
    public void MovingAShapeToAnotherSlide_GivesItAnIdOfThatSlide_AndTheOldRefDoesNotResolve()
    {
        Deck deck = BuildDeck();
        var oldRef = ElementRef.Of(deck.Last);
        uint oldId = deck.Last.Id;
        Assert.IsTrue(deck.First.Shapes.Shapes.Remove(deck.Last));

        deck.Third.Shapes.Shapes.Add(deck.Last);

        var newRef = ElementRef.Of(deck.Last);
        Assert.AreNotEqual(oldRef, newRef);
        Assert.StartsWith(SlideScope(deck.Third) + "/shape:", newRef.ToString());
        Assert.AreSame(deck.Last, newRef.Resolve(deck.Presentation).Node);
        RefError error = Unresolved(deck.Presentation, oldRef);
        Assert.AreEqual(RefErrorReason.NotFound, error.Reason);
        Assert.AreEqual(SlideScope(deck.First), error.NearestAncestor.ToString());
        Assert.IsNull(deck.First.Shapes.FindById(oldId), "No shape took over the ID the moved shape left behind.");
    }

    // ---- Edits that keep the element ----

    [TestMethod]
    public void RenamingRetextingAndAddingParagraphs_KeepsTheRefsOfTheShapes()
    {
        Deck deck = BuildDeck();
        var titleRef = ElementRef.Of(deck.Title);
        var firstParagraph = ElementRef.Of(deck.Title.TextBody!.Paragraphs[0]);
        var firstRun = ElementRef.Of(deck.Title.TextBody.Paragraphs[0].Items[0]);

        deck.Title.Name = "Renamed title";
        ((Run)deck.Title.TextBody.Paragraphs[0].Items[0]).Text = "Changed text";
        _ = deck.Title.TextBody.AddParagraph("Added last");
        _ = deck.Title.TextBody.Paragraphs[0].AppendRun(" and more");

        Assert.AreEqual(titleRef, ElementRef.Of(deck.Title));
        Assert.AreSame(deck.Title, titleRef.Resolve(deck.Presentation).Node);
        Assert.AreSame(deck.Title.TextBody.Paragraphs[0], firstParagraph.Resolve(deck.Presentation).Node, "Paragraphs and runs are positional: appending after them keeps them.");
        Assert.AreSame(deck.Title.TextBody.Paragraphs[0].Items[0], firstRun.Resolve(deck.Presentation).Node);
        Assert.AreEqual(titleRef + "/text/para:0/run:0", firstRun.ToString());
    }

    // ---- Save and load ----

    [TestMethod]
    public void SaveAndLoad_KeepsEveryRef_AlsoAfterASecondRoundTrip()
    {
        Deck deck = BuildDeck();
        List<Tracked> before = TrackAll(deck.Presentation);
        Assert.IsGreaterThan(30, before.Count, "The deck has pages, groups, shapes, text bodies, paragraphs and runs.");

        using Presentation loaded = Load(Save(deck.Presentation));
        AssertSameElements(loaded, before);
        using Presentation again = Load(Save(loaded));

        AssertSameElements(again, before);
        CollectionAssert.AreEqual(
            before.Select(static item => item.Ref.ToString()).ToArray(),
            TrackAll(again).Select(static item => item.Ref.ToString()).ToArray(),
            "Loading gives the same set of refs in the same order.");
    }

    [TestMethod]
    public void SaveAndLoad_AfterInsertsDeletesAndMoves_KeepsTheRefsOfTheSurvivors()
    {
        Deck deck = BuildDeck();
        List<Tracked> before = TrackAll(deck.Presentation);
        string removedSlide = ElementRef.Of(deck.Second).ToString();
        string removedShape = ElementRef.Of(deck.InOuter).ToString();
        _ = InsertSlide(deck.Presentation, 0, "Inserted first");
        deck.First.Shapes.Shapes.Insert(0, NewText("Behind everything", "back"));
        Assert.IsTrue(deck.Presentation.Slides.DetachItem(deck.Second));
        Assert.IsTrue(deck.Outer.Shapes.Remove(deck.InOuter));
        Assert.IsTrue(deck.Presentation.Slides.MoveItem(2, 0));
        deck.First.Shapes.Shapes.Move(deck.First.Shapes.Shapes.IndexOf(deck.Title), 0);
        var survivors = before.Where(item => !IsAtOrUnder(item.Ref, removedSlide) && !IsAtOrUnder(item.Ref, removedShape)).ToList();
        Assert.IsLessThan(before.Count, survivors.Count);
        Assert.IsGreaterThan(20, survivors.Count);

        using Presentation loaded = Load(Save(deck.Presentation));

        AssertSameElements(loaded, survivors);
        foreach (Tracked gone in before.Except(survivors))
        {
            Assert.AreEqual(RefErrorReason.NotFound, Unresolved(loaded, gone.Ref).Reason, gone.Ref.ToString());
        }

        List<Tracked> afterLoad = TrackAll(loaded);
        Assert.AreEqual(
            TrackAll(deck.Presentation).Count,
            afterLoad.Count,
            "Nothing appeared or vanished in the round trip.");
    }

    /// <summary>Tells whether a ref is the given ref or lies below it (the next character after the prefix is a slash).</summary>
    private static bool IsAtOrUnder(ElementRef reference, string prefix)
    {
        string text = reference.ToString();
        return text == prefix || text.StartsWith(prefix + "/", StringComparison.Ordinal);
    }

    [TestMethod]
    public void EditsAfterLoad_KeepTheRefsOfTheLoadedElements_AndNewShapesGetFreshIds()
    {
        Deck deck = BuildDeck();
        List<Tracked> before = TrackAll(deck.Presentation);
        using Presentation loaded = Load(Save(deck.Presentation));
        var loadedTracked = before.Select(item => new Tracked(item.Ref, item.Ref.Resolve(loaded).Node!, item.Description)).ToList();
        Slide loadedFirst = loaded.Slides[0];

        Slide inserted = InsertSlide(loaded, 0, "Inserted after load");
        loadedFirst.Shapes.Shapes.Insert(0, NewText("Added after load", "x"));
        _ = AddText(loadedFirst, "Added last after load", "y");
        Assert.IsTrue(loaded.Slides.DetachItem(loaded.Slides[^1]));

        var kept = loadedTracked.Where(item => item.Ref.Resolve(loaded).Succeeded).ToList();
        AssertSameNodes(loaded, kept);
        Assert.IsGreaterThan(before.Count / 2, kept.Count);
        uint highestLoadedShapeId = deck.First.Shapes.Descendants().Max(static shape => shape.Id);
        Assert.IsTrue(loadedFirst.Shapes.Descendants().Where(shape => shape.Name.StartsWith("Added", StringComparison.Ordinal)).All(shape => shape.Id > highestLoadedShapeId));
        Assert.IsGreaterThan(deck.Third.Id, inserted.Id);
    }

    // ---- Duplicate shape IDs ----

    [TestMethod]
    public void DuplicateShapeIds_AreRepairedByTheReader_SoEveryIdResolvesToOneShape()
    {
        // Shape IDs in document order: 2, 3, 2, 4, 3, 2 under the tree root 1. The first occurrences keep 2, 3 and 4; the later
        // duplicates take the IDs above the tree's maximum (4) in document order: 5, 6 and 7 (spec 09 section 6.14, FR-SHP-271).
        string document = string.Join(
            '\n',
            "slide\t300",
            "shape\t0\ttext\t2\tFirst two\tfirst",
            "shape\t0\tgroup\t3\tFirst three",
            "shape\t1\ttext\t2\tTwo in the group\tin group",
            "shape\t1\ttext\t4\tFour in the group\tfour",
            "shape\t0\ttext\t3\tThree again\tagain",
            "shape\t0\ttext\t2\tTwo once more\tlast",
            string.Empty);

        using Presentation loaded = Load(Encoding.UTF8.GetBytes(document));

        Slide slide = loaded.Slides.Single();
        string scope = "slide:300/";
        (string Ref, string Name)[] expected =
        [
            (scope + "shape:2", "text shape 'First two'"),
            (scope + "shape:3", "group 'First three'"),
            (scope + "shape:4", "text shape 'Four in the group'"),
            (scope + "shape:5", "text shape 'Two in the group'"),
            (scope + "shape:6", "text shape 'Three again'"),
            (scope + "shape:7", "text shape 'Two once more'"),
        ];
        foreach ((string text, string description) in expected)
        {
            RefResolution resolution = ElementRef.Parse(text).Resolve(loaded);
            Assert.IsTrue(resolution.Succeeded, text + ": " + resolution.Error?.Message);
            Assert.AreEqual(description, Describe(resolution.Node), text);
            Assert.AreEqual(text, ElementRef.Of(resolution.Node).ToString(), "The canonical ref of the shape is the ref that found it.");
        }

        uint[] ids = [.. slide.Shapes.Descendants().Select(static shape => shape.Id)];
        CollectionAssert.AreEqual(new uint[] { 2, 3, 5, 4, 6, 7 }, ids, "Paint order keeps the document order; only the later duplicates changed.");
        Assert.IsNull(ElementRef.Parse(scope + "shape:1").Resolve(loaded).Node, "The root ID of the tree addresses no shape.");
        Assert.AreEqual(RefErrorReason.NotFound, Unresolved(loaded, ElementRef.Parse(scope + "shape:8")).Reason);
    }

    [TestMethod]
    public void RepairedDuplicates_KeepTheirRefsAcrossSaveAndLoad_AndNewShapesAvoidThem()
    {
        string document = string.Join(
            '\n',
            "slide\t300",
            "shape\t0\ttext\t2\tFirst\ta",
            "shape\t0\ttext\t2\tSecond\tb",
            string.Empty);
        using Presentation loaded = Load(Encoding.UTF8.GetBytes(document));
        List<Tracked> repaired = TrackAll(loaded);
        Assert.AreEqual("slide:300/shape:2", repaired.Single(static item => item.Description == "text shape 'First'").Ref.ToString());
        Assert.AreEqual("slide:300/shape:3", repaired.Single(static item => item.Description == "text shape 'Second'").Ref.ToString());

        using Presentation again = Load(Save(loaded));
        AssertSameElements(again, repaired);

        TextShape added = AddText(again.Slides[0], "Added", "c");
        Assert.AreEqual("slide:300/shape:4", ElementRef.Of(added).ToString());
        AssertSameElements(again, repaired);
    }

    [TestMethod]
    public void TheSameShapeIdOnDifferentPages_IsNotADuplicate_AndTheScopeTellsThemApart()
    {
        string document = string.Join(
            '\n',
            "master\t2147483648",
            "shape\t0\ttext\t2\tOn master\tm",
            "layout\t2147483649",
            "shape\t0\ttext\t2\tOn layout\tl",
            "slide\t300",
            "shape\t0\ttext\t2\tOn first slide\ta",
            "slide\t301",
            "shape\t0\ttext\t2\tOn second slide\tb",
            string.Empty);

        using Presentation loaded = Load(Encoding.UTF8.GetBytes(document));

        (string Ref, string Description)[] expected =
        [
            ("master:2147483648/shape:2", "text shape 'On master'"),
            ("layout:2147483649/shape:2", "text shape 'On layout'"),
            ("slide:300/shape:2", "text shape 'On first slide'"),
            ("slide:301/shape:2", "text shape 'On second slide'"),
        ];
        foreach ((string text, string description) in expected)
        {
            RefResolution resolution = ElementRef.Parse(text).Resolve(loaded);
            Assert.IsTrue(resolution.Succeeded, text + ": " + resolution.Error?.Message);
            Assert.AreEqual(description, Describe(resolution.Node), text);
            Assert.AreEqual(text, ElementRef.Of(resolution.Node).ToString());
        }
    }

    // ---- The test format ----

    /// <summary>
    /// A reader and writer for the text form of a deck, standing in for the PPTX reader and writer until E21 lands. Lines are
    /// tab separated: <c>master|layout|slide id</c> opens a page (a layout belongs to the master before it), and
    /// <c>shape depth kind id name paragraph...</c> adds a <c>text</c> or <c>group</c> shape at that nesting depth to the page.
    /// </summary>
    private sealed class DeckTextFormat : IPresentationReader, IPresentationWriter
    {
        private static readonly DocumentFormat[] s_formats = [DocumentFormat.Pptx];

        private DeckTextFormat()
        {
        }

        internal static DeckTextFormat Instance { get; } = new();

        public IReadOnlyList<DocumentFormat> Formats => s_formats;

        // ---- Writing ----

        public void Write(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options)
        {
            var text = new StringBuilder();
            foreach (SlideMaster master in presentation.Masters)
            {
                AppendPage(text, "master", master);
                foreach (SlideLayout layout in master.Layouts)
                {
                    AppendPage(text, "layout", layout);
                }
            }

            foreach (Slide slide in presentation.Slides)
            {
                AppendPage(text, "slide", slide);
            }

            byte[] bytes = new UTF8Encoding(false).GetBytes(text.ToString());
            stream.Write(bytes, 0, bytes.Length);
        }

        public ValueTask WriteAsync(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken)
        {
            Write(presentation, stream, format, options);
            return ValueTask.CompletedTask;
        }

        private static void AppendPage(StringBuilder text, string kind, SlideBase page)
        {
            _ = text.Append(kind).Append('\t').Append(Id(page.PageId)).Append('\n');
            AppendShapes(text, page.Shapes.Shapes, 0);
        }

        private static void AppendShapes(StringBuilder text, ShapeCollection shapes, int depth)
        {
            foreach (Shape shape in shapes)
            {
                string kind = shape is GroupShape ? "group" : "text";
                _ = text.Append("shape\t").Append(depth.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(kind).Append('\t')
                    .Append(Id(shape.Id)).Append('\t').Append(shape.Name);
                if (shape is TextShape { TextBody: { } body })
                {
                    foreach (Paragraph paragraph in body.Paragraphs)
                    {
                        _ = text.Append('\t').Append(string.Concat(paragraph.Items.OfType<Run>().Select(static run => run.Text)));
                    }
                }

                _ = text.Append('\n');
                if (shape is GroupShape group)
                {
                    AppendShapes(text, group.Shapes, depth + 1);
                }
            }
        }

        // ---- Reading ----

        public Presentation Read(Stream stream, DocumentFormat format, LoadOptions options)
        {
            string content;
            using (var reader = new StreamReader(stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true))
            {
                content = reader.ReadToEnd();
            }

            List<PageRecord> pages = Parse(content);
            var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid("6c1f0a3e-2b7d-4e58-9a41-d3e5f7081b26") });
            var created = new List<SlideBase>();
            SlideMaster? currentMaster = null;
            var masterOf = new Dictionary<PageRecord, SlideMaster>();
            foreach (PageRecord record in pages)
            {
                SlideBase page;
                switch (record.Kind)
                {
                    case "master":
                        currentMaster = new SlideMaster(presentation);
                        page = currentMaster;
                        break;
                    case "layout":
                        page = new SlideLayout(presentation);
                        masterOf[record] = currentMaster!;
                        break;
                    default:
                        page = new Slide(presentation);
                        break;
                }

                page.PageId = record.Id;
                created.Add(page);
            }

            // A reader reserves the file IDs of every page before it attaches one (PageIdSpace.ReserveFileIds).
            Assert.IsEmpty(presentation.PageIds.ReserveFileIds(created), "The test documents have unique page IDs.");
            for (int i = 0; i < pages.Count; i++)
            {
                switch (created[i])
                {
                    case SlideMaster master:
                        presentation.Masters.AttachLast(master);
                        break;
                    case SlideLayout layout:
                        masterOf[pages[i]].Layouts.AttachLast(layout);
                        break;
                    case Slide slide:
                        presentation.Slides.AttachLast(slide);
                        break;
                }

                BuildShapes(created[i], pages[i]);
            }

            return presentation;
        }

        public ValueTask<Presentation> ReadAsync(Stream stream, DocumentFormat format, LoadOptions options, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(Read(stream, format, options));
        }

        private static List<PageRecord> Parse(string content)
        {
            var pages = new List<PageRecord>();
            foreach (string line in content.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] fields = line.Split('\t');
                if (fields[0] == "shape")
                {
                    pages[^1].Shapes.Add(new ShapeRecord(
                        int.Parse(fields[1], CultureInfo.InvariantCulture),
                        fields[2],
                        uint.Parse(fields[3], CultureInfo.InvariantCulture),
                        fields[4],
                        [.. fields.Skip(5)]));
                }
                else
                {
                    pages.Add(new PageRecord(fields[0], uint.Parse(fields[1], CultureInfo.InvariantCulture)));
                }
            }

            return pages;
        }

        private static void BuildShapes(SlideBase page, PageRecord record)
        {
            RepairDuplicateIds(record.Shapes, page.Shapes.RootId);
            var levels = new List<ShapeCollection> { page.Shapes.Shapes };
            foreach (ShapeRecord shapeRecord in record.Shapes)
            {
                levels.RemoveRange(shapeRecord.Depth + 1, levels.Count - shapeRecord.Depth - 1);
                Shape shape;
                if (shapeRecord.Kind == "group")
                {
                    shape = new GroupShape();
                }
                else
                {
                    var textShape = new TextShape();
                    FillText(textShape, shapeRecord.Paragraphs);
                    shape = textShape;
                }

                shape.Name = shapeRecord.Name;
                shape.Id = shapeRecord.Id;
                levels[shapeRecord.Depth].Add(shape);
                if (shape is GroupShape group)
                {
                    levels.Add(group.Shapes);
                }
            }
        }

        // Spec 09 section 6.14 for shapes without AlternateContent: the first occurrence of an ID keeps it, every later one gets
        // max + 1 in document order, where max is the largest ID anywhere in the tree, the root included.
        private static void RepairDuplicateIds(List<ShapeRecord> shapes, uint rootId)
        {
            var seen = new HashSet<uint> { rootId };
            uint max = Math.Max(rootId, shapes.Count == 0 ? 0 : shapes.Max(static shape => shape.Id));
            for (int i = 0; i < shapes.Count; i++)
            {
                if (!seen.Add(shapes[i].Id))
                {
                    max++;
                    shapes[i] = shapes[i] with { Id = max };
                    _ = seen.Add(max);
                }
            }
        }

        private sealed record PageRecord(string Kind, uint Id)
        {
            public List<ShapeRecord> Shapes { get; } = [];
        }

        private sealed record ShapeRecord(int Depth, string Kind, uint Id, string Name, string[] Paragraphs);
    }
}
