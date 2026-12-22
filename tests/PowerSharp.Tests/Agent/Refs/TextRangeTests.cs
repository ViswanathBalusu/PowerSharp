// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using TextRange = PowerSharp.AgentInterface.TextRange;

namespace PowerSharp.Tests.Agent.Refs;

/// <summary>
/// Text ranges of element refs (T38.01.05, FR-AIX-103): validation against the length of the addressed text, rejection of ranges that
/// split a surrogate pair, a field or a math item, and the mapping onto paragraphs, runs and offsets.
/// </summary>
/// <remarks>
/// The fixture body has three paragraphs. Paragraph 0 is the runs "Hello " and "world" (11 code units, body offsets 0 to 11), paragraph 1
/// the run "😀 ok" (5 code units: the emoji is a surrogate pair), a line break and the run "x" (7, body offsets 12 to 19), paragraph 2 a
/// slide-number field cached as "12", a math item and the run "end" (6, body offsets 20 to 26). The two <c>\n</c> that join them are body
/// offsets 11 and 19, so the body has 26 code units.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-103")]
[Requirement("FR-AIX-102")]
public sealed class TextRangeTests
{
    private const int TotalLength = 26;

    private sealed record Deck(Presentation Presentation, Slide Slide, TextShape Shape, TextBody Body, string Text)
    {
        public Paragraph ParagraphAt(int index)
        {
            return Body.Paragraphs[index];
        }

        public string Para(int index)
        {
            return Text + "/para:" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    private static Deck NewDeck()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        TextBody body = shape.EnsureTextBody();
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
        return new Deck(presentation, slide, shape, body, "slide:" + Id(slide.Id) + "/shape:" + Id(shape.Id) + "/text");
    }

    private static TextRange Resolved(Deck deck, string text)
    {
        var reference = ElementRef.Parse(text);
        bool resolved = TextRange.TryResolve(deck.Presentation, reference, out TextRange? range, out RefError? error);
        Assert.IsTrue(resolved, error?.Message);
        Assert.IsNull(error);
        Assert.IsNotNull(range);
        return range;
    }

    private static RefError Rejected(Deck deck, string text)
    {
        var reference = ElementRef.Parse(text);
        bool resolved = TextRange.TryResolve(deck.Presentation, reference, out TextRange? range, out RefError? error);
        Assert.IsFalse(resolved, "The range resolved: " + range);
        Assert.IsNull(range);
        Assert.IsNotNull(error);
        Assert.AreEqual(reference.ToString(), error.Ref.ToString());
        Assert.AreEqual(error.Message, error.ToString());
        return error;
    }

    private static string Describe(TextRange range)
    {
        return string.Join("; ", range.Segments.Select(static segment => segment.ToString() + " at " + segment.ParagraphIndex + ":" + segment.ParagraphStart));
    }

    // ---- Mapping onto runs and offsets ----

    [TestMethod]
    public void BodyWithoutARange_CoversTheWholeAgentText()
    {
        Deck deck = NewDeck();

        TextRange range = Resolved(deck, deck.Text);

        Assert.AreSame(deck.Body, range.Body);
        Assert.IsNull(range.Paragraph);
        Assert.AreEqual(new RefRange(0, TotalLength), range.Range);
        Assert.AreEqual(0, range.Start);
        Assert.AreEqual(TotalLength, range.End);
        Assert.AreEqual(TotalLength, range.Length);
        Assert.AreEqual(TotalLength, range.TextLength);
        Assert.IsFalse(range.IsEmpty);
        Assert.AreEqual((0, 0, 2, 6), (range.StartParagraphIndex, range.StartParagraphOffset, range.EndParagraphIndex, range.EndParagraphOffset));
        Assert.AreEqual(
            "Run 0 [0..6) at 0:0; Run 1 [0..5) at 0:6; paragraph break at 0:11; Run 0 [0..5) at 1:0; LineBreak 1 [0..1) at 1:5; Run 2 [0..1) at 1:6; "
            + "paragraph break at 1:7; TextField 0 [0..2) at 2:0; MathItem 1 [0..1) at 2:2; Run 2 [0..3) at 2:3",
            Describe(range));
        Assert.IsTrue(range.Segments.All(static segment => segment.IsParagraphBreak || segment.IsWholeItem));
    }

