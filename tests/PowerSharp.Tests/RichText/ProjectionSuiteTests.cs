// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using TextRange = PowerSharp.AgentInterface.TextRange;

namespace PowerSharp.Tests.RichText;

/// <summary>
/// The projection suite of the text model (T11.16.04, TR-TXT-011): one fixture deck that holds every inline item kind, with golden agent
/// text, golden offsets and golden refs, and the round trips of <c>TextRange.ToRef</c>, <c>ElementRef.Of</c> and
/// <c>ElementRef.Resolve</c> over every valid range of the main text.
/// </summary>
/// <remarks>
/// <para>
/// Every expected value in this file is written by hand from spec 11 section 6.5 (agent text and offsets) and section 12.2 (ref steps)
/// and spec 38 section 4.1 (ref grammar); none is produced by running the code under test. The tables below show the arithmetic.
/// </para>
/// <para>
/// The main text body, on slide 1, has six paragraphs (UTF-16 code units; the emoji U+1F600 and the clef U+1D11E are surrogate pairs):
/// </para>
/// <code>
/// para 0  Run "Q3 " (3), Run "results" (7)                                      10  starts at body offset  0
/// para 1  Run "go " + emoji (5), LineBreak (1), Run clef + "!" (3)               9  starts at body offset 11
/// para 2  Run "Page " (5), Field "7" (1), Run " of " (4), Field "12" (2)        12  starts at body offset 21
/// para 3  Run "E=" (2), inline math (1), Run " and " (5), display math (1),
///         preserved inline item (1)                                             10  starts at body offset 34
/// para 4  no items                                                               0  starts at body offset 45
/// para 5  Run "" (0), Field without cache (0), Run "tail" (4)                    4  starts at body offset 46
/// </code>
/// <para>
/// The five <c>\n</c> that join the paragraphs make the body 10 + 9 + 12 + 10 + 0 + 4 + 5 = 50 code units. The offsets that are not
/// valid boundaries are 15 and 18 (inside the emoji and the clef, paragraph 1 offsets 4 and 7) and 32 (inside the field "12",
/// paragraph 2 offset 11); a field of one unit or a math item has no interior.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-TXT-011")]
[Requirement("FR-TXT-320")]
[Requirement("FR-TXT-321")]
[Requirement("FR-TXT-322")]
[Requirement("FR-TXT-323")]
[Requirement("FR-TXT-324")]
[Requirement("FR-TXT-410")]
[Requirement("FR-TXT-411")]
public sealed class ProjectionSuiteTests
{
    private const string BodyText = "Q3 results\ngo \uD83D\uDE00\n\uD834\uDD1E!\nPage 7 of 12\nE=\uFFFC and \uFFFC\uFFFC\n\ntail";

    private const int BodyLength = 50;

    private static readonly string[] s_paragraphText =
    [
        "Q3 results",
        "go \uD83D\uDE00\n\uD834\uDD1E!",
        "Page 7 of 12",
        "E=\uFFFC and \uFFFC\uFFFC",
        string.Empty,
        "tail",
    ];

    private static readonly int[] s_paragraphLength = [10, 9, 12, 10, 0, 4];

    private static readonly int[] s_paragraphStart = [0, 11, 21, 34, 45, 46];

    private static readonly int[] s_invalidOffsets = [15, 18, 32];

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
        Paragraph p0 = body.Paragraphs[0];
        _ = p0.AppendRun("Q3 ");
        _ = p0.AppendRun("results");

        Paragraph p1 = body.AddParagraph();
        _ = p1.AppendRun("go \uD83D\uDE00");
        _ = p1.AppendLineBreak();
        _ = p1.AppendRun("\uD834\uDD1E!");

        Paragraph p2 = body.AddParagraph();
        _ = p2.AppendRun("Page ");
        p2.AppendField(FieldType.SlideNumber).CachedText = "7";
        _ = p2.AppendRun(" of ");
        p2.AppendField(FieldType.DateTime).CachedText = "12";

        Paragraph p3 = body.AddParagraph();
        _ = p3.AppendRun("E=");
        p3.InsertItem(1, MathItem.FromContent(new MathZone()));
        _ = p3.AppendRun(" and ");
        p3.InsertItem(3, MathItem.FromContent(new MathParagraph()));
        p3.InsertItem(4, new PreservedInline(UnknownPayload()));

