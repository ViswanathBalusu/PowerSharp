// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Text;

/// <summary>Blocks and their order (spec 31 section 6.5 step 4).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-313")]
public sealed class XyCutTests
{
    [TestMethod]
    public void OneColumn_IsOneBlock()
    {
        using TextPage page = new TextPage().Lines(50, 100, 10, 12, "one", "two", "three");

        Assert.AreEqual("one+two+three", Read(page));
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(3)]
    public void Columns_AreReadOneAfterTheOther(int count)
    {
        // The content goes from row to row, as a table of columns would.
        using var page = new TextPage();
        for (int row = 0; row < 4; row++)
        {
            for (int column = 0; column < count; column++)
            {
                _ = page.Text(50 + (column * 115), 100 + (12 * row), 10, TextPage.Invariant($"c{column}r{row} words here now"));
            }
        }

        string expected = string.Join('|', Enumerable.Range(0, count).Select(column => string.Join('+', Enumerable.Range(0, 4).Select(row => TextPage.Invariant($"c{column}r{row} words here now")))));
        Assert.AreEqual(expected, Read(page));
    }

    [TestMethod]
    public void ATitleAndANoteAroundColumns_AreFirstAndLast()
    {
        // Neither is far enough away for a band of its own.
        using TextPage page = new TextPage()
            .Text(50, 88, 10, "a title that goes over both of the columns")
            .Lines(50, 100, 10, 12, "left one text here", "left two text here", "left three")
            .Lines(170, 100, 10, 12, "right one text", "right two text", "right three")
            .Text(50, 136, 10, "a note that goes under both of the columns");

        Assert.AreEqual(
            "a title that goes over both of the columns|left one text here+left two text here+left three|right one text+right two text+right three|a note that goes under both of the columns",
            Read(page));
    }

    [TestMethod]
    public void AColumnThatIsLonger_StaysWhole()
    {
        using TextPage page = new TextPage()
            .Text(50, 88, 10, "a title that goes over both of the columns")
            .Lines(50, 100, 10, 12, "left one text here", "left two text here", "left three", "left four")
            .Lines(170, 100, 10, 12, "right one text", "right two text");

        Assert.AreEqual("a title that goes over both of the columns|left one text here+left two text here+left three+left four|right one text+right two text", Read(page));
    }

    [TestMethod]
    public void NumbersInFrontOfText_AreNoColumn()
    {
        using var page = new TextPage();
        for (int i = 0; i < 4; i++)
        {
            _ = page.Text(50, 100 + (12 * i), 10, TextPage.Invariant($"{i + 1}.")).Text(78, 100 + (12 * i), 10, "some words here");
        }

        Assert.AreEqual("1. some words here+2. some words here+3. some words here+4. some words here", Read(page));
    }

    [TestMethod]
    public void ATitleOverCloseColumns_IsABlock()
    {
        using TextPage page = new TextPage()
            .Text(50, 88, 10, "a title that goes over both of the columns")
            .Lines(50, 100, 10, 12, "left one text here", "left two text here", "left three lines")
            .Lines(155, 100, 10, 12, "right one text", "right two text", "right three");

        Assert.AreEqual("a title that goes over both of the columns|left one text here+left two text here+left three lines|right one text+right two text+right three", Read(page));
    }

    [TestMethod]
    public void ASidebar_IsABlock()
    {
        using TextPage page = new TextPage()
            .Lines(50, 100, 12, 14, "the main text is here", "and goes on for some", "lines on this page")
            .Lines(260, 107, 8, 10, "see also", "chapter 3");

        Assert.AreEqual("the main text is here+and goes on for some+lines on this page|see also+chapter 3", Read(page));
    }

    [TestMethod]
    public void AWideSpaceBetweenParagraphs_SeparatesBlocks()
    {
        using TextPage page = new TextPage().Lines(50, 100, 10, 12, "one", "two", "three").Lines(50, 154, 10, 12, "four", "five");

        Assert.AreEqual("one+two+three|four+five", Read(page));
    }

    [TestMethod]
    public void ColumnsOfRightToLeftText_StartAtTheRight()
    {
        string word = "\u05D0\u05D1\u05D2\u05D3\u05D4";
        using TextPage page = new TextPage().Lines(50, 100, 10, 12, word + "\u05E9", word, word).Lines(150, 100, 10, 12, word + "\u05EA", word, word);

        Assert.AreEqual('\u05EA', Read(page)[0]);
    }

    [TestMethod]
    public void LinesNextToEachOtherWithoutABand_StayApart()
    {
        // The middle line closes the band between the others.
        using TextPage page = new TextPage()
            .Text(50, 100, 10, "abcdef").Text(112, 100, 10, "ghijkl")
            .Text(70, 111, 10, "abcdef").Text(132, 111, 10, "ghijkl")
            .Text(90, 122, 10, "abcdef").Text(152, 122, 10, "ghijkl");

        Assert.AreEqual(6, Read(page).Split('|').Length);
    }

    [TestMethod]
    public void AStaircase_IsCutInBoundedTime()
    {
        // Every cut takes one line off, so without a bound the work is the square of their number.
        using TextPage page = new TextPage().Text(0, 0, 10, "x");
        TextLine model = page.BuildLines().Single();
        GlyphBox glyph = model.Glyphs[0];
        TextLine[] lines = [.. Enumerable.Range(0, 50_000).Select(i => new TextLine(
            model.Frame,
            [
                new GlyphBox
                {
                    Source = glyph.Source, Index = 0, Order = i, Text = "x", Size = 10, Start = 30.0 * i, End = (30.0 * i) + 5, InkEnd = (30.0 * i) + 5, FontWidth = 5, Baseline = 30 * i,
                    Top = (30 * i) - 8, Bottom = (30 * i) + 2,
                },
            ],
            10,
            30 * i))];

        IReadOnlyList<IReadOnlyList<TextLine>> blocks = XyCut.Cut(lines);

        Assert.AreEqual(lines.Length, blocks.Sum(static block => block.Count));
        CollectionAssert.AreEqual(Enumerable.Range(0, lines.Length).ToArray(), blocks.SelectMany(static block => block).Select(static line => line.Order).ToArray());
    }

    private static string Read(TextPage page)
    {
        return string.Join('|', XyCut.Cut(page.BuildLines()).Select(static block => string.Join('+', block.Select(static line => line.Text))));
    }
}
