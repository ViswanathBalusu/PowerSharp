// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests;

/// <summary>
/// Tests of the Markdown paragraphs, hard breaks, subtitles and nested lists (T30.18.02, FR-WEB-236, FR-WEB-252, SR-WEB-020,
/// SR-WEB-021, spec 30 section 6.3). Every expected text is written out in full, not computed by the writer.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-236")]
[Requirement("FR-WEB-252")]
[Requirement("SR-WEB-020")]
[Requirement("SR-WEB-021")]
public sealed class MarkdownBlockWriterTests
{
    // The feature set of the Default flavor (spec 30 section 6.11): the hard break is a backslash.
    private static readonly MarkdownFeatureSet s_default = new(
        Tables: true,
        Strikethrough: true,
        InlineHtml: true,
        HardBreaks: HardBreakStyle.Backslash,
        Math: MathSyntax.None,
        Superscript: SuperscriptSyntax.Html,
        FencedCode: true,
        ImageSize: ImageSizeSyntax.Html);

    private static readonly MarkdownFeatureSet s_spaces = s_default with { HardBreaks = HardBreakStyle.TrailingSpaces };
    private static readonly MarkdownFeatureSet s_html = s_default with { HardBreaks = HardBreakStyle.HtmlBreak };

    private static MarkdownParagraph Text(params string[] lines)
    {
        return new MarkdownParagraph(lines);
    }

    private static MarkdownParagraph Bullet(int level, string text)
    {
        return new MarkdownParagraph([text], MarkdownListKind.Bulleted, level);
    }

    private static MarkdownParagraph Number(int level, string text, int start = 1, string scheme = "arabicPeriod")
    {
        return new MarkdownParagraph([text], MarkdownListKind.Numbered, level, start, scheme);
    }

    private static MarkdownTextShape Shape(params MarkdownParagraph[] paragraphs)
    {
        return new MarkdownTextShape(paragraphs);
    }

    private static string Write(MarkdownFeatureSet features, params MarkdownTextShape[] shapes)
    {
        var writer = new MarkdownWriter(features);
        new MarkdownBlockWriter(writer, features).WriteShapes(shapes);
        return writer.ToText();
    }

    private static string Write(params MarkdownTextShape[] shapes)
    {
        return Write(s_default, shapes);
    }

    // ------------------------------------------------------------------ paragraphs

    [TestMethod]
    public void Paragraphs_AreSeparatedByOneBlankLine()
    {
        string markdown = Write(Shape(Text("First paragraph"), Text("Second paragraph"), Text("Third")));

        Assert.AreEqual("First paragraph\n\nSecond paragraph\n\nThird\n", markdown);
    }

    [TestMethod]
    public void Paragraphs_OfSeveralShapes_FollowTheOrderOfTheShapes()
    {
        string markdown = Write(Shape(Text("a"), Text("b")), Shape(Text("c")), Shape(Text("d")));

        Assert.AreEqual("a\n\nb\n\nc\n\nd\n", markdown);
    }

    [TestMethod]
    public void Paragraph_WithoutText_IsNotWritten()
    {
        string markdown = Write(Shape(Text("a"), Text(), Text(string.Empty), Text("  ", "\t"), Text("b")));

        Assert.AreEqual("a\n\nb\n", markdown);
    }

    [TestMethod]
    public void Shape_WithoutParagraphs_WritesNothing()
    {
        Assert.AreEqual(string.Empty, Write(Shape(), Shape(Text())));
    }

    [TestMethod]
    public void Paragraph_TextIsOneLineAndEscapedByTheWriter()
    {
        string markdown = Write(Shape(Text("  2 * 3 = 6\tand a_b  ")));

        Assert.AreEqual("2 \\* 3 = 6 and a\\_b\n", markdown);
    }

    // ------------------------------------------------------------------ hard breaks

    [TestMethod]
    public void HardBreak_InTheDefaultFlavor_IsABackslash()
    {
        string markdown = Write(Shape(Text("line one", "line two", "line three")));

        Assert.AreEqual("line one\\\nline two\\\nline three\n", markdown);
    }

