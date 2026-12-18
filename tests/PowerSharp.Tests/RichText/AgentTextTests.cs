// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>
/// Agent text of paragraphs and bodies and the conversion of offsets (T11.16.01, FR-TXT-320, FR-TXT-323, spec 11 sections 3.2 invariant 5
/// and 6.5).
/// </summary>
/// <remarks>
/// The fixture body has five paragraphs. Paragraph 0 is the runs "Hello " and "world" (11 code units). Paragraph 1 is the run "😀 ok"
/// (5 code units, the emoji is a surrogate pair), a line break and the run "x" (7). Paragraph 2 is a slide-number field cached as "12",
/// a math item (U+FFFC) and the run "end" (6). Paragraph 3 holds one preserved inline item (1), paragraph 4 is empty (0). The four
/// <c>\n</c> that join them make the body 11 + 7 + 6 + 1 + 0 + 4 = 29 code units, and the paragraphs start at body offsets 0, 12, 20,
/// 27 and 29.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-320")]
[Requirement("FR-TXT-323")]
public sealed class AgentTextTests
{
    private const string ExpectedBodyText = "Hello world\n\uD83D\uDE00 ok\nx\n12\uFFFCend\n\uFFFC\n";

    private static readonly int[] s_paragraphStarts = [0, 12, 20, 27, 29];

