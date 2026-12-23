// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Graphics.Text;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>The faces that the display list gets (T31.12.07).</summary>
[TestClass]
[Requirement("FR-IMP-199")]
public sealed class PdfFontFaceTests
{
    [TestMethod]
    public void TrueType_HasTheOutlinesOfTheProgram_AndTheMetricsOfTheDescriptor()
    {
        using FontTestDocument fonts = Embed("/Ascent 900 /Descent -210 /FontWeight 700 /ItalicAngle -10", new TrueTypeFontWriter().Map(3, 1, ('A', 3)).Write());

        AssertFace(fonts.Get(3), 3, 0.3f, 0.4f, 0.9f, -0.21f, FontProgramFormat.TrueType);

        FontFaceIdentity identity = fonts.Get(3).Face.Identity;
        Assert.AreEqual("Test", identity.Family);
        Assert.AreEqual(700, identity.Weight);
        Assert.AreEqual(FontFaceStyle.Italic, identity.Style);
    }

    [TestMethod]
    public void TrueType_WithoutDescriptorMetrics_HasThoseOfTheProgram()
    {
        using FontTestDocument fonts = Embed(string.Empty, new TrueTypeFontWriter().Map(3, 1, ('A', 3)).Write());

        AssertFace(fonts.Get(3), 3, 0.3f, 0.4f, 0.75f, -0.25f, FontProgramFormat.TrueType);
    }

    [TestMethod]
    public void Type1_BecomesAnOpenTypeProgram()
    {
        byte[] file = new Type1FontWriter { Glyphs = new() { ["A"] = "0 600 hsbw 300 hlineto 300 vlineto -300 hlineto closepath endchar" } }.Write();
        using FontTestDocument fonts = Embed("/Ascent 900 /Descent -210", file);

        AssertFace(fonts.Get(3), 1, 0.3f, 0.6f, 0.9f, -0.21f, FontProgramFormat.Cff);
    }

    [TestMethod]
    public void WithoutAnyFont_TheFaceDrawsNothing()
    {
        using var fonts = new FontTestDocument(null, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        PdfFont font = fonts.Get(3);

        Assert.AreSame(PdfFontFace.Blank, font.Face);
        Assert.AreEqual(1, font.Face.GlyphCount);
        Assert.IsTrue(font.Face.GetOutline(0).IsEmpty);
        Assert.AreEqual("A", font.GetGlyph(new('A', 1)).Text);
        Assert.AreEqual("noFont", fonts.Factory.Substitutions.Single().Reason);
    }

    // The contract of IFontFaceRef: equal identities have equal metrics.
    [TestMethod]
    public void EqualIdentities_AreOneFace()
    {
        byte[] file = new TrueTypeFontWriter().Write();
        using var fonts = new FontTestDocument(
            null,
            null,
            ("<< /Type /Font /Subtype /TrueType /BaseFont /Test /FontDescriptor << /Ascent 900 /Descent -200 /FontFile2 5 0 R >> >>", null),
            ("<< /Type /Font /Subtype /TrueType /BaseFont /Test /FontDescriptor << /Ascent 800 /Descent -100 /FontFile2 6 0 R >> >>", null),
            ("<< >>", file),
            ("<< >>", file));

        Assert.AreEqual(fonts.Get(3).Face.Identity, fonts.Get(4).Face.Identity);
        Assert.AreSame(fonts.Get(3).Face, fonts.Get(4).Face);
        Assert.AreEqual(0.8, fonts.Get(4).Ascent, 1e-9);
    }

    // A square of 300 units from the origin; the program can be loaded again, as the exporters do.
    private static void AssertFace(PdfFont font, uint glyph, float size, float advance, float ascender, float descender, FontProgramFormat format)
    {
        Assert.AreEqual(glyph, font.GetGlyph(new('A', 1)).GlyphId);
        Assert.AreEqual(size, font.Face.GetOutline(glyph).Bounds.Width, 1e-6f);
        Assert.AreEqual(size, font.Face.GetOutline(glyph).Bounds.Height, 1e-6f);
        Assert.AreEqual(advance, font.Face.GetHorizontalAdvance(glyph), 1e-6f);
        Assert.AreEqual(ascender, font.Face.Metrics.Ascender, 1e-6f);
        Assert.AreEqual(descender, font.Face.Metrics.Descender, 1e-6f);
        Assert.AreEqual(format, font.Face.Program.Format);
        Assert.AreEqual(font.Face.GlyphCount, FontFace.Load(font.Face.Program.Bytes).Single().GlyphCount);
    }

    private static FontTestDocument Embed(string entries, byte[] file)
    {
        return new FontTestDocument(
            null,
            null,
            ("<< /Type /Font /Subtype /TrueType /BaseFont /ABCDEF+Test /FontDescriptor 4 0 R >>", null),
            ($"<< /Type /FontDescriptor /FontName /ABCDEF+Test /Flags 32 {entries} /FontFile2 5 0 R >>", null),
            ("<< >>", file));
    }
}
