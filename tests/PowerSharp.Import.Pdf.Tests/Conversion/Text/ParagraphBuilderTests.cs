// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Text;

/// <summary>Paragraphs of blocks (spec 31 section 6.5 step 5). Lines are 10 points high in a pitch of 12, and a letter is 5 points wide.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ParagraphBuilderTests
{
    // 41 letters and spaces; the lines end within a word of each other.
    private const string Full = "nine words are in this one line of a text";

    [TestMethod]
    [Requirement("FR-IMP-314")]
    public void LinesThatFillTheBlock_AreOneParagraph()
    {
        using TextPage page = new TextPage().Lines(50, 100, 10, 12, Full, "which goes on in the next line of the te", "and ends here");

        TextParagraph paragraph = Single(page);

        Assert.AreEqual(3, paragraph.Lines.Count);
        Assert.AreEqual(TextAlignment.Left, paragraph.Alignment);
        Assert.AreEqual(12, paragraph.LineSpacing!.Value, 0.001);
        Assert.AreEqual((0.0, 0.0), (paragraph.Margin, paragraph.Indent));
    }

    [TestMethod]
    [Requirement("FR-IMP-314")]
    [DataRow(15.0, 1, DisplayName = "1.25 times the pitch is the same paragraph")]
    [DataRow(16.0, 2, DisplayName = "1.33 times is another one")]
    public void AWiderPitch_StartsAParagraph(double pitch, int expected)
    {
        using TextPage page = new TextPage().Lines(50, 100, 10, 12, Full, Full, Full).Lines(50, 124 + pitch, 10, 12, Full, Full);

        Assert.AreEqual(expected, page.Blocks().Single().Paragraphs.Count);
    }

    [TestMethod]
    [Requirement("FR-IMP-314")]
    [DataRow(11.0, 1)]
    [DataRow(12.0, 2)]
    public void AnotherSize_StartsAParagraph(double size, int expected)
    {
        using TextPage page = new TextPage().Text(50, 100, size, Full).Text(50, 112, 10, Full + " and more");

        Assert.AreEqual(expected, page.Blocks().Single().Paragraphs.Count);
    }

    [TestMethod]
    [Requirement("FR-IMP-314")]
    [DataRow("this line is short and it ends.", 2, DisplayName = "a sentence that ends in a short line")]
    [DataRow("this line is short and it ends", 1, DisplayName = "no end of a sentence")]
    [DataRow("this line is longer, and here it ends.", 1, DisplayName = "a line that is not short")]
    public void AShortLineThatEndsASentence_EndsTheParagraph(string first, int expected)
    {
        // The next word is so long that it would not have fitted.
        using TextPage page = new TextPage().Lines(50, 100, 10, 12, first, "Incomprehensibilities are a very long word");

        Assert.AreEqual(expected, page.Blocks().Single().Paragraphs.Count);
    }

    [TestMethod]
    [Requirement("FR-IMP-318")]
    [DataRow("the next word would fit", "so it is", 2)]
    [DataRow("the next word would not fit", "characteristically", 1)]
    [DataRow("the word is divided on pur-", "pose", 1)]
    public void ALineWithRoomForTheNextWord_EndsTheParagraph(string first, string second, int expected)
    {
        using TextPage page = new TextPage().Lines(50, 100, 10, 12, Full, first, second);

        Assert.AreEqual(expected, page.Blocks().Single().Paragraphs.Count);
    }

    [TestMethod]
    [Requirement("FR-IMP-314")]
    public void AnotherAlignment_StartsAParagraph()
    {
        // Two lines from the left, then two that end at the right.
        using TextPage page = new TextPage().Lines(50, 100, 10, 12, Full, Full).Text(70, 124, 10, "incomprehensibilities to the right").Text(95, 136, 10, "incomprehensibilities at right");

        TextBlock block = page.Blocks().Single();

        Assert.AreEqual(2, block.Paragraphs.Count);
        Assert.AreEqual(2, block.Paragraphs[0].Lines.Count);
    }

    [TestMethod]
    [Requirement("FR-IMP-314")]
    [DataRow(0.0, TextAlignment.Left)]
    [DataRow(0.5, TextAlignment.Center)]
    [DataRow(1.0, TextAlignment.Right)]
    public void Alignment_IsThatOfTheEdges(double share, TextAlignment expected)
    {
        using var page = new TextPage();
        string[] lines = ["incomprehensibilities of a text", "characteristically in a line", "incomprehensibilities at the end"];
        for (int i = 0; i < lines.Length; i++)
        {
            _ = page.Text(100 + (share * (200 - GetWidth(lines[i]))), 100 + (12 * i), 10, lines[i]);
        }

        Assert.AreEqual(expected, Single(page).Alignment);
    }

    [TestMethod]
    [Requirement("FR-IMP-314")]
    public void LinesWithTheSameEdges_AreJustified()
    {
        // Word spacing (Tw) does not work on codes of two bytes, so the words are moved.
        using TextPage page = new TextPage()
            .Adjusted(50, 100, 10, "these[-250] words[-250] are[-250] spread[-250] out")
            .Adjusted(50, 112, 10, "so[-250] that[-250] both[-250] ends[-250] are[-250] even")
            .Text(50, 124, 10, "but not the last");

        double[] ends = [.. page.BuildLines().Select(static line => line.End)];
        Assert.AreEqual(ends[0], ends[1], 1, "The lines of the test must end at the same place.");
        Assert.AreEqual(TextAlignment.Justify, Single(page).Alignment);
    }

    [TestMethod]
    [Requirement("FR-IMP-314")]
    [DataRow(20.0, 0.0, DisplayName = "first line")]
    [DataRow(0.0, 15.0, DisplayName = "hanging")]
    public void Indents_AreMeasured(double first, double rest)
    {
        using TextPage page = new TextPage().Text(50 + first, 100, 10, Full).Lines(50 + rest, 112, 10, 12, Full, Full);

        TextParagraph paragraph = Single(page);

        Assert.AreEqual(TextAlignment.Left, paragraph.Alignment);
        Assert.AreEqual(rest, paragraph.Margin, 0.001);
        Assert.AreEqual(first - rest, paragraph.Indent, 0.001);
    }

    [TestMethod]
    [Requirement("FR-IMP-314")]
    public void AnIndentedLine_StartsAParagraph()
    {
        using TextPage page = new TextPage().Text(70, 100, 10, Full).Lines(50, 112, 10, 12, Full, Full).Text(70, 136, 10, Full).Text(50, 148, 10, Full);

        TextBlock block = page.Blocks().Single();

        Assert.AreEqual("3 2", string.Join(' ', block.Paragraphs.Select(static paragraph => paragraph.Lines.Count)));
        Assert.IsTrue(block.Paragraphs.All(static paragraph => paragraph is { Margin: 0, Indent: 20 }));
    }

    [TestMethod]
    [Requirement("FR-IMP-314")]
    public void RightToLeftText_StartsAtTheRight()
    {
        string word = "\u05D0\u05D1\u05D2\u05D3\u05D4";
        string line = string.Join(' ', Enumerable.Repeat(word, 6));
        using TextPage page = new TextPage().Text(50, 100, 10, line).Text(70, 112, 10, line).Text(70, 124, 10, line);

        TextParagraph paragraph = Single(page);

        Assert.IsTrue(paragraph.IsRightToLeft);
        Assert.AreEqual(TextAlignment.Right, paragraph.Alignment);
        Assert.AreEqual((0.0, 20.0), (paragraph.Margin, paragraph.Indent));
    }

    [TestMethod]
    [Requirement("FR-IMP-314")]
    public void LinesAtUnequalDistances_HaveSingleSpacing()
    {
        using TextPage page = new TextPage().Text(50, 100, 10, Full).Text(50, 112, 10, Full).Text(50, 125, 10, Full);

        Assert.IsNull(Single(page).LineSpacing);
    }

    [TestMethod]
    [Requirement("FR-IMP-318")]
    [DataRow("one", "two", "one two", DisplayName = "a space")]
    [DataRow("exam\u00AD", "ple", "example", DisplayName = "a soft hyphen goes away")]
    [DataRow("well-", "known", "well-known", DisplayName = "a hyphen in a word stays")]
    [DataRow("pages 1 -", "2", "pages 1 - 2", DisplayName = "a dash between words")]
    [DataRow("\u6F22\u5B57", "\u6587\u66F8", "\u6F22\u5B57\u6587\u66F8", DisplayName = "nothing between ideographs")]
    [DataRow("\u6F22\u5B57", "PDF", "\u6F22\u5B57 PDF", DisplayName = "an ideograph and a Latin word")]
    public void Lines_AreJoined(string first, string second, string expected)
    {
        using TextPage page = new TextPage().Lines(50, 100, 10, 12, first, second);
        var paragraph = new TextParagraph(page.BuildLines());

        Assert.AreEqual(expected, string.Concat(new RunAttributes(null).CreateRuns(paragraph).Select(static run => run.Text)));
    }

    private static TextParagraph Single(TextPage page)
    {
        return page.Blocks().Single().Paragraphs.Single();
    }

    private static double GetWidth(string text)
    {
        return text.Sum(static c => c == ' ' ? 2.5 : 5);
    }
}
