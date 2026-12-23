// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>The sources of the text of a glyph and their order (T31.12.04).</summary>
[TestClass]
[Requirement("FR-IMP-197")]
[Requirement("FR-IMP-198")]
public sealed class UnicodeMapperTests
{
    [TestMethod]
    [DataRow("a", true)]
    [DataRow("ffi", true)]
    [DataRow("\U0001F600", true)]
    [DataRow("", false)]
    [DataRow(null, false)]
    public void IsUsable(string? text, bool isUsable)
    {
        Assert.AreEqual(isUsable, UnicodeMapper.IsUsable(text));
    }

    // The code 65 is the A of WinAnsiEncoding; ToUnicode wins unless its entry is unusable.
    [TestMethod]
    [DataRow("<41> <0062>", "b")]
    [DataRow("<41> <006600660069>", "ffi")]
    [DataRow("<41> <D83DDE00>", "\U0001F600")]
    [DataRow("<0041> <0062>", "b")]
    [DataRow("<41> <0000>", "A")]
    [DataRow("<41> <FFFD>", "A")]
    [DataRow("<41> <D83D>", "A")]
    [DataRow("<41> <DE00D83D>", "A")]
    [DataRow("<41> <>", "A")]
    [DataRow("<42> <0062>", "A")]
    public void ToUnicode_ComesFirst(string mapping, string text)
    {
        using var fonts = new FontTestDocument(
            null,
            null,
            ("<< /Type /Font /Subtype /Type1 /BaseFont /Test /Encoding /WinAnsiEncoding /ToUnicode 4 0 R >>", null),
            ("<< >>", Encoding.ASCII.GetBytes($"1 beginbfchar {mapping} endbfchar")));

        Assert.AreEqual(text, FontTestDocument.GetText(fonts.Get(3), 65));
        Assert.AreEqual(0, fonts.Document.Count("PS3109"));
    }

    // Symbolic TrueType fonts without names: the cmap of the program, then its glyph names, then nothing.
    [TestMethod]
    public void TheProgram_ComesLast()
    {
        var font = new TrueTypeFontWriter { GlyphNames = [".notdef", "x", "f_l", "odd"], GlyphCount = 4 };
        using var fonts = new FontTestDocument(
            null,
            null,
            ("<< /Type /Font /Subtype /TrueType /BaseFont /Test /FontDescriptor 4 0 R >>", null),
            ("<< /Type /FontDescriptor /FontName /Test /Flags 4 /FontFile2 5 0 R >>", null),
            ("<< >>", font.Map(3, 0, (0xF001, 1), (0xF002, 2), (0xF003, 3)).Write()));

        Assert.AreEqual("xfl\uFFFD\uFFFD\uFFFD", FontTestDocument.GetText(fonts.Get(3), 1, 2, 3, 4, 3));
        Assert.AreEqual(3, fonts.Document.Count("PS3109"));
    }

    [TestMethod]
    public void TheCMapOfTheProgram_GivesTheTextOfCids()
    {
        using var fonts = new FontTestDocument(
            null,
            null,
            ("<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /Identity-H /DescendantFonts [<< /Subtype /CIDFontType2 /BaseFont /Test /FontDescriptor 4 0 R >>] >>", null),
            ("<< /Type /FontDescriptor /FontName /Test /Flags 4 /FontFile2 5 0 R >>", null),
            ("<< >>", new TrueTypeFontWriter().Map(3, 1, ('A', 2), ('B', 2), (0xE000, 3)).Write()));

        Assert.AreEqual("A\uFFFD\uFFFD", FontTestDocument.GetText(fonts.Get(3), 0, 2, 0, 3, 0, 0));
        Assert.AreEqual(2, fonts.Document.Count("PS3109"));
    }

    // CID 34 of Adobe-Japan1 is the letter A; a ToUnicode entry goes before it.
    [TestMethod]
    public void TheCollection_GivesTheTextOfCids()
    {
        using var fonts = new FontTestDocument(
            null,
            null,
            ("<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /Identity-H /ToUnicode 4 0 R /DescendantFonts [<< /Subtype /CIDFontType0 /BaseFont /Test /CIDSystemInfo << /Registry (Adobe) /Ordering (Japan1) /Supplement 0 >> >>] >>", null),
            ("<< >>", Encoding.ASCII.GetBytes("1 beginbfchar <0023> <0078> <0022> <0000> endbfchar")));

        Assert.AreEqual("Ax", FontTestDocument.GetText(fonts.Get(3), 0, 34, 0, 35));
    }
}