    [TestMethod]
    public void RangeAcrossTwoRuns_MapsToTheSlicesOfBoth()
    {
        Deck deck = NewDeck();

        TextRange range = Resolved(deck, deck.Text + "@3..9");

        Assert.AreEqual("Run 0 [3..6) at 0:3; Run 1 [0..3) at 0:6", Describe(range));
        Assert.AreSame(deck.ParagraphAt(0).Items[0], range.Segments[0].Item);
        Assert.AreSame(deck.ParagraphAt(0), range.Segments[0].Paragraph);
        Assert.AreEqual(0, range.Segments[0].ItemIndex);
        Assert.AreEqual(3, range.Segments[0].Length);
        Assert.IsFalse(range.Segments[0].IsWholeItem);
        Assert.IsFalse(range.Segments[1].IsParagraphBreak);
        Assert.AreEqual((0, 3, 0, 9), (range.StartParagraphIndex, range.StartParagraphOffset, range.EndParagraphIndex, range.EndParagraphOffset));
    }

    [TestMethod]
    public void RangeAcrossParagraphs_IncludesTheParagraphBreaksAndTheSlicesOfTheItems()
    {
        Deck deck = NewDeck();

        TextRange range = Resolved(deck, deck.Text + "@6..15");

        Assert.AreEqual("Run 1 [0..5) at 0:6; paragraph break at 0:11; Run 0 [0..3) at 1:0", Describe(range));
        Assert.AreEqual(1, range.Segments[1].Length);
        Assert.AreEqual(-1, range.Segments[1].ItemIndex);
        Assert.IsNull(range.Segments[1].Item);
        Assert.AreSame(deck.ParagraphAt(0), range.Segments[1].Paragraph);
        Assert.AreEqual((0, 6, 1, 3), (range.StartParagraphIndex, range.StartParagraphOffset, range.EndParagraphIndex, range.EndParagraphOffset));
    }

    [TestMethod]
    public void RangeSpanningThreeParagraphs_KeepsEveryItemInBetween()
    {
        Deck deck = NewDeck();

        TextRange range = Resolved(deck, deck.Text + "@10..24");

        Assert.AreEqual(
            "Run 1 [4..5) at 0:10; paragraph break at 0:11; Run 0 [0..5) at 1:0; LineBreak 1 [0..1) at 1:5; Run 2 [0..1) at 1:6; paragraph break at 1:7; "
            + "TextField 0 [0..2) at 2:0; MathItem 1 [0..1) at 2:2; Run 2 [0..1) at 2:3",
            Describe(range));
        Assert.AreEqual((0, 10, 2, 4), (range.StartParagraphIndex, range.StartParagraphOffset, range.EndParagraphIndex, range.EndParagraphOffset));
    }

    [TestMethod]
    public void EndRightAfterAParagraphBreak_IsOffsetZeroOfTheNextParagraph()
    {
        Deck deck = NewDeck();

        TextRange atBreak = Resolved(deck, deck.Text + "@6..11");
        TextRange afterBreak = Resolved(deck, deck.Text + "@6..12");

        Assert.AreEqual("Run 1 [0..5) at 0:6", Describe(atBreak));
        Assert.AreEqual(0, atBreak.EndParagraphIndex);
        Assert.AreEqual(11, atBreak.EndParagraphOffset);
        Assert.AreEqual("Run 1 [0..5) at 0:6; paragraph break at 0:11", Describe(afterBreak));
        Assert.AreEqual(1, afterBreak.EndParagraphIndex);
        Assert.AreEqual(0, afterBreak.EndParagraphOffset);
    }

