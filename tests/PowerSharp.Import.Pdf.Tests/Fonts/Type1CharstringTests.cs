// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Text;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>
/// The outlines of Type 1 charstrings (T31.11.06). The expected points follow by hand from the definitions of Adobe Type 1 Font Format, chapters 6 and 8.
/// </summary>
[TestClass]
[Requirement("FR-IMP-188")]
public sealed class Type1CharstringTests
{
    [TestMethod]
    [DataRow("50 800 hsbw 0 100 vstem 0 100 hstem 600 100 hstem 0 hmoveto 700 hlineto 100 vlineto -600 hlineto 500 vlineto 600 hlineto 100 vlineto -700 hlineto closepath endchar",
        800, "M 50,0 L 750,0 L 750,100 L 150,100 L 150,600 L 750,600 L 750,700 L 50,700 Z", DisplayName = "the example C")]
    [DataRow("10 500 hsbw 20 30 rmoveto 40 50 rlineto 5 vmoveto -10 -10 rlineto endchar", 500, "M 30,30 L 70,80 Z M 70,85 L 60,75 Z", DisplayName = "open contours")]
    [DataRow("0 500 hsbw 1 2 3 4 5 6 rrcurveto 10 20 30 40 vhcurveto 10 20 30 40 hvcurveto closepath endchar", 500,
        "M 0,0 C 1,2 4,6 9,12 C 9,22 29,52 69,52 C 79,52 99,82 99,122 Z", DisplayName = "curves")]
    [DataRow("10 20 500 0 sbw 5 hmoveto 10 hlineto 10 vlineto closepath 3 vmoveto 7 hlineto closepath endchar", 500, "M 15,20 L 25,20 L 25,30 Z M 25,33 L 32,33 Z", DisplayName = "sbw; closepath keeps the point")]
    [DataRow("0 1001 2 div hsbw 1 2 div hlineto 2000 vlineto closepath endchar", 500, "M 0,0 L 0.5,0 L 0.5,2000 Z", DisplayName = "div")]
    [DataRow("0 500 hsbw 10 10 rmoveto 20 20 rmoveto endchar", 500, "", DisplayName = "moves only")]
    [DataRow("0 500 hsbw 10 hlineto 4 callsubr closepath endchar", 500, "M 0,0 L 10,0 L 10,30 L 40,30 Z", DisplayName = "nested subroutines")]
    [DataRow("0 500 hsbw 50 hlineto 1 callsubr -35 0 rmoveto 2 callsubr", 500, "", DisplayName = "no endchar")]
    [DataRow("0 500 hsbw 10 hlineto rlineto endchar", 500, "", DisplayName = "missing operands")]
    [DataRow("0 500 hsbw 10 hlineto 9 callsubr endchar", 500, "", DisplayName = "missing subroutine")]
    [DataRow("0 500 hsbw 10 hlineto 6 callsubr endchar", 500, "", DisplayName = "endless recursion")]
    [DataRow("0 500 hsbw 10 hlineto 5 0 div hlineto endchar", 500, "", DisplayName = "division by zero")]
    [DataRow("0 500 hsbw 40000 hlineto endchar", 500, "", DisplayName = "too far away")]
    [DataRow("0 500 hsbw dotsection 1 2 3 4 5 6 hstem3 1 2 3 4 5 6 vstem3 10 hlineto 10 vlineto closepath endchar", 500, "M 0,0 L 10,0 L 10,10 Z", DisplayName = "hints")]
    [DataRow("0 500 hsbw 7 1 3 callothersubr pop callsubr 10 hlineto 10 vlineto closepath endchar", 500, "M 0,0 L 10,0 L 10,10 Z", DisplayName = "hint replacement")]
    [DataRow("0 500 hsbw 1 2 3 3 12 callothersubr 4 1 13 callothersubr 10 hlineto 10 vlineto closepath endchar", 500, "M 0,0 L 10,0 L 10,10 Z", DisplayName = "counter control")]
    public void Outlines(string charstring, double width, string outline)
    {
        string[] subroutines = [.. Type1FontWriter.StandardSubroutines, "30 vlineto 5 callsubr return", "30 hlineto return", "6 callsubr return", "0 20 hstem return"];

        FontFace face = Load(new Type1FontWriter { Glyphs = new() { ["A"] = charstring }, Subroutines = subroutines });

        Assert.AreEqual(outline, FontTestDocument.Outline(face, "A"));
        Assert.AreEqual(width, GetWidth(face, "A"), 0.51);
    }

