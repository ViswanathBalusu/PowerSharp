// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests;

/// <summary>
/// Tests of the Markdown document skeleton (T30.18.01, FR-WEB-232, FR-WEB-253, SR-WEB-020): the deck heading, the slide headings with
/// their fallback and hidden marker, the blank line between blocks, the removal of trailing white space with the hard-break exception,
/// and the one-line escaped text of a heading. Every expected text is written out in full, not computed by the writer.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-232")]
[Requirement("FR-WEB-253")]
[Requirement("SR-WEB-020")]
public sealed class MarkdownWriterTests
{
    // The feature set of the Default flavor (spec 30 section 6.11): inline HTML and strikethrough.
    private static readonly MarkdownFeatureSet s_default = new(
        Tables: true,
        Strikethrough: true,
        InlineHtml: true,
        HardBreaks: HardBreakStyle.Backslash,
        Math: MathSyntax.None,
        Superscript: SuperscriptSyntax.Html,
        FencedCode: true,
        ImageSize: ImageSizeSyntax.Html);

    // A flavor without inline HTML and without strikethrough, such as Markua.
    private static readonly MarkdownFeatureSet s_plain = s_default with { InlineHtml = false, Strikethrough = false, HardBreaks = HardBreakStyle.TrailingSpaces };

    private static MarkdownWriter NewWriter()
    {
        return new MarkdownWriter(s_default);
    }

    // ------------------------------------------------------------------ headings

    [TestMethod]
    public void DeckTitle_IsAnAtxLevelOneHeading()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteDeckTitle("Quarterly review");