    [TestMethod]
    public void HardBreak_WithTrailingSpaces_KeepsExactlyTwoSpaces()
    {
        string markdown = Write(s_spaces, Shape(Text("line one", "line two"), Text("next")));

        Assert.AreEqual("line one  \nline two\n\nnext\n", markdown);
    }

    [TestMethod]
    public void HardBreak_WithHtmlBreak_EndsTheLineWithBr()
    {
        string markdown = Write(s_html, Shape(Text("line one", "line two")));

        Assert.AreEqual("line one<br>\nline two\n", markdown);
    }

    [TestMethod]
    public void HardBreak_AfterATextThatEndsInABackslash_IsStillABreak()
    {
        string markdown = Write(Shape(Text("C:\\", "next")));

        // The backslash of the text is escaped (two), the third one is the break.
        Assert.AreEqual("C:\\\\\\\nnext\n", markdown);
    }

    [TestMethod]
    public void HardBreak_WithoutTextAround_IsNotWritten()
    {
        string markdown = Write(s_spaces, Shape(Text(string.Empty, "a", " ", string.Empty, "b", string.Empty)));

        Assert.AreEqual("a  \nb\n", markdown);
    }

    [TestMethod]
    public void HardBreak_WithTrailingSpaces_NeverLeavesSpacesAtTheEndOfTheBlock()
    {
        string markdown = Write(s_spaces, Shape(Text("a", "b", "c")));

        Assert.AreEqual("a  \nb  \nc\n", markdown);
        Assert.IsFalse(markdown.EndsWith(" \n", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ subtitles

    [TestMethod]
    public void Subtitle_IsALevelThreeHeading()
    {
        string markdown = Write(new MarkdownTextShape([Text("The year in numbers")], IsSubtitle: true));

        Assert.AreEqual("### The year in numbers\n", markdown);
    }

    [TestMethod]
    public void Subtitle_WithSeveralParagraphsAndBreaks_IsOneHeadingLine()
    {
        string markdown = Write(new MarkdownTextShape([Text("Part one", "of two"), Text(string.Empty), Text("and more")], IsSubtitle: true));

        Assert.AreEqual("### Part one of two and more\n", markdown);
    }

    [TestMethod]
    public void Subtitle_WithoutText_IsNotWritten()
    {
        string markdown = Write(new MarkdownTextShape([Text(" "), Text()], IsSubtitle: true), Shape(Text("body")));

        Assert.AreEqual("body\n", markdown);
    }

    [TestMethod]
    public void Subtitle_TextIsEscapedLikeAHeading()
    {
        string markdown = Write(new MarkdownTextShape([Text("a*b #")], IsSubtitle: true));

        Assert.AreEqual("### a\\*b \\#\n", markdown);
    }

    [TestMethod]
    public void Subtitle_StaysWhereTheReadingOrderPutsIt()
    {
        string markdown = Write(
            Shape(Text("before")),
            new MarkdownTextShape([Text("Subtitle")], IsSubtitle: true),
            Shape(Text("after")));

        Assert.AreEqual("before\n\n### Subtitle\n\nafter\n", markdown);
    }

    // ------------------------------------------------------------------ lists

    [TestMethod]
    public void BulletedList_IsOneBlockOfDashItems()
    {
        string markdown = Write(Shape(Bullet(0, "one"), Bullet(0, "two"), Bullet(0, "three")));

        Assert.AreEqual("- one\n- two\n- three\n", markdown);
    }

    [TestMethod]
    public void NumberedList_CountsUpFromItsFirstStartNumber()
    {
        string markdown = Write(Shape(Number(0, "a"), Number(0, "b"), Number(0, "c")));

        Assert.AreEqual("1. a\n2. b\n3. c\n", markdown);
    }

    [TestMethod]
    public void NumberedList_KeepsTheStartNumber()
    {
        string markdown = Write(Shape(Number(0, "a", start: 5), Number(0, "b", start: 5), Number(0, "c", start: 5)));

        Assert.AreEqual("5. a\n6. b\n7. c\n", markdown);
    }

    [TestMethod]
    public void NumberedList_WithAStartNumberOfZero_StartsAtZero()
    {
        string markdown = Write(Shape(Number(0, "a", start: 0), Number(0, "b", start: 0)));

        Assert.AreEqual("0. a\n1. b\n", markdown);
    }

    [TestMethod]
    public void NestedList_IsIndentedByFourSpacesForEachLevel()
    {
        string markdown = Write(Shape(
            Bullet(0, "a"),
            Bullet(1, "a.1"),
            Bullet(2, "a.1.1"),
            Bullet(1, "a.2"),
            Bullet(0, "b")));

        Assert.AreEqual("- a\n    - a.1\n        - a.1.1\n    - a.2\n- b\n", markdown);
    }

    [TestMethod]
    public void NestedList_ThatSkipsALevel_IsIndentedByOneStep()
    {
        string markdown = Write(Shape(Bullet(0, "a"), Bullet(2, "deep"), Bullet(2, "deeper"), Bullet(0, "b")));

        Assert.AreEqual("- a\n    - deep\n    - deeper\n- b\n", markdown);
    }

    [TestMethod]
    public void NestedList_ThatStartsBelowLevelZero_StartsAtTheMargin()
    {
        string markdown = Write(Shape(Bullet(1, "x"), Bullet(2, "y"), Bullet(1, "z")));

        Assert.AreEqual("- x\n    - y\n- z\n", markdown);
    }

    [TestMethod]
    public void NestedNumberedList_RestartsAtItsOwnStartNumberEachTimeItOpens()
    {
        string markdown = Write(Shape(
            Number(0, "a"),
            Number(1, "a.1", start: 3),
            Number(1, "a.2", start: 3),
            Number(0, "b"),
            Number(1, "b.1", start: 3)));

        Assert.AreEqual("1. a\n    3. a.1\n    4. a.2\n2. b\n    3. b.1\n", markdown);
    }

    [TestMethod]
    public void NestedList_MixesBulletedAndNumberedLevels()
    {
        string markdown = Write(Shape(Number(0, "step"), Bullet(1, "detail"), Number(2, "sub", start: 2), Number(0, "next")));

        Assert.AreEqual("1. step\n    - detail\n        2. sub\n2. next\n", markdown);
    }

    [TestMethod]
    public void List_ChangingKindAtTheTopLevel_StartsANewBlock()
    {
        string markdown = Write(Shape(Bullet(0, "a"), Bullet(0, "b"), Number(0, "c"), Number(0, "d")));

        Assert.AreEqual("- a\n- b\n\n1. c\n2. d\n", markdown);
    }

    [TestMethod]
    public void List_ChangingKindInsideAnItem_StartsAListInTheSameItem()
    {
        string markdown = Write(Shape(Bullet(0, "a"), Bullet(1, "x"), Number(1, "y"), Number(1, "z")));

        Assert.AreEqual("- a\n    - x\n    1. y\n    2. z\n", markdown);
    }

    [TestMethod]
    public void NumberedList_ChangingTheSchemeAtOneLevel_StartsANewList()
    {
        string markdown = Write(Shape(
            Number(0, "a", scheme: "arabicPeriod"),
            Number(0, "b", scheme: "arabicPeriod"),
            Number(0, "c", scheme: "alphaLcPeriod"),
            Number(0, "d", scheme: "alphaLcPeriod")));

        Assert.AreEqual("1. a\n2. b\n\n1. c\n2. d\n", markdown);
    }

    [TestMethod]
    public void BulletedList_IgnoresTheNumberingScheme()
    {
        string markdown = Write(Shape(
            new MarkdownParagraph(["a"], MarkdownListKind.Bulleted, 0, 1, "x"),
            new MarkdownParagraph(["b"], MarkdownListKind.Bulleted, 0, 1, "y")));

        Assert.AreEqual("- a\n- b\n", markdown);
    }

    [TestMethod]
    public void List_AfterAParagraph_HasABlankLineBefore_AndAfterItToo()
    {
        string markdown = Write(Shape(Text("Intro"), Bullet(0, "one"), Bullet(0, "two"), Text("Outro")));

        Assert.AreEqual("Intro\n\n- one\n- two\n\nOutro\n", markdown);
    }

    [TestMethod]
    public void List_DoesNotContinueInTheNextShape()
    {
        string markdown = Write(Shape(Number(0, "a"), Number(0, "b")), Shape(Number(0, "c")));

        Assert.AreEqual("1. a\n2. b\n\n1. c\n", markdown);
    }

    [TestMethod]
    public void ParagraphWithoutText_InsideAList_DoesNotCloseIt()
    {
        string markdown = Write(Shape(Bullet(0, "a"), Text(), new MarkdownParagraph(["  "], MarkdownListKind.Bulleted, 1), Bullet(0, "b")));

        Assert.AreEqual("- a\n- b\n", markdown);
    }

    [TestMethod]
    public void ListItem_WithHardBreaks_IndentsItsContinuationLinesByFourMore()
    {
        var item = new MarkdownParagraph(["first", "second"], MarkdownListKind.Bulleted, 0);
        var nested = new MarkdownParagraph(["inner one", "inner two"], MarkdownListKind.Numbered, 1, 4, "arabicPeriod");

        string markdown = Write(Shape(item, nested, Bullet(0, "last")));

        Assert.AreEqual("- first\\\n    second\n    4. inner one\\\n        inner two\n- last\n", markdown);
    }

    [TestMethod]
    public void ListItem_WithHardBreaksAndTrailingSpaces_KeepsTwoSpaces()
    {
        var item = new MarkdownParagraph(["first", "second", "third"], MarkdownListKind.Bulleted, 0);

        string markdown = Write(s_spaces, Shape(item, Bullet(0, "next")));

        Assert.AreEqual("- first  \n    second  \n    third\n- next\n", markdown);
    }

    [TestMethod]
    public void ListItem_TextIsEscaped()
    {
        string markdown = Write(Shape(Bullet(0, "[x] <b> & *bold*")));

        Assert.AreEqual("- \\[x\\] &lt;b> &amp; \\*bold\\*\n", markdown);
    }

    [TestMethod]
    public void ListLevel_OutsideTheRange_IsMovedIntoIt()
    {
        string markdown = Write(Shape(Bullet(-3, "a"), Bullet(99, "b")));

        Assert.AreEqual("- a\n    - b\n", markdown);
    }

    // ------------------------------------------------------------------ whole documents

    [TestMethod]
    public void Document_WritesTheTextOfEachSlideAfterItsHeading()
    {
        var deck = new MarkdownDeck(
            "Deck",
            [
                new MarkdownSlide(1, Hidden: false, "One", [Shape(Text("body")), Shape(Bullet(0, "x"), Bullet(1, "y"))]),
                new MarkdownSlide(2, Hidden: false, null),
                new MarkdownSlide(3, Hidden: true, "Three", [new MarkdownTextShape([Text("sub")], IsSubtitle: true), Shape(Text("a", "b"))]),
            ]);
        var writer = new MarkdownWriter(s_default);

        writer.WriteDeck(deck, progress: null, CancellationToken.None);

        Assert.AreEqual(
            "# Deck\n\n## One\n\nbody\n\n- x\n    - y\n\n## Slide 2\n\n## Three (hidden)\n\n### sub\n\na\\\nb\n",
            writer.ToText());
    }

    [TestMethod]
    public void Export_WithTextShapes_IsDeterministicAndFreeOfTrailingWhitespace()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(2);
        Func<Slide, IReadOnlyList<MarkdownTextShape>?> bodyOf = slide => slide.Number == 1
            ? [Shape(Text("one", "two"), Number(0, "a", start: 2), Number(0, "b", start: 2))]
            : [new MarkdownTextShape([Text("Sub")], IsSubtitle: true), Shape(Bullet(0, "x"))];

        string first = MarkdownExport.Render(presentation, new MarkdownExportOptions(), titleOf: null, CancellationToken.None, out MarkdownDeck _, bodyOf);
        string second = MarkdownExport.Render(presentation, new MarkdownExportOptions(), titleOf: null, CancellationToken.None, out MarkdownDeck _, bodyOf);

        Assert.AreEqual(
            "# Presentation\n\n## Slide 1\n\none\\\ntwo\n\n2. a\n3. b\n\n## Slide 2\n\n### Sub\n\n- x\n",
            first);
        Assert.AreEqual(first, second);
        foreach (string line in first.Split('\n'))
        {
            Assert.AreEqual(line.TrimEnd(' '), line);
        }
    }
}