    // A flex like that of section 8.3: the reference point (150, 0), and two curves whose points are given relative to it.
    [TestMethod]
    public void Flex_DrawsTwoCurves()
    {
        const string Glyph = "0 500 hsbw 100 0 rmoveto 1 callsubr 50 0 rmoveto 2 callsubr -35 0 rmoveto 2 callsubr 10 -10 rmoveto 2 callsubr 25 0 rmoveto 2 callsubr"
            + " 25 0 rmoveto 2 callsubr 10 10 rmoveto 2 callsubr 15 0 rmoveto 2 callsubr 50 200 0 0 callsubr 0 300 rlineto -100 hlineto closepath endchar";

        FontFace face = Load(new Type1FontWriter { Glyphs = new() { ["A"] = Glyph } });

        Assert.AreEqual("M 100,0 C 115,0 125,-10 150,-10 C 175,-10 185,0 200,0 L 200,300 L 100,300 Z", FontTestDocument.Outline(face, "A"));
    }

    // seac: the left sidebearing point of the accent is moved by (adx, ady) from that of the composite (Technical Note #5015, chapter 6).
    [TestMethod]
    [DataRow("20 600 hsbw 30 100 200 65 193 seac", "M 20,0 L 120,0 L 120,100 Z M 120,200 L 130,200 L 130,210 Z")]
    [DataRow("0 600 hsbw 30 100 200 65 193 seac", "M 20,0 L 120,0 L 120,100 Z M 100,200 L 110,200 L 110,210 Z")]
    [DataRow("20 600 hsbw 30 100 200 65 66 seac", "")]
    [DataRow("20 600 hsbw 30 100 200 65 0 seac", "")]
    [DataRow("20 600 hsbw 30 100 200 67 193 seac", "")]
    public void Seac_CombinesTwoGlyphs(string composite, string outline)
    {
        FontFace face = Load(new Type1FontWriter
        {
            Glyphs = new()
            {
                ["Agrave"] = composite,
                ["A"] = "20 700 hsbw 100 hlineto 100 vlineto closepath endchar",
                ["grave"] = "30 300 hsbw 10 hlineto 10 vlineto closepath endchar",
                ["C"] = composite,
            },
        });

        Assert.AreEqual(outline, FontTestDocument.Outline(face, "Agrave"));
        Assert.AreEqual(600, GetWidth(face, "Agrave"), 0.01);
    }

    // Technical Note #5015, section 3.12: a1 b1 and the differences of the second master, weighted with 0.25.
    [TestMethod]
    public void MultipleMasters_AreInterpolated()
    {
        string[] subroutines = [.. Type1FontWriter.StandardSubroutines, "2 14 callothersubr pop return", "4 15 callothersubr pop pop return"];
        FontFace face = Load(new Type1FontWriter
        {
            Extra = "/WeightVector [0.75 0.25] def",
            Subroutines = subroutines,
            Glyphs = new() { ["A"] = "0 500 hsbw 100 40 4 callsubr hlineto 10 20 40 80 5 callsubr rlineto closepath endchar" },
        });

        Assert.AreEqual("M 0,0 L 110,0 L 130,40 Z", FontTestDocument.Outline(face, "A"));
    }

    [TestMethod]
    public void Matrix_IsApplied()
    {
        FontFace face = Load(new Type1FontWriter
        {
            Matrix = "[0.0005 0 0.0001 0.0005 0 0]",
            Glyphs = new() { ["A"] = "0 1200 hsbw 1000 vlineto 1000 hlineto closepath endchar" },
        });

        Assert.AreEqual("M 0,0 L 100,500 L 600,500 Z", FontTestDocument.Outline(face, "A"));
        Assert.AreEqual(600, GetWidth(face, "A"), 0.01);
    }

    [TestMethod]
    public void ADamagedGlyph_LeavesTheOthersAlone()
    {
        var context = new PdfOpenContext();
        byte[] file = new Type1FontWriter { Glyphs = new() { ["A"] = "0 500 hsbw rlineto", ["B"] = "0 500 hsbw 10 hlineto 10 vlineto closepath endchar" } }.Write();

        FontFace face = EmbeddedPrograms.Parse(file, context.Guard)!.Face;

        Assert.AreEqual(string.Empty, FontTestDocument.Outline(face, "A"));
        Assert.AreEqual("M 0,0 L 10,0 L 10,10 Z", FontTestDocument.Outline(face, "B"));
        Assert.AreEqual(1, context.Count("PS3104"));
    }

    private static FontFace Load(Type1FontWriter font)
    {
        return EmbeddedPrograms.Parse(font.Write(), new PdfOpenContext().Guard)!.Face;
    }

    private static double GetWidth(FontFace face, string name)
    {
        Assert.IsTrue(face.TryGetGlyphByName(name, out ushort glyph));
        return ((IFontFaceRef)face).GetHorizontalAdvance(glyph) * 1000.0;
    }
}
