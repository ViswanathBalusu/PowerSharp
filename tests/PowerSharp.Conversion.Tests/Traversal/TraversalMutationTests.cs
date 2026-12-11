// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Traversal;

/// <summary>
/// Tests of the mutation rule of <see cref="PresentationTraversal"/> (T34.05.02, FR-LOW-082): each collection is copied when the
/// enumeration reaches it, elements removed before they are reached are skipped, elements inserted later are not visited, the
/// reported index is the live one, and nothing the caller does while enumerating makes the enumeration throw.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-082")]
public sealed class TraversalMutationTests
{
    private static string Join(IEnumerable<string> names)
    {
        return string.Join(",", names);
    }

    private static string Join(IEnumerable<int> indexes)
    {
        return string.Join(",", indexes.Select(static index => index.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Four slides named by their shapes: slide k holds one shape "sk".</summary>
    private static (Presentation Presentation, Slide[] Slides) FourSlides()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        var slides = new Slide[4];
        for (int i = 0; i < slides.Length; i++)
        {
            slides[i] = TraversalDeck.AddSlide(presentation);
            _ = TraversalDeck.AddShape(slides[i], "s" + i.ToString(CultureInfo.InvariantCulture));
        }

        return (presentation, slides);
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

    private static string Text(Run run)
    {
        return run.Text;
    }

    // ---- Slides ----

    [TestMethod]
    public void Slides_ARemovedSlideIsSkippedAndTheIndexesAreLive()
    {
        (Presentation presentation, Slide[] slides) = FourSlides();
        List<string> seen = [];
        List<int> indexes = [];

        foreach (SlideItem item in PresentationTraversal.Slides(presentation))
        {
            seen.Add(item.Slide.Shapes.Shapes[0].Name);
            indexes.Add(item.Index);
            if (item.Index == 0)
            {
                TraversalDeck.Remove(presentation.Slides, slides[2]);
            }
        }

        Assert.AreEqual("s0,s1,s3", Join(seen));
        Assert.AreEqual("0,1,2", Join(indexes), "s3 moved from index 3 to index 2 when s2 was removed.");
    }

    [TestMethod]
    public void Slides_RemovingEachSlideAfterItIsVisitedVisitsAll()
    {
        (Presentation presentation, Slide[] slides) = FourSlides();
        List<Slide> seen = [];
        List<int> indexes = [];

        foreach (SlideItem item in PresentationTraversal.Slides(presentation))
        {
            seen.Add(item.Slide);
            indexes.Add(item.Index);
            TraversalDeck.Remove(presentation.Slides, item.Slide);
        }

        CollectionAssert.AreEqual(slides, seen);
        Assert.AreEqual("0,0,0,0", Join(indexes));
        Assert.AreEqual(0, presentation.Slides.Count);
    }

    [TestMethod]
    public void Slides_InsertedSlidesAreNotVisitedAndTheIndexesShift()
    {
        (Presentation presentation, Slide[] slides) = FourSlides();
        List<Slide> seen = [];
        List<int> indexes = [];
        Slide? inserted = null;

        foreach (SlideItem item in PresentationTraversal.Slides(presentation))
        {
            seen.Add(item.Slide);
            indexes.Add(item.Index);
            if (item.Index == 0)
            {
                inserted = TraversalDeck.InsertSlide(presentation, 0);
                _ = TraversalDeck.InsertSlide(presentation, presentation.Slides.Count);
            }
        }

        CollectionAssert.AreEqual(slides, seen);
        Assert.AreEqual("0,2,3,4", Join(indexes), "The first index was read before the insertion; the others are live.");
        Assert.IsFalse(seen.Contains(inserted!));
        Assert.AreEqual(6, presentation.Slides.Count);
    }

    [TestMethod]
    public void Slides_AMovedSlideIsVisitedOnceAtItsOriginalPlaceInTheCopyWithItsLiveIndex()
    {
        (Presentation presentation, Slide[] slides) = FourSlides();
        List<Slide> seen = [];

        foreach (SlideItem item in PresentationTraversal.Slides(presentation))
        {
            seen.Add(item.Slide);
            Assert.AreSame(item.Slide, presentation.Slides[item.Index]);
            if (seen.Count == 1)
            {
                TraversalDeck.Move(presentation.Slides, 3, 0);
            }
        }

        CollectionAssert.AreEqual(slides, seen);
    }

    [TestMethod]
    public void Slides_AllSlidesRemovedAtOnceEndTheEnumerationWithoutAnException()
    {
        (Presentation presentation, Slide[] slides) = FourSlides();
        int count = 0;

        foreach (SlideItem item in PresentationTraversal.Slides(presentation))
        {
            count++;
            foreach (Slide slide in slides)
            {
                TraversalDeck.Remove(presentation.Slides, slide);
            }

            Assert.AreSame(slides[0], item.Slide);
        }

        Assert.AreEqual(1, count);
    }

    [TestMethod]
    public void Slides_TheCopyIsTakenWhenTheFirstElementIsRequested()
    {
        (Presentation presentation, Slide[] slides) = FourSlides();

        IEnumerable<SlideItem> enumeration = PresentationTraversal.Slides(presentation);
        TraversalDeck.Remove(presentation.Slides, slides[1]);
        _ = TraversalDeck.AddSlide(presentation);

        List<Slide> seen = [.. enumeration.Select(static item => item.Slide)];

        CollectionAssert.AreEqual(new[] { slides[0], slides[2], slides[3], presentation.Slides[3] }, seen);
    }

    [TestMethod]
    public void Slides_ASecondEnumerationSeesTheModelAsItIsThen()
    {
        (Presentation presentation, Slide[] slides) = FourSlides();
        IEnumerable<SlideItem> enumeration = PresentationTraversal.Slides(presentation);

        Assert.HasCount(4, enumeration.ToList());
        TraversalDeck.Remove(presentation.Slides, slides[0]);

        Assert.HasCount(3, enumeration.ToList());
    }

    [TestMethod]
    public void Shapes_ASlideThatTurnsHiddenBeforeItIsReachedIsSkippedWhenHiddenSlidesAreExcluded()
    {
        (Presentation presentation, Slide[] slides) = FourSlides();
        var options = new TraversalOptions(IncludeHiddenSlides: false);
        List<string> seen = [];

        foreach (ShapeItem item in PresentationTraversal.Shapes(presentation, options))
        {
            seen.Add(item.Shape.Name);
            if (item.Shape.Name == "s0")
            {
                slides[1].Hidden = true;
            }
        }

        Assert.AreEqual("s0,s2,s3", Join(seen));
    }

    // ---- Masters and layouts ----

    [TestMethod]
    public void Masters_ARemovedMasterIsSkippedAndTheIndexesAreLive()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        SlideMaster first = TraversalDeck.AddMaster(presentation, 1, "M0");
        SlideMaster second = TraversalDeck.AddMaster(presentation, 1, "M1");
        SlideMaster third = TraversalDeck.AddMaster(presentation, 1, "M2");
        List<string> seen = [];
        List<int> indexes = [];

        foreach (PageItem<SlideMaster> item in PresentationTraversal.Masters(presentation))
        {
            seen.Add(item.Page.Name!);
            indexes.Add(item.Index);
            if (item.Index == 0)
            {
                TraversalDeck.Remove(presentation.Masters, second);
            }
        }

        Assert.AreEqual("M0,M2", Join(seen));
        Assert.AreEqual("0,1", Join(indexes));
        Assert.AreSame(first, presentation.Masters[0]);
        Assert.AreSame(third, presentation.Masters[1]);
    }

    [TestMethod]
    public void Layouts_ARemovedLayoutIsSkippedAndALayoutOfARemovedMasterGoesWithIt()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        SlideMaster first = TraversalDeck.AddMaster(presentation, 3, "M0");
        SlideMaster second = TraversalDeck.AddMaster(presentation, 2, "M1");
        SlideMaster third = TraversalDeck.AddMaster(presentation, 1, "M2");
        List<string> seen = [];
        List<int> indexes = [];

        foreach (PageItem<SlideLayout> item in PresentationTraversal.Layouts(presentation))
        {
            seen.Add(item.Page.Name!);
            indexes.Add(item.Index);
            if (item.Page.Name == "M0/layout0")
            {
                TraversalDeck.Remove(first.Layouts, first.Layouts[1]);
                TraversalDeck.Remove(presentation.Masters, second);
            }
        }

        Assert.AreEqual("M0/layout0,M0/layout2,M2/layout0", Join(seen));
        Assert.AreEqual("0,1,0", Join(indexes));
        Assert.AreSame(third, presentation.Masters[1]);
    }

    [TestMethod]
    public void Layouts_AMasterRemovedWhileItsLayoutsAreVisitedStopsItsLayouts()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        SlideMaster first = TraversalDeck.AddMaster(presentation, 3, "M0");
        _ = TraversalDeck.AddMaster(presentation, 1, "M1");
        List<string> seen = [];

        foreach (PageItem<SlideLayout> item in PresentationTraversal.Layouts(presentation))
        {
            seen.Add(item.Page.Name!);
            if (item.Page.Name == "M0/layout0")
            {
                TraversalDeck.Remove(presentation.Masters, first);
            }
        }

        Assert.AreEqual("M0/layout0,M1/layout0", Join(seen));
    }

