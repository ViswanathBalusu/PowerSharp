// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent;

/// <summary>
/// The text refs of spec 11 section 12.2 (T11.16.03, FR-TXT-324, FR-TXT-410, FR-TXT-411): <c>text</c>, <c>para:</c>, <c>run:</c> and
/// <c>math:</c> steps and <c>@a..b</c> ranges resolve to typed targets, and every target and range gives back its canonical ref.
/// </summary>
/// <remarks>
/// The fixture body has three paragraphs; the offsets below are counted by hand from spec 11 section 6.5 (UTF-16 code units). Paragraph
/// 0 is the runs "Hello " (6) and "world" (5): 11 units, body offsets 0 to 11. Paragraph 1 is the run "😀 ok" (surrogate pair, space,
/// "ok": 5), a line break (1) and the run "x" (1): 7 units, body offsets 12 to 19. Paragraph 2 is a slide-number field cached as "12"
/// (2), a math item (1) and the run "end" (3): 6 units, body offsets 20 to 26. The two <c>\n</c> that join them are body offsets 11 and
/// 19, so the body has 26 units.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-324")]
[Requirement("FR-TXT-410")]
[Requirement("FR-TXT-411")]
public sealed class TextRefTests
{
    private sealed record Deck(Presentation Presentation, Slide Slide, TextShape Shape, TextBody Body, string Text);