    [TestMethod]
    public void EmptyRange_IsACaretWithAPositionAndNoSegments()
    {
        Deck deck = NewDeck();

        TextRange endOfFirst = Resolved(deck, deck.Text + "@11..11");
        TextRange startOfSecond = Resolved(deck, deck.Text + "@12..12");
        TextRange inRun = Resolved(deck, deck.Text + "@3..3");

        foreach (TextRange caret in new[] { endOfFirst, startOfSecond, inRun })
        {
            Assert.IsTrue(caret.IsEmpty);
            Assert.AreEqual(0, caret.Length);
            Assert.IsEmpty(caret.Segments);
        }

        Assert.AreEqual((0, 11, 0, 11), (endOfFirst.StartParagraphIndex, endOfFirst.StartParagraphOffset, endOfFirst.EndParagraphIndex, endOfFirst.EndParagraphOffset));
        Assert.AreEqual((1, 0, 1, 0), (startOfSecond.StartParagraphIndex, startOfSecond.StartParagraphOffset, startOfSecond.EndParagraphIndex, startOfSecond.EndParagraphOffset));
        Assert.AreEqual((0, 3), (inRun.StartParagraphIndex, inRun.StartParagraphOffset));
    }

    [TestMethod]
    public void ParagraphRefs_CountOffsetsInTheParagraph()
    {
        Deck deck = NewDeck();

        TextRange whole = Resolved(deck, deck.Para(1));
        TextRange part = Resolved(deck, deck.Para(1) + "@5..7");

        Assert.IsNull(whole.Body);
        Assert.AreSame(deck.ParagraphAt(1), whole.Paragraph);
        Assert.AreEqual(new RefRange(0, 7), whole.Range);
        Assert.AreEqual(7, whole.TextLength);
        Assert.AreEqual((1, 0, 1, 7), (whole.StartParagraphIndex, whole.StartParagraphOffset, whole.EndParagraphIndex, whole.EndParagraphOffset));
        Assert.AreEqual("Run 0 [0..5) at 1:0; LineBreak 1 [0..1) at 1:5; Run 2 [0..1) at 1:6", Describe(whole));
        Assert.AreEqual("LineBreak 1 [0..1) at 1:5; Run 2 [0..1) at 1:6", Describe(part));
        Assert.AreEqual(2, part.Length);
        Assert.AreEqual(7, part.TextLength);
    }

    [TestMethod]
    public void ItemsWithoutText_AreSkipped()
    {
        Deck deck = NewDeck();
        Paragraph paragraph = deck.ParagraphAt(0);
        _ = paragraph.AppendRun(string.Empty);
        paragraph.InsertItem(1, new Run(string.Empty));

        TextRange range = Resolved(deck, deck.Para(0));

        Assert.AreEqual("Run 0 [0..6) at 0:0; Run 2 [0..5) at 0:6", Describe(range));
    }

    // ---- Boundaries that cannot be divided ----

    [TestMethod]
    public void RangeStartInsideASurrogatePair_IsInvalidWithTheNearestValidOffsets()
    {
        Deck deck = NewDeck();

        RefError error = Rejected(deck, deck.Text + "@13..15");

        Assert.AreEqual(RefErrorReason.InvalidRange, error.Reason);
        Assert.AreEqual(TotalLength, error.ValidLength);
        Assert.AreEqual(1, error.StepIndex);
        Assert.AreEqual(deck.Text, error.NearestAncestor.ToString());
        Assert.IsEmpty(error.ClosestNames);
        Assert.AreEqual(
            "The range '@13..15' of '" + deck.Text + "@13..15' does not resolve: The range start 13 falls inside a surrogate pair; the nearest valid offsets are 12 and 14. "
            + "The text is 26 UTF-16 code units long. The nearest existing ancestor is '" + deck.Text + "'.",
            error.Message);
    }

