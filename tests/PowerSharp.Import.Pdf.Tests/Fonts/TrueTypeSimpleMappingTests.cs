// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>The codes of simple TrueType fonts for every layout of the <c>cmap</c> table (T31.11.04).</summary>
[TestClass]
[Requirement("FR-IMP-186")]
public sealed class TrueTypeSimpleMappingTests
{
    private const string WinAnsi = "/Encoding /WinAnsiEncoding";
    private const string MacRoman = "/Encoding /MacRomanEncoding";
    private const int Nonsymbolic = 32;
    private const int Symbolic = 4;

    // Code 0x80 is the Euro in WinAnsiEncoding and Adieresis in MacRomanEncoding; Mac OS Roman has the Euro at 0xDB and notequal at 0xAD.
    [TestMethod]
    [DataRow("3,1", WinAnsi, Nonsymbolic, 0x80, 2)]
    [DataRow("3,1", MacRoman, Nonsymbolic, 0x80, 3)]
    [DataRow("3,1", WinAnsi, Symbolic, 0x41, 1)]
    [DataRow("3,10", WinAnsi, Nonsymbolic, 0x41, 1)]
    [DataRow("0,3", WinAnsi, Nonsymbolic, 0x41, 1)]
    [DataRow("3,1", "", Nonsymbolic, 0x41, 1)]
    [DataRow("3,1", "", Symbolic, 0x41, 1)]
    [DataRow("3,1", "/Encoding << /Differences [1 /Euro /A] >>", Nonsymbolic, 1, 2)]
    [DataRow("3,1", "/Encoding << /Differences [1 /Euro /A] >>", Symbolic, 2, 1)]
    [DataRow("3,1", "/Encoding << /BaseEncoding /WinAnsiEncoding /Differences [65 /Euro] >>", Nonsymbolic, 0x41, 2)]
    [DataRow("3,1", "/Encoding << /Differences [1 /a7] >>", Nonsymbolic, 1, 0)]
    public void UnicodeSubtable(string subtable, string encoding, int flags, int code, int glyph)
    {
        AssertGlyph(new TrueTypeFontWriter().Map(subtable[0] - '0', int.Parse(subtable[2..], null), ('A', 1), (0x20AC, 2), (0xC4, 3)), encoding, flags, code, glyph);
    }

    [TestMethod]
    [DataRow(0xF000, "", 0x41, 1)]
    [DataRow(0xF000, WinAnsi, 0x41, 1)]
    [DataRow(0xF100, "", 0x41, 1)]
    [DataRow(0, "", 0x41, 1)]
    [DataRow(0xF000, "", 0x42, 0)]
    public void SymbolSubtable(int offset, string encoding, int code, int glyph)
    {
        AssertGlyph(new TrueTypeFontWriter().Map(3, 0, (offset + 0x41, 1)), encoding, Symbolic, code, glyph);
    }

    [TestMethod]
    [DataRow("", Symbolic, 0x41, 1)]
    [DataRow("", Symbolic, 5, 4)]
    [DataRow(MacRoman, Nonsymbolic, 0x80, 2)]
    [DataRow(WinAnsi, Nonsymbolic, 0xC4, 2)]
    [DataRow(WinAnsi, Nonsymbolic, 0x80, 3)]
    [DataRow("/Encoding << /Differences [7 /notequal] >>", Nonsymbolic, 7, 5)]
    public void MacintoshSubtable(string encoding, int flags, int code, int glyph)
    {
        AssertGlyph(new TrueTypeFontWriter().Map(1, 0, (0x41, 1), (0x80, 2), (0xDB, 3), (5, 4), (0xAD, 5)), encoding, flags, code, glyph);
    }

    [TestMethod]
    public void SymbolicFont_PrefersTheSymbolSubtable()
    {
        AssertGlyph(new TrueTypeFontWriter().Map(1, 0, (0x41, 1)).Map(3, 0, (0xF041, 2)), string.Empty, Symbolic, 0x41, 2);
    }

    [TestMethod]
    public void PostNames_AreTheLastWayForANamedCode()
    {
        var font = new TrueTypeFontWriter { GlyphNames = [".notdef", "A", "odd"], GlyphCount = 3 };

        AssertGlyph(font.Map(3, 1, ('A', 1)), "/Encoding << /Differences [9 /odd] >>", Nonsymbolic, 9, 2);
    }

    [TestMethod]
    [DataRow(4, 4)]
    [DataRow(9, 9)]
    [DataRow(10, 0)]
    public void WithoutSubtables_TheCodeIsTheGlyph(int code, int glyph)
    {
        AssertGlyph(new TrueTypeFontWriter(), string.Empty, Symbolic, code, glyph);
    }

    private static void AssertGlyph(TrueTypeFontWriter font, string encoding, int flags, int code, int glyph)
    {
        using var fonts = new FontTestDocument(
            null,
            null,
            ($"<< /Type /Font /Subtype /TrueType /BaseFont /ABCDEF+Test /FontDescriptor 4 0 R {encoding} >>", null),
            ($"<< /Type /FontDescriptor /FontName /ABCDEF+Test /Flags {flags} /FontFile2 5 0 R >>", null),
            ("<< >>", font.Write()));

        PdfFont pdfFont = fonts.Get(3);

        Assert.IsNull(pdfFont.Substitute);
        Assert.AreEqual((uint)glyph, pdfFont.GetGlyph(new((uint)code, 1)).GlyphId);
    }
}
