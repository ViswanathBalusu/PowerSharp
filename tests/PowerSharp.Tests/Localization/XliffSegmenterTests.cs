// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Enhancements;
using PowerSharp.Localization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Localization;

/// <summary>
/// Segmentation of a deck into XLIFF translation units (T40.19.01, FR-ENH-140, FR-ENH-145): the unit per paragraph or per shape, the
/// IDs built from the slide ID, shape ID and paragraph index and their stability, the optional groups of notes, comments, alternative
/// text and chart text, and the paragraphs that are skipped.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-140")]
[Requirement("FR-ENH-145")]
public sealed class XliffSegmenterTests
{
    private static readonly Guid s_seed = new("3e9a1c47-5d02-4b86-a7f3-91c8e2d5b640");

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    // Adds a slide with the given slide ID.
    private static Slide AddSlide(Presentation presentation, uint id)
    {
        var slide = new Slide(presentation) { PageId = id };
        Assert.IsTrue(presentation.PageIds.TryReserve(PageKind.Slide, id), "The test gives each slide of a deck its own ID.");
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    // Adds a text shape whose body has one paragraph per text.
    private static TextShape AddText(SlideBase page, params string[] paragraphs)
    {
        var shape = new TextShape();
        page.Shapes.Shapes.Add(shape);
        TextBody body = shape.EnsureTextBody();
        for (int i = 0; i < paragraphs.Length; i++)
        {
            Paragraph paragraph = i == 0 ? body.Paragraphs[0] : body.AddParagraph();
            if (paragraphs[i].Length > 0)
            {
                _ = paragraph.AppendRun(paragraphs[i]);
            }
        }

        return shape;
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static string[] Ids(XliffSegmentation segmentation)
    {
        return [.. segmentation.EnumerateUnits().Select(static unit => unit.Id)];
    }

    private static string Sh(uint slideId, Shape shape)
    {
        return "s" + slideId.ToString(CultureInfo.InvariantCulture) + "-sh" + shape.Id.ToString(CultureInfo.InvariantCulture);
    }

    // A deck of two slides that the stability tests build more than once.
    private static Presentation BuildDeck()
    {
        Presentation deck = NewPresentation();
        Slide first = AddSlide(deck, 256);
        _ = AddText(first, "Agenda", "Welcome", "Questions");
        Slide second = AddSlide(deck, 257);
        _ = AddText(second, "Results");
        _ = AddText(second, "Revenue grew", string.Empty, "Costs fell");
        return deck;
    }

    // ------------------------------------------------------------------ unit IDs

    [TestMethod]
    public void UnitIds_HaveTheDocumentedShapes()
    {
        Assert.AreEqual("s257", XliffUnitIds.Slide(257));
        Assert.AreEqual("s257-sh4", XliffUnitIds.Shape(257, 4));
        Assert.AreEqual("s257-sh4-p1", XliffUnitIds.Paragraph(XliffUnitIds.Shape(257, 4), 1));
        Assert.AreEqual("s257-sh9-r0c2", XliffUnitIds.TableCell(257, 9, 0, 2));
        Assert.AreEqual("s257-sh9-r0c2-p0", XliffUnitIds.Paragraph(XliffUnitIds.TableCell(257, 9, 0, 2), 0));
        Assert.AreEqual("s257-notes-sh2", XliffUnitIds.NotesShape(257, 2));
        Assert.AreEqual("s257-cm3", XliffUnitIds.Comment(257, 3, null));
        Assert.AreEqual("s257-cm3-r1", XliffUnitIds.Comment(257, 3, 1));
        Assert.AreEqual("s257-notes", XliffUnitIds.Group(257, XliffGroupKind.Notes));
        Assert.AreEqual("s257-comments", XliffUnitIds.Group(257, XliffGroupKind.Comments));
        Assert.AreEqual("s257-alt", XliffUnitIds.Group(257, XliffGroupKind.AltText));
        Assert.AreEqual("s257-charts", XliffUnitIds.Group(257, XliffGroupKind.ChartText));
    }

    // ------------------------------------------------------------------ paragraph granularity

    [TestMethod]
    public void Paragraph_OneUnitPerParagraphWithSlideShapeAndParagraphIndex()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 257);
        TextShape shape = AddText(slide, "Title", "Second", "Third");

        XliffSegmentation result = XliffSegmenter.Segment(deck, XliffOptions.Default);

        string prefix = Sh(257, shape);
        AssertSequence(Ids(result), prefix + "-p0", prefix + "-p1", prefix + "-p2");
        AssertSequence(result.EnumerateUnits().Select(static u => u.Text).ToArray(), "Title", "Second", "Third");
        Assert.AreEqual(3, result.UnitCount);
        XliffGroup group = result.Slides.Single();
        Assert.AreEqual("s257", group.Id);
        Assert.AreEqual(XliffGroupKind.Slide, group.Kind);
        XliffUnit second = group.Units[1];
        Assert.AreEqual(XliffUnitKind.ShapeText, second.Kind);
        Assert.AreSame(shape, second.Node);
        Assert.AreSame(shape.TextBody, second.Body);
        AssertSequence(second.ParagraphIndexes.ToArray(), 1);
    }