    [TestMethod]
    public void RangeEndInsideASurrogatePair_IsInvalid()
    {
        Deck deck = NewDeck();

        RefError error = Rejected(deck, deck.Text + "@0..13");
        RefError inParagraph = Rejected(deck, deck.Para(1) + "@1..3");

        StringAssert.Contains(error.Message, "The range end 13 falls inside a surrogate pair; the nearest valid offsets are 12 and 14.");
        Assert.AreEqual(RefErrorReason.InvalidRange, error.Reason);
        StringAssert.Contains(inParagraph.Message, "The range start 1 falls inside a surrogate pair; the nearest valid offsets are 0 and 2.");
        Assert.AreEqual(7, inParagraph.ValidLength);
        Assert.AreEqual(2, inParagraph.StepIndex);
        Assert.AreEqual(deck.Para(1), inParagraph.NearestAncestor.ToString());
    }

    [TestMethod]
    public void BoundariesAroundASurrogatePair_AreValid()
    {
        Deck deck = NewDeck();

        TextRange range = Resolved(deck, deck.Text + "@12..14");

        Assert.AreEqual("Run 0 [0..2) at 1:0", Describe(range));
    }

    [TestMethod]
    public void RangeInsideAField_IsInvalid_AndTheFieldAsAWholeIsValid()
    {
        Deck deck = NewDeck();

        RefError end = Rejected(deck, deck.Text + "@18..21");
        RefError start = Rejected(deck, deck.Text + "@21..24");
        TextRange whole = Resolved(deck, deck.Text + "@20..22");

        Assert.AreEqual(RefErrorReason.InvalidRange, end.Reason);
        StringAssert.Contains(end.Message, "The range end 21 falls inside a field; the nearest valid offsets are 20 and 22.");
        StringAssert.Contains(start.Message, "The range start 21 falls inside a field; the nearest valid offsets are 20 and 22.");
        Assert.AreEqual("TextField 0 [0..2) at 2:0", Describe(whole));
        Assert.IsTrue(whole.Segments[0].IsWholeItem);
    }

    [TestMethod]
    public void MathItem_IsOneCodeUnit_SoItCanBeSelectedOrLeftOut()
    {
        Deck deck = NewDeck();

        TextRange math = Resolved(deck, deck.Text + "@22..23");
        TextRange around = Resolved(deck, deck.Text + "@20..24");

        Assert.AreEqual("MathItem 1 [0..1) at 2:2", Describe(math));
        Assert.AreEqual("TextField 0 [0..2) at 2:0; MathItem 1 [0..1) at 2:2; Run 2 [0..1) at 2:3", Describe(around));
    }

    // ---- Ranges that do not fit the text ----

    [TestMethod]
    public void RangeEndBeyondTheText_IsOutOfRangeWithTheValidLength()
    {
        Deck deck = NewDeck();

        RefError error = Rejected(deck, deck.Text + "@0..27");

        Assert.AreEqual(RefErrorReason.IndexOutOfRange, error.Reason);
        Assert.AreEqual(TotalLength, error.ValidLength);
        Assert.AreEqual(
            "The range '@0..27' of '" + deck.Text + "@0..27' does not resolve: The range end 27 is beyond the end of the text, which is 26 UTF-16 code units long; "
            + "offsets are 0 to 26. The nearest existing ancestor is '" + deck.Text + "'.",
            error.Message);
        Assert.AreEqual(TotalLength, Resolved(deck, deck.Text + "@0..26").TextLength);
    }

    [TestMethod]
    public void RangeStartBeyondTheText_IsReportedBeforeTheEnd_AndParagraphsCountTheirOwnLength()
    {
        Deck deck = NewDeck();

        RefError body = Rejected(deck, deck.Text + "@30..31");
        RefError paragraph = Rejected(deck, deck.Para(0) + "@0..12");

        StringAssert.Contains(body.Message, "The range start 30 is beyond the end of the text, which is 26 UTF-16 code units long");
        StringAssert.Contains(paragraph.Message, "The range end 12 is beyond the end of the text, which is 11 UTF-16 code units long; offsets are 0 to 11.");
        Assert.AreEqual(11, paragraph.ValidLength);
        Assert.AreEqual(RefErrorReason.IndexOutOfRange, paragraph.Reason);
    }

