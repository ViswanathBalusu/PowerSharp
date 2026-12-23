// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Fonts.Cid;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>Composite fonts (T31.12.02).</summary>
[TestClass]
[Requirement("FR-IMP-192")]
[Requirement("FR-IMP-195")]
[Requirement("FR-IMP-196")]
public sealed class Type0FontTests
{
    [TestMethod]
    public void Strings_AreSplitByTheCodespace()
    {
        using var fonts = new FontTestDocument(
            null,
            null,
            ("<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding 4 0 R /DescendantFonts [<< /Subtype /CIDFontType0 /BaseFont /Test /DW 500 /W [5 [250 300]] >>] >>", null),
            ("<< >>", Encoding.ASCII.GetBytes(
                "3 begincodespacerange <00> <80> <8140> <8DFC> <8EA1A1A1> <8EA2FEFE> endcodespacerange 1 begincidrange <40> <41> 5 endcidrange 2 begincidchar <8141> 5 <8EA1A1A2> 6 endcidchar")));

        string widths = string.Join(' ', FontTestDocument.Show(fonts.Get(3), 0x40, 0x81, 0x41, 0x8E, 0xA1, 0xA1, 0xA2, 0x20, 0x41).Select(g => (int)(g.Width * 1000)));

        Assert.AreEqual("250 250 300 500 300", widths);
    }

    [TestMethod]
    [DataRow(1, 0.1)]
    [DataRow(2, 0.2)]
    [DataRow(3, 0.75)]
    [DataRow(10, 0.4)]
    [DataRow(20, 0.4)]
    [DataRow(21, 0.75)]
    [DataRow(30, 0.6)]
    public void Widths_HaveTwoForms(int cid, double width)
    {
        using var document = PdfTestDocument.Open("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [] /Count 0 >>", "<< /DW 750 /W [1 [100 200] 10 20 4 0 R 30 5 0 R 40] >>", "400", "[600]");

        Assert.AreEqual(width, CidFontMetrics.Read(document.Store, document.Object(3).AsDictionary()!).GetWidth(cid), 1e-9);
    }

    [TestMethod]
    [DataRow("", 1, -1.0, 0.5, 0.88)]
    [DataRow("/DW2 [800 -900] /W [1 [600]]", 1, -0.9, 0.3, 0.8)]
    [DataRow("/W2 [1 [-500 250 700 -600 260 710] 5 9 -700 270 720]", 1, -0.5, 0.25, 0.7)]
    [DataRow("/W2 [1 [-500 250 700 -600 260 710] 5 9 -700 270 720]", 2, -0.6, 0.26, 0.71)]
    [DataRow("/W2 [1 [-500 250 700 -600 260 710] 5 9 -700 270 720]", 9, -0.7, 0.27, 0.72)]
    [DataRow("/W2 [1 [-500 250 700 -600 260 710] 5 9 -700 270 720]", 3, -1.0, 0.5, 0.88)]
    public void VerticalMetrics(string entries, int cid, double advance, double x, double y)
    {
        using var fonts = new FontTestDocument(null, $"<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /Identity-V /DescendantFonts [<< /Subtype /CIDFontType2 /BaseFont /Test {entries} >>] >>");

        PdfFont font = fonts.Get(3);
        PdfGlyph glyph = font.GetGlyph(font.ReadCode([0, (byte)cid]));

        Assert.IsTrue(font.IsVertical);
        Assert.AreEqual(advance, glyph.VerticalAdvance, 1e-9);
        Assert.AreEqual(x, glyph.VerticalOriginX, 1e-9);
        Assert.AreEqual(y, glyph.VerticalOriginY, 1e-9);
    }

    [TestMethod]
    [DataRow("/CIDToGIDMap /Identity", 4, 4)]
    [DataRow("", 4, 4)]
    [DataRow("", 10, 0)]
    [DataRow("/CIDToGIDMap 6 0 R", 1, 7)]
    [DataRow("/CIDToGIDMap 6 0 R", 2, 0)]
    [DataRow("/CIDToGIDMap 6 0 R", 3, 0)]
    public void CidToGidMap(string entries, int cid, int glyph)
    {
        using var fonts = new FontTestDocument(
            null,
            null,
            ($"<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /Identity-H /DescendantFonts [<< /Subtype /CIDFontType2 /BaseFont /Test /FontDescriptor 4 0 R {entries} >>] >>", null),
            ("<< /Type /FontDescriptor /FontName /Test /Flags 4 /FontFile2 5 0 R >>", null),
            ("<< >>", new TrueTypeFontWriter().Write()),
            ("<< >>", [0, 0, 0, 7, 0, 99, 1]));

        PdfFont font = fonts.Get(3);

        Assert.AreEqual((uint)glyph, font.GetGlyph(font.ReadCode([0, (byte)cid])).GlyphId);
    }

    // Without a program the CIDs lead to characters, and these to the glyphs of a font that has them.
    [TestMethod]
    [DataRow("/Encoding /90ms-RKSJ-H", "/CIDSystemInfo << /Registry (Adobe) /Ordering (Japan1) /Supplement 2 >>")]
    [DataRow("/Encoding /90ms-RKSJ-H", "")]
    public void AFontThatIsNotEmbedded_IsReplaced(string encoding, string info)
    {
        var provider = new ListFontProvider(new TrueTypeFontWriter { Family = "Latin" }.Map(3, 1, ('A', 1)).Load(), new TrueTypeFontWriter { Family = "MS Mincho" }.Map(3, 1, (0x4E9C, 3)).Load());
        using var fonts = new FontTestDocument(provider, $"<< /Type /Font /Subtype /Type0 /BaseFont /Ryumin-Light {encoding} /DescendantFonts [<< /Subtype /CIDFontType0 /BaseFont /Ryumin-Light {info} >>] >>");

        PdfFont font = fonts.Get(3);
        PdfGlyph glyph = FontTestDocument.Show(font, 0x88, 0x9F).Single();

        Assert.AreEqual("MS Mincho", font.Substitute!.Family);
        Assert.AreEqual("\u4E9C", glyph.Text);
        Assert.AreEqual(3u, glyph.GlyphId);
        Assert.AreEqual(1.0, glyph.Width);
    }

    [TestMethod]
    public void AnUnknownEncoding_CountsAsIdentity()
    {
        using var fonts = new FontTestDocument(null, "<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /Unknown-H /DescendantFonts [<< /Subtype /CIDFontType2 /BaseFont /Test >>] >>");

        Assert.AreEqual(2, fonts.Get(3).ReadCode([1, 2, 3]).Length);
        Assert.AreEqual(1, fonts.Document.Count("PS3104"));
    }
}
