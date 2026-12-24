// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Inspection;
using PowerSharp.Sanitization;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Inspection;

/// <summary>
/// The content detectors of a document inspection (T40.12.02, FR-ENH-080, FR-ENH-081): comments with author counts, speaker notes with word
/// counts, hidden slides and hidden shapes, with the refs, counts and sanitize category of each finding, and the rule that a finding never
/// holds a name or a text.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-080")]
[Requirement("FR-ENH-081")]
public sealed class ContentDetectorTests
{
    private static readonly Guid s_seed = new("3e9a5c71-0b2d-4f86-a1c4-7d58e2f93b06");

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static (SlideMaster Master, SlideLayout Layout) AddMasterAndLayout(Presentation presentation)
    {
        var master = new SlideMaster(presentation);
        presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        var layout = new SlideLayout(presentation);
        presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        return (master, layout);
    }

    private static AutoShape AddShape(SlideBase page, bool hidden = false)
    {
        var shape = new AutoShape();
        page.Shapes.Shapes.Add(shape);
        shape.IsHidden = hidden;
        return shape;
    }

    private static string Id(uint id)
    {
        return id.ToString(CultureInfo.InvariantCulture);
    }

    private static InspectionOptions Only(params InspectionCategory[] categories)
    {
        return new InspectionOptions { Categories = categories };
    }

    // ---- Detect: selection and the empty deck ----

    [TestMethod]
    public void Detect_AnEmptyPresentation_HasNoFindings()
    {
        using Presentation presentation = NewPresentation();

        Assert.AreEqual(0, ContentDetectors.Detect(presentation, InspectionOptions.Default).Count);
    }

    [TestMethod]
    public void Detect_RunsOnlyTheSelectedCategories()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        slide.Hidden = true;
        _ = AddShape(slide, hidden: true);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        _ = slide.Comments.Add(author, "text");

        InspectionFinding[] all = [.. ContentDetectors.Detect(presentation, InspectionOptions.Default)];
        InspectionFinding[] hiddenSlidesOnly = [.. ContentDetectors.Detect(presentation, Only(InspectionCategory.HiddenSlides))];
        InspectionFinding[] unrelated = [.. ContentDetectors.Detect(presentation, Only(InspectionCategory.Macros, InspectionCategory.CustomProperties))];