    [TestMethod]
    public void EmptyText_HasLengthZero()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        _ = shape.EnsureTextBody();
        string text = "slide:" + Id(slide.Id) + "/shape:" + Id(shape.Id) + "/text";

        _ = TextRange.TryResolve(presentation, ElementRef.Parse(text + "@0..0"), out TextRange? caret, out RefError? caretError);
        _ = TextRange.TryResolve(presentation, ElementRef.Parse(text + "@0..1"), out TextRange? beyond, out RefError? beyondError);

        Assert.IsNull(caretError);
        Assert.AreEqual(0, caret!.TextLength);
        Assert.IsTrue(caret.IsEmpty);
        Assert.IsNull(beyond);
        Assert.AreEqual(0, beyondError!.ValidLength);
        StringAssert.Contains(beyondError.Message, "which is 0 UTF-16 code units long; offsets are 0 to 0.");
    }

    [TestMethod]
    public void RangeErrors_NeverQuoteTheText()
    {
        Deck deck = NewDeck();

        foreach (string text in new[] { "@0..27", "@13..15", "@18..21" })
        {
            RefError error = Rejected(deck, deck.Text + text);

            Assert.DoesNotContain("Hello", error.Message);
            Assert.DoesNotContain("world", error.Message);
            Assert.DoesNotContain("😀", error.Message);
        }
    }

    // ---- Refs that do not address text, and refs that do not resolve ----

    [TestMethod]
    public void RangeOnSomethingThatIsNotAnAgentText_IsNotApplicable()
    {
        Deck deck = NewDeck();
        string shape = "slide:" + Id(deck.Slide.Id) + "/shape:" + Id(deck.Shape.Id);

        RefError onShape = Rejected(deck, shape + "@0..1");
        RefError onRun = Rejected(deck, deck.Para(0) + "/run:0@0..1");
        RefError onSlide = Rejected(deck, "slide:" + Id(deck.Slide.Id) + "@0..1");
        RefError onDeck = Rejected(deck, "deck@0..1");
        RefError noRange = Rejected(deck, shape);

        foreach (RefError error in new[] { onShape, onRun, onSlide, onDeck, noRange })
        {
            Assert.AreEqual(RefErrorReason.StepNotApplicable, error.Reason, error.Message);
            Assert.IsNull(error.ValidLength);
        }

        Assert.AreEqual(0, onShape.StepIndex);
        Assert.AreEqual(3, onRun.StepIndex);
        Assert.AreEqual(-1, onSlide.StepIndex);
        Assert.AreEqual(-1, onDeck.StepIndex);
        StringAssert.Contains(onShape.Message, "A text range belongs to a 'text' or 'para' ref, and this ref addresses a node of type TextShape.");
        StringAssert.Contains(onDeck.Message, "this ref addresses the deck.");
        StringAssert.Contains(noRange.Message, "does not address text: A text range belongs to");
        Assert.AreEqual(shape, onShape.NearestAncestor.ToString());
    }

    [TestMethod]
    public void RefsThatDoNotResolve_ReportTheResolverError()
    {
        Deck deck = NewDeck();

        RefError paragraph = Rejected(deck, deck.Para(9) + "@0..1");
        RefError slide = Rejected(deck, "slide:99999/shape:1/text@0..1");

        Assert.AreEqual(RefErrorReason.IndexOutOfRange, paragraph.Reason);
        Assert.AreEqual(2, paragraph.StepIndex);
        Assert.IsNull(paragraph.ValidLength);
        Assert.AreEqual(RefErrorReason.NotFound, slide.Reason);
        Assert.AreEqual(-1, slide.StepIndex);
    }

