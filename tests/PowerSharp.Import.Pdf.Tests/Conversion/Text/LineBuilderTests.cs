// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Text;

/// <summary>Lines of glyphs (spec 31 section 6.5 step 3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-312")]
public sealed class LineBuilderTests
{
    [TestMethod]
    [DataRow(2.0, "first second", DisplayName = "a fifth of the size off the baseline")]
    [DataRow(3.0, "first|second", DisplayName = "more is another line")]
    public void TheBaseline_MayDifferByAQuarter(double offset, string expected)
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "first").Text(78, 100 + offset, 10, "second");

        Assert.AreEqual(expected, page.LineTexts());
    }

    [TestMethod]
    [DataRow(29.0, "left right")]
    [DataRow(31.0, "left|right")]
    public void AGapOfThreeEms_SeparatesALine(double gap, string expected)
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "left").Text(70 + gap, 100, 10, "right");

        Assert.AreEqual(expected, page.LineTexts());
    }

    [TestMethod]
    public void ContentInAnyOrder_IsSortedAlongTheLine()
    {
        using TextPage page = new TextPage().Text(110, 100, 10, "three").Text(50, 100, 10, "one").Text(80, 100, 10, "two");

        Assert.AreEqual("one two three", page.LineTexts());
    }

    [TestMethod]
    [DataRow(30)]
    [DataRow(90)]
    [DataRow(180)]
    [DataRow(-45)]
    public void RotatedText_HasItsOwnFrame(double angle)
    {
        double radians = angle * Math.PI / 180;
        using TextPage page = new TextPage()
            .Text(50, 60, 10, "level")
            .Text(300, 400, 10, "turned", angle: angle)
            .Text(300 + (35 * Math.Cos(radians)), 400 + (35 * Math.Sin(radians)), 10, "text", angle: angle + 0.4);

        TextLine line = page.BuildLines().Single(static line => line.Frame.Angle != 0);

        Assert.AreEqual("turned text", line.Text);
        Assert.AreEqual((angle + 360) % 360, line.Frame.Angle, 0.001);
        PdfPoint start = line.Frame.ToSlide(line.Start, line.Baseline);
        Assert.AreEqual(300, start.X, 0.05);
        Assert.AreEqual(400, start.Y, 0.05);
    }

    [TestMethod]
    [DataRow(-4.0, 7.0, "mc2 is", DisplayName = "superscript")]
    [DataRow(2.5, 7.0, "mc2 is", DisplayName = "subscript")]
    [DataRow(-4.0, 9.0, "2|mc is", DisplayName = "too large for a superscript")]
    [DataRow(-9.0, 7.0, "2|mc is", DisplayName = "too far away")]
    public void Superscripts_BelongToTheirLine(double shift, double size, string expected)
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "mc").Text(60, 100 + shift, size, "2").Text(68, 100, 10, "is");

        Assert.AreEqual(expected, page.LineTexts());
    }

    [TestMethod]
    public void AFraction_IsNotMixed()
    {
        // Both numbers are next to the line, one above the other.
        using TextPage page = new TextPage().Text(50, 100, 12, "about").Text(82, 95, 8, "17").Text(82, 104, 8, "23");

        Assert.AreEqual("17|about|23", page.LineTexts());
    }

    [TestMethod]
    [DataRow("\u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD", DisplayName = "Hebrew")]
    [DataRow("\u0645\u0631\u062D\u0628\u0627 \u0628\u0643\u0645", DisplayName = "Arabic")]
    [DataRow("\u05D1\u05E9\u05E0\u05EA 1948 \u05D5\u05D2\u05DD 3.14", DisplayName = "numbers run from left to right")]
    [DataRow("\u05D7\u05D1\u05E8\u05EA Microsoft \u05D4\u05D5\u05D3\u05D9\u05E2\u05D4 \u05D4\u05D9\u05D5\u05DD", DisplayName = "a Latin word")]
    [DataRow("\u05D7\u05D5\u05E7 (\u05D7\u05D3\u05E9) \u05E9\u05DC", DisplayName = "brackets")]
    public void RightToLeftText_IsReadInItsOrder(string logical)
    {
        using TextPage page = new TextPage().Text(50, 100, 10, Show(logical));

        TextLine line = page.BuildLines().Single();

        Assert.IsTrue(line.IsRightToLeft);
        Assert.AreEqual(logical, line.Text);
    }

    [TestMethod]
    public void HebrewInLatinText_IsTurned()
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "The word \u05DD\u05D5\u05DC\u05E9 means peace");

        TextLine line = page.BuildLines().Single();

        Assert.IsFalse(line.IsRightToLeft);
        Assert.AreEqual("The word \u05E9\u05DC\u05D5\u05DD means peace", line.Text);
    }

    [TestMethod]
    public void LettersPlacedFromRightToLeft_AreOneLine()
    {
        using var page = new TextPage();
        string text = "\u05E9\u05DC\u05D5\u05DD";
        for (int i = 0; i < text.Length; i++)
        {
            _ = page.Text(100 - (5 * i), 100, 10, text[i].ToString());
        }

        Assert.AreEqual(text, page.LineTexts());
    }

    [TestMethod]
    [Requirement("FR-IMP-225")]
    public void VerticalText_RunsDown()
    {
        using TextPage page = new TextPage().Text(300, 100, 20, "\u7E26\u66F8\u304D", "V").Text(270, 100, 20, "\u4E8C\u884C", "V");

        TextLine[] lines = [.. page.BuildLines()];

        Assert.AreEqual("\u7E26\u66F8\u304D|\u4E8C\u884C", string.Join('|', lines.Select(static line => line.Text)));
        Assert.IsTrue(lines[0].Frame is { IsVertical: true, Angle: 90 });
        Assert.AreEqual(60, lines[0].End - lines[0].Start, 0.001);
    }

    [TestMethod]
    [Requirement("FR-IMP-226")]
    public void ArtifactsAndInvisibleText_AreOnTheirOwn()
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "body").Raw("/Artifact BMC").Text(72, 100, 10, "7").Raw("EMC 3 Tr").Text(80, 100, 10, "hidden");

        Assert.AreEqual("body|7|hidden", page.LineTexts());
    }

    [TestMethod]
    public void TextOverOtherText_StaysApart()
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "CONFIDENTIAL").Text(62, 100, 10, "some words");

        Assert.AreEqual("CONFIDENTIAL|some words", page.LineTexts());
    }

    // A page shows glyphs from left to right: the runs in reverse order, and the letters of right-to-left runs reversed with their brackets mirrored.
    private static string Show(string logical)
    {
        string[] words = logical.Split(' ');
        return string.Join(' ', words.Reverse().Select(static word => word.Any(char.IsAsciiLetterOrDigit) ? word
            : string.Concat(word.Reverse().Select(static c => c switch { '(' => ')', ')' => '(', _ => c }))));
    }
}
