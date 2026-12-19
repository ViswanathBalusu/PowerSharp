// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Diffing;
using PowerSharp.Enhancements;
using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formats.Ppt.Writer.Losses;
using PowerSharp.Localization;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Refs;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// The text body of auto shapes and text boxes (T09.28.02, FR-SHP-002, FR-TXT-009): creation through <c>EnsureTextBody</c>, ownership,
/// undo, and one test per piece of code that looks for the text of a shape through the owner contract, driven with real
/// <see cref="AutoShape"/> objects, where the tests of those pieces use test owners. Expected values are written out by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-002")]
[Requirement("FR-TXT-009")]
[Requirement("FR-TXT-010")]
public sealed class AutoShapeTextBodyTests
{
    private static readonly string[] s_expectedTexts = ["Agenda", "Welcome", "Questions"];

    private static readonly Guid s_seed = new("8a41c6e2-0b5d-4f37-a9c1-2e7d63b0f518");

    // ---- Fixtures ----

    private static AutoShape AddShape(SlideBase page, string? text = null, bool textBox = false)
    {
        var shape = new AutoShape { IsTextBox = textBox };
        page.Shapes.Shapes.Add(shape);
        if (text is not null)
        {
            _ = shape.EnsureTextBody().Paragraphs[0].AppendRun(text);
        }

        return shape;
    }

    private static AutoShape AddPlaceholder(SlideBase page, PlaceholderType type, string text)
    {
        AutoShape shape = AddShape(page, text);
        shape.Placeholder = new Placeholder(type);
        return shape;
    }

    // ---- The members ----

    [TestMethod]
    public void TextBody_IsNullForANewShape_AndReadingItCreatesNothing()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        AutoShape shape = AddShape(slide);
        long version = presentation.Version;

        Assert.IsNull(shape.TextBody);
        Assert.IsNull(shape.TextBody);
        Assert.IsNull(((ITextBodyOwner)shape).TextBody);