        _ = body.AddParagraph();

        Paragraph p5 = body.AddParagraph();
        _ = p5.AppendRun(string.Empty);
        p5.AppendField(FieldType.SlideNumber).CachedText = string.Empty;
        _ = p5.AppendRun("tail");
    }

    private static PreservedPayload UnknownPayload()
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            "urn:example:inline",
            "marker",
            "<x:marker xmlns:x=\"urn:example:inline\"/>",
            prefix: "x");
    }

    private static TextRefTarget Resolved(Presentation presentation, string text)
    {
        var reference = ElementRef.Parse(text);
        Assert.IsTrue(TextRefResolver.TryResolve(presentation, reference, out TextRefTarget? target, out RefError? error), error?.Message);
        Assert.IsNull(error);
        Assert.IsNotNull(target);
        return target;
    }

    private static RefError Rejected(Presentation presentation, string text)
    {
        var reference = ElementRef.Parse(text);
        Assert.IsFalse(TextRefResolver.TryResolve(presentation, reference, out TextRefTarget? target, out RefError? error), "The ref resolved: " + target);
        Assert.IsNull(target);
        Assert.IsNotNull(error);
        return error;
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    // The text a range covers, rebuilt from its segments with the rules of spec 11 section 6.5 written out again here (a run its text,
    // a line break "\n", a field its cached text, anything else U+FFFC, and "\n" for a paragraph break).
    private static string TextOf(TextRange range)
    {
        var builder = new StringBuilder();
        foreach (TextRangeSegment segment in range.Segments)
        {
            if (segment.IsParagraphBreak)
            {
                builder.Append('\n');
                continue;
            }

            string whole = segment.Item switch
            {
                Run run => run.Text,
                LineBreak => "\n",
                TextField field => field.CachedText,
                _ => "\uFFFC",
            };
            builder.Append(whole, segment.ItemStart, segment.ItemEnd - segment.ItemStart);
        }

        return builder.ToString();
    }

    // The paragraph that holds a body offset: the last one that starts at or before it (the end of a paragraph is still in it, the offset
    // after the line feed starts the next one).
    private static int ParagraphOf(int bodyOffset)
    {
        int index = 0;
        while (index + 1 < s_paragraphStart.Length && s_paragraphStart[index + 1] <= bodyOffset)
        {
            index++;
        }

        return index;
    }

    // ---- Golden agent text ----

    [TestMethod]
    public void AgentText_OfTheBody_IsTheGolden()
    {
        Deck deck = NewDeck();

        Assert.AreEqual(BodyText, AgentText.GetText(deck.Body));
        Assert.AreEqual(BodyLength, BodyText.Length);
        Assert.AreEqual(BodyLength, AgentText.GetLength(deck.Body));
    }

    [TestMethod]
    public void AgentText_OfEachParagraph_IsTheGolden()
    {
        Deck deck = NewDeck();

        Assert.AreEqual(s_paragraphText.Length, deck.Body.Paragraphs.Count);
        for (int k = 0; k < s_paragraphText.Length; k++)
        {
            Assert.AreEqual(s_paragraphText[k], AgentText.GetText(deck.Body.Paragraphs[k]), "paragraph " + k);
            Assert.AreEqual(s_paragraphLength[k], s_paragraphText[k].Length, "golden length of paragraph " + k);
            Assert.AreEqual(s_paragraphLength[k], AgentText.GetLength(deck.Body.Paragraphs[k]), "length of paragraph " + k);
            Assert.AreEqual(s_paragraphStart[k], AgentText.GetParagraphStart(deck.Body, k), "start of paragraph " + k);
        }
    }

    [TestMethod]
    public void AgentText_EachItemKind_ContributesItsGolden()
    {
        Deck deck = NewDeck();
        Paragraph p1 = deck.Body.Paragraphs[1];
        Paragraph p2 = deck.Body.Paragraphs[2];
        Paragraph p3 = deck.Body.Paragraphs[3];
        Paragraph p5 = deck.Body.Paragraphs[5];

        // A run is its text, a surrogate pair counts two units.
        Assert.AreEqual(5, p1.Items[0].AgentLength);
        Assert.AreEqual(3, p1.Items[2].AgentLength);

        // A line break is one "\n".
        Assert.IsInstanceOfType<LineBreak>(p1.Items[1]);
        Assert.AreEqual(1, p1.Items[1].AgentLength);

        // A field is its cached text, whatever its length.
        Assert.AreEqual(1, p2.Items[1].AgentLength);
        Assert.AreEqual(2, p2.Items[3].AgentLength);

        // Math and preserved items are one U+FFFC each until chapter 19 defines more.
        Assert.AreEqual(1, p3.Items[1].AgentLength);
        Assert.AreEqual(1, p3.Items[3].AgentLength);
        Assert.AreEqual(1, p3.Items[4].AgentLength);
        Assert.AreEqual("\uFFFC", AgentText.GetText(deck.Body).Substring(36, 1));
        Assert.AreEqual("\uFFFC\uFFFC", AgentText.GetText(deck.Body).Substring(42, 2));

        // Items without text add nothing: an empty run and a field without cache.
        Assert.AreEqual(0, p5.Items[0].AgentLength);
        Assert.AreEqual(0, p5.Items[1].AgentLength);
        Assert.AreEqual(4, p5.Items[2].AgentLength);
    }

    [TestMethod]
    public void AgentText_OfAnEmptyParagraph_IsEmpty_AndKeepsItsSeparators()
    {
        Deck deck = NewDeck();

        Assert.AreEqual(string.Empty, AgentText.GetText(deck.Body.Paragraphs[4]));
        Assert.AreEqual(0, AgentText.GetLength(deck.Body.Paragraphs[4]));
        Assert.AreEqual("\uFFFC\n\ntail", BodyText.Substring(43));
    }

    [TestMethod]
    public void BoundaryOffsets_AreAllValidExceptInsideSurrogatePairsAndMultiUnitFields()
    {
        Deck deck = NewDeck();

        for (int offset = -1; offset <= BodyLength + 1; offset++)
        {
            bool expected = offset >= 0 && offset <= BodyLength && Array.IndexOf(s_invalidOffsets, offset) < 0;
            Assert.AreEqual(expected, AgentText.IsBoundary(deck.Body, offset), "body offset " + offset);
        }
    }

    [TestMethod]
    public void BodyOffsets_MapToTheGoldenParagraphsAndBack()
    {
        Deck deck = NewDeck();

        for (int offset = 0; offset <= BodyLength; offset++)
        {
            int k = ParagraphOf(offset);
            Assert.IsTrue(AgentText.TryGetParagraphOffset(deck.Body, offset, out int paragraph, out int inParagraph), "offset " + offset);
            Assert.AreEqual(k, paragraph, "paragraph of " + offset);
            Assert.AreEqual(offset - s_paragraphStart[k], inParagraph, "offset in paragraph of " + offset);
            Assert.AreEqual(offset, AgentText.ToBodyOffset(deck.Body, paragraph, inParagraph), "round trip of " + offset);
        }

        Assert.IsFalse(AgentText.TryGetParagraphOffset(deck.Body, BodyLength + 1, out _, out _));
        Assert.IsFalse(AgentText.TryGetParagraphOffset(deck.Body, -1, out _, out _));
    }

    // ---- Golden refs of paragraphs and items ----

    [TestMethod]
    public void ParagraphRefs_GiveTheGoldenRangesAndRoundTripThroughElementRef()
    {
        Deck deck = NewDeck();

        for (int k = 0; k < s_paragraphText.Length; k++)
        {
            string text = deck.Text + "/para:" + Number(k);
            TextRefTarget target = Resolved(deck.Presentation, text);

            Assert.AreEqual(TextRefKind.Paragraph, target.Kind, text);
            Assert.AreSame(deck.Body.Paragraphs[k], target.Paragraph, text);
            Assert.AreEqual(k, target.ParagraphIndex, text);
            Assert.AreEqual(new RefRange(0, s_paragraphLength[k]), target.Range.Range, text);
            Assert.AreEqual(text, ElementRef.Of(deck.Body.Paragraphs[k]).ToString(), text);
            Assert.AreEqual(text + "@0.." + Number(s_paragraphLength[k]), target.Range.ToRef().ToString(), text);
            Assert.AreEqual(s_paragraphText[k], TextOf(target.Range), text);

            RefResolution viaRef = ElementRef.Parse(text).Resolve(deck.Presentation);
            Assert.IsTrue(viaRef.Succeeded, text);
            Assert.AreSame(deck.Body.Paragraphs[k], viaRef.Node, text);
        }
    }

    [TestMethod]
    public void TheBodyRef_GivesTheWholeTextAndRoundTrips()
    {
        Deck deck = NewDeck();

        TextRefTarget target = Resolved(deck.Presentation, deck.Text);

        Assert.AreEqual(TextRefKind.Body, target.Kind);
        Assert.AreSame(deck.Body, target.Body);
        Assert.AreEqual(new RefRange(0, BodyLength), target.Range.Range);
        Assert.AreEqual(BodyLength, target.Range.TextLength);
        Assert.AreEqual(BodyText, TextOf(target.Range));
        Assert.AreEqual(deck.Text, ElementRef.Of(deck.Body).ToString());
        Assert.AreEqual(deck.Text + "@0..50", target.Range.ToRef().ToString());
        Assert.AreSame(deck.Body, ElementRef.Parse(deck.Text).Resolve(deck.Presentation).Node);
    }

    [TestMethod]
    [DataRow(0, 0, 0, 3, "Run", "run:0", "Q3 ")]
    [DataRow(0, 1, 3, 10, "Run", "run:1", "results")]
    [DataRow(1, 0, 0, 5, "Run", "run:0", "go \uD83D\uDE00")]
    [DataRow(1, 1, 5, 6, "LineBreak", "run:1", "\n")]
    [DataRow(1, 2, 6, 9, "Run", "run:2", "\uD834\uDD1E!")]
    [DataRow(2, 0, 0, 5, "Run", "run:0", "Page ")]
    [DataRow(2, 1, 5, 6, "TextField", "run:1", "7")]
    [DataRow(2, 2, 6, 10, "Run", "run:2", " of ")]
    [DataRow(2, 3, 10, 12, "TextField", "run:3", "12")]
    [DataRow(3, 0, 0, 2, "Run", "run:0", "E=")]
    [DataRow(3, 1, 2, 3, "MathItem", "math:0", "\uFFFC")]
    [DataRow(3, 2, 3, 8, "Run", "run:2", " and ")]
    [DataRow(3, 3, 8, 9, "MathItem", "math:1", "\uFFFC")]
    [DataRow(3, 4, 9, 10, "PreservedInline", "run:4", "\uFFFC")]
    [DataRow(5, 0, 0, 0, "Run", "run:0", "")]
    [DataRow(5, 1, 0, 0, "TextField", "run:1", "")]
    [DataRow(5, 2, 0, 4, "Run", "run:2", "tail")]
    public void EveryItemKind_HasItsGoldenRangeAndCanonicalRef(int paragraph, int item, int start, int end, string type, string step, string text)
    {
        Deck deck = NewDeck();
        string paragraphRef = deck.Text + "/para:" + Number(paragraph);
        string canonical = paragraphRef + "/" + step;

        // The canonical step is the one that Of gives; run:j also reaches every item, math items included (spec 11 section 12.2).
        TextRefTarget target = Resolved(deck.Presentation, canonical);

        Assert.AreEqual(TextRefKind.Item, target.Kind);
        Assert.AreEqual(paragraph, target.ParagraphIndex);
        Assert.AreEqual(item, target.ItemIndex);
        Assert.AreEqual(type, target.Item!.GetType().Name);
        Assert.AreSame(deck.Body.Paragraphs[paragraph].Items[item], target.Item);
        Assert.AreEqual(new RefRange(start, end), target.Range.Range);
        Assert.AreEqual(text, TextOf(target.Range));
        Assert.AreEqual(canonical, ElementRef.Of(target.Item).ToString());
        Assert.AreEqual(paragraphRef + "@" + Number(start) + ".." + Number(end), target.Range.ToRef().ToString());
        Assert.AreSame(target.Item, ElementRef.Parse(canonical).Resolve(deck.Presentation).Node);

        TextRefTarget byPosition = Resolved(deck.Presentation, paragraphRef + "/run:" + Number(item));
        Assert.AreSame(target.Item, byPosition.Item);
        Assert.AreEqual(target.Range.Range, byPosition.Range.Range);
    }

    [TestMethod]
    public void ItemRefs_BeyondTheItems_AreIndexOutOfRange()
    {
        Deck deck = NewDeck();

        RefError emptyParagraph = Rejected(deck.Presentation, deck.Text + "/para:4/run:0");
        RefError past = Rejected(deck.Presentation, deck.Text + "/para:3/run:5");
        RefError mathPast = Rejected(deck.Presentation, deck.Text + "/para:3/math:2");
        RefError paragraphPast = Rejected(deck.Presentation, deck.Text + "/para:6");

        Assert.AreEqual(RefErrorReason.IndexOutOfRange, emptyParagraph.Reason);
        Assert.AreEqual(deck.Text + "/para:4", emptyParagraph.NearestAncestor.ToString());
        Assert.AreEqual(RefErrorReason.IndexOutOfRange, past.Reason);
        Assert.AreEqual(deck.Text + "/para:3", past.NearestAncestor.ToString());
        Assert.AreEqual(RefErrorReason.IndexOutOfRange, mathPast.Reason);
        Assert.AreEqual(RefErrorReason.IndexOutOfRange, paragraphPast.Reason);
        Assert.AreEqual(deck.Text, paragraphPast.NearestAncestor.ToString());
        StringAssert.Contains(paragraphPast.Message, "The text body has 6 paragraphs; indices are 0 to 5.");
    }

    // ---- Golden ranges ----

    [TestMethod]
    [DataRow("@0..10", "/para:0@0..10", "Q3 results")]
    [DataRow("@3..10", "/para:0@3..10", "results")]
    [DataRow("@10..11", "@10..11", "\n")]
    [DataRow("@3..14", "@3..14", "results\ngo ")]
    [DataRow("@11..20", "/para:1@0..9", "go \uD83D\uDE00\n\uD834\uDD1E!")]
    [DataRow("@11..16", "/para:1@0..5", "go \uD83D\uDE00")]
    [DataRow("@16..17", "/para:1@5..6", "\n")]
    [DataRow("@17..19", "/para:1@6..8", "\uD834\uDD1E")]
    [DataRow("@26..27", "/para:2@5..6", "7")]
    [DataRow("@31..33", "/para:2@10..12", "12")]
    [DataRow("@24..31", "/para:2@3..10", "e 7 of ")]
    [DataRow("@36..37", "/para:3@2..3", "\uFFFC")]
    [DataRow("@34..44", "/para:3@0..10", "E=\uFFFC and \uFFFC\uFFFC")]
    [DataRow("@42..44", "/para:3@8..10", "\uFFFC\uFFFC")]
    [DataRow("@44..46", "@44..46", "\n\n")]
    [DataRow("@45..45", "/para:4@0..0", "")]
    [DataRow("@46..50", "/para:5@0..4", "tail")]
    [DataRow("@44..44", "/para:3@10..10", "")]
    [DataRow("@0..50", "@0..50", BodyText)]
    [DataRow("@20..35", "@20..35", "\nPage 7 of 12\nE")]
    public void BodyRange_HasItsGoldenTextAndCanonicalRef(string written, string canonical, string text)
    {
        Deck deck = NewDeck();

        TextRefTarget target = Resolved(deck.Presentation, deck.Text + written);

        Assert.AreEqual(TextRefKind.Body, target.Kind);
        Assert.AreEqual(text, TextOf(target.Range));
        Assert.AreEqual(text, BodyText.Substring(target.Range.Start, target.Range.Length));
        string reference = target.Range.ToRef().ToString();
        Assert.AreEqual(deck.Text + canonical, reference);

        // The canonical ref resolves to the same range, in whichever form it is written.
        TextRefTarget again = Resolved(deck.Presentation, reference);
        Assert.AreEqual(text, TextOf(again.Range));
        Assert.AreEqual(target.Range.ToRef(), again.Range.ToRef());
    }

    [TestMethod]
    public void RangeInParagraphForm_NamesTheSameTextAsTheBodyForm()
    {
        Deck deck = NewDeck();

        TextRefTarget inParagraph = Resolved(deck.Presentation, deck.Text + "/para:2@5..12");
        TextRefTarget inBody = Resolved(deck.Presentation, deck.Text + "@26..33");

        Assert.AreEqual(TextRefKind.Paragraph, inParagraph.Kind);
        Assert.AreEqual(TextRefKind.Body, inBody.Kind);
        Assert.AreEqual("7 of 12", TextOf(inParagraph.Range));
        Assert.AreEqual("7 of 12", TextOf(inBody.Range));
        Assert.AreEqual(inParagraph.Range.ToRef(), inBody.Range.ToRef());
        Assert.AreEqual(deck.Text + "/para:2@5..12", inBody.Range.ToRef().ToString());
    }

    [TestMethod]
    public void EveryValidBodyRange_RoundTripsThroughTheCanonicalRef()
    {
        Deck deck = NewDeck();
        int checkedRanges = 0;

        for (int start = 0; start <= BodyLength; start++)
        {
            for (int end = start; end <= BodyLength; end++)
            {
                if (Array.IndexOf(s_invalidOffsets, start) >= 0 || Array.IndexOf(s_invalidOffsets, end) >= 0)
                {
                    continue;
                }

                string written = deck.Text + "@" + Number(start) + ".." + Number(end);
                TextRefTarget target = Resolved(deck.Presentation, written);

                // The text is the slice of the golden text; the ref is the paragraph form exactly when one paragraph holds both ends.
                Assert.AreEqual(BodyText.Substring(start, end - start), TextOf(target.Range), written);
                int first = ParagraphOf(start);
                int last = ParagraphOf(end);
                string expected = first == last
                    ? deck.Text + "/para:" + Number(first) + "@" + Number(start - s_paragraphStart[first]) + ".." + Number(end - s_paragraphStart[first])
                    : written;
                ElementRef canonical = target.Range.ToRef();
                Assert.AreEqual(expected, canonical.ToString(), written);

                // Parse, resolve and write again: the same range.
                var parsed = ElementRef.Parse(canonical.ToString());
                Assert.AreEqual(canonical, parsed, written);
                Assert.IsTrue(TextRange.TryResolve(deck.Presentation, parsed, out TextRange? back, out RefError? error), written + ": " + error?.Message);
                Assert.AreEqual(canonical, back.ToRef(), written);
                Assert.AreEqual(BodyText.Substring(start, end - start), TextOf(back), written);
                checkedRanges++;
            }
        }

        // 51 offsets minus the 3 invalid ones, as ordered pairs a <= b: 48 * 49 / 2.
        Assert.AreEqual(1176, checkedRanges);
    }

    // ---- Golden errors ----

    [TestMethod]
    public void RangesThatDoNotFit_AreRejectedWithTheValidLength()
    {
        Deck deck = NewDeck();

        RefError beyond = Rejected(deck.Presentation, deck.Text + "@0..51");
        RefError startBeyond = Rejected(deck.Presentation, deck.Text + "@60..61");
        RefError paragraphBeyond = Rejected(deck.Presentation, deck.Text + "/para:2@0..13");
        RefError emptyParagraph = Rejected(deck.Presentation, deck.Text + "/para:4@0..1");

        Assert.AreEqual(RefErrorReason.IndexOutOfRange, beyond.Reason);
        Assert.AreEqual(50, beyond.ValidLength);
        Assert.AreEqual(deck.Text, beyond.NearestAncestor.ToString());
        Assert.AreEqual(RefErrorReason.IndexOutOfRange, startBeyond.Reason);
        Assert.AreEqual(50, startBeyond.ValidLength);
        Assert.AreEqual(RefErrorReason.IndexOutOfRange, paragraphBeyond.Reason);
        Assert.AreEqual(12, paragraphBeyond.ValidLength);
        Assert.AreEqual(deck.Text + "/para:2", paragraphBeyond.NearestAncestor.ToString());
        Assert.AreEqual(RefErrorReason.IndexOutOfRange, emptyParagraph.Reason);
        Assert.AreEqual(0, emptyParagraph.ValidLength);
    }

    [TestMethod]
    public void RangesInsideAPairOrAField_AreInvalidRanges_WithTheNearestOffsets()
    {
        Deck deck = NewDeck();

        RefError emoji = Rejected(deck.Presentation, deck.Text + "/para:1@4..6");
        RefError clef = Rejected(deck.Presentation, deck.Text + "/para:1@6..7");
        RefError field = Rejected(deck.Presentation, deck.Text + "@31..32");
        RefError bodyEmoji = Rejected(deck.Presentation, deck.Text + "@15..20");
        RefError bodyClef = Rejected(deck.Presentation, deck.Text + "@11..18");

        Assert.AreEqual(RefErrorReason.InvalidRange, emoji.Reason);
        Assert.AreEqual(9, emoji.ValidLength);
        StringAssert.Contains(emoji.Message, "falls inside a surrogate pair; the nearest valid offsets are 3 and 5");
        Assert.AreEqual(RefErrorReason.InvalidRange, clef.Reason);
        StringAssert.Contains(clef.Message, "the nearest valid offsets are 6 and 8");
        Assert.AreEqual(RefErrorReason.InvalidRange, field.Reason);
        Assert.AreEqual(50, field.ValidLength);
        StringAssert.Contains(field.Message, "falls inside a field; the nearest valid offsets are 31 and 33");
        Assert.AreEqual(RefErrorReason.InvalidRange, bodyEmoji.Reason);
        StringAssert.Contains(bodyEmoji.Message, "the nearest valid offsets are 14 and 16");
        Assert.AreEqual(RefErrorReason.InvalidRange, bodyClef.Reason);
        StringAssert.Contains(bodyClef.Message, "the nearest valid offsets are 17 and 19");
    }

    [TestMethod]
    public void RangeErrors_NeverQuoteTheDocumentText()
    {
        Deck deck = NewDeck();
        string[] failing = [deck.Text + "@0..99", deck.Text + "@15..20", deck.Text + "@31..32", deck.Text + "/para:3/run:9", deck.Text + "/para:2/run:0@0..1"];

        foreach (string text in failing)
        {
            string message = Rejected(deck.Presentation, text).Message;
            Assert.DoesNotContain("Page", message, text);
            Assert.DoesNotContain("results", message, text);
            Assert.DoesNotContain("tail", message, text);
        }
    }

    // ---- Other text owners ----

    [TestMethod]
    public void LayoutAndNotesMasterText_ProjectAndRoundTripLikeSlideText()
    {
        Presentation presentation = NewPresentation();
        (_, SlideLayout layout) = AddMasterAndLayout(presentation);
        TextShape onLayout = AddTextShape(layout);
        TextBody layoutBody = onLayout.EnsureTextBody();
        _ = layoutBody.Paragraphs[0].AppendRun("Edit \uD83D\uDE00");
        layoutBody.Paragraphs[0].AppendField(FieldType.SlideNumber).CachedText = "\u2039#\u203A";
        Paragraph second = layoutBody.AddParagraph();
        second.InsertItem(0, MathItem.FromContent(new MathZone()));

        var notesMaster = new NotesMaster(presentation);
        _ = presentation.SetNotesMaster(notesMaster);
        TextShape notes = AddTextShape(notesMaster);
        TextBody notesBody = notes.EnsureTextBody();
        _ = notesBody.Paragraphs[0].AppendRun("Notes");
        _ = notesBody.Paragraphs[0].AppendLineBreak();
        _ = notesBody.Paragraphs[0].AppendRun("end");

        string layoutText = "layout:" + Id(layout.Id) + "/shape:" + Id(onLayout.Id) + "/text";
        string notesText = "notesMaster/shape:" + Id(notes.Id) + "/text";

        // Layout: "Edit " + emoji (7), field "<#>" (3) = 10 units, "\n", math (1): 12 units.
        Assert.AreEqual("Edit \uD83D\uDE00\u2039#\u203A\n\uFFFC", AgentText.GetText(layoutBody));
        Assert.AreSame(layoutBody, Resolved(presentation, layoutText).Body);
        Assert.AreEqual(new RefRange(0, 12), Resolved(presentation, layoutText).Range.Range);
        Assert.AreEqual(layoutText + "/para:0@7..10", Resolved(presentation, layoutText + "@7..10").Range.ToRef().ToString());
        Assert.AreEqual(layoutText + "@10..12", Resolved(presentation, layoutText + "@10..12").Range.ToRef().ToString());
        Assert.AreEqual(layoutText + "/para:1/math:0", ElementRef.Of(second.Items[0]).ToString());
        RefError insideField = Rejected(presentation, layoutText + "@8..10");
        Assert.AreEqual(RefErrorReason.InvalidRange, insideField.Reason);

        // Notes master: "Notes", "\n", "end" = 9 units.
        Assert.AreEqual("Notes\nend", AgentText.GetText(notesBody));
        Assert.AreEqual(new RefRange(0, 9), Resolved(presentation, notesText).Range.Range);
        Assert.AreEqual(notesText + "/para:0@6..9", Resolved(presentation, notesText + "@6..9").Range.ToRef().ToString());
        Assert.AreEqual(notesText + "/para:0/run:1", ElementRef.Of(notesBody.Paragraphs[0].Items[1]).ToString());
    }

    // ---- Determinism ----

    [TestMethod]
    public void Projections_DoNotDependOnTheCurrentCulture()
    {
        Deck deck = NewDeck();
        var hostile = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        hostile.NumberFormat.NegativeSign = "~";
        hostile.NumberFormat.PositiveSign = "#";
        hostile.NumberFormat.NativeDigits = ["\u0660", "\u0661", "\u0662", "\u0663", "\u0664", "\u0665", "\u0666", "\u0667", "\u0668", "\u0669"];
        hostile.DateTimeFormat.DateSeparator = "|";
        CultureInfo original = CultureInfo.CurrentCulture;
        CultureInfo originalUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = hostile;
            CultureInfo.CurrentUICulture = hostile;

            Assert.AreEqual(BodyText, AgentText.GetText(deck.Body));
            Assert.AreEqual(BodyLength, AgentText.GetLength(deck.Body));
            TextRefTarget target = Resolved(deck.Presentation, deck.Text + "@31..33");
            Assert.AreEqual(deck.Text + "/para:2@10..12", target.Range.ToRef().ToString());
            Assert.AreEqual(deck.Text + "/para:3/math:1", ElementRef.Of(deck.Body.Paragraphs[3].Items[3]).ToString());
            Assert.AreEqual("Body @31..33", target.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
            CultureInfo.CurrentUICulture = originalUi;
        }
    }

    [TestMethod]
    public void Projections_NeverChangeTheModel()
    {
        Deck deck = NewDeck();
        long version = deck.Presentation.Version;

        _ = AgentText.GetText(deck.Body);
        _ = Resolved(deck.Presentation, deck.Text + "@3..14").Range.ToRef();
        _ = Resolved(deck.Presentation, deck.Text + "/para:3/math:1");
        _ = Rejected(deck.Presentation, deck.Text + "@0..99");

        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual(BodyText, AgentText.GetText(deck.Body));
    }

    // ---- Plain text ----

    // The plain text of the same deck (spec 11 section 3.7, FR-TXT-321): the math items are empty zones, which have no linear text, and
    // preserved content is left out. Line breaks and paragraph separators are written as the options say.
    private const string PlainBody = "Q3 results\ngo \uD83D\uDE00\n\uD834\uDD1E!\nPage 7 of 12\nE= and \n\ntail";

    [TestMethod]
    public void PlainText_IsTheGolden()
    {
        Deck deck = NewDeck();

        Assert.AreEqual(PlainBody, deck.Body.GetPlainText());
        Assert.AreEqual(PlainBody, deck.Body.GetPlainText(new PlainTextOptions { Math = MathTextMode.None }));
        Assert.AreEqual(
            "Q3 results|go \uD83D\uDE00^\uD834\uDD1E!|Page 7 of 12|E= and ||tail",
            deck.Body.GetPlainText(new PlainTextOptions { ParagraphSeparator = "|", LineBreak = "^" }));
    }

    // FR-TXT-322: two spaces per level, then the bullet or the number and a space. The second numbered paragraph continues the first.
    [TestMethod]
    public void PlainText_WithBullets_IsTheGolden()
    {
        Deck deck = NewDeck();
        Bullet[] bullets =
        [
            new Bullet.Character("-"),
            new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 3),
            new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 3),
            new Bullet.None(),
            new Bullet.None(),
            new Bullet.Character("*"),
        ];
        int[] levels = [0, 1, 1, 0, 0, 2];
        for (int k = 0; k < bullets.Length; k++)
        {
            deck.Body.Paragraphs[k].Properties.Bullet = bullets[k];
            deck.Body.Paragraphs[k].Properties.Level = levels[k];
        }

        Assert.AreEqual(
            "- Q3 results\n  3. go \uD83D\uDE00\n\uD834\uDD1E!\n  4. Page 7 of 12\nE= and \n\n    * tail",
            deck.Body.GetPlainText(new PlainTextOptions { IncludeBullets = true }));
        Assert.AreEqual(PlainBody, deck.Body.GetPlainText());
        Assert.AreEqual(BodyText, AgentText.GetText(deck.Body));
    }
}
