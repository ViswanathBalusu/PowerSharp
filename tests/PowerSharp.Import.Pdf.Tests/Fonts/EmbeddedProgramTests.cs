// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>Embedded font programs (T31.12.05).</summary>
[TestClass]
[Requirement("FR-IMP-189")]
[Requirement("FR-IMP-190")]
public sealed class EmbeddedProgramTests
{
    // The writer leaves out cmap, name and post unless asked for them.
    [TestMethod]
    [DataRow(true, true)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(false, false)]
    public void TrueTypeSubsets_LackTables(bool hasOs2, bool hasHhea)
    {
        byte[] file = new TrueTypeFontWriter { HasOs2 = hasOs2, HasHhea = hasHhea }.Write();

        EmbeddedProgram program = EmbeddedPrograms.Parse(file, new PdfOpenContext().Guard)!;

        Assert.AreEqual(10, program.Face.GlyphCount);
        Assert.IsFalse(program.HasNamedOutlines);
        Assert.IsEmpty(program.CmapRecords);
        Assert.AreEqual("M 0,0 L 0,300 L 300,300 L 300,0 Z", FontTestDocument.Outline(program.Face, 3u));
    }

    // The same program under every key: the content decides.
    [TestMethod]
    [DataRow("/FontFile 5 0 R", 0)]
    [DataRow("/FontFile2 5 0 R", 0)]
    [DataRow("/FontFile3 5 0 R", 0)]
    [DataRow("/FontFile 6 0 R", 1)]
    [DataRow("/FontFile3 6 0 R", 1)]
    public void TheContentDecidesAboutTheFormat(string key, int kind)
    {
        using FontTestDocument fonts = Embed("/Subtype /TrueType", key, new TrueTypeFontWriter().Map(3, 1, ('A', 1)).Write(), Type1());

        PdfFont font = fonts.Get(3);

        Assert.IsNull(font.Substitute);
        Assert.AreEqual(0, fonts.Document.Count("PS3108") + fonts.Document.Count("PS3104"));
        Assert.AreEqual(kind == 0 ? 1u : 2u, font.GetGlyph(new('A', 1)).GlyphId);
    }

    // A bare CFF program: the Type 1 font of the test, written as CFF. Its glyphs are chosen by name, its own encoding is the default one of CFF.
    [TestMethod]
    [DataRow("", 'A', 2)]
    [DataRow("/Encoding << /Differences [1 /space /A] >>", 2, 2)]
    [DataRow("/Encoding << /Differences [1 /missing] >>", 1, 0)]
    [DataRow("/Encoding /WinAnsiEncoding", 'A', 2)]
    public void Cff_ChoosesGlyphsByName(string encoding, int code, int glyph)
    {
        var context = new PdfOpenContext();
        byte[] cff = PowerSharp.Import.Pdf.Fonts.Type1.Type1Converter.ToCff(PowerSharp.Import.Pdf.Fonts.Type1.Type1Parser.Parse(Type1(), context.Guard)!, context.Guard);
        using FontTestDocument fonts = Embed("/Subtype /Type1 " + encoding, "/FontFile3 5 0 R", cff, []);

        PdfFont font = fonts.Get(3);

        Assert.IsNull(font.Substitute);
        Assert.AreEqual((uint)glyph, font.GetGlyph(new((uint)code, 1)).GlyphId);
    }

    [TestMethod]
    [Requirement("FR-IMP-506")]
    [DataRow(new byte[0])]
    [DataRow(new byte[] { 0, 1, 0, 0, 0, 9 })]
    [DataRow(new byte[] { 1, 0, 4, 1, 0, 1, 1, 1 })]
    [DataRow(new byte[] { 0x80, 1, 255, 255, 255, 255, 1 })]
    [DataRow(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 })]
    public void AnUnusableProgram_IsReplaced(byte[] data)
    {
        var provider = new ListFontProvider(new TrueTypeFontWriter { Family = "Arial" }.Map(3, 1, ('A', 5)).Load());
        using FontTestDocument fonts = Embed("/Subtype /TrueType", "/FontFile2 5 0 R", data, [], provider);

        PdfFont font = fonts.Get(3);

        Assert.AreEqual("Arial", font.Substitute!.Family);
        Assert.AreEqual(5u, font.GetGlyph(new('A', 1)).GlyphId);
        Assert.AreEqual(1, fonts.Document.Count("PS3108"));
    }

    [TestMethod]
    public void AProgramThatFontsShare_IsLoadedOnce()
    {
        using FontTestDocument fonts = Embed("/Subtype /TrueType", "/FontFile2 5 0 R", new TrueTypeFontWriter().Map(3, 1, ('A', 1)).Write(), [], null, "<< /Type /Font /Subtype /TrueType /BaseFont /Test /FontDescriptor 4 0 R >>");

        Assert.AreNotSame(fonts.Get(3), fonts.Get(7));
        Assert.AreSame(fonts.Get(3).Face, fonts.Get(7).Face);
    }

    private static byte[] Type1()
    {
        return new Type1FontWriter { Glyphs = new() { ["space"] = "0 300 hsbw endchar", ["A"] = "0 600 hsbw 10 hlineto 10 vlineto closepath endchar" } }.Write();
    }

    private static FontTestDocument Embed(string entries, string key, byte[] first, byte[] second, ListFontProvider? provider = null, string other = "null")
    {
        return new FontTestDocument(
            provider,
            null,
            ($"<< /Type /Font /BaseFont /Test /FontDescriptor 4 0 R {entries} >>", null),
            ($"<< /Type /FontDescriptor /FontName /Test /Flags 32 {key} >>", null),
            ("<< >>", first),
            ("<< >>", second),
            (other, null));
    }
}