        Assert.AreEqual(version, presentation.Version);
        Assert.IsNull(shape.TextBody);
    }

    [TestMethod]
    public void EnsureTextBody_CreatesABodyWithOneEmptyParagraph_OwnedByTheShape_WithOneVersionIncrement()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        AutoShape shape = AddShape(slide);
        long version = presentation.Version;

        TextBody body = shape.EnsureTextBody();

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreSame(body, shape.TextBody);
        Assert.AreSame(shape, body.Parent);
        Assert.AreSame(shape, body.Owner);
        Assert.AreSame(presentation, body.Presentation);
        Assert.HasCount(1, body.Paragraphs);
        Assert.IsEmpty(body.Paragraphs[0].Items);
        Assert.AreSame(body, shape.EnsureTextBody(), "A second call returns the same body.");
        Assert.AreEqual(version + 1, presentation.Version, "A second call changes nothing.");
    }

    [TestMethod]
    public void EnsureTextBody_WorksOnTextBoxesAndOnShapesOutsideAPresentation()
    {
        var detached = new AutoShape { IsTextBox = true };

        TextBody body = detached.EnsureTextBody();
        _ = body.Paragraphs[0].AppendRun("kept");

        Assert.AreEqual(ShapeKind.TextBox, detached.Kind);
        Assert.AreSame(detached, body.Owner);
        Assert.IsNull(body.Presentation);

        Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        slide.Shapes.Shapes.Add(detached);

        Assert.AreSame(presentation, detached.TextBody!.Presentation);
        Assert.AreEqual("kept", TextBodyOwner.GetSummary(detached.TextBody));
    }

    [TestMethod]
    public void ChangingTheKindOfTheShape_KeepsItsText()
    {
        AutoShape shape = AddShape(RefFixtures.AddSlide(RefFixtures.NewPresentation()), "Words");

        shape.IsTextBox = true;

        Assert.AreEqual("Words", TextBodyOwner.GetSummary(shape.TextBody));
    }

    [TestMethod]
    public void EditingTheBody_IsVersionedThroughTheShape()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        AutoShape shape = AddShape(RefFixtures.AddSlide(presentation));
        TextBody body = shape.EnsureTextBody();
        long version = presentation.Version;

        _ = body.Paragraphs[0].AppendRun("Hello");

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(body.IsLayoutDirty);
    }

    // ---- Ownership ----

    [TestMethod]
    public void TheBodyOfOneShape_CannotBeGivenToAnotherShape()
    {
        Slide slide = RefFixtures.AddSlide(RefFixtures.NewPresentation());
        AutoShape first = AddShape(slide, "one");
        AutoShape second = AddShape(slide);
        TextBody body = first.TextBody!;

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => ((ITextBodyOwner)second).SetTextBody(body));

        StringAssert.Contains(exception.Message, "TextBody");
        Assert.IsNull(second.TextBody);
        Assert.AreSame(first, body.Owner);
    }

    [TestMethod]
    public void RemovingTheBody_DetachesIt_AndEnsureTextBodyCreatesANewOne()
    {
        AutoShape shape = AddShape(RefFixtures.AddSlide(RefFixtures.NewPresentation()), "gone");
        TextBody old = shape.TextBody!;

        ((ITextBodyOwner)shape).SetTextBody(null);
        TextBody fresh = shape.EnsureTextBody();

        Assert.IsNull(old.Owner);
        Assert.AreNotSame(old, fresh);
        Assert.AreSame(shape, fresh.Owner);
        Assert.IsNull(TextBodyOwner.GetSummary(fresh));
    }

    [TestMethod]
    public void TheBodyOfAShape_BelongsToTheShapeWhereverTheShapeGoes()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        var group = new GroupShape();
        slide.Shapes.Shapes.Add(group);
        AutoShape shape = AddShape(slide, "grouped");
        TextBody body = shape.TextBody!;

        Assert.IsTrue(slide.Shapes.Shapes.Remove(shape));
        Assert.IsNull(body.Presentation);
        group.Shapes.Add(shape);

        Assert.AreSame(body, shape.TextBody);
        Assert.AreSame(presentation, body.Presentation);
        Assert.AreEqual("grouped", TextBodyOwner.GetSummary(body));
    }

    // ---- Undo ----

    [TestMethod]
    public void EnsureTextBody_IsOneUndoStep_AndRedoBringsBackTheSameBody()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        AutoShape shape = AddShape(slide);
        _ = slide.Comments;
        PresentationHistory history = presentation.EnableHistory(new HistoryOptions());

        TextBody body = shape.EnsureTextBody();

        Assert.HasCount(1, history.ChangeSets);
        Assert.IsNotNull(history.Undo());
        Assert.IsNull(shape.TextBody, "One undo step removes the body that EnsureTextBody created.");
        Assert.IsNull(body.Owner);
        Assert.IsFalse(history.CanUndo);
        Assert.IsNotNull(history.Redo());
        Assert.AreSame(body, shape.TextBody);
        Assert.AreSame(shape, body.Owner);
    }

    [TestMethod]
    public void RemovingAShapeAndUndoingIt_BringsTheSameTextBack()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        AutoShape shape = AddShape(slide, "Quarterly results");
        TextBody body = shape.TextBody!;
        var run = (Run)body.Paragraphs[0].Items[0];
        _ = slide.Comments;
        PresentationHistory history = presentation.EnableHistory(new HistoryOptions());

        Assert.IsTrue(slide.Shapes.Shapes.Remove(shape));
        Assert.HasCount(0, slide.Shapes.Shapes);
        Assert.IsNotNull(history.Undo());

        Assert.AreSame(shape, slide.Shapes.Shapes[0]);
        Assert.AreSame(body, shape.TextBody);
        Assert.AreSame(run, body.Paragraphs[0].Items[0]);
        Assert.AreEqual("Quarterly results", run.Text);
        Assert.AreSame(presentation, body.Presentation);
    }

    [TestMethod]
    public void EditingTheText_IsUndoneWithoutLosingTheBody()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        AutoShape shape = AddShape(slide, "First");
        _ = slide.Comments;
        PresentationHistory history = presentation.EnableHistory(new HistoryOptions());

        _ = shape.TextBody!.AddParagraph("Second");
        Assert.HasCount(2, shape.TextBody.Paragraphs);
        Assert.IsNotNull(history.Undo());

        Assert.HasCount(1, shape.TextBody.Paragraphs);
        Assert.AreEqual("First", TextBodyOwner.GetSummary(shape.TextBody));
    }

    // ---- Consumers: refs ----

    [TestMethod]
    public void Refs_TextStep_ResolvesTheBodyOfAnAutoShape_AndGivesTheRefBack()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        AutoShape box = AddShape(slide, "Box", textBox: true);
        AutoShape shape = AddShape(slide, "Shape");
        _ = shape.TextBody!.AddParagraph("Second");
        string scope = "slide:" + RefFixtures.Id(slide.Id);

        foreach ((AutoShape owner, string text) in new[] { (box, "/shape:" + RefFixtures.Id(box.Id)), (shape, "/shape:" + RefFixtures.Id(shape.Id)) })
        {
            string path = scope + text + "/text";
            RefResolution body = ElementRef.Parse(path).Resolve(presentation);
            Assert.IsTrue(body.Succeeded, body.Error?.Message);
            Assert.AreSame(owner.TextBody, body.Node);
            Assert.AreEqual(path, RefResolver.Default.Of(owner.TextBody!).ToString());
            RefResolution paragraph = ElementRef.Parse(path + "/para:0/run:0").Resolve(presentation);
            Assert.IsTrue(paragraph.Succeeded, paragraph.Error?.Message);
            Assert.AreSame(owner.TextBody!.Paragraphs[0].Items[0], paragraph.Node);
        }

        Assert.AreEqual(scope + "/shape:" + RefFixtures.Id(shape.Id) + "/text/para:1", RefResolver.Default.Of(shape.TextBody!.Paragraphs[1]).ToString());
    }

    [TestMethod]
    public void Refs_TextStep_OfAShapeWithoutABody_FailsAsNotFound_AndNeverCreatesOne()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        AutoShape shape = AddShape(slide);
        long version = presentation.Version;
        var reference = ElementRef.Parse("slide:" + RefFixtures.Id(slide.Id) + "/shape:" + RefFixtures.Id(shape.Id) + "/text");

        bool resolved = RefResolver.Default.TryResolve(presentation, reference, out object? node, out RefError? error);

        Assert.IsFalse(resolved);
        Assert.IsNull(node);
        Assert.AreEqual(RefErrorReason.NotFound, error!.Reason);
        StringAssert.Contains(error.Message, "AutoShape has no text body");
        Assert.IsNull(shape.TextBody);
        Assert.AreEqual(version, presentation.Version);
    }

    // ---- Consumers: DeckView ----

    [TestMethod]
    public void DeckView_Content_ListsTheTextOfAutoShapesAndTextBoxes_WithRolesByKind()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        AutoShape plain = AddShape(slide, "Callout");
        AutoShape box = AddShape(slide, "Caption", textBox: true);
        _ = box.TextBody!.AddParagraph("Second line").Level = 2;
        AutoShape empty = AddShape(slide);

        DeckView view = presentation.Describe(new DescribeOptions(DetailLevel.Content));

        DeckViewNode[] shapes = [.. view.Deck["slides"].AsArray()[0].AsNode()["shapes"].AsArray().Select(static value => value.AsNode())];
        Assert.HasCount(3, shapes);
        Assert.AreEqual("autoShape", shapes[0]["kind"].AsString());
        DeckViewNode first = shapes[0]["text"].AsNode();
        Assert.AreEqual("shape", first["role"].AsString());
        Assert.AreEqual("slide:" + RefFixtures.Id(slide.Id) + "/shape:" + RefFixtures.Id(plain.Id) + "/text", first.Ref.ToString());
        Assert.AreEqual("Callout", first["paragraphs"].AsArray()[0].AsNode()["text"].AsString());
        Assert.AreEqual("textBox", shapes[1]["kind"].AsString());
        DeckViewNode second = shapes[1]["text"].AsNode();
        Assert.AreEqual("textbox", second["role"].AsString());
        DeckViewNode[] paragraphs = [.. second["paragraphs"].AsArray().Select(static value => value.AsNode())];
        Assert.AreEqual("Caption", paragraphs[0]["text"].AsString());
        Assert.AreEqual("Second line", paragraphs[1]["text"].AsString());
        Assert.AreEqual(2, paragraphs[1]["level"].AsInteger());
        Assert.IsFalse(shapes[2].TryGetField("text", out _), "A shape without a body has no text field.");
        Assert.IsNull(empty.TextBody, "Describing creates no body.");
    }

    [TestMethod]
    public void DeckView_Content_AnchorsACommentToTheParagraphOfAnAutoShape()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        AutoShape shape = AddShape(slide, "Revenue grew");
        _ = shape.TextBody!.AddParagraph("Costs fell");
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = slide.Comments.Add(author, "Source?", new CommentOptions { Storage = CommentStorage.Modern });

        // The paragraphs are "Revenue grew" and "Costs fell"; a paragraph break counts as one character of the agent text, so "Costs" is 13..18.
        comment.Anchor = new TextRangeAnchor(shape.Id, null, 13, 5);
        DeckView view = presentation.Describe(new DescribeOptions(DetailLevel.Content));

        DeckViewNode node = view.Deck["slides"].AsArray()[0].AsNode()["comments"].AsArray()[0].AsNode();
        Assert.AreEqual("slide:" + RefFixtures.Id(slide.Id) + "/shape:" + RefFixtures.Id(shape.Id) + "/text/para:1@0..5", node["anchorRef"].AsRef().ToString());
    }

    [TestMethod]
    public void DeckView_Outline_TitleOfTheSlide_IsTheTextOfTheTitleAutoShape()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        Slide titled = RefFixtures.AddSlide(presentation);
        Slide untitled = RefFixtures.AddSlide(presentation);
        Slide empty = RefFixtures.AddSlide(presentation);
        _ = AddShape(titled, "Not the title");
        _ = AddPlaceholder(titled, PlaceholderType.Title, "Quarterly review");
        _ = AddShape(untitled, "Body only");
        AutoShape emptyTitle = AddShape(empty);
        emptyTitle.Placeholder = new Placeholder(PlaceholderType.CenteredTitle);

        DeckView view = presentation.Describe(new DescribeOptions(DetailLevel.Outline));

        DeckViewNode[] slides = [.. view.Deck["slides"].AsArray().Select(static value => value.AsNode())];
        Assert.AreEqual("Quarterly review", slides[0]["title"].AsString());
        Assert.IsFalse(slides[1].TryGetField("title", out _));
        Assert.AreEqual(string.Empty, slides[2]["title"].AsString());
        Assert.IsNull(emptyTitle.TextBody);
    }

    // ---- Consumers: diff ----

    [TestMethod]
    public void SlideMatcher_MatchesSlidesByTheTextOfTheirAutoShapes()
    {
        Presentation before = NewDiffDeck(("Quarterly revenue grew strongly in every region", 10u), ("Hiring plan for the engineering organization", 11u));
        Presentation after = NewDiffDeck(("Hiring plan for the engineering organization", 21u), ("Quarterly revenue grew strongly in every region", 20u));

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default);

        Assert.HasCount(2, result.Matches);
        SlideMatch[] matches = [.. result.Matches.OrderBy(static match => match.BeforeIndex)];
        Assert.AreEqual(new SlideMatch(0, 1, SlideMatchMethod.Similarity, 1.0), matches[0]);
        Assert.AreEqual(new SlideMatch(1, 0, SlideMatchMethod.Similarity, 1.0), matches[1]);
    }

    private static Presentation NewDiffDeck(params (string Text, uint CreationId)[] slides)
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        foreach ((string text, uint creationId) in slides)
        {
            Slide slide = RefFixtures.AddSlide(presentation);
            slide.CreationId = creationId;
            _ = AddShape(slide, text);
        }

        return presentation;
    }

    // ---- Consumers: PPT losses ----

    [TestMethod]
    public void PptLossRules_FindTheParagraphLevelsOfAnAutoShape()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        AutoShape shape = AddShape(slide, "deep");
        shape.TextBody!.Paragraphs[0].Level = 7;
        _ = shape.TextBody.AddParagraph("deeper").Level = 8;
        _ = shape.TextBody.AddParagraph("shallow").Level = 1;
        var planner = new PptConversionPlanner([new TextLossRules()]);

        PptConversionPlan plan = planner.Plan(presentation, new PptSaveOptions(), DocumentFormat.Ppt);

        Assert.HasCount(1, plan.Report.Losses);
        ConversionLoss loss = plan.Report.Losses[0];
        Assert.AreEqual("PS2240", loss.Code);
        Assert.AreEqual("text.level", loss.Feature);
        Assert.AreEqual(2, loss.Occurrences);
    }

    // ---- Consumers: hyperlinks ----

    [TestMethod]
    public void Hyperlinks_OfAPage_ListTheLinksInTheTextOfAnAutoShape()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        Slide target = RefFixtures.AddSlide(presentation);
        AutoShape shape = AddShape(slide, "See the report");
        var link = Hyperlink.ToSlide(target);
        var run = (Run)shape.TextBody!.Paragraphs[0].Items[0];
        run.Properties.ClickHyperlink = link;

        HyperlinkUse[] uses = [.. slide.Hyperlinks];

        Assert.HasCount(1, uses);
        Assert.AreEqual(new HyperlinkUse(run, HyperlinkTrigger.Click, link), uses[0]);
    }

    [TestMethod]
    public void Hyperlinks_AShapeWhoseTextLinksToAForeignSlide_IsRefused_AndOneWithoutTextIsNot()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        Presentation other = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        Slide foreign = RefFixtures.AddSlide(other);
        var detached = new AutoShape();
        _ = detached.EnsureTextBody().Paragraphs[0].AppendRun("link").Properties.ClickHyperlink = Hyperlink.ToSlide(foreign);
        long version = presentation.Version;

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => slide.Shapes.Shapes.Add(detached));

        StringAssert.Contains(exception.Message, "FR-DOM-225");
        Assert.AreEqual(0, slide.Shapes.Shapes.Count);
        Assert.AreEqual(version, presentation.Version);
        slide.Shapes.Shapes.Add(new AutoShape());
        Assert.AreEqual(1, slide.Shapes.Shapes.Count);
    }

    [TestMethod]
    public void Hyperlinks_RemovingASlide_ResetsTheLinksInTheTextOfAnAutoShape()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        Slide target = RefFixtures.AddSlide(presentation);
        AutoShape shape = AddShape(slide, "go");
        var run = (Run)shape.TextBody!.Paragraphs[0].Items[0];
        run.Properties.ClickHyperlink = Hyperlink.ToSlide(target);

        Assert.AreEqual(1, slide.Hyperlinks.RemoveAll());

        Assert.IsNull(run.Properties.ClickHyperlink);
    }

    // ---- Consumers: XLIFF ----

    [TestMethod]
    public void Xliff_SegmentsTheTextOfAutoShapesAndTextBoxes_ByShapeAndParagraph()
    {
        var deck = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var slide = new Slide(deck) { PageId = 257 };
        Assert.IsTrue(deck.PageIds.TryReserve(PageKind.Slide, 257));
        deck.Slides.AttachLast(slide);
        AutoShape shape = AddShape(slide, "Agenda");
        _ = shape.TextBody!.AddParagraph("Welcome");
        AutoShape box = AddShape(slide, "Questions", textBox: true);
        _ = AddShape(slide);

        XliffSegmentation result = XliffSegmenter.Segment(deck, XliffOptions.Default);

        string first = "s257-sh" + shape.Id.ToString(CultureInfo.InvariantCulture);
        string second = "s257-sh" + box.Id.ToString(CultureInfo.InvariantCulture);
        CollectionAssert.AreEqual(
            new[] { first + "-p0", first + "-p1", second + "-p0" },
            result.EnumerateUnits().Select(static unit => unit.Id).ToArray());
        CollectionAssert.AreEqual(s_expectedTexts, result.EnumerateUnits().Select(static unit => unit.Text).ToArray());
        XliffUnit unit = result.EnumerateUnits().First();
        Assert.AreSame(shape, unit.Node);
        Assert.AreSame(shape.TextBody, unit.Body);
    }

    // ---- Consumers: statistics and titles ----

    [TestMethod]
    public void DocumentStatistics_CountTheParagraphsWordsAndTitlesOfAutoShapes()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        Slide second = RefFixtures.AddSlide(presentation);
        _ = AddPlaceholder(slide, PlaceholderType.Title, "Quarterly review");
        AutoShape body = AddShape(slide, "Revenue grew", textBox: true);
        _ = body.TextBody!.AddParagraph("Costs fell sharply");
        _ = AddShape(slide);
        _ = AddShape(second, "Appendix");

        var statistics = DocumentStatistics.Compute(presentation);

        Assert.AreEqual(2, statistics.Slides);
        Assert.AreEqual(4, statistics.Paragraphs);
        Assert.AreEqual(2 + 2 + 3 + 1, statistics.Words);
        string[] titles = [.. statistics.TitlesOfParts.TakeLast(2)];
        CollectionAssert.AreEqual(new[] { "Quarterly review", string.Empty }, titles);
    }

    // ---- Consumers: accessibility and prompt text ----

    [TestMethod]
    public void GetAccessibleName_UsesTheTextOfTheAutoShapeBeforeItsName()
    {
        Slide slide = RefFixtures.AddSlide(RefFixtures.NewPresentation());
        AutoShape shape = AddShape(slide, "Quarterly");
        shape.Name = "Rectangle 4";
        _ = shape.TextBody!.Paragraphs[0].AppendLineBreak();
        _ = shape.TextBody.Paragraphs[0].AppendRun("results");
        _ = shape.TextBody.AddParagraph("2026");

        Assert.AreEqual("Quarterly results 2026", shape.GetAccessibleName());

        shape.AltText = "A bar chart";
        Assert.AreEqual("A bar chart", shape.GetAccessibleName(), "The alternative text comes first.");
        AutoShape blank = AddShape(slide);
        blank.Name = "Rectangle 5";
        _ = blank.EnsureTextBody().Paragraphs[0].AppendRun("   ");
        Assert.AreEqual("Rectangle 5", blank.GetAccessibleName(), "Text of white space does not name the shape.");
    }

    [TestMethod]
    public void PromptText_OfALayoutPlaceholder_IsTheTextOfItsAutoShape()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        (_, SlideLayout layout) = RefFixtures.AddMasterAndLayout(presentation);
        AutoShape placeholder = AddPlaceholder(layout, PlaceholderType.Body, "Click to edit");
        _ = placeholder.TextBody!.AddParagraph("Second level");
        Slide slide = RefFixtures.AddSlide(presentation);
        AutoShape onSlide = AddPlaceholder(slide, PlaceholderType.Body, "Real text");

        Assert.AreEqual("Click to edit\nSecond level", placeholder.PromptText);
        Assert.IsNull(onSlide.PromptText, "A placeholder of a slide has no prompt text.");
    }
}