        CollectionAssert.AreEquivalent(
            new[] { InspectionCategory.Comments, InspectionCategory.HiddenSlides, InspectionCategory.HiddenShapes },
            all.Select(static f => f.Category).ToArray());
        Assert.AreEqual(1, hiddenSlidesOnly.Length);
        Assert.AreEqual(InspectionCategory.HiddenSlides, hiddenSlidesOnly[0].Category);
        Assert.AreEqual(0, unrelated.Length);
    }

    [TestMethod]
    public void Detect_RejectsNullArguments()
    {
        using Presentation presentation = NewPresentation();

        Assert.ThrowsExactly<ArgumentNullException>(() => ContentDetectors.Detect(null!, InspectionOptions.Default));
        Assert.ThrowsExactly<ArgumentNullException>(() => ContentDetectors.Detect(presentation, null!));
    }

    [TestMethod]
    public void Categories_AreTheFourContentCategories()
    {
        CollectionAssert.AreEquivalent(
            new[] { InspectionCategory.Comments, InspectionCategory.SpeakerNotes, InspectionCategory.HiddenSlides, InspectionCategory.HiddenShapes },
            ContentDetectors.Categories.ToArray());
    }

    // ---- Comments ----

    [TestMethod]
    [DataRow(CommentStorage.Legacy)]
    [DataRow(CommentStorage.Modern)]
    public void Comments_CountCommentsAndRepliesAndDistinctAuthors_InBothStorages(CommentStorage storage)
    {
        using Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada Lovelace", "AL");
        CommentAuthor bob = presentation.CommentAuthors.Add("Bob Barker", "BB");
        Comment root = first.Comments.Add(ada, "first secret", new CommentOptions { Storage = storage });
        _ = root.AddReply(bob, "second secret");
        _ = root.AddReply(ada, "third secret");
        _ = second.Comments.Add(bob, "fourth secret", new CommentOptions { Storage = storage });

        InspectionFinding[] findings = [.. ContentDetectors.DetectComments(presentation)];

        Assert.AreEqual(2, findings.Length);
        Assert.AreEqual(InspectionCategory.Comments, findings[0].Category);
        Assert.AreEqual(SanitizeCategory.Comments, findings[0].SanitizeCategory);
        Assert.AreEqual(3, findings[0].Count);
        CollectionAssert.AreEqual(new[] { ElementRef.Parse("slide:" + Id(first.Id)) }, findings[0].Refs.ToArray());
        Assert.AreEqual("3 comments by 2 authors", findings[0].Detail);
        Assert.AreEqual(1, findings[1].Count);
        CollectionAssert.AreEqual(new[] { ElementRef.Parse("slide:" + Id(second.Id)) }, findings[1].Refs.ToArray());
        Assert.AreEqual("1 comment by 1 author", findings[1].Detail);
    }

    [TestMethod]
    public void Comments_NeverHoldNamesInitialsOrText()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Zebediah Quux", "ZQ");
        _ = slide.Comments.Add(author, "the launch date is confidential");

        InspectionFinding finding = ContentDetectors.DetectComments(presentation).Single();

        string shown = finding.Detail + "|" + finding + "|" + string.Join(",", finding.Refs) + "|" + string.Join(",", finding.PartNames);
        foreach (string secret in new[] { "Zebediah", "Quux", "ZQ", "launch", "confidential" })
        {
            Assert.DoesNotContain(secret, shown, StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void Comments_SlidesWithoutComments_AreNotReported()
    {
        using Presentation presentation = NewPresentation();
        Slide quiet = AddSlide(presentation);
        _ = quiet.Comments; // creating the empty collection reports nothing
        Slide loud = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        _ = loud.Comments.Add(author, "x");

        InspectionFinding finding = ContentDetectors.DetectComments(presentation).Single();

        CollectionAssert.AreEqual(new[] { ElementRef.Parse("slide:" + Id(loud.Id)) }, finding.Refs.ToArray());
    }

    [TestMethod]
    public void Comments_AuthorsWithoutAnyComment_AreOneFindingOnTheDeck()
    {
        using Presentation presentation = NewPresentation();
        _ = AddSlide(presentation);
        _ = presentation.CommentAuthors.Add("Ada", "A");
        _ = presentation.CommentAuthors.Add("Bob", "B");

        InspectionFinding finding = ContentDetectors.DetectComments(presentation).Single();

        Assert.AreEqual(InspectionCategory.Comments, finding.Category);
        Assert.AreEqual(2, finding.Count);
        CollectionAssert.AreEqual(new[] { ElementRef.Deck }, finding.Refs.ToArray());
        Assert.AreEqual("2 comment authors without comments", finding.Detail);
    }

    [TestMethod]
    public void Comments_AuthorsAreNotReportedAgainWhenCommentsExist()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        _ = presentation.CommentAuthors.Add("Unused", "U");
        _ = slide.Comments.Add(ada, "x");

        InspectionFinding finding = ContentDetectors.DetectComments(presentation).Single();

        Assert.AreEqual("1 comment by 1 author", finding.Detail);
    }

    [TestMethod]
    public void Comments_RemovedCommentsAreNotReported()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = slide.Comments.Add(ada, "x");
        comment.Remove();
        _ = presentation.CommentAuthors.Remove(ada);

        Assert.AreEqual(0, ContentDetectors.DetectComments(presentation).Count());
    }

    // ---- Hidden slides ----

    [TestMethod]
    public void HiddenSlides_AreOneFindingWithTheRefOfEachHiddenSlide()
    {
        using Presentation presentation = NewPresentation();
        Slide a = AddSlide(presentation);
        Slide b = AddSlide(presentation);
        Slide c = AddSlide(presentation);
        Slide d = AddSlide(presentation);
        b.Hidden = true;
        d.Hidden = true;

        InspectionFinding finding = ContentDetectors.DetectHiddenSlides(presentation).Single();

        Assert.AreEqual(InspectionCategory.HiddenSlides, finding.Category);
        Assert.AreEqual(SanitizeCategory.HiddenSlides, finding.SanitizeCategory);
        Assert.AreEqual(2, finding.Count);
        Assert.IsNull(finding.Bytes);
        Assert.AreEqual("2 hidden slides", finding.Detail);
        CollectionAssert.AreEqual(
            new[] { ElementRef.Parse("slide:" + Id(b.Id)), ElementRef.Parse("slide:" + Id(d.Id)) },
            finding.Refs.ToArray());
        Assert.IsFalse(finding.Refs.Contains(ElementRef.Parse("slide:" + Id(a.Id))));
        Assert.IsFalse(finding.Refs.Contains(ElementRef.Parse("slide:" + Id(c.Id))));
    }

    [TestMethod]
    public void HiddenSlides_NoHiddenSlide_NoFinding()
    {
        using Presentation presentation = NewPresentation();
        _ = AddSlide(presentation);

        Assert.AreEqual(0, ContentDetectors.DetectHiddenSlides(presentation).Count());
    }

    [TestMethod]
    public void HiddenSlides_ASlideThatIsShownAgain_IsNotReported()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        slide.Hidden = true;
        slide.Hidden = false;

        Assert.AreEqual(0, ContentDetectors.DetectHiddenSlides(presentation).Count());
    }

    // ---- Hidden shapes ----

    [TestMethod]
    public void HiddenShapes_AreOneFindingPerPageWithTheRefOfEachHiddenShape()
    {
        using Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        AutoShape visible = AddShape(first);
        AutoShape hiddenA = AddShape(first, hidden: true);
        AutoShape hiddenB = AddShape(first, hidden: true);
        AutoShape hiddenC = AddShape(second, hidden: true);
        _ = visible;

        InspectionFinding[] findings = [.. ContentDetectors.DetectHiddenShapes(presentation)];

        Assert.AreEqual(2, findings.Length);
        Assert.AreEqual(InspectionCategory.HiddenShapes, findings[0].Category);
        Assert.AreEqual(SanitizeCategory.HiddenShapes, findings[0].SanitizeCategory);
        Assert.AreEqual(2, findings[0].Count);
        Assert.AreEqual("2 hidden shapes", findings[0].Detail);
        CollectionAssert.AreEqual(
            new[]
            {
                ElementRef.Parse("slide:" + Id(first.Id) + "/shape:" + Id(hiddenA.Id)),
                ElementRef.Parse("slide:" + Id(first.Id) + "/shape:" + Id(hiddenB.Id)),
            },
            findings[0].Refs.ToArray());
        Assert.AreEqual(1, findings[1].Count);
        Assert.AreEqual("1 hidden shape", findings[1].Detail);
        CollectionAssert.AreEqual(
            new[] { ElementRef.Parse("slide:" + Id(second.Id) + "/shape:" + Id(hiddenC.Id)) },
            findings[1].Refs.ToArray());
    }

    [TestMethod]
    public void HiddenShapes_InsideAGroup_AreFoundAtAnyDepth()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var outer = new GroupShape();
        slide.Shapes.Shapes.Add(outer);
        var inner = new GroupShape();
        outer.Shapes.Add(inner);
        var leaf = new AutoShape();
        inner.Shapes.Add(leaf);
        leaf.IsHidden = true;
        var sibling = new AutoShape();
        outer.Shapes.Add(sibling);

        InspectionFinding finding = ContentDetectors.DetectHiddenShapes(presentation).Single();

        Assert.AreEqual(1, finding.Count);
        CollectionAssert.AreEqual(new[] { ElementRef.Of(leaf) }, finding.Refs.ToArray());
    }

    [TestMethod]
    public void HiddenShapes_AHiddenGroup_IsOneFindingAndItsVisibleChildrenAreNotCounted()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var group = new GroupShape();
        slide.Shapes.Shapes.Add(group);
        group.IsHidden = true;
        group.Shapes.Add(new AutoShape());
        group.Shapes.Add(new AutoShape());

        InspectionFinding finding = ContentDetectors.DetectHiddenShapes(presentation).Single();

        Assert.AreEqual(1, finding.Count);
        CollectionAssert.AreEqual(new[] { ElementRef.Of(group) }, finding.Refs.ToArray());
    }

    [TestMethod]
    public void HiddenShapes_OnLayoutsAndMasters_AreReportedWithTheirOwnRefs()
    {
        using Presentation presentation = NewPresentation();
        (SlideMaster master, SlideLayout layout) = AddMasterAndLayout(presentation);
        AutoShape onMaster = AddShape(master, hidden: true);
        AutoShape onLayout = AddShape(layout, hidden: true);

        InspectionFinding[] findings = [.. ContentDetectors.DetectHiddenShapes(presentation)];

        Assert.AreEqual(2, findings.Length);
        CollectionAssert.AreEqual(
            new[] { ElementRef.Parse("master:" + Id(master.Id) + "/shape:" + Id(onMaster.Id)) },
            findings[0].Refs.ToArray());
        CollectionAssert.AreEqual(
            new[] { ElementRef.Parse("layout:" + Id(layout.Id) + "/shape:" + Id(onLayout.Id)) },
            findings[1].Refs.ToArray());
    }

    [TestMethod]
    public void HiddenShapes_AShapeThatIsShownAgain_IsNotReported()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide, hidden: true);
        shape.IsHidden = false;

        Assert.AreEqual(0, ContentDetectors.DetectHiddenShapes(presentation).Count());
    }

    // ---- Speaker notes ----

    [TestMethod]
    public void SpeakerNotes_ReportOneFindingPerSlideWithTheWordCount()
    {
        using Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        Slide third = AddSlide(presentation);

        InspectionFinding[] findings =
        [
            .. ContentDetectors.DetectSpeakerNotes(
            [
                (first, "Open with the story.\nThen show the chart."),
                (second, string.Empty),
                (third, "Thanks"),
            ]),
        ];

        Assert.AreEqual(2, findings.Length);
        Assert.AreEqual(InspectionCategory.SpeakerNotes, findings[0].Category);
        Assert.AreEqual(SanitizeCategory.SpeakerNotes, findings[0].SanitizeCategory);
        Assert.AreEqual(1, findings[0].Count);
        Assert.AreEqual("8 words", findings[0].Detail);
        CollectionAssert.AreEqual(new[] { ElementRef.Parse("slide:" + Id(first.Id)) }, findings[0].Refs.ToArray());
        Assert.AreEqual("1 word", findings[1].Detail);
        CollectionAssert.AreEqual(new[] { ElementRef.Parse("slide:" + Id(third.Id)) }, findings[1].Refs.ToArray());
    }

    [TestMethod]
    public void SpeakerNotes_OfOnlyWhiteSpace_AreNotReported()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);

        Assert.AreEqual(0, ContentDetectors.DetectSpeakerNotes([(slide, " \t\r\n\u00A0\u3000 ")]).Count());
    }

    [TestMethod]
    public void SpeakerNotes_NeverHoldTheText()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);

        InspectionFinding finding = ContentDetectors.DetectSpeakerNotes([(slide, "price floor is nine hundred")]).Single();

        Assert.DoesNotContain("price", finding.Detail!, StringComparison.Ordinal);
        Assert.AreEqual("5 words", finding.Detail);
    }

    [TestMethod]
    public void SpeakerNotes_OfTheSlidesOfThePresentation_AreFound()
    {
        using Presentation presentation = NewPresentation();
        _ = AddSlide(presentation);
        Slide slide = AddSlide(presentation);
        Slide empty = AddSlide(presentation);

        Assert.AreEqual(0, ContentDetectors.Detect(presentation, Only(InspectionCategory.SpeakerNotes)).Count);

        slide.EnsureNotes().Text = "price floor\nis nine";
        _ = empty.EnsureNotes();
        InspectionFinding finding = ContentDetectors.Detect(presentation, Only(InspectionCategory.SpeakerNotes)).Single();

        Assert.AreEqual(ElementRef.Of(slide), finding.Refs.Single());
        Assert.AreEqual("4 words", finding.Detail);
    }

    [TestMethod]
    public void SpeakerNotes_RejectNullArguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ContentDetectors.DetectSpeakerNotes(null!).ToArray());
        Assert.ThrowsExactly<ArgumentNullException>(() => ContentDetectors.CountWords(null!));
    }

    // ---- CountWords ----

    [TestMethod]
    [DataRow("", 0)]
    [DataRow("   ", 0)]
    [DataRow("one", 1)]
    [DataRow(" one ", 1)]
    [DataRow("one two", 2)]
    [DataRow("one\ttwo\nthree\r\nfour", 4)]
    [DataRow("one  \u00A0 two", 2)]
    [DataRow("a\u3000b\u2003c", 3)]
    [DataRow("don't stop-me now", 3)]
    public void CountWords_CountsRunsOfNonWhiteSpace(string text, int expected)
    {
        Assert.AreEqual(expected, ContentDetectors.CountWords(text));
    }

    // ---- Determinism ----

    [TestMethod]
    public void Detect_TheSamePresentationGivesEqualFindingsEveryTime()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        slide.Hidden = true;
        _ = AddShape(slide, hidden: true);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        _ = slide.Comments.Add(author, "x");

        InspectionFinding[] first = [.. ContentDetectors.Detect(presentation, InspectionOptions.Default)];
        InspectionFinding[] second = [.. ContentDetectors.Detect(presentation, InspectionOptions.Default)];

        CollectionAssert.AreEqual(first, second);
    }

    [TestMethod]
    public void Detect_DoesNotChangeThePresentation()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        slide.Hidden = true;
        _ = AddShape(slide, hidden: true);
        long before = presentation.Version;

        _ = ContentDetectors.Detect(presentation, InspectionOptions.Default);

        Assert.AreEqual(before, presentation.Version);
    }
}