    private static TextBody NewBody()
    {
        var body = new TextBody();
        Paragraph first = body.Paragraphs[0];
        _ = first.AppendRun("Hello ");
        _ = first.AppendRun("world");
        Paragraph second = body.AddParagraph();
        _ = second.AppendRun("\uD83D\uDE00 ok");
        _ = second.AppendLineBreak();
        _ = second.AppendRun("x");
        Paragraph third = body.AddParagraph();
        third.AppendField(FieldType.SlideNumber).CachedText = "12";
        third.InsertItem(1, MathItem.FromContent(new MathZone()));
        _ = third.AppendRun("end");
        Paragraph fourth = body.AddParagraph();
        fourth.InsertItem(0, new PreservedInline(UnknownPayload()));
        _ = body.AddParagraph();
        return body;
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

    // ---- Text and length ----

    [TestMethod]
    public void GetText_OfEachParagraph_ConcatenatesItems()
    {
        TextBody body = NewBody();

        Assert.AreEqual("Hello world", AgentText.GetText(body.Paragraphs[0]));
        Assert.AreEqual("\uD83D\uDE00 ok\nx", AgentText.GetText(body.Paragraphs[1]));
        Assert.AreEqual("12\uFFFCend", AgentText.GetText(body.Paragraphs[2]));
        Assert.AreEqual("\uFFFC", AgentText.GetText(body.Paragraphs[3]));
        Assert.AreEqual(string.Empty, AgentText.GetText(body.Paragraphs[4]));
    }

    [TestMethod]
    public void GetText_OfBody_JoinsParagraphsWithLineFeed()
    {
        TextBody body = NewBody();

        Assert.AreEqual(ExpectedBodyText, AgentText.GetText(body));
        Assert.AreEqual(29, ExpectedBodyText.Length);
    }

    [TestMethod]
    public void GetLength_MatchesTheTextAndTheItemLengths()
    {
        TextBody body = NewBody();

        int[] expected = [11, 7, 6, 1, 0];
        for (int k = 0; k < expected.Length; k++)
        {
            Assert.AreEqual(expected[k], AgentText.GetLength(body.Paragraphs[k]), "paragraph " + k);
            Assert.AreEqual(expected[k], AgentText.GetText(body.Paragraphs[k]).Length, "text of paragraph " + k);
        }

        Assert.AreEqual(29, AgentText.GetLength(body));
    }

    [TestMethod]
    public void GetText_OfNewBody_IsEmptyAndHasNoSeparator()
    {
        var body = new TextBody();

        Assert.AreEqual(string.Empty, AgentText.GetText(body));
        Assert.AreEqual(0, AgentText.GetLength(body));
    }

    [TestMethod]
    public void GetText_AfterEdits_FollowsTheModel()
    {
        TextBody body = NewBody();
        Paragraph first = body.Paragraphs[0];

        ((Run)first.Items[1]).Text = "there";
        body.RemoveParagraphAt(4);

        Assert.AreEqual("Hello there\n\uD83D\uDE00 ok\nx\n12\uFFFCend\n\uFFFC", AgentText.GetText(body));
        Assert.AreEqual(28, AgentText.GetLength(body));
    }

    [TestMethod]
    public void GetText_OfAFieldWithoutCache_ContributesNothing()
    {
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun("a");
        _ = paragraph.AppendField(FieldType.SlideNumber);
        _ = paragraph.AppendRun("b");

        Assert.AreEqual("ab", AgentText.GetText(paragraph));
        Assert.AreEqual(2, AgentText.GetLength(paragraph));
    }

    // ---- Items ----

    [TestMethod]
    public void GetItemStart_GivesTheOffsetWhereEachItemStarts()
    {
        TextBody body = NewBody();

        // Paragraph 1: run (5), break (1), run (1).
        int[] starts = [0, 5, 6, 7];
        for (int i = 0; i < starts.Length; i++)
        {
            Assert.AreEqual(starts[i], AgentText.GetItemStart(body.Paragraphs[1], i), "item " + i);
        }

        // Paragraph 2: field (2), math (1), run (3).
        Assert.AreEqual(2, AgentText.GetItemStart(body.Paragraphs[2], 1));
        Assert.AreEqual(3, AgentText.GetItemStart(body.Paragraphs[2], 2));
        Assert.AreEqual(0, AgentText.GetItemStart(body.Paragraphs[4], 0));
    }

    [TestMethod]
    public void GetItemStart_WithIndexOutsideTheItems_Throws()
    {
        TextBody body = NewBody();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AgentText.GetItemStart(body.Paragraphs[1], -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AgentText.GetItemStart(body.Paragraphs[1], 4));
    }

    [TestMethod]
    public void TryGetItemOffset_MapsOffsetsOntoItems()
    {
        TextBody body = NewBody();
        Paragraph second = body.Paragraphs[1];

        (int Offset, int Item, int InItem)[] cases =
        [
            (0, 0, 0),
            (2, 0, 2),
            (4, 0, 4),
            (5, 1, 0),
            (6, 2, 0),
            (7, 3, 0),
        ];
        foreach ((int offset, int item, int inItem) in cases)
        {
            Assert.IsTrue(AgentText.TryGetItemOffset(second, offset, out int index, out int itemOffset), "offset " + offset);
            Assert.AreEqual(item, index, "item of offset " + offset);
            Assert.AreEqual(inItem, itemOffset, "item offset of offset " + offset);
        }

        Assert.IsFalse(AgentText.TryGetItemOffset(second, 8, out int beyondItem, out int beyondOffset));
        Assert.AreEqual(0, beyondItem);
        Assert.AreEqual(0, beyondOffset);
        Assert.IsFalse(AgentText.TryGetItemOffset(second, -1, out _, out _));
    }

    [TestMethod]
    public void TryGetItemOffset_InsideAFieldAndAfterMath_MapsToTheItem()
    {
        TextBody body = NewBody();
        Paragraph third = body.Paragraphs[2];

        Assert.IsTrue(AgentText.TryGetItemOffset(third, 1, out int fieldItem, out int fieldOffset));
        Assert.AreEqual(0, fieldItem);
        Assert.AreEqual(1, fieldOffset);
        Assert.IsTrue(AgentText.TryGetItemOffset(third, 2, out int mathItem, out int mathOffset));
        Assert.AreEqual(1, mathItem);
        Assert.AreEqual(0, mathOffset);
        Assert.IsTrue(AgentText.TryGetItemOffset(third, 4, out int runItem, out int runOffset));
        Assert.AreEqual(2, runItem);
        Assert.AreEqual(1, runOffset);
    }

    [TestMethod]
    public void TryGetItemOffset_SkipsItemsWithoutText()
    {
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun(string.Empty);
        _ = paragraph.AppendRun("ab");
        _ = paragraph.AppendField(FieldType.SlideNumber);
        _ = paragraph.AppendRun("c");

        Assert.IsTrue(AgentText.TryGetItemOffset(paragraph, 0, out int first, out int firstOffset));
        Assert.AreEqual(1, first);
        Assert.AreEqual(0, firstOffset);

        // The field has no cached text, so offset 2 is the start of the run after it.
        Assert.IsTrue(AgentText.TryGetItemOffset(paragraph, 2, out int third, out int thirdOffset));
        Assert.AreEqual(3, third);
        Assert.AreEqual(0, thirdOffset);

        Assert.IsTrue(AgentText.TryGetItemOffset(paragraph, 3, out int end, out int endOffset));
        Assert.AreEqual(4, end);
        Assert.AreEqual(0, endOffset);
    }

    [TestMethod]
    public void TryGetItemOffset_InAnEmptyParagraph_OnlyOffsetZeroFits()
    {
        TextBody body = NewBody();

        Assert.IsTrue(AgentText.TryGetItemOffset(body.Paragraphs[4], 0, out int index, out int offset));
        Assert.AreEqual(0, index);
        Assert.AreEqual(0, offset);
        Assert.IsFalse(AgentText.TryGetItemOffset(body.Paragraphs[4], 1, out _, out _));
    }

    // ---- Body offsets ----

    [TestMethod]
    public void GetParagraphStart_AddsOneSeparatorPerParagraph()
    {
        TextBody body = NewBody();

        for (int k = 0; k < s_paragraphStarts.Length; k++)
        {
            Assert.AreEqual(s_paragraphStarts[k], AgentText.GetParagraphStart(body, k), "paragraph " + k);
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AgentText.GetParagraphStart(body, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AgentText.GetParagraphStart(body, 5));
    }

    [TestMethod]
    public void ToBodyOffset_AddsTheParagraphStart()
    {
        TextBody body = NewBody();

        Assert.AreEqual(0, AgentText.ToBodyOffset(body, 0, 0));
        Assert.AreEqual(11, AgentText.ToBodyOffset(body, 0, 11));
        Assert.AreEqual(12, AgentText.ToBodyOffset(body, 1, 0));
        Assert.AreEqual(19, AgentText.ToBodyOffset(body, 1, 7));
        Assert.AreEqual(23, AgentText.ToBodyOffset(body, 2, 3));
        Assert.AreEqual(28, AgentText.ToBodyOffset(body, 3, 1));
        Assert.AreEqual(29, AgentText.ToBodyOffset(body, 4, 0));
    }

    [TestMethod]
    public void ToBodyOffset_WithOffsetOutsideTheParagraph_Throws()
    {
        TextBody body = NewBody();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AgentText.ToBodyOffset(body, 0, 12));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AgentText.ToBodyOffset(body, 0, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AgentText.ToBodyOffset(body, 4, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AgentText.ToBodyOffset(body, 5, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AgentText.ToBodyOffset(body, -1, 0));
    }

    [TestMethod]
    public void TryGetParagraphOffset_MapsEveryEdgeAndInteriorOffset()
    {
        TextBody body = NewBody();

        // The end of a paragraph belongs to it; the offset after the line feed starts the next one.
        (int Body, int Paragraph, int Offset)[] cases =
        [
            (0, 0, 0),
            (5, 0, 5),
            (11, 0, 11),
            (12, 1, 0),
            (14, 1, 2),
            (19, 1, 7),
            (20, 2, 0),
            (26, 2, 6),
            (27, 3, 0),
            (28, 3, 1),
            (29, 4, 0),
        ];
        foreach ((int bodyOffset, int paragraph, int offset) in cases)
        {
            Assert.IsTrue(AgentText.TryGetParagraphOffset(body, bodyOffset, out int index, out int paragraphOffset), "offset " + bodyOffset);
            Assert.AreEqual(paragraph, index, "paragraph of offset " + bodyOffset);
            Assert.AreEqual(offset, paragraphOffset, "paragraph offset of offset " + bodyOffset);
        }
    }

    [TestMethod]
    public void TryGetParagraphOffset_OutsideTheText_ReturnsFalse()
    {
        TextBody body = NewBody();

        Assert.IsFalse(AgentText.TryGetParagraphOffset(body, 30, out int index, out int offset));
        Assert.AreEqual(0, index);
        Assert.AreEqual(0, offset);
        Assert.IsFalse(AgentText.TryGetParagraphOffset(body, -1, out _, out _));
        Assert.IsFalse(AgentText.TryGetParagraphOffset(body, int.MaxValue, out _, out _));
        Assert.IsFalse(AgentText.TryGetParagraphOffset(body, int.MinValue, out _, out _));
    }

    [TestMethod]
    public void BodyAndParagraphOffsets_RoundTripForEveryOffset()
    {
        TextBody body = NewBody();

        for (int offset = 0; offset <= 29; offset++)
        {
            Assert.IsTrue(AgentText.TryGetParagraphOffset(body, offset, out int paragraph, out int inParagraph), "offset " + offset);
            Assert.AreEqual(offset, AgentText.ToBodyOffset(body, paragraph, inParagraph), "round trip of " + offset);
            Assert.AreEqual(offset, s_paragraphStarts[paragraph] + inParagraph, "table of " + offset);
        }
    }

    [TestMethod]
    public void BodyOffsets_IndexTheBodyText()
    {
        TextBody body = NewBody();
        string text = AgentText.GetText(body);

        // The code unit that a paragraph offset names is the same one that the body offset names.
        for (int k = 0; k < body.Paragraphs.Count; k++)
        {
            string paragraphText = AgentText.GetText(body.Paragraphs[k]);
            for (int i = 0; i < paragraphText.Length; i++)
            {
                Assert.AreEqual(paragraphText[i], text[AgentText.ToBodyOffset(body, k, i)], "paragraph " + k + " offset " + i);
            }
        }
    }

    // ---- Boundaries ----

    [TestMethod]
    public void IsBoundary_OfAParagraph_RejectsSurrogatePairsAndFields()
    {
        TextBody body = NewBody();
        Paragraph second = body.Paragraphs[1];
        Paragraph third = body.Paragraphs[2];

        // "😀 ok" + break + "x": offset 1 is between the two halves of the emoji.
        bool[] second0To8 = [true, false, true, true, true, true, true, true, false];
        for (int offset = 0; offset < second0To8.Length; offset++)
        {
            Assert.AreEqual(second0To8[offset], AgentText.IsBoundary(second, offset), "paragraph 1 offset " + offset);
        }

        // Field "12", math, "end": offset 1 is inside the field, the others are on item edges or inside the run "end" (any offset of
        // a run without surrogates).
        bool[] third0To7 = [true, false, true, true, true, true, true, false];
        for (int offset = 0; offset < third0To7.Length; offset++)
        {
            Assert.AreEqual(third0To7[offset], AgentText.IsBoundary(third, offset), "paragraph 2 offset " + offset);
        }

        Assert.IsFalse(AgentText.IsBoundary(second, -1));
        Assert.IsTrue(AgentText.IsBoundary(body.Paragraphs[4], 0));
        Assert.IsFalse(AgentText.IsBoundary(body.Paragraphs[4], 1));
    }

    [TestMethod]
    public void IsBoundary_OfABody_UsesBodyOffsets()
    {
        TextBody body = NewBody();

        // Body offset 13 is paragraph 1 offset 1, inside the emoji; 21 is paragraph 2 offset 1, inside the field.
        int[] invalid = [13, 21, 30, -1];
        for (int offset = -1; offset <= 30; offset++)
        {
            bool expected = Array.IndexOf(invalid, offset) < 0;
            Assert.AreEqual(expected, AgentText.IsBoundary(body, offset), "body offset " + offset);
        }
    }

    [TestMethod]
    public void IsBoundary_AtTheLineFeedBetweenParagraphs_IsValidOnBothSides()
    {
        TextBody body = NewBody();

        Assert.IsTrue(AgentText.IsBoundary(body, 11));
        Assert.IsTrue(AgentText.IsBoundary(body, 12));
        Assert.IsTrue(AgentText.IsBoundary(body, 28));
        Assert.IsTrue(AgentText.IsBoundary(body, 29));
    }

    [TestMethod]
    public void IsBoundary_BetweenAnUnpairedHighAndLowSurrogateOfDifferentRuns_IsValid()
    {
        // A pair split across two runs is not a pair of the model (runs never hold unpaired surrogates), so the edge is not interior.
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun("a");
        _ = paragraph.AppendRun("b");

        Assert.IsTrue(AgentText.IsBoundary(paragraph, 1));
    }

    // ---- Culture and platform (FR-TXT-323) ----

    [TestMethod]
    public void Text_DoesNotDependOnTheCurrentCulture()
    {
        TextBody body = NewBody();
        body.Paragraphs[0].AppendField(FieldType.SlideNumber).CachedText = "\u0661\u0662";

        // The test host runs in invariant-globalization mode, so a culture with other separators, signs and digits is built by hand.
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

            Assert.AreEqual("Hello world\u0661\u0662\n\uD83D\uDE00 ok\nx\n12\uFFFCend\n\uFFFC\n", AgentText.GetText(body));
            Assert.AreEqual(31, AgentText.GetLength(body));
            Assert.AreEqual(22, AgentText.GetParagraphStart(body, 2));
            Assert.IsTrue(AgentText.TryGetParagraphOffset(body, 31, out int paragraph, out int offset));
            Assert.AreEqual(4, paragraph);
            Assert.AreEqual(0, offset);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
            CultureInfo.CurrentUICulture = originalUi;
        }
    }
    // ---- Arguments ----

    [TestMethod]
    public void Methods_WithNullArguments_Throw()
    {
        TextBody body = NewBody();
        Paragraph paragraph = body.Paragraphs[0];

        Assert.ThrowsExactly<ArgumentNullException>(() => AgentText.GetLength((Paragraph)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => AgentText.GetLength((TextBody)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => AgentText.GetText((Paragraph)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => AgentText.GetText((TextBody)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => AgentText.GetItemStart(null!, 0));
        Assert.ThrowsExactly<ArgumentNullException>(() => AgentText.GetParagraphStart(null!, 0));
        Assert.ThrowsExactly<ArgumentNullException>(() => AgentText.ToBodyOffset(null!, 0, 0));
        Assert.ThrowsExactly<ArgumentNullException>(() => AgentText.TryGetParagraphOffset(null!, 0, out _, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => AgentText.TryGetItemOffset(null!, 0, out _, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => AgentText.IsBoundary((Paragraph)null!, 0));
        Assert.ThrowsExactly<ArgumentNullException>(() => AgentText.IsBoundary((TextBody)null!, 0));
        Assert.AreEqual(11, AgentText.GetLength(paragraph));
    }
}