    // ---- Shapes ----

    [TestMethod]
    public void Shapes_ARemovedSiblingIsSkippedAndAnInsertedOneIsNotVisited()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        Shape a = TraversalDeck.AddShape(slide, "A");
        _ = TraversalDeck.AddShape(slide, "B");
        _ = TraversalDeck.AddShape(slide, "C");
        Shape d = TraversalDeck.AddShape(slide, "D");
        List<string> seen = [];
        List<int> indexes = [];

        foreach (ShapeItem item in PresentationTraversal.Shapes(presentation))
        {
            seen.Add(item.Shape.Name);
            indexes.Add(item.Index);
            Assert.AreSame(item.Shape, slide.Shapes.Shapes[item.Index]);
            if (item.Shape == a)
            {
                _ = slide.Shapes.Shapes.Remove(slide.Shapes.Shapes[2]);
                slide.Shapes.Shapes.Insert(0, TraversalDeck.NewShape("X"));
            }
        }

        Assert.AreEqual("A,B,D", Join(seen));
        Assert.AreEqual("0,2,3", Join(indexes));
        Assert.AreEqual(4, slide.Shapes.Shapes.Count);
        Assert.AreSame(d, slide.Shapes.Shapes[3]);
    }

    [TestMethod]
    public void Shapes_ARemovedGroupIsNotDescendedInto()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        GroupShape group = TraversalDeck.AddGroup(slide, "G");
        _ = TraversalDeck.AddShape(group.Shapes, "B");
        _ = TraversalDeck.AddShape(group.Shapes, "C");
        _ = TraversalDeck.AddShape(slide, "E");
        List<string> seen = [];

        foreach (ShapeItem item in PresentationTraversal.Shapes(presentation))
        {
            seen.Add(item.Shape.Name);
            if (item.Shape == group)
            {
                _ = slide.Shapes.Shapes.Remove(group);
            }
        }

        Assert.AreEqual("G,E", Join(seen));
    }

    [TestMethod]
    public void Shapes_AChildRemovedBeforeItIsReachedIsSkippedAndAGroupThatLosesItsLastChildGoesAway()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        GroupShape outer = TraversalDeck.AddGroup(slide, "G");
        Shape b = TraversalDeck.AddShape(outer.Shapes, "B");
        GroupShape inner = TraversalDeck.AddGroup(outer.Shapes, "H");
        Shape c = TraversalDeck.AddShape(inner.Shapes, "C");
        _ = TraversalDeck.AddShape(outer.Shapes, "D");
        _ = TraversalDeck.AddShape(slide, "E");
        List<string> seen = [];

        foreach (ShapeItem item in PresentationTraversal.Shapes(presentation))
        {
            seen.Add(item.Shape.Name);
            if (item.Shape == b)
            {
                // C is the only child of H: removing it removes H too (FR-SHP-207), before H is reached.
                _ = inner.Shapes.Remove(c);
            }
        }

        Assert.AreEqual("G,B,D,E", Join(seen));
        Assert.IsNull(inner.Presentation);
    }

    [TestMethod]
    public void Shapes_AShapeMovedToAnotherContainerIsNotVisitedThroughTheOldOneButWhereItIsReached()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        GroupShape group = TraversalDeck.AddGroup(slide, "G");
        Shape b = TraversalDeck.AddShape(group.Shapes, "B");
        _ = TraversalDeck.AddShape(group.Shapes, "C");
        _ = TraversalDeck.AddShape(slide, "E");
        List<string> seen = [];
        List<int> indexes = [];

        foreach (ShapeItem item in PresentationTraversal.Shapes(presentation))
        {
            seen.Add(item.Shape.Name);
            indexes.Add(item.Index);
            if (item.Shape == group)
            {
                // B leaves the group and goes to the end of the slide. The slide's copy was taken before, so it lacks B, and the
                // group's copy is taken only now that the enumeration descends into the group, so it lacks B as well.
                _ = group.Shapes.Remove(b);
                slide.Shapes.Shapes.Add(b);
            }
        }

        Assert.AreEqual("G,C,E", Join(seen));
        Assert.AreEqual("0,0,1", Join(indexes));
    }

    [TestMethod]
    public void Shapes_TheShapesOfASlideRemovedWhileItsShapesAreVisitedAreSkippedAndTheNextSlideContinues()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide first = TraversalDeck.AddSlide(presentation);
        Slide second = TraversalDeck.AddSlide(presentation);
        _ = TraversalDeck.AddShape(first, "A");
        _ = TraversalDeck.AddShape(first, "B");
        _ = TraversalDeck.AddShape(second, "C");
        List<string> seen = [];
        List<int> indexes = [];

        foreach (ShapeItem item in PresentationTraversal.Shapes(presentation))
        {
            seen.Add(item.Shape.Name);
            indexes.Add(item.Index);
            if (item.Shape.Name == "A")
            {
                TraversalDeck.Remove(presentation.Slides, first);
            }
        }

        Assert.AreEqual("A,C", Join(seen));
        Assert.AreEqual("0,0", Join(indexes));
    }

    [TestMethod]
    public void Shapes_ASlideRemovedBeforeItIsReachedContributesNothing()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide first = TraversalDeck.AddSlide(presentation);
        Slide second = TraversalDeck.AddSlide(presentation);
        Slide third = TraversalDeck.AddSlide(presentation);
        _ = TraversalDeck.AddShape(first, "A");
        _ = TraversalDeck.AddShape(second, "B");
        _ = TraversalDeck.AddShape(third, "C");
        List<string> seen = [];

        foreach (ShapeItem item in PresentationTraversal.Shapes(presentation))
        {
            seen.Add(item.Shape.Name);
            TraversalDeck.Remove(presentation.Slides, second);
        }

        Assert.AreEqual("A,C", Join(seen));
    }

    [TestMethod]
    public void Shapes_ALayoutAndAMasterRemovedBeforeTheyAreReachedContributeNothing()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        SlideMaster master0 = TraversalDeck.AddMaster(presentation, 2, "M0");
        SlideMaster master1 = TraversalDeck.AddMaster(presentation, 1, "M1");
        _ = TraversalDeck.AddShape(master0, "m0");
        _ = TraversalDeck.AddShape(master1, "m1");
        _ = TraversalDeck.AddShape(master0.Layouts[0], "l0");
        _ = TraversalDeck.AddShape(master0.Layouts[1], "l1");
        _ = TraversalDeck.AddShape(master1.Layouts[0], "l2");
        Slide slide = TraversalDeck.AddSlide(presentation);
        _ = TraversalDeck.AddShape(slide, "s");
        List<string> seen = [];

        foreach (ShapeItem item in PresentationTraversal.Shapes(presentation, new TraversalOptions(IncludeLayouts: true, IncludeMasters: true)))
        {
            seen.Add(item.Shape.Name);
            if (item.Shape.Name == "s")
            {
                TraversalDeck.Remove(master0.Layouts, master0.Layouts[0]);
                TraversalDeck.Remove(presentation.Masters, master1);
            }
        }

        // l0 and the layout of the removed master M1 are gone, the masters list only M0.
        Assert.AreEqual("s,l1,m0", Join(seen));
    }

    [TestMethod]
    public void Shapes_APageThatIsEnumeratedOnItsOwnStaysEnumerableWhenItIsDetachedDuringTheLoop()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        _ = TraversalDeck.AddShape(slide, "A");
        _ = TraversalDeck.AddShape(slide, "B");
        _ = TraversalDeck.AddShape(slide, "C");
        List<string> seen = [];

        foreach (ShapeItem item in PresentationTraversal.Shapes(slide))
        {
            seen.Add(item.Shape.Name);
            if (item.Shape.Name == "A")
            {
                TraversalDeck.Remove(presentation.Slides, slide);
            }
        }

        Assert.AreEqual("A,B,C", Join(seen));
    }

    [TestMethod]
    public void Shapes_APageEnumeratedOnItsOwnSkipsAShapeRemovedBeforeItIsReached()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        _ = TraversalDeck.AddShape(slide, "A");
        _ = TraversalDeck.AddShape(slide, "B");
        _ = TraversalDeck.AddShape(slide, "C");
        List<string> seen = [];

        foreach (ShapeItem item in PresentationTraversal.Shapes(slide))
        {
            seen.Add(item.Shape.Name);
            slide.Shapes.Shapes.Clear();
        }

        Assert.AreEqual("A", Join(seen));
    }

    [TestMethod]
    public void Shapes_DeletingEveryVisitedShapeVisitsAllOfThemOnceWithIndexZero()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        for (int i = 0; i < 300; i++)
        {
            _ = TraversalDeck.AddShape(slide, "s" + i.ToString(CultureInfo.InvariantCulture));
        }

        int count = 0;
        foreach (ShapeItem item in PresentationTraversal.Shapes(presentation))
        {
            Assert.AreEqual(0, item.Index);
            _ = slide.Shapes.Shapes.Remove(item.Shape);
            count++;
        }

        Assert.AreEqual(300, count);
        Assert.AreEqual(0, slide.Shapes.Shapes.Count);
    }

    [TestMethod]
    public void Shapes_AShapeCanBeReorderedWhileItIsVisitedWithoutVisitingAnythingTwice()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        Slide slide = TraversalDeck.AddSlide(presentation);
        _ = TraversalDeck.AddShape(slide, "A");
        _ = TraversalDeck.AddShape(slide, "B");
        _ = TraversalDeck.AddShape(slide, "C");
        List<string> seen = [];

        foreach (ShapeItem item in PresentationTraversal.Shapes(presentation))
        {
            seen.Add(item.Shape.Name);
            Assert.AreSame(item.Shape, slide.Shapes.Shapes[item.Index]);
            if (item.Shape.Name == "A")
            {
                slide.Shapes.Shapes.Move(0, 2);
            }
        }

        Assert.AreEqual("A,B,C", Join(seen));
    }

    // ---- Paragraphs and runs ----

    private sealed class TextDeck
    {
        internal TextDeck()
        {
            Presentation = TraversalDeck.NewPresentation();
            Slide = TraversalDeck.AddSlide(Presentation);
            First = TraversalDeck.AddShape(Slide, "first");
            Second = TraversalDeck.AddShape(Slide, "second");
            P1 = Para("a1", "a2");
            P2 = Para("b1", "b2", "b3");
            P3 = Para("c1");
            FirstBody = [P1, P2, P3];
            SecondBody = [Para("d1")];
        }

        internal Presentation Presentation { get; }

        internal Slide Slide { get; }

        internal AutoShape First { get; }

        internal AutoShape Second { get; }

        internal Paragraph P1 { get; }

        internal Paragraph P2 { get; }

        internal Paragraph P3 { get; }

        internal List<Paragraph> FirstBody { get; }

        internal List<Paragraph> SecondBody { get; }

        internal TraversalSources Sources()
        {
            return new TraversalSources(
                static _ => null,
                shape => shape == First ? FirstBody : shape == Second ? SecondBody : null);
        }
    }

    [TestMethod]
    public void Paragraphs_ARemovedParagraphIsSkippedAndAnInsertedOneIsNotVisited()
    {
        var deck = new TextDeck();
        List<Paragraph> seen = [];
        List<int> indexes = [];

        foreach (ParagraphItem item in PresentationTraversal.ParagraphsWith(deck.Presentation, new TraversalOptions(), deck.Sources()))
        {
            seen.Add(item.Paragraph);
            indexes.Add(item.Index);
            if (item.Paragraph == deck.P1)
            {
                deck.FirstBody.Remove(deck.P2);
                deck.FirstBody.Insert(0, Para("new"));
                deck.FirstBody.Add(Para("late"));
            }
        }

        Assert.HasCount(3, seen);
        Assert.AreSame(deck.P1, seen[0]);
        Assert.AreSame(deck.P3, seen[1]);
        Assert.AreSame(deck.SecondBody[0], seen[2]);
        Assert.AreEqual("0,2,0", Join(indexes), "P2 left and one paragraph came in front, so P3 is still at index 2.");
    }

    [TestMethod]
    public void Paragraphs_ABodyThatGrowsBeforeItsShapeIsReachedIsCopiedWithTheNewParagraphs()
    {
        var deck = new TextDeck();
        List<Paragraph> seen = [];
        Paragraph added = Para("added");

        foreach (ParagraphItem item in PresentationTraversal.ParagraphsWith(deck.Presentation, new TraversalOptions(), deck.Sources()))
        {
            seen.Add(item.Paragraph);
            if (item.Paragraph == deck.P3)
            {
                deck.SecondBody.Add(added);
            }
        }

        Assert.IsTrue(seen.Contains(added), "The text body of the second shape is copied when the enumeration reaches that shape.");
        Assert.AreEqual(5, seen.Count);
    }

    [TestMethod]
    public void Paragraphs_TheParagraphsOfAShapeRemovedWhileTheyAreVisitedAreSkipped()
    {
        var deck = new TextDeck();
        List<Paragraph> seen = [];

        foreach (ParagraphItem item in PresentationTraversal.ParagraphsWith(deck.Presentation, new TraversalOptions(), deck.Sources()))
        {
            seen.Add(item.Paragraph);
            if (item.Paragraph == deck.P1)
            {
                _ = deck.Slide.Shapes.Shapes.Remove(deck.First);
            }
        }

        Assert.HasCount(2, seen);
        Assert.AreSame(deck.P1, seen[0]);
        Assert.AreSame(deck.SecondBody[0], seen[1]);
    }

    [TestMethod]
    public void Paragraphs_AShapeWhoseBodyDisappearsEndsItsParagraphsWithoutAnException()
    {
        var deck = new TextDeck();
        bool bodyGone = false;
        var sources = new TraversalSources(
            static _ => null,
            shape => shape == deck.First && !bodyGone ? deck.FirstBody : null);
        List<Paragraph> seen = [];

        foreach (ParagraphItem item in PresentationTraversal.ParagraphsWith(deck.Presentation, new TraversalOptions(), sources))
        {
            seen.Add(item.Paragraph);
            bodyGone = true;
        }

        Assert.HasCount(1, seen);
    }

    [TestMethod]
    public void Runs_ARemovedRunIsSkippedAndTheIndexIsTheLiveOneInTheInlineItems()
    {
        var deck = new TextDeck();
        List<string> seen = [];
        List<int> indexes = [];

        foreach (RunItem item in PresentationTraversal.RunsWith(deck.Presentation, new TraversalOptions(), deck.Sources()))
        {
            seen.Add(Text(item.Run));
            indexes.Add(item.Index);
            Assert.AreSame(item.Run, item.Paragraph.Items[item.Index]);
            if (Text(item.Run) == "b1")
            {
                item.Paragraph.RemoveItemAt(1);
            }
        }

        Assert.AreEqual("a1,a2,b1,b3,c1,d1", Join(seen));
        Assert.AreEqual("0,1,0,1,0,0", Join(indexes));
    }

    [TestMethod]
    public void Runs_ARunInsertedWhileTheParagraphIsVisitedIsNotVisited()
    {
        var deck = new TextDeck();
        List<string> seen = [];

        foreach (RunItem item in PresentationTraversal.RunsWith(deck.Presentation, new TraversalOptions(), deck.Sources()))
        {
            seen.Add(Text(item.Run));
            if (Text(item.Run) == "a1")
            {
                item.Paragraph.InsertItem(0, new Run("front"));
            }
        }

        Assert.AreEqual("a1,a2,b1,b2,b3,c1,d1", Join(seen));
    }

    [TestMethod]
    public void Runs_TheRunsOfAParagraphRemovedFromItsBodyAreSkipped()
    {
        var deck = new TextDeck();
        List<string> seen = [];

        foreach (RunItem item in PresentationTraversal.RunsWith(deck.Presentation, new TraversalOptions(), deck.Sources()))
        {
            seen.Add(Text(item.Run));
            if (Text(item.Run) == "b1")
            {
                deck.FirstBody.Remove(deck.P2);
            }
        }

        Assert.AreEqual("a1,a2,b1,c1,d1", Join(seen));
    }

    [TestMethod]
    public void Runs_TheRunsOfAShapeOnARemovedSlideAreSkipped()
    {
        var deck = new TextDeck();
        Slide later = TraversalDeck.AddSlide(deck.Presentation);
        AutoShape third = TraversalDeck.AddShape(later, "third");
        List<Paragraph> thirdBody = [Para("z1")];
        var sources = new TraversalSources(
            static _ => null,
            shape => shape == deck.First ? deck.FirstBody : shape == third ? thirdBody : null);
        List<string> seen = [];

        foreach (RunItem item in PresentationTraversal.RunsWith(deck.Presentation, new TraversalOptions(), sources))
        {
            seen.Add(Text(item.Run));
            if (Text(item.Run) == "a1")
            {
                TraversalDeck.Remove(deck.Presentation.Slides, deck.Slide);
            }
        }

        Assert.AreEqual("a1,z1", Join(seen));
    }

    // ---- Never throws ----

    [TestMethod]
    public void Mutations_OfEveryKindDuringEveryEnumerationNeverThrow()
    {
        var deck = new TextDeck();
        _ = TraversalDeck.AddSlide(deck.Presentation);
        SlideMaster master = TraversalDeck.AddMaster(deck.Presentation, 2, "M");
        _ = TraversalDeck.AddShape(master, "m");
        _ = TraversalDeck.AddShape(master.Layouts[0], "l");
        GroupShape group = TraversalDeck.AddGroup(deck.Slide, "G");
        _ = TraversalDeck.AddShape(group.Shapes, "g1");
        _ = TraversalDeck.AddShape(group.Shapes, "g2");
        var everything = new TraversalOptions(IncludeLayouts: true, IncludeMasters: true);
        TraversalSources sources = deck.Sources();

        // Every visited element triggers a different mutation, cycling through all kinds, and every enumeration is run to the end.
        int step = 0;
        void Mutate()
        {
            switch (step++ % 6)
            {
                case 0:
                    deck.Slide.Shapes.Shapes.Clear();
                    break;
                case 1:
                    _ = TraversalDeck.InsertSlide(deck.Presentation, 0);
                    break;
                case 2:
                    if (deck.Presentation.Slides.Count > 1)
                    {
                        TraversalDeck.Remove(deck.Presentation.Slides, deck.Presentation.Slides[^1]);
                    }

                    break;
                case 3:
                    deck.FirstBody.Clear();
                    break;
                case 4:
                    if (deck.P1.Items.Count > 0)
                    {
                        deck.P1.RemoveItemAt(0);
                    }

                    break;
                default:
                    if (master.Layouts.Count > 0)
                    {
                        TraversalDeck.Remove(master.Layouts, master.Layouts[0]);
                    }

                    break;
            }
        }

        foreach (SlideItem unused in PresentationTraversal.Slides(deck.Presentation))
        {
            Mutate();
        }

        foreach (PageItem<SlideMaster> unused in PresentationTraversal.Masters(deck.Presentation))
        {
            Mutate();
        }

        foreach (PageItem<SlideLayout> unused in PresentationTraversal.Layouts(deck.Presentation))
        {
            Mutate();
        }

        foreach (ShapeItem unused in PresentationTraversal.ShapesWith(deck.Presentation, everything, sources))
        {
            Mutate();
        }

        foreach (ParagraphItem unused in PresentationTraversal.ParagraphsWith(deck.Presentation, everything, sources))
        {
            Mutate();
        }

        foreach (RunItem unused in PresentationTraversal.RunsWith(deck.Presentation, everything, sources))
        {
            Mutate();
        }

        Assert.IsGreaterThan(0, step);
    }

    [TestMethod]
    public void Visiting_WithACallbackThatOnlyEditsProperties_KeepsTheOrder()
    {
        var deck = new TextDeck();
        string before = Join(PresentationTraversal.ShapesWith(deck.Presentation, new TraversalOptions(), deck.Sources()).Select(static item => item.Shape.Name));

        // Visiting alone, even with a callback that edits properties, changes nothing of the order.
        List<string> during = [];
        foreach (ShapeItem item in PresentationTraversal.ShapesWith(deck.Presentation, new TraversalOptions(), deck.Sources()))
        {
            during.Add(item.Shape.Name);
            item.Shape.Name += "-edited";
        }

        Assert.AreEqual(before, Join(during));
    }
}