    [TestMethod]
    public void ResolverOverload_UsesTheStepResolversOfTheGivenResolver()
    {
        Deck deck = NewDeck();
        var empty = new RefResolver([]);

        bool resolved = TextRange.TryResolve(empty, deck.Presentation, ElementRef.Parse(deck.Text + "@0..1"), out TextRange? range, out RefError? error);
        bool withDefault = TextRange.TryResolve(RefResolver.Default, deck.Presentation, ElementRef.Parse(deck.Text + "@0..1"), out TextRange? other, out _);

        Assert.IsFalse(resolved);
        Assert.IsNull(range);
        Assert.AreEqual(RefErrorReason.NotSupported, error!.Reason);
        Assert.IsTrue(withDefault);
        Assert.AreEqual(1, other!.Length);
    }

    // ---- Back to a ref ----

    [TestMethod]
    public void ToRef_UsesTheParagraphFormWhenTheRangeLiesInOneParagraph()
    {
        Deck deck = NewDeck();

        Assert.AreEqual(deck.Para(0) + "@3..9", Resolved(deck, deck.Text + "@3..9").ToRef().ToString());
        Assert.AreEqual(deck.Para(1) + "@0..7", Resolved(deck, deck.Text + "@12..19").ToRef().ToString());
        Assert.AreEqual(deck.Para(1) + "@3..3", Resolved(deck, deck.Text + "@15..15").ToRef().ToString());
        Assert.AreEqual(deck.Para(0) + "@6..11", Resolved(deck, deck.Text + "@6..11").ToRef().ToString());
        Assert.AreEqual(deck.Para(2) + "@0..6", Resolved(deck, deck.Para(2)).ToRef().ToString());
        Assert.AreEqual(deck.Para(1) + "@5..7", Resolved(deck, deck.Para(1) + "@5..7").ToRef().ToString());
    }

    [TestMethod]
    public void ToRef_UsesTheBodyFormWhenTheRangeSpansParagraphs()
    {
        Deck deck = NewDeck();

        Assert.AreEqual(deck.Text + "@6..15", Resolved(deck, deck.Text + "@6..15").ToRef().ToString());
        Assert.AreEqual(deck.Text + "@6..12", Resolved(deck, deck.Text + "@6..12").ToRef().ToString());
        Assert.AreEqual(deck.Text + "@0..26", Resolved(deck, deck.Text).ToRef().ToString());
    }

    [TestMethod]
    public void ToRef_RoundTripsThroughTryResolve()
    {
        Deck deck = NewDeck();
        string[] inputs = ["@0..26", "@3..9", "@6..15", "@10..23", "@11..11", "@12..12", "@12..19", "@20..22", "@22..23", "@25..26"];

        foreach (string input in inputs)
        {
            TextRange range = Resolved(deck, deck.Text + input);

            TextRange again = Resolved(deck, range.ToRef().ToString());

            Assert.AreEqual(range.Signature(), again.Signature(), input);
        }
    }

    [TestMethod]
    public void ToRef_OfADetachedText_IsAnInvalidOperation()
    {
        var detached = new Paragraph();
        _ = detached.AppendRun("alone");
        var range = TextRange.Create(detached, new RefRange(1, 3));

        Assert.ThrowsExactly<InvalidOperationException>(() => range.ToRef());
        Assert.ThrowsExactly<ArgumentNullException>(() => range.ToRef(null!));
        Assert.AreEqual("@1..3", range.ToString());
    }

    // ---- Creation without a ref ----

    [TestMethod]
    public void Create_CoversTheWholeText_OrTheGivenRange()
    {
        Deck deck = NewDeck();

        var body = TextRange.Create(deck.Body);
        var part = TextRange.Create(deck.Body, new RefRange(6, 15));
        var paragraph = TextRange.Create(deck.ParagraphAt(1));
        var slice = TextRange.Create(deck.ParagraphAt(1), new RefRange(2, 5));

        Assert.AreEqual(new RefRange(0, TotalLength), body.Range);
        Assert.AreEqual("Run 1 [0..5) at 0:6; paragraph break at 0:11; Run 0 [0..3) at 1:0", Describe(part));
        Assert.AreEqual(new RefRange(0, 7), paragraph.Range);
        Assert.AreEqual(1, paragraph.StartParagraphIndex);
        Assert.AreEqual("Run 0 [2..5) at 1:2", Describe(slice));
    }