        Assert.AreEqual("# Quarterly review\n", writer.ToText());
    }

    [TestMethod]
    public void SlideHeading_IsAnAtxLevelTwoHeading()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteSlideHeading(3, "Results", hidden: false);

        Assert.AreEqual("## Results\n", writer.ToText());
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("\r\n\t ")]
    [DataRow("\u2028")]
    public void SlideHeading_WithoutTitleText_FallsBackToTheSlideNumber(string? title)
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteSlideHeading(7, title, hidden: false);

        Assert.AreEqual("## Slide 7\n", writer.ToText());
    }

    [TestMethod]
    public void SlideHeading_OfAHiddenSlide_EndsWithHidden()
    {
        MarkdownWriter writer = NewWriter();
        writer.WriteSlideHeading(2, "Backup", hidden: true);
        writer.WriteSlideHeading(4, null, hidden: true);

        Assert.AreEqual("## Backup (hidden)\n\n## Slide 4 (hidden)\n", writer.ToText());
    }

    [TestMethod]
    public void DeckTitle_WithoutText_IsPresentation()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteDeckTitle("  \t ");

        Assert.AreEqual("# Presentation\n", writer.ToText());
    }

    [TestMethod]
    public void Heading_LineBreaksAndControlCharactersBecomeOneSpace()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteDeckTitle("\r\nLine one\r\nline\ttwo\u0085\u2029x \n");

        Assert.AreEqual("# Line one line two x\n", writer.ToText());
    }

    [TestMethod]
    public void Heading_EscapesTheCharactersThatStartInlineSyntax()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteDeckTitle("a*b_c[d]e\\f`g");

        Assert.AreEqual("# a\\*b\\_c\\[d\\]e\\\\f\\`g\n", writer.ToText());
    }

    [TestMethod]
    public void Heading_WhereTheFlavorPassesHtml_WritesAngleBracketAndAmpersandAsEntities()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteDeckTitle("R&D <draft>");

        Assert.AreEqual("# R&amp;D &lt;draft>\n", writer.ToText());
    }

    [TestMethod]
    public void Heading_WhereTheFlavorHasNoHtmlOrStrikethrough_KeepsAngleBracketAmpersandAndTilde()
    {
        var writer = new MarkdownWriter(s_plain);

        writer.WriteDeckTitle("R&D <draft> ~~x~~");

        Assert.AreEqual("# R&D <draft> ~~x~~\n", writer.ToText());
    }

    [TestMethod]
    public void Heading_WhereTheFlavorHasStrikethrough_EscapesTheTilde()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteDeckTitle("a~~b~~");

        Assert.AreEqual("# a\\~\\~b\\~\\~\n", writer.ToText());
    }

    [TestMethod]
    public void Heading_EndingInANumberSign_EscapesIt_ButAMiddleOneStays()
    {
        MarkdownWriter writer = NewWriter();
        writer.WriteDeckTitle("Learning C#");
        writer.WriteSlideHeading(1, "C# and F# basics", hidden: false);

        Assert.AreEqual("# Learning C\\#\n\n## C# and F# basics\n", writer.ToText());
    }

    [TestMethod]
    public void Heading_KeepsNonAsciiTextAndNoBreakSpaces()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteDeckTitle("Übersicht \u00A0日本語 \U0001F600");

        Assert.AreEqual("# Übersicht \u00A0日本語 \U0001F600\n", writer.ToText());
    }

    [TestMethod]
    public void Heading_ReplacesALoneSurrogateAndKeepsAPair()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteDeckTitle("a\uD800b\U0001F600c\uDC00");

        Assert.AreEqual("# a\uFFFDb\U0001F600c\uFFFD\n", writer.ToText());
    }

    [TestMethod]
    public void HasText_IsFalseForNullSpacesAndControlCharacters_AndTrueForAnythingElse()
    {
        Assert.IsFalse(MarkdownWriter.HasText(null));
        Assert.IsFalse(MarkdownWriter.HasText(string.Empty));
        Assert.IsFalse(MarkdownWriter.HasText("  \t\r\n\u2028"));
        Assert.IsTrue(MarkdownWriter.HasText(" a "));
        Assert.IsTrue(MarkdownWriter.HasText("\u00A0"));
    }

    // ------------------------------------------------------------------ block spacing

    [TestMethod]
    public void ToText_WithNothingWritten_IsEmpty()
    {
        Assert.AreEqual(string.Empty, NewWriter().ToText());
    }

    [TestMethod]
    public void Blocks_AreSeparatedByOneBlankLine_AndTheDocumentEndsWithOneLf()
    {
        MarkdownWriter writer = NewWriter();
        writer.WriteDeckTitle("Deck");
        writer.WriteSlideHeading(1, "First", hidden: false);
        writer.WriteBlock("Some text.");
        writer.WriteBlock("- one\n- two");
        writer.WriteSlideHeading(2, "Second", hidden: false);

        Assert.AreEqual("# Deck\n\n## First\n\nSome text.\n\n- one\n- two\n\n## Second\n", writer.ToText());
        Assert.AreEqual(5, writer.BlockCount);
    }

    [TestMethod]
    public void Block_LeadingAndTrailingBlankLinesAreDropped_ButIndentationOfTheFirstLineIsKept()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteBlock("\n  \n    code line\n    more\n\t\n\n");

        Assert.AreEqual("    code line\n    more\n", writer.ToText());
    }

    [TestMethod]
    public void Block_BlankLinesInsideABlockAreKept()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteBlock("- item\n\n    continued");

        Assert.AreEqual("- item\n\n    continued\n", writer.ToText());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("\n\n")]
    [DataRow(" \t\r\n \r")]
    public void Block_WithoutText_IsNotWritten(string block)
    {
        MarkdownWriter writer = NewWriter();
        writer.WriteBlock(block);
        writer.WriteLiteralBlock(block);

        Assert.AreEqual(0, writer.BlockCount);
        Assert.AreEqual(string.Empty, writer.ToText());
    }

    [TestMethod]
    public void Block_LineEndingsAreAlwaysLf()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteBlock("a\r\nb\rc\nd");

        Assert.AreEqual("a\nb\nc\nd\n", writer.ToText());
    }

    // ------------------------------------------------------------------ trailing white space

    [TestMethod]
    public void Block_TrailingSpacesAndTabsAreRemoved()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteBlock("one \t\n \ntwo\t \nthree ");

        Assert.AreEqual("one\n\ntwo\nthree\n", writer.ToText());
    }

    [TestMethod]
    public void Block_AHardBreakKeepsExactlyTwoSpaces()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteBlock("one  \ntwo     \nthree");

        Assert.AreEqual("one  \ntwo  \nthree\n", writer.ToText());
    }

    [TestMethod]
    public void Block_ASingleTrailingSpaceIsNotAHardBreak()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteBlock("one \ntwo");

        Assert.AreEqual("one\ntwo\n", writer.ToText());
    }

    [TestMethod]
    public void Block_TwoSpacesAtTheEndOfTheBlockOrBeforeABlankLineAreNotAHardBreak()
    {
        MarkdownWriter writer = NewWriter();
        writer.WriteBlock("last line  ");
        writer.WriteBlock("para  \n\nnext  ");

        Assert.AreEqual("last line\n\npara\n\nnext\n", writer.ToText());
    }

    [TestMethod]
    public void Block_ALineOfOnlySpacesIsNotAHardBreak()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteBlock("a\n    \nb");

        Assert.AreEqual("a\n\nb\n", writer.ToText());
    }

    [TestMethod]
    public void LiteralBlock_RemovesEveryTrailingSpace_EvenTwo()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteLiteralBlock("```\nint a;  \nint b;\t\n```");

        Assert.AreEqual("```\nint a;\nint b;\n```\n", writer.ToText());
    }

    [TestMethod]
    public void Block_NoBreakSpacesAtTheEndOfALineAreContent()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteBlock("a\u00A0\u00A0\nb\u3000");

        Assert.AreEqual("a\u00A0\u00A0\nb\u3000\n", writer.ToText());
    }

    [TestMethod]
    public void Block_NulAndLoneSurrogatesBecomeTheReplacementCharacter()
    {
        MarkdownWriter writer = NewWriter();

        writer.WriteBlock("a\0b\uD800c\U0001F600d\uDC00");

        Assert.AreEqual("a\uFFFDb\uFFFDc\U0001F600d\uFFFD\n", writer.ToText());
    }

    [TestMethod]
    public void Output_NeverHasCarriageReturnsOrTrailingSpaces_ExceptHardBreaks()
    {
        MarkdownWriter writer = NewWriter();
        writer.WriteDeckTitle(" T \r\n ");
        writer.WriteSlideHeading(1, "x \t", hidden: false);
        writer.WriteBlock("p \r\nq  \r\nr\t\r\n");

        string text = writer.ToText();

        Assert.IsFalse(text.Contains('\r'), "No carriage return.");
        Assert.DoesNotContain("\t", text);
        Assert.AreEqual("# T\n\n## x\n\np\nq  \nr\n", text);
    }

    // ------------------------------------------------------------------ invariants

    [TestMethod]
    public void SlideNumber_IsWrittenInvariantly_InAnyCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            // The tests run with invariant globalization, so the foreign culture is a modified clone of the invariant one.
            var foreign = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            foreign.NumberFormat.NegativeSign = "\u2212";
            CultureInfo.CurrentCulture = foreign;
            MarkdownWriter writer = NewWriter();

            writer.WriteSlideHeading(-5, null, hidden: false);

            Assert.AreEqual("## Slide -5\n", writer.ToText());
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    public void WriteDeck_WritesTheTitleThenEverySlide_AndReportsEachSlide()
    {
        var deck = new MarkdownDeck(
            "Deck",
            [new MarkdownSlide(1, Hidden: false, "One"), new MarkdownSlide(3, Hidden: true, null), new MarkdownSlide(4, Hidden: false, "Four")]);
        var reports = new List<ExportProgress>();
        MarkdownWriter writer = NewWriter();

        writer.WriteDeck(deck, new ListProgress(reports), CancellationToken.None);

        Assert.AreEqual("# Deck\n\n## One\n\n## Slide 3 (hidden)\n\n## Four\n", writer.ToText());
        CollectionAssert.AreEqual(
            new[]
            {
                new ExportProgress(1, 3, "write"),
                new ExportProgress(2, 3, "write"),
                new ExportProgress(3, 3, "write"),
            },
            reports);
    }

    [TestMethod]
    public void WriteDeck_WithACancelledToken_Throws()
    {
        var deck = new MarkdownDeck("Deck", [new MarkdownSlide(1, Hidden: false, "One")]);
        using var source = new CancellationTokenSource();
        source.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => NewWriter().WriteDeck(deck, progress: null, source.Token));
    }

    /// <summary>A progress receiver that records each report on the calling thread.</summary>
    private sealed class ListProgress(List<ExportProgress> reports) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value)
        {
            reports.Add(value);
        }
    }
}
