// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>The standard 14 fonts and the widths of simple fonts (T31.11.03).</summary>
[TestClass]
[Requirement("FR-IMP-182")]
[Requirement("FR-IMP-183")]
public sealed class StandardFontsTests
{
    private static readonly ListFontProvider s_provider = new(
        Latin("Liberation Sans", 400),
        Latin("Liberation Serif", 500),
        Latin("Liberation Mono", 600),
        new TrueTypeFontWriter { Family = "Pictures", Advance = 700 }.Map(3, 1, (0x2701, 1), (0x2702, 2), (0x3B1, 3), (0x2200, 4), (0x2217, 5)).Load());

    [TestMethod]
    [DataRow("Times-Roman", "Liberation Serif", false, false, 0.5)]
    [DataRow("Times-Bold", "Liberation Serif", true, false, 0.5)]
    [DataRow("Times-Italic", "Liberation Serif", false, true, 0.5)]
    [DataRow("Times-BoldItalic", "Liberation Serif", true, true, 0.5)]
    [DataRow("Helvetica", "Liberation Sans", false, false, 0.4)]
    [DataRow("Helvetica-Bold", "Liberation Sans", true, false, 0.4)]
    [DataRow("Helvetica-Oblique", "Liberation Sans", false, true, 0.4)]
    [DataRow("Helvetica-BoldOblique", "Liberation Sans", true, true, 0.4)]
    [DataRow("Courier", "Liberation Mono", false, false, 0.6)]
    [DataRow("Courier-Bold", "Liberation Mono", true, false, 0.6)]
    [DataRow("Courier-Oblique", "Liberation Mono", false, true, 0.6)]
    [DataRow("Courier-BoldOblique", "Liberation Mono", true, true, 0.6)]
    [DataRow("TimesNewRoman,Bold", "Liberation Serif", true, false, 0.5)]
    [DataRow("ArialMT", "Liberation Sans", false, false, 0.4)]
    [DataRow("CourierNewPS-BoldMT", "Liberation Mono", true, false, 0.6)]
    public void LatinFonts_UseAFamilyWithTheirMetrics(string name, string family, bool isBold, bool isItalic, double width)
    {
        using var fonts = new FontTestDocument(s_provider, $"<< /Type /Font /Subtype /Type1 /BaseFont /{name} >>");

        PdfFont font = fonts.Get(3);
        PdfGlyph[] glyphs = [.. FontTestDocument.Show(font, (byte)'A', 0x27)];

        Assert.AreEqual(family, font.Substitute!.Family);
        Assert.AreEqual(isBold, font.Substitute.IsSyntheticBold);
        Assert.AreEqual(isItalic, font.Substitute.IsSyntheticItalic);
        Assert.AreEqual(width, glyphs[0].Width, 1e-6);
        Assert.AreEqual(1u, glyphs[0].GlyphId);
        Assert.AreEqual("A", glyphs[0].Text);

        // Without /Encoding the standard encoding counts.
        Assert.AreEqual("\u2019", glyphs[1].Text);
        Assert.AreEqual(1, fonts.Document.Count("PS3108"));
        Assert.AreEqual(family, fonts.Factory.Substitutions.Single().UsedFamily);
    }

    [TestMethod]
    [DataRow("Symbol", 0x61, "\u03B1", 3)]
    [DataRow("Symbol", 0x22, "\u2200", 4)]
    [DataRow("Symbol", 0x2A, "\u2217", 5)]
    [DataRow("ZapfDingbats", 0x21, "\u2701", 1)]
    [DataRow("ZapfDingbats", 0x22, "\u2702", 2)]
    public void SymbolFonts_MapToUnicode(string name, int code, string text, int glyph)
    {
        foreach (string encoding in new[] { string.Empty, "/Encoding /WinAnsiEncoding" })
        {
            using var fonts = new FontTestDocument(s_provider, $"<< /Type /Font /Subtype /Type1 /BaseFont /{name} {encoding} >>");

            PdfGlyph shown = fonts.Get(3).GetGlyph(new((uint)code, 1));

            Assert.AreEqual(text, shown.Text);
            Assert.AreEqual((uint)glyph, shown.GlyphId);
            Assert.AreEqual(0.7, shown.Width, 1e-6);
        }
    }

    [TestMethod]
    public void SymbolFont_TakesTheNamesOfDifferences()
    {
        using var fonts = new FontTestDocument(s_provider, "<< /Type /Font /Subtype /Type1 /BaseFont /Symbol /Encoding << /Differences [65 /universal] >> >>");

        Assert.AreEqual("\u2200\u0392", FontTestDocument.GetText(fonts.Get(3), 65, 66));
    }

    // 65 and 66 have widths; 67 is above LastChar, 64 below FirstChar.
    [TestMethod]
    [DataRow("/Widths [100 200 300] /FirstChar 65 /LastChar 66", 65, 0.1)]
    [DataRow("/Widths [100 200 300] /FirstChar 65 /LastChar 66", 66, 0.2)]
    [DataRow("/Widths [100 200 300] /FirstChar 65 /LastChar 66", 67, 0.123)]
    [DataRow("/Widths [100 200 300] /FirstChar 65 /LastChar 66", 64, 0.123)]
    [DataRow("/Widths [100 200 300] /FirstChar -1", 0, 0.2)]
    [DataRow("/Widths [/a 200] /FirstChar 65", 65, 0.123)]
    [DataRow("", 65, 0.2)]
    [DataRow("", 1, 0.123)]
    [DataRow("/Widths 7", 65, 0.2)]
    public void Widths_ComeFromTheDictionary_ThenFromTheProgram(string entries, int code, double width)
    {
        using var fonts = new FontTestDocument(
            null,
            null,
            ($"<< /Type /Font /Subtype /TrueType /BaseFont /Test /FontDescriptor 4 0 R /Encoding /WinAnsiEncoding {entries} >>", null),
            ("<< /Type /FontDescriptor /FontName /Test /Flags 32 /MissingWidth 123 /FontFile2 5 0 R >>", null),
            ("<< >>", new TrueTypeFontWriter().Map(3, 1, ('A', 1)).Write()));

        Assert.AreEqual(width, fonts.Get(3).GetGlyph(new((uint)code, 1)).Width, 1e-6);
    }

    private static FontFace Latin(string family, ushort advance)
    {
        return new TrueTypeFontWriter { Family = family, Advance = advance }.Map(3, 1, ('A', 1), ('B', 2)).Load();
    }
}