    [TestMethod]
    public void Create_RejectsWithArgumentExceptions_AndNumbersOnly()
    {
        Deck deck = NewDeck();

        ArgumentOutOfRangeException beyond = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextRange.Create(deck.Body, new RefRange(0, 27)));
        ArgumentException split = Assert.ThrowsExactly<ArgumentException>(() => TextRange.Create(deck.ParagraphAt(1), new RefRange(0, 1)));
        ArgumentException field = Assert.ThrowsExactly<ArgumentException>(() => TextRange.Create(deck.Body, new RefRange(20, 21)));

        StringAssert.Contains(beyond.Message, "The range end 27 is beyond the end of the text, which is 26 UTF-16 code units long");
        StringAssert.Contains(split.Message, "The range end 1 falls inside a surrogate pair; the nearest valid offsets are 0 and 2.");
        StringAssert.Contains(field.Message, "falls inside a field");
        Assert.AreEqual("range", split.ParamName);
        Assert.ThrowsExactly<ArgumentNullException>(() => TextRange.Create((TextBody)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => TextRange.Create((Paragraph)null!, new RefRange(0, 0)));
        Assert.ThrowsExactly<ArgumentNullException>(() => TextRange.Create((TextBody)null!, new RefRange(0, 0)));
        Assert.ThrowsExactly<ArgumentNullException>(() => TextRange.Create((Paragraph)null!));
    }

    [TestMethod]
    public void TryResolve_ChecksArguments_AndNeverChangesTheModel()
    {
        Deck deck = NewDeck();
        long version = deck.Presentation.Version;
        var reference = ElementRef.Parse(deck.Text + "@0..3");

        _ = TextRange.TryResolve(deck.Presentation, reference, out _, out _);
        _ = TextRange.TryResolve(deck.Presentation, ElementRef.Parse(deck.Text + "@0..99"), out _, out _);

        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.ThrowsExactly<ArgumentNullException>(() => TextRange.TryResolve(null!, reference, out _, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => TextRange.TryResolve(deck.Presentation, null!, out _, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => TextRange.TryResolve(null!, deck.Presentation, reference, out _, out _));
    }

    // ---- Segments ----

    [TestMethod]
    public void Segments_AreValuesWithEquality_AndAReadOnlyList()
    {
        Deck deck = NewDeck();
        TextRange first = Resolved(deck, deck.Text + "@3..9");
        TextRange second = Resolved(deck, deck.Text + "@3..9");
        TextRange other = Resolved(deck, deck.Text + "@4..9");

        Assert.AreEqual(first.Segments[0], second.Segments[0]);
        Assert.IsTrue(first.Segments[0] == second.Segments[0]);
        Assert.IsTrue(first.Segments[0] != other.Segments[0]);
        Assert.IsTrue(first.Segments[0].Equals((object)second.Segments[0]));
        Assert.IsFalse(first.Segments[0].Equals(new object()));
        Assert.AreEqual(first.Segments[0].GetHashCode(), second.Segments[0].GetHashCode());
        Assert.IsInstanceOfType<System.Collections.ObjectModel.ReadOnlyCollection<TextRangeSegment>>(first.Segments);
        Assert.AreEqual("paragraph break", Resolved(deck, deck.Text + "@11..12").Segments[0].ToString());
    }
}

internal static class TextRangeTestExtensions
{
    // A comparable description of a range: its offsets, positions and segments.
    internal static string Signature(this TextRange range)
    {
        return range.Length + "|" + range.StartParagraphIndex + ":" + range.StartParagraphOffset + "-" + range.EndParagraphIndex + ":" + range.EndParagraphOffset + "|"
            + string.Join(";", range.Segments.Select(static segment => segment.ToString() + "@" + segment.ParagraphIndex + ":" + segment.ParagraphStart));
    }
}
