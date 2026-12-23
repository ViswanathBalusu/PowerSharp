// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Text;

/// <summary>Words of glyphs (spec 31 section 6.5 steps 1 and 2).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class WordGrouperTests
{
    [TestMethod]
    [Requirement("FR-IMP-310")]
    public void GlyphBoxes_AreOnTheSlide()
    {
        using TextPage page = new TextPage().Text(100, 200, 20, "AB");

        FramedGlyphs frame = page.Glyphs().Single();

        Assert.AreEqual(0, frame.Frame.Angle);
        GlyphBox second = frame.Glyphs[1];
        Assert.AreEqual("110 120 200 184 204 20", TextPage.Invariant($"{second.Start:0.###} {second.End:0.###} {second.Baseline:0.###} {second.Top:0.###} {second.Bottom:0.###} {second.Size:0.###}"));
    }

    [TestMethod]
    [Requirement("FR-IMP-311")]
    [DataRow("AB[-90]CD", "ABCD", DisplayName = "a gap below a tenth of an em is kerning")]
    [DataRow("AB[-110]CD", "AB CD", DisplayName = "a wider one is a space")]
    [DataRow("A[120]V[120]A", "AVA", DisplayName = "letters that are set closer")]
    [DataRow("AB  CD", "AB CD", DisplayName = "spaces collapse")]
    [DataRow("AB [-300]CD", "AB CD", DisplayName = "a space and a gap are one space")]
    [DataRow(" AB ", "AB", DisplayName = "spaces at the ends go away")]
    [DataRow("H[-180]E[-180]A[-180]D[-500]O[-180]N[-180]E", "HEAD ONE", DisplayName = "letters that are spaced out")]
    [DataRow("a[-250]b[-250]c[-250]d[-250]e[-250]f", "a b c d e f", DisplayName = "words of one letter")]
    public void AGap_IsASpaceOrNot(string text, string expected)
    {
        using TextPage page = new TextPage().Adjusted(50, 100, 10, text);

        Assert.AreEqual(expected, page.LineTexts());
    }

    [TestMethod]
    [Requirement("FR-IMP-310")]
    public void LettersPlacedOneByOne_AreWords()
    {
        using var page = new TextPage();
        string text = "One by one";
        double x = 40;
        foreach (char c in text)
        {
            if (c != ' ')
            {
                _ = page.Text(x, 100, 12, c.ToString());
            }

            x += c == ' ' ? 3 : 6;
        }

        Assert.AreEqual(text, page.LineTexts());
    }

    [TestMethod]
    [Requirement("FR-IMP-310")]
    public void AWordOfTwoFonts_StaysOne()
    {
        using TextPage page = new TextPage().Font("B", "Other-Bold").Text(40, 100, 12, "Imp").Text(58, 100, 12, "ort", "B").Text(76, 100, 12, "ed");

        Assert.AreEqual("Imported", page.LineTexts());
    }

    [TestMethod]
    [Requirement("FR-IMP-311")]
    [DataRow(1.0, "0 g", true, DisplayName = "a close copy in the same color is bold")]
    [DataRow(1.4, "1 0 0 rg", false, DisplayName = "a shadow is not")]
    [DataRow(0.0, "1 0 0 rg", false, DisplayName = "a copy at the same place")]
    public void Copies_AreOneText(double offset, string color, bool isBold)
    {
        // The parts of the copies differ, so whole marks do not repeat each other.
        using TextPage page = new TextPage().Text(50 + offset, 100 + (offset / 2), 12, "Will it fill?").Raw(color).Text(50, 100, 12, "Will it").Text(89, 100, 12, " fill?");

        TextLine line = page.BuildLines().Single();

        Assert.AreEqual("Will it fill?", line.Text);
        Assert.AreEqual(50, line.Start, 0.001);
        Assert.IsTrue(line.Glyphs.Where(static glyph => !glyph.IsSpace).All(glyph => glyph.IsBold == isBold));
    }

    [TestMethod]
    [Requirement("FR-IMP-311")]
    public void DoubleLetters_AreNoCopies()
    {
        using TextPage page = new TextPage().Adjusted(50, 100, 12, "wil[60]l al[60]l");

        Assert.AreEqual("will all", page.LineTexts());
    }

    [TestMethod]
    [Requirement("FR-IMP-310")]
    public void AnAccentOnItsOwn_FollowsItsLetter()
    {
        // The accent is painted first, over the e.
        using TextPage page = new TextPage().Text(68, 100, 12, "\u0301").Text(50, 100, 12, "cafes");

        Assert.AreEqual("cafe\u0301s", page.LineTexts());
    }

    [TestMethod]
    [Requirement("SR-IMP-013")]
    public void Clean_DropsWhatXmlDoesNotAllow()
    {
        Assert.AreEqual("x", GlyphBoxes.Clean("\uFFFE\uD800x\uDC00"));
    }

    [TestMethod]
    [Requirement("FR-IMP-310")]
    public void SpacedLettersInALineWithSpaces_AreAWord()
    {
        // 1.5 pt between the letters of the last word is more than the word gap of 0.1 em, but the other words of the line have spaces.
        using TextPage page = new TextPage().Text(50, 100, 10, "two words ").Raw("1.5 Tc").Text(97.5, 100, 10, "apart");

        Assert.AreEqual("two words apart", page.LineTexts());
    }

    [TestMethod]
    public void TextPaintedIntoAGap_IsReadThere()
    {
        // A link in another color is often painted after the rest of its line, over spaces.
        using TextPage page = new TextPage().Text(50, 100, 10, "see      here").Raw("0 0 1 rg").Text(68, 100, 10, "it");

        Assert.AreEqual("see it here", page.LineTexts());
    }

    [TestMethod]
    [DataRow("\uFB01", "fi")]
    [DataRow("a\u0001\r\nb", "a b")]
    [DataRow("\uFEFB", "\u0644\u0627")]
    [DataRow("\u00A0", " ")]
    [DataRow("\uD83D\uDE00", "\uD83D\uDE00")]
    [Requirement("SR-IMP-013")]
    public void Clean_GivesTextForXml(string text, string expected)
    {
        Assert.AreEqual(expected, GlyphBoxes.Clean(text));
    }
}