    private static Deck NewDeck()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        TextBody body = shape.EnsureTextBody();
        Fill(body);
        return new Deck(presentation, slide, shape, body, "slide:" + Id(slide.Id) + "/shape:" + Id(shape.Id) + "/text");
    }

    private static void Fill(TextBody body)
    {
        Paragraph first = body.Paragraphs[0];
        _ = first.AppendRun("Hello ");
        _ = first.AppendRun("world");
        Paragraph second = body.AddParagraph();
        _ = second.AppendRun("😀 ok");
        _ = second.AppendLineBreak();
        _ = second.AppendRun("x");
        Paragraph third = body.AddParagraph();
        third.AppendField(FieldType.SlideNumber).CachedText = "12";
        third.InsertItem(1, MathItem.FromContent(new MathParagraph()));
        _ = third.AppendRun("end");
    }

    private static TextRefTarget Resolved(Presentation presentation, string text, RefResolver? resolver = null)
    {
        var reference = ElementRef.Parse(text);
        bool resolved = resolver is null
            ? TextRefResolver.TryResolve(presentation, reference, out TextRefTarget? target, out RefError? error)
            : TextRefResolver.TryResolve(resolver, presentation, reference, out target, out error);
        Assert.IsTrue(resolved, error?.Message);
        Assert.IsNull(error);
        Assert.IsNotNull(target);
        return target;
    }

    private static RefError Rejected(Presentation presentation, string text, RefResolver? resolver = null)
    {
        var reference = ElementRef.Parse(text);
        bool resolved = resolver is null
            ? TextRefResolver.TryResolve(presentation, reference, out TextRefTarget? target, out RefError? error)
            : TextRefResolver.TryResolve(resolver, presentation, reference, out target, out error);
        Assert.IsFalse(resolved, "The ref resolved: " + target);
        Assert.IsNull(target);
        Assert.IsNotNull(error);
        Assert.AreEqual(reference.ToString(), error.Ref.ToString());
        return error;
    }

    // Resolve, write the canonical ref of the range, parse it and resolve it again: the same range comes back.
    private static string CanonicalRangeRef(Presentation presentation, string text)
    {
        TextRefTarget first = Resolved(presentation, text);
        ElementRef canonical = first.Range.ToRef();
        TextRefTarget second = Resolved(presentation, canonical.ToString());
        Assert.AreEqual(first.Range.StartParagraphIndex, second.Range.StartParagraphIndex, text);
        Assert.AreEqual(first.Range.StartParagraphOffset, second.Range.StartParagraphOffset, text);
        Assert.AreEqual(first.Range.EndParagraphIndex, second.Range.EndParagraphIndex, text);
        Assert.AreEqual(first.Range.EndParagraphOffset, second.Range.EndParagraphOffset, text);
        Assert.AreEqual(canonical, ElementRef.Parse(canonical.ToString()));
        return canonical.ToString();
    }

    // ---- Steps resolve to bodies, paragraphs and items ----

    [TestMethod]
    public void TextStep_ResolvesToTheBody_WithTheWholeAgentText()
    {
        Deck deck = NewDeck();

        TextRefTarget target = Resolved(deck.Presentation, deck.Text);

        Assert.AreEqual(TextRefKind.Body, target.Kind);
        Assert.AreSame(deck.Body, target.Body);
        Assert.IsNull(target.Paragraph);
        Assert.AreEqual(-1, target.ParagraphIndex);
        Assert.IsNull(target.Item);
        Assert.AreEqual(-1, target.ItemIndex);
        Assert.AreEqual(new RefRange(0, 26), target.Range.Range);
        Assert.AreSame(deck.Body, target.Range.Body);
        Assert.AreEqual(deck.Text, ElementRef.Of(target.Body!).ToString());
    }

    [TestMethod]
    [DataRow(0, 0, 11)]
    [DataRow(1, 0, 7)]
    [DataRow(2, 0, 6)]
    public void ParaStep_ResolvesToTheParagraph_WithItsOwnOffsets(int index, int start, int end)
    {
        Deck deck = NewDeck();
        string text = deck.Text + "/para:" + index.ToString(CultureInfo.InvariantCulture);

        TextRefTarget target = Resolved(deck.Presentation, text);

        Assert.AreEqual(TextRefKind.Paragraph, target.Kind);
        Assert.AreSame(deck.Body, target.Body);
        Assert.AreSame(deck.Body.Paragraphs[index], target.Paragraph);
        Assert.AreEqual(index, target.ParagraphIndex);
        Assert.IsNull(target.Item);
        Assert.AreEqual(new RefRange(start, end), target.Range.Range);
        Assert.AreSame(target.Paragraph, target.Range.Paragraph);
        Assert.AreEqual(text, ElementRef.Of(target.Paragraph!).ToString());
    }

    [TestMethod]
    [DataRow(0, 0, 0, 6, "Run")]
    [DataRow(0, 1, 6, 11, "Run")]
    [DataRow(1, 0, 0, 5, "Run")]
    [DataRow(1, 1, 5, 6, "LineBreak")]
    [DataRow(1, 2, 6, 7, "Run")]
    [DataRow(2, 0, 0, 2, "TextField")]
    [DataRow(2, 2, 3, 6, "Run")]
    public void RunStep_ResolvesToTheItem_AndGivesItsParagraphRange(int paragraph, int item, int start, int end, string type)
    {
        Deck deck = NewDeck();
        string text = deck.Text + "/para:" + paragraph.ToString(CultureInfo.InvariantCulture) + "/run:" + item.ToString(CultureInfo.InvariantCulture);

        TextRefTarget target = Resolved(deck.Presentation, text);

        Assert.AreEqual(TextRefKind.Item, target.Kind);
        Assert.AreSame(deck.Body, target.Body);
        Assert.AreSame(deck.Body.Paragraphs[paragraph], target.Paragraph);
        Assert.AreEqual(paragraph, target.ParagraphIndex);
        Assert.AreEqual(item, target.ItemIndex);
        Assert.AreSame(target.Paragraph!.Items[item], target.Item);
        Assert.AreEqual(type, target.Item!.GetType().Name);
        Assert.AreEqual(new RefRange(start, end), target.Range.Range);
        Assert.AreSame(target.Paragraph, target.Range.Paragraph);
        Assert.AreEqual(text, ElementRef.Of(target.Item).ToString());
        Assert.AreEqual(
            deck.Text + "/para:" + paragraph.ToString(CultureInfo.InvariantCulture) + "@" + start.ToString(CultureInfo.InvariantCulture) + ".."
                + end.ToString(CultureInfo.InvariantCulture),
            target.Range.ToRef().ToString());
    }

    [TestMethod]
    public void MathStep_ResolvesToTheMathItem_AtItsPlaceInTheParagraph()
    {
        Deck deck = NewDeck();

        TextRefTarget target = Resolved(deck.Presentation, deck.Text + "/para:2/math:0");

        Assert.AreEqual(TextRefKind.Item, target.Kind);
        Assert.AreEqual(2, target.ParagraphIndex);
        Assert.AreEqual(1, target.ItemIndex);
        Assert.IsInstanceOfType<MathItem>(target.Item);
        Assert.AreEqual(new RefRange(2, 3), target.Range.Range);
        Assert.AreEqual(deck.Text + "/para:2/math:0", ElementRef.Of(target.Item!).ToString());
        Assert.AreEqual(deck.Text + "/para:2@2..3", target.Range.ToRef().ToString());
    }

    [TestMethod]
    public void AnItemWithoutText_GivesAnEmptyRangeAtItsPlace()
    {
        Deck deck = NewDeck();
        Paragraph fourth = deck.Body.AddParagraph();
        _ = fourth.AppendRun("ab");
        Run empty = fourth.AppendRun(string.Empty);
        _ = fourth.AppendRun("cd");

        TextRefTarget target = Resolved(deck.Presentation, deck.Text + "/para:3/run:1");

        Assert.AreSame(empty, target.Item);
        Assert.AreEqual(1, target.ItemIndex);
        Assert.AreEqual(new RefRange(2, 2), target.Range.Range);
        Assert.IsTrue(target.Range.IsEmpty);
        Assert.AreEqual(deck.Text + "/para:3@2..2", target.Range.ToRef().ToString());
    }

    // ---- Ranges ----

    [TestMethod]
    [DataRow("@2..9", "/para:0@2..9", 0, 2, 0, 9)]
    [DataRow("@0..11", "/para:0@0..11", 0, 0, 0, 11)]
    [DataRow("@12..14", "/para:1@0..2", 1, 0, 1, 2)]
    [DataRow("@20..26", "/para:2@0..6", 2, 0, 2, 6)]
    [DataRow("@8..14", "@8..14", 0, 8, 1, 2)]
    [DataRow("@11..12", "@11..12", 0, 11, 1, 0)]
    [DataRow("@0..26", "@0..26", 0, 0, 2, 6)]
    [DataRow("@11..11", "/para:0@11..11", 0, 11, 0, 11)]
    [DataRow("@12..12", "/para:1@0..0", 1, 0, 1, 0)]
    [DataRow("@26..26", "/para:2@6..6", 2, 6, 2, 6)]
    public void BodyRange_ToRefIsTheParagraphFormExactlyWhenTheRangeLiesInOneParagraph(
        string written,
        string canonical,
        int startParagraph,
        int startOffset,
        int endParagraph,
        int endOffset)
    {
        Deck deck = NewDeck();

        TextRefTarget target = Resolved(deck.Presentation, deck.Text + written);

        Assert.AreEqual(TextRefKind.Body, target.Kind);
        Assert.AreEqual((startParagraph, startOffset, endParagraph, endOffset), (target.Range.StartParagraphIndex, target.Range.StartParagraphOffset, target.Range.EndParagraphIndex, target.Range.EndParagraphOffset));
        Assert.AreEqual(deck.Text + canonical, CanonicalRangeRef(deck.Presentation, deck.Text + written));
    }

    [TestMethod]
    public void WholeBodyAndWholeParagraph_HaveTheirCanonicalRangeRefs()
    {
        Deck deck = NewDeck();

        Assert.AreEqual(deck.Text + "@0..26", CanonicalRangeRef(deck.Presentation, deck.Text));
        Assert.AreEqual(deck.Text + "/para:1@0..7", CanonicalRangeRef(deck.Presentation, deck.Text + "/para:1"));
    }

    [TestMethod]
    public void ParagraphRange_KeepsItsParagraphForm_AndNamesTheParagraphOffsets()
    {
        Deck deck = NewDeck();
        string paragraph = deck.Text + "/para:1";

        TextRefTarget target = Resolved(deck.Presentation, paragraph + "@5..7");

        Assert.AreEqual(TextRefKind.Paragraph, target.Kind);
        Assert.AreEqual(1, target.ParagraphIndex);
        Assert.AreEqual(new RefRange(5, 7), target.Range.Range);
        Assert.AreEqual(paragraph + "@5..7", target.Range.ToRef().ToString());
        Assert.AreEqual(2, target.Range.Segments.Count);
        Assert.AreEqual("LineBreak 1 [0..1) at 1:5; Run 2 [0..1) at 1:6", string.Join("; ", target.Range.Segments.Select(static s => s.ToString() + " at " + s.ParagraphIndex + ":" + s.ParagraphStart)));
    }

    [TestMethod]
    public void SameRangeInBodyAndParagraphForm_AreTheSameText()
    {
        Deck deck = NewDeck();

        TextRefTarget inBody = Resolved(deck.Presentation, deck.Text + "@14..19");
        TextRefTarget inParagraph = Resolved(deck.Presentation, deck.Text + "/para:1@2..7");

        Assert.AreEqual(inBody.Range.ToRef(), inParagraph.Range.ToRef());
        Assert.AreEqual(deck.Text + "/para:1@2..7", inBody.Range.ToRef().ToString());
        Assert.AreEqual(
            string.Join("|", inBody.Range.Segments.Select(static s => s.ToString())),
            string.Join("|", inParagraph.Range.Segments.Select(static s => s.ToString())));
    }

    // ---- Errors ----

    [TestMethod]
    public void IndexBeyondTheParagraphs_IsIndexOutOfRange_AtTheStep()
    {
        Deck deck = NewDeck();

        RefError error = Rejected(deck.Presentation, deck.Text + "/para:3");

        Assert.AreEqual(RefErrorReason.IndexOutOfRange, error.Reason);
        Assert.AreEqual(2, error.StepIndex);
        Assert.AreEqual(deck.Text, error.NearestAncestor.ToString());
        StringAssert.Contains(error.Message, "The text body has 3 paragraphs; indices are 0 to 2.");
    }

    [TestMethod]
    public void IndexBeyondTheItems_IsIndexOutOfRange_AtTheStep()
    {
        Deck deck = NewDeck();

        RefError run = Rejected(deck.Presentation, deck.Text + "/para:1/run:3");
        RefError math = Rejected(deck.Presentation, deck.Text + "/para:2/math:1");

        Assert.AreEqual(RefErrorReason.IndexOutOfRange, run.Reason);
        Assert.AreEqual(3, run.StepIndex);
        Assert.AreEqual(deck.Text + "/para:1", run.NearestAncestor.ToString());
        StringAssert.Contains(run.Message, "The paragraph has 3 inline items");
        Assert.AreEqual(RefErrorReason.IndexOutOfRange, math.Reason);
        StringAssert.Contains(math.Message, "The paragraph has 1 math item; the only index is 0.");
    }

    [TestMethod]
    public void RangeBeyondTheText_IsIndexOutOfRange_WithTheValidLength()
    {
        Deck deck = NewDeck();

        RefError body = Rejected(deck.Presentation, deck.Text + "@0..27");
        RefError start = Rejected(deck.Presentation, deck.Text + "@30..31");
        RefError paragraph = Rejected(deck.Presentation, deck.Text + "/para:1@0..8");

        Assert.AreEqual(RefErrorReason.IndexOutOfRange, body.Reason);
        Assert.AreEqual(26, body.ValidLength);
        Assert.AreEqual(deck.Text, body.NearestAncestor.ToString());
        Assert.AreEqual(RefErrorReason.IndexOutOfRange, start.Reason);
        Assert.AreEqual(26, start.ValidLength);
        Assert.AreEqual(RefErrorReason.IndexOutOfRange, paragraph.Reason);
        Assert.AreEqual(7, paragraph.ValidLength);
        Assert.AreEqual(deck.Text + "/para:1", paragraph.NearestAncestor.ToString());
    }

    [TestMethod]
    public void RangeInsideASurrogatePairOrAField_IsInvalidRange_WithTheNearestOffsets()
    {
        Deck deck = NewDeck();

        RefError pair = Rejected(deck.Presentation, deck.Text + "/para:1@1..5");
        RefError field = Rejected(deck.Presentation, deck.Text + "@21..26");

        Assert.AreEqual(RefErrorReason.InvalidRange, pair.Reason);
        Assert.AreEqual(7, pair.ValidLength);
        StringAssert.Contains(pair.Message, "the nearest valid offsets are 0 and 2");
        Assert.AreEqual(RefErrorReason.InvalidRange, field.Reason);
        Assert.AreEqual(26, field.ValidLength);
        StringAssert.Contains(field.Message, "falls inside a field; the nearest valid offsets are 20 and 22");
    }

    [TestMethod]
    public void ARangeOnAnItem_IsNotApplicable()
    {
        Deck deck = NewDeck();

        RefError error = Rejected(deck.Presentation, deck.Text + "/para:0/run:1@0..2");

        Assert.AreEqual(RefErrorReason.StepNotApplicable, error.Reason);
        Assert.IsNull(error.ValidLength);
        Assert.AreEqual(deck.Text + "/para:0/run:1", error.NearestAncestor.ToString());
        StringAssert.Contains(error.Message, "A text range belongs to a 'text' or 'para' ref");
    }

    [TestMethod]
    public void ARefThatIsNotText_IsNotApplicable()
    {
        Deck deck = NewDeck();
        string shape = "slide:" + Id(deck.Slide.Id) + "/shape:" + Id(deck.Shape.Id);

        RefError onShape = Rejected(deck.Presentation, shape);
        RefError onSlide = Rejected(deck.Presentation, "slide:" + Id(deck.Slide.Id));
        RefError onDeck = Rejected(deck.Presentation, "deck");

        Assert.AreEqual(RefErrorReason.StepNotApplicable, onShape.Reason);
        Assert.AreEqual(RefErrorReason.StepNotApplicable, onSlide.Reason);
        Assert.AreEqual(RefErrorReason.StepNotApplicable, onDeck.Reason);
        StringAssert.Contains(onShape.Message, "addresses a node of type TextShape");
        StringAssert.Contains(onDeck.Message, "addresses the deck");
    }

    [TestMethod]
    public void ARefThatDoesNotResolve_ReportsTheResolverError()
    {
        Deck deck = NewDeck();
        Slide empty = AddSlide(deck.Presentation);
        TextShape withoutBody = AddTextShape(empty);

        RefError noBody = Rejected(deck.Presentation, "slide:" + Id(empty.Id) + "/shape:" + Id(withoutBody.Id) + "/text");
        RefError noShape = Rejected(deck.Presentation, "slide:" + Id(empty.Id) + "/shape:999/text");
        RefError noSlide = Rejected(deck.Presentation, "slide:99999/shape:1/text");

        Assert.AreEqual(RefErrorReason.NotFound, noBody.Reason);
        Assert.AreEqual(1, noBody.StepIndex);
        Assert.AreEqual(RefErrorReason.NotFound, noShape.Reason);
        Assert.AreEqual(RefErrorReason.NotFound, noSlide.Reason);
        Assert.AreEqual(-1, noSlide.StepIndex);
    }

    [TestMethod]
    public void ErrorMessages_NeverQuoteTheDocumentText()
    {
        Deck deck = NewDeck();
        string[] failing =
        [
            deck.Text + "/para:9",
            deck.Text + "/para:0/run:9",
            deck.Text + "@0..99",
            deck.Text + "@21..26",
            deck.Text + "/para:1@1..5",
            deck.Text + "/para:0/run:0@0..1",
        ];

        foreach (string text in failing)
        {
            string message = Rejected(deck.Presentation, text).Message;
            Assert.DoesNotContain("Hello", message, text);
            Assert.DoesNotContain("world", message, text);
            Assert.DoesNotContain("😀", message, text);
        }
    }

    // ---- Typed accessors ----

    [TestMethod]
    public void TypedAccessors_ReturnTheNode_AndRejectAnotherKind()
    {
        Deck deck = NewDeck();
        var body = ElementRef.Parse(deck.Text);
        var paragraph = ElementRef.Parse(deck.Text + "/para:1");
        var item = ElementRef.Parse(deck.Text + "/para:1/run:2");

        Assert.IsTrue(TextRefResolver.TryResolveBody(deck.Presentation, body, out TextBody? foundBody, out RefError? bodyError));
        Assert.IsNull(bodyError);
        Assert.AreSame(deck.Body, foundBody);
        Assert.IsTrue(TextRefResolver.TryResolveParagraph(deck.Presentation, paragraph, out Paragraph? foundParagraph, out RefError? paragraphError));
        Assert.IsNull(paragraphError);
        Assert.AreSame(deck.Body.Paragraphs[1], foundParagraph);
        Assert.IsTrue(TextRefResolver.TryResolveItem(deck.Presentation, item, out InlineItem? foundItem, out RefError? itemError));
        Assert.IsNull(itemError);
        Assert.AreSame(deck.Body.Paragraphs[1].Items[2], foundItem);

        Assert.IsFalse(TextRefResolver.TryResolveBody(deck.Presentation, paragraph, out foundBody, out bodyError));
        Assert.IsNull(foundBody);
        Assert.AreEqual(RefErrorReason.StepNotApplicable, bodyError!.Reason);
        StringAssert.Contains(bodyError.Message, "must address a text body, and it addresses a paragraph");
        Assert.AreEqual(deck.Text + "/para:1", bodyError.NearestAncestor.ToString());
        Assert.IsFalse(TextRefResolver.TryResolveParagraph(deck.Presentation, item, out foundParagraph, out paragraphError));
        Assert.IsNull(foundParagraph);
        StringAssert.Contains(paragraphError!.Message, "must address a paragraph, and it addresses an inline item");
        Assert.IsFalse(TextRefResolver.TryResolveItem(deck.Presentation, body, out foundItem, out itemError));
        Assert.IsNull(foundItem);
        StringAssert.Contains(itemError!.Message, "must address an inline item, and it addresses a text body");
    }

    [TestMethod]
    public void TypedAccessors_PassTheErrorsOfTheRef()
    {
        Deck deck = NewDeck();

        Assert.IsFalse(TextRefResolver.TryResolveParagraph(deck.Presentation, ElementRef.Parse(deck.Text + "/para:5"), out Paragraph? paragraph, out RefError? error));

        Assert.IsNull(paragraph);
        Assert.AreEqual(RefErrorReason.IndexOutOfRange, error!.Reason);
    }

    // ---- Cells and notes ----

    [TestMethod]
    public void TableCellText_ResolvesAndRoundTripsThroughTheCellStep()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var table = new GroupShape();
        slide.Shapes.Shapes.Add(table);
        var cells = new TextShape[4];
        for (int i = 0; i < cells.Length; i++)
        {
            cells[i] = new TextShape();
            table.Shapes.Add(cells[i]);
        }

        TextBody body = cells[3].EnsureTextBody();
        Paragraph first = body.Paragraphs[0];
        _ = first.AppendRun("Total ");
        _ = first.AppendRun("42");
        Paragraph second = body.AddParagraph();
        _ = second.AppendRun("USD");
        var resolver = new RefResolver([new FakeCellStep(table), .. RefResolver.Default.StepResolvers]);
        string cell = "slide:" + Id(slide.Id) + "/shape:" + Id(table.Id) + "/cell:r1c1/text";

        TextRefTarget whole = Resolved(presentation, cell, resolver);
        TextRefTarget para = Resolved(presentation, cell + "/para:1", resolver);
        TextRefTarget item = Resolved(presentation, cell + "/para:0/run:1", resolver);
        TextRefTarget range = Resolved(presentation, cell + "@4..10", resolver);

        Assert.AreEqual(TextRefKind.Body, whole.Kind);
        Assert.AreSame(body, whole.Body);
        Assert.AreEqual(new RefRange(0, 12), whole.Range.Range);
        Assert.AreEqual(cell, resolver.Of(body).ToString());
        Assert.AreSame(second, para.Paragraph);
        Assert.AreEqual(cell + "/para:1", resolver.Of(para.Paragraph!).ToString());
        Assert.AreEqual(new RefRange(6, 8), item.Range.Range);
        Assert.AreEqual(cell + "/para:0@6..8", item.Range.ToRef(resolver).ToString());
        Assert.AreEqual(cell + "@4..10", range.Range.ToRef(resolver).ToString());
        RefError none = Rejected(presentation, "slide:" + Id(slide.Id) + "/shape:" + Id(table.Id) + "/cell:r0c0/text", resolver);
        Assert.AreEqual(RefErrorReason.NotFound, none.Reason);
        RefError beyond = Rejected(presentation, cell + "/para:0@0..99", resolver);
        Assert.AreEqual(RefErrorReason.IndexOutOfRange, beyond.Reason);
        Assert.AreEqual(8, beyond.ValidLength);
    }

    [TestMethod]
    public void NotesMasterText_Resolves_AndTheNotesOfASlideWithoutNotesAreNotFound()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var notesMaster = new NotesMaster(presentation);
        _ = presentation.SetNotesMaster(notesMaster);
        TextShape notes = AddTextShape(notesMaster);
        TextBody body = notes.EnsureTextBody();
        _ = body.Paragraphs[0].AppendRun("Speaker notes");
        string text = "notesMaster/shape:" + Id(notes.Id) + "/text";

        TextRefTarget whole = Resolved(presentation, text);
        TextRefTarget range = Resolved(presentation, text + "@8..13");

        Assert.AreSame(body, whole.Body);
        Assert.AreEqual(new RefRange(0, 13), whole.Range.Range);
        Assert.AreEqual(text, ElementRef.Of(body).ToString());
        Assert.AreEqual(text + "/para:0@8..13", range.Range.ToRef().ToString());
        Assert.AreEqual(text + "/para:0@8..13", CanonicalRangeRef(presentation, text + "@8..13"));

        RefError notesSlide = Rejected(presentation, "notes:" + Id(slide.Id) + "/shape:4/text");
        Assert.AreEqual(RefErrorReason.NotFound, notesSlide.Reason);
        Assert.AreEqual(-1, notesSlide.StepIndex);
    }

    [TestMethod]
    public void ShapesOnLayoutsAndMasters_Resolve()
    {
        Presentation presentation = NewPresentation();
        (SlideMaster master, SlideLayout layout) = AddMasterAndLayout(presentation);
        TextShape onLayout = AddTextShape(layout);
        _ = onLayout.EnsureTextBody().Paragraphs[0].AppendRun("Click to edit");
        TextShape onMaster = AddTextShape(master);
        _ = onMaster.EnsureTextBody().Paragraphs[0].AppendRun("Master");
        string layoutText = "layout:" + Id(layout.Id) + "/shape:" + Id(onLayout.Id) + "/text";
        string masterText = "master:" + Id(master.Id) + "/shape:" + Id(onMaster.Id) + "/text";

        Assert.AreEqual(layoutText + "/para:0@6..13", CanonicalRangeRef(presentation, layoutText + "@6..13"));
        Assert.AreEqual(masterText + "/para:0@0..6", CanonicalRangeRef(presentation, masterText + "@0..6"));
    }

    // ---- Agent text and offsets agree ----

    [TestMethod]
    public void TargetRanges_UseTheOffsetsOfAgentText()
    {
        Deck deck = NewDeck();
        string agent = AgentText.GetText(deck.Body);
        Assert.AreEqual("Hello world\n😀 ok\nx\n12\uFFFCend", agent);

        TextRefTarget body = Resolved(deck.Presentation, deck.Text);

        Assert.AreEqual(agent.Length, body.Range.TextLength);
        Assert.AreEqual(AgentText.GetLength(deck.Body), body.Range.End);
        for (int k = 0; k < deck.Body.Paragraphs.Count; k++)
        {
            TextRefTarget paragraph = Resolved(deck.Presentation, deck.Text + "/para:" + k.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(AgentText.GetLength(deck.Body.Paragraphs[k]), paragraph.Range.End);

            TextRefTarget inBody = Resolved(
                deck.Presentation,
                deck.Text + "@" + AgentText.GetParagraphStart(deck.Body, k).ToString(CultureInfo.InvariantCulture) + ".."
                    + AgentText.ToBodyOffset(deck.Body, k, paragraph.Range.End).ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(k, inBody.Range.StartParagraphIndex);
            Assert.AreEqual(0, inBody.Range.StartParagraphOffset);
            Assert.AreEqual(k, inBody.Range.EndParagraphIndex);
            Assert.AreEqual(paragraph.Range.End, inBody.Range.EndParagraphOffset);
        }
    }

    [TestMethod]
    public void Resolution_NeverChangesTheModel()
    {
        Deck deck = NewDeck();
        long version = deck.Presentation.Version;

        _ = Resolved(deck.Presentation, deck.Text + "@3..14");
        _ = Resolved(deck.Presentation, deck.Text + "/para:2/run:2");
        _ = Rejected(deck.Presentation, deck.Text + "@0..99");

        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    public void NullArguments_AreRejected()
    {
        Deck deck = NewDeck();
        var reference = ElementRef.Parse(deck.Text);

        Assert.ThrowsExactly<ArgumentNullException>(() => TextRefResolver.TryResolve(null!, reference, out _, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => TextRefResolver.TryResolve(deck.Presentation, null!, out _, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => TextRefResolver.TryResolve(null!, deck.Presentation, reference, out _, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => TextRefResolver.TryResolveBody(null!, reference, out _, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => TextRefResolver.TryResolveParagraph(deck.Presentation, null!, out _, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => TextRefResolver.TryResolveItem(null!, reference, out _, out _));
    }

    [TestMethod]
    public void TargetDescriptions_AreCultureInvariant_AndHaveNoText()
    {
        Deck deck = NewDeck();

        Assert.AreEqual("Body @0..26", Resolved(deck.Presentation, deck.Text).ToString());
        Assert.AreEqual("Paragraph 1 @0..7", Resolved(deck.Presentation, deck.Text + "/para:1").ToString());
        Assert.AreEqual("Item 1 of paragraph 1 @5..6", Resolved(deck.Presentation, deck.Text + "/para:1/run:1").ToString());
    }

    // ---- Test doubles ----

    /// <summary>
    /// An area resolver that makes the children of a group the cells of a table with two columns: <c>cell:r1c1</c> is child 3. Row 0
    /// column 0 is not a cell, so that it can fail.
    /// </summary>
    private sealed class FakeCellStep(GroupShape table) : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Cell;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (!ReferenceEquals(parent, table))
            {
                return RefStepResult.NotApplicable;
            }

            int index = (refStep.Index * 2) + refStep.Column;
            return index is > 0 && index < table.Shapes.Count
                ? RefStepResult.Found(table.Shapes[index])
                : RefStepResult.Failed(RefErrorReason.NotFound, "The table has no such cell.");
        }

        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            if (ReferenceEquals(parent, table) && node is Shape shape)
            {
                for (int i = 0; i < table.Shapes.Count; i++)
                {
                    if (ReferenceEquals(table.Shapes[i], shape))
                    {
                        refStep = RefStep.Cell(i / 2, i % 2);
                        return true;
                    }
                }
            }

            refStep = default;
            return false;
        }
    }
}