    [TestMethod]
    public void Paragraph_SkippedParagraphsKeepTheIndexOfTheOthers()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 257);
        TextShape shape = AddText(slide, "One", string.Empty, "   ", "Four");
        _ = shape.TextBody!.Paragraphs[2].AppendRun("\t \u00A0\u2003");

        XliffSegmentation result = XliffSegmenter.Segment(deck, XliffOptions.Default);

        string prefix = Sh(257, shape);
        AssertSequence(Ids(result), prefix + "-p0", prefix + "-p3");
    }

    [TestMethod]
    public void Skipped_ShapesWithoutTextAndSlidesWithoutUnitsGiveNothing()
    {
        Presentation deck = NewPresentation();
        Slide empty = AddSlide(deck, 256);
        _ = AddText(empty, string.Empty);
        _ = AddText(empty, "  ", " ");
        var plain = new TextShape();
        empty.Shapes.Shapes.Add(plain);
        Slide filled = AddSlide(deck, 257);
        TextShape shape = AddText(filled, "Hello");

        XliffSegmentation result = XliffSegmenter.Segment(deck, XliffOptions.Default);

        Assert.AreEqual(1, result.Slides.Count, "The slide without a unit has no group.");
        Assert.AreEqual("s257", result.Slides[0].Id);
        AssertSequence(Ids(result), Sh(257, shape) + "-p0");
    }

    [TestMethod]
    public void Paragraph_ShapesOfGroupsAreSegmentedInPaintOrder()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 257);
        TextShape before = AddText(slide, "Before");
        var group = new GroupShape();
        slide.Shapes.Shapes.Add(group);
        var inner = new TextShape();
        group.Shapes.Add(inner);
        _ = inner.EnsureTextBody().Paragraphs[0].AppendRun("Inside");
        TextShape after = AddText(slide, "After");

        XliffSegmentation result = XliffSegmenter.Segment(deck, XliffOptions.Default);

        AssertSequence(Ids(result), Sh(257, before) + "-p0", Sh(257, inner) + "-p0", Sh(257, after) + "-p0");
        AssertSequence(result.EnumerateUnits().Select(static u => u.Text).ToArray(), "Before", "Inside", "After");
    }

    // ------------------------------------------------------------------ shape granularity

    [TestMethod]
    public void Shape_OneUnitPerShapeHoldingItsParagraphsWithText()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 257);
        TextShape shape = AddText(slide, "Line one", string.Empty, "Line three");
        TextShape single = AddText(slide, "Only");
        var options = new XliffOptions { Granularity = XliffGranularity.Shape };

        XliffSegmentation result = XliffSegmenter.Segment(deck, options);

        AssertSequence(Ids(result), Sh(257, shape), Sh(257, single));
        XliffUnit first = result.Slides[0].Units[0];
        Assert.AreEqual("Line one\nLine three", first.Text);
        AssertSequence(first.ParagraphIndexes.ToArray(), 0, 2);
        Assert.AreEqual("Only", result.Slides[0].Units[1].Text);
    }

    [TestMethod]
    public void Shape_AShapeWithoutTextGivesNoUnit()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 257);
        _ = AddText(slide, " ", string.Empty);

        XliffSegmentation result = XliffSegmenter.Segment(deck, new XliffOptions { Granularity = XliffGranularity.Shape });

        Assert.AreEqual(0, result.UnitCount);
        Assert.AreEqual(0, result.Slides.Count);
    }

    // ------------------------------------------------------------------ table cells (the table model comes with chapter 13)

    [TestMethod]
    public void SegmentBody_UsesTheCellPrefixForParagraphAndShapeGranularity()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 257);
        TextShape owner = AddText(slide, "Cell one", "Cell two");
        string prefix = XliffUnitIds.TableCell(257, 9, 0, 2);

        IReadOnlyList<XliffUnit> paragraphs = XliffSegmenter.SegmentBody(owner.TextBody!, prefix, owner, XliffUnitKind.TableCellText, XliffOptions.Default);
        IReadOnlyList<XliffUnit> whole = XliffSegmenter.SegmentBody(
            owner.TextBody!, prefix, owner, XliffUnitKind.TableCellText, new XliffOptions { Granularity = XliffGranularity.Shape });

        AssertSequence(paragraphs.Select(static u => u.Id).ToArray(), "s257-sh9-r0c2-p0", "s257-sh9-r0c2-p1");
        Assert.AreEqual(XliffUnitKind.TableCellText, paragraphs[0].Kind);
        Assert.AreEqual(1, whole.Count);
        Assert.AreEqual("s257-sh9-r0c2", whole[0].Id);
        Assert.AreEqual("Cell one\nCell two", whole[0].Text);
    }

    // ------------------------------------------------------------------ stability

    [TestMethod]
    public void Ids_AreTheSameAcrossTwoExportsOfTheSameDeckAndOfTwoBuilds()
    {
        Presentation deck = BuildDeck();

        string[] one = Ids(XliffSegmenter.Segment(deck, XliffOptions.Default));
        string[] two = Ids(XliffSegmenter.Segment(deck, XliffOptions.Default));
        string[] rebuilt = Ids(XliffSegmenter.Segment(BuildDeck(), XliffOptions.Default));

        Assert.AreEqual(6, one.Length);
        CollectionAssert.AreEqual(one, two);
        CollectionAssert.AreEqual(one, rebuilt);
        Assert.AreEqual(6, one.Distinct(StringComparer.Ordinal).Count(), "The IDs are unique.");
        Assert.IsTrue(one.All(static id => id.All(static c => char.IsAsciiLetterOrDigit(c) || c == '-')), "The IDs are valid XLIFF IDs.");
    }

    [TestMethod]
    public void Ids_OfASlideDoNotChangeWhenAnotherSlideIsEdited()
    {
        Presentation deck = BuildDeck();
        string[] before = Ids(XliffSegmenter.Segment(deck, XliffOptions.Default)).Where(static id => id.StartsWith("s257-", StringComparison.Ordinal)).ToArray();

        // Edit slide 256 (insert a paragraph at the front, add a shape), add a slide before the other and one after it.
        Slide edited = deck.Slides.Single(static s => s.Id == 256);
        var shape = (TextShape)edited.Shapes.Shapes[0];
        shape.TextBody!.InsertParagraph(0, new Paragraph());
        _ = shape.TextBody.Paragraphs[0].AppendRun("New first line");
        _ = AddText(edited, "Another shape");
        Slide added = AddSlide(deck, 300);
        _ = AddText(added, "Appended slide");
        string[] after = Ids(XliffSegmenter.Segment(deck, XliffOptions.Default)).Where(static id => id.StartsWith("s257-", StringComparison.Ordinal)).ToArray();

        Assert.AreEqual(3, before.Length);
        CollectionAssert.AreEqual(before, after);
    }

    [TestMethod]
    public void Ids_OfASlideDoNotChangeWhenAnotherSlideIsRemoved()
    {
        Presentation deck = BuildDeck();
        string[] before = Ids(XliffSegmenter.Segment(deck, XliffOptions.Default)).Where(static id => id.StartsWith("s257-", StringComparison.Ordinal)).ToArray();

        Slide first = deck.Slides.Single(static s => s.Id == 256);
        Assert.IsTrue(deck.Slides.DetachItem(first));
        string[] after = Ids(XliffSegmenter.Segment(deck, XliffOptions.Default));

        CollectionAssert.AreEqual(before, after);
    }

    // ------------------------------------------------------------------ optional groups

    [TestMethod]
    public void Groups_NotesCommentsAndAltTextFormOptionalGroupsInAFixedOrder()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 257);
        TextShape body = AddText(slide, "Body");
        body.AltText = "A chart of revenue";
        body.AltTextTitle = "Revenue";
        var picture = new TextShape { AltText = "Logo" };
        slide.Shapes.Shapes.Add(picture);
        CommentAuthor author = deck.CommentAuthors.Add("Ada", "A");
        Comment comment = slide.Comments.Add(author, "Please check");
        _ = comment.AddReply(author, "Done");
        _ = slide.Comments.Add(author, "   ");
        var notes = new NotesSlide(deck);
        TextShape noteShape = AddText(notes, "Speaker note", string.Empty);

        XliffSegmentation result = XliffSegmenter.Segment(deck, XliffOptions.Default, s => s == slide ? notes : null);

        XliffGroup group = result.Slides.Single();
        AssertSequence(group.Units.Select(static u => u.Id).ToArray(), Sh(257, body) + "-p0");
        AssertSequence(group.Groups.Select(static g => g.Kind).ToArray(), XliffGroupKind.Notes, XliffGroupKind.Comments, XliffGroupKind.AltText);
        AssertSequence(group.Groups.Select(static g => g.Id).ToArray(), "s257-notes", "s257-comments", "s257-alt");
        AssertSequence(group.Groups[0].Units.Select(static u => u.Id).ToArray(), "s257-notes-sh" + noteShape.Id.ToString(CultureInfo.InvariantCulture) + "-p0");
        Assert.AreEqual(XliffUnitKind.NotesText, group.Groups[0].Units[0].Kind);
        AssertSequence(group.Groups[1].Units.Select(static u => u.Id).ToArray(), "s257-cm0", "s257-cm0-r0");
        AssertSequence(group.Groups[1].Units.Select(static u => u.Text).ToArray(), "Please check", "Done");
        Assert.AreSame(comment, group.Groups[1].Units[0].Node);
        AssertSequence(group.Groups[2].Units.Select(static u => u.Id), Sh(257, body) + "-alttitle", Sh(257, body) + "-alt", Sh(257, picture) + "-alt");
        AssertSequence(group.Groups[2].Units.Select(static u => u.Text), "Revenue", "A chart of revenue", "Logo");
        Assert.AreEqual(7, result.UnitCount, "One shape unit, one note, two comments, three alternative texts.");
    }

    [TestMethod]
    public void Groups_AreAbsentWhenTheyHaveNoUnitsOrTheirOptionIsOff()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 257);
        TextShape body = AddText(slide, "Body");
        body.AltText = "Alt";
        CommentAuthor author = deck.CommentAuthors.Add("Ada", "A");
        _ = slide.Comments.Add(author, "Comment");
        var notes = new NotesSlide(deck);
        _ = AddText(notes, "Note");
        Func<Slide, NotesSlide?> notesOf = _ => notes;

        XliffGroup all = XliffSegmenter.Segment(deck, XliffOptions.Default, notesOf).Slides.Single();
        XliffGroup noNotes = XliffSegmenter.Segment(deck, new XliffOptions { IncludeNotes = false }, notesOf).Slides.Single();
        XliffGroup noComments = XliffSegmenter.Segment(deck, new XliffOptions { IncludeComments = false }, notesOf).Slides.Single();
        XliffGroup noAlt = XliffSegmenter.Segment(deck, new XliffOptions { IncludeAltText = false }, notesOf).Slides.Single();
        XliffGroup noChartText = XliffSegmenter.Segment(deck, new XliffOptions { IncludeChartText = false }, notesOf).Slides.Single();
        XliffGroup noNotesResolver = XliffSegmenter.Segment(deck, XliffOptions.Default).Slides.Single();

        Assert.AreEqual(3, all.Groups.Count);
        AssertSequence(noNotes.Groups.Select(static g => g.Kind).ToArray(), XliffGroupKind.Comments, XliffGroupKind.AltText);
        AssertSequence(noComments.Groups.Select(static g => g.Kind).ToArray(), XliffGroupKind.Notes, XliffGroupKind.AltText);
        AssertSequence(noAlt.Groups.Select(static g => g.Kind).ToArray(), XliffGroupKind.Notes, XliffGroupKind.Comments);
        Assert.AreEqual(3, noChartText.Groups.Count, "No chart model exists yet, so the option changes nothing.");
        AssertSequence(noNotesResolver.Groups.Select(static g => g.Kind).ToArray(), XliffGroupKind.Comments, XliffGroupKind.AltText);
    }

    [TestMethod]
    public void Groups_ASlideWithOnlyAGroupKeepsItsSlideGroup()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 257);
        CommentAuthor author = deck.CommentAuthors.Add("Ada", "A");
        _ = slide.Comments.Add(author, "Only a comment");

        XliffSegmentation result = XliffSegmenter.Segment(deck, XliffOptions.Default);

        XliffGroup group = result.Slides.Single();
        Assert.AreEqual(0, group.Units.Count);
        Assert.AreEqual("s257-cm0", group.Groups.Single().Units.Single().Id);
    }

    [TestMethod]
    public void AltText_OfDecorativeShapesAndBlankTextIsSkipped()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 257);
        var decorative = new TextShape { AltText = "Ignored", IsDecorative = true };
        var blank = new TextShape { AltText = "  ", AltTextTitle = string.Empty };
        slide.Shapes.Shapes.Add(decorative);
        slide.Shapes.Shapes.Add(blank);

        XliffSegmentation result = XliffSegmenter.Segment(deck, XliffOptions.Default);

        Assert.AreEqual(0, result.UnitCount);
    }

    [TestMethod]
    public void Ids_OfCommentsUseTheirPositionOnTheSlide()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 257);
        CommentAuthor author = deck.CommentAuthors.Add("Ada", "A");
        _ = slide.Comments.Add(author, "First");
        Comment second = slide.Comments.Add(author, "Second");
        _ = second.AddReply(author, "Reply one");
        _ = second.AddReply(author, "Reply two");

        string[] ids = Ids(XliffSegmenter.Segment(deck, XliffOptions.Default));

        AssertSequence(ids, "s257-cm0", "s257-cm1", "s257-cm1-r0", "s257-cm1-r1");
    }

    // ------------------------------------------------------------------ limits and options

    [TestMethod]
    public void Limit_UnitsBeyondMaxXliffUnitsFailBeforeTheyAreBuilt()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck, 257);
        _ = AddText(slide, "One", "Two", "Three");
        var atLimit = new XliffOptions { Limits = new EnhancementLimits { MaxXliffUnits = 3 } };
        var below = new XliffOptions { Limits = new EnhancementLimits { MaxXliffUnits = 2 } };

        Assert.AreEqual(3, XliffSegmenter.Segment(deck, atLimit).UnitCount);
        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => XliffSegmenter.Segment(deck, below));

        Assert.AreEqual("MaxXliffUnits", exception.LimitId.Name);
        Assert.AreEqual(2, exception.ConfiguredValue);
        Assert.AreEqual(3, exception.ObservedValue);
    }

    [TestMethod]
    public void Options_HaveTheDocumentedDefaultsAndValidateTheirValues()
    {
        var options = new XliffOptions();

        Assert.AreEqual(XliffGranularity.Paragraph, options.Granularity);
        Assert.IsTrue(options.IncludeNotes && options.IncludeComments && options.IncludeAltText && options.IncludeChartText);
        Assert.IsNull(options.SourceLanguage);
        Assert.IsNull(options.TargetLanguage);
        Assert.AreSame(EnhancementLimits.Default, options.Limits);
        Assert.AreEqual(new XliffOptions(), XliffOptions.Default);
        _ = Assert.Throws<ArgumentException>(() => new XliffOptions { SourceLanguage = " " });
        _ = Assert.Throws<ArgumentException>(() => new XliffOptions { TargetLanguage = string.Empty });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new XliffOptions { Granularity = (XliffGranularity)7 });
        _ = Assert.Throws<ArgumentNullException>(() => new XliffOptions { Limits = null! });
        Assert.AreEqual("de-DE", new XliffOptions { TargetLanguage = "de-DE" }.TargetLanguage);
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        Presentation deck = NewPresentation();

        _ = Assert.Throws<ArgumentNullException>(() => XliffSegmenter.Segment(null!, XliffOptions.Default));
        _ = Assert.Throws<ArgumentNullException>(() => XliffSegmenter.Segment(deck, null!));
    }

    /// <summary>A shape that hosts a text body the way an auto shape will (chapter 11).</summary>
    private sealed class TextShape : Shape, ITextBodyOwner
    {
        private TextBody? _textBody;

        public override ShapeKind Kind => ShapeKind.TextBox;

        public TextBody? TextBody => _textBody;

        public TextBody EnsureTextBody()
        {
            return TextBodyOwner.Ensure(this);
        }

        void ITextBodyOwner.SetTextBody(TextBody? body)
        {
            SetChild(ref _textBody, body);
        }
    }
}
