// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Text;

/// <summary>Tests of <see cref="TextMark"/> and <see cref="TextMarkBuilder"/> (T31.13.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-222")]
public sealed class TextMarkTests
{
    private const string Type3 = "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1000 1000] /FontMatrix [0.001 0 0 0.001 0 0] /CharProcs << /a 5 0 R /b 6 0 R >>"
        + " /Encoding << /Differences [65 /a /b] >> /FirstChar 65 /LastChar 66 /Widths [500 600] >>";

    private static double Degrees(double angle)
    {
        return Math.Round(angle * 180 / Math.PI, 3);
    }

    [TestMethod]
    [DataRow("1 0 0 1 0 0", 10d, 0d, 0d, 1d, false, DisplayName = "Plain")]
    [DataRow("0 2 -2 0 0 0", 20d, 90d, 0d, 1d, false, DisplayName = "Turned and scaled")]
    [DataRow("2 0 0 4 0 0", 40d, 0d, 0d, 0.5, false, DisplayName = "Narrow")]
    [DataRow("1 0 0.26794919 1 0 0", 10d, 0d, 15d, 1d, false, DisplayName = "Leaning")]
    [DataRow("0 1 -1 0.26794919 0 0", 10d, 90d, 15d, 1d, false, DisplayName = "Turned and leaning")]
    [DataRow("1 0 0 -1 0 0", 10d, 0d, 0d, 1d, true, DisplayName = "Upside down")]
    public void TheGeometry_ComesFromTheMatrix(string matrix, double size, double angle, double shear, double scale, bool isMirrored)
    {
        using PdfContentRun run = TextRun.Open($"BT /F 10 Tf {matrix} Tm (A) Tj ET");
        TextMark mark = run.Mark();
        Assert.AreEqual((size, angle, shear, scale, isMirrored), (Math.Round(mark.Size, 5), Degrees(mark.Angle), Degrees(mark.Shear), Math.Round(mark.HorizontalScale, 5), mark.IsMirrored));
    }

    [TestMethod]
    public void AMark_HasItsPartOfTheState()
    {
        using PdfContentRun run = TextRun.Open(
            "0 0 50 60 re W n /G gs 1 0 0 rg 0 0 1 RG 3 w /P << /MCID 7 /Lang (de) >> BDC 2 0 0 2 0 0 cm BT /F 10 Tf 2 Tr 1 Tc 3 Ts (AB) Tj ET EMC",
            "/ExtGState << /G << /ca 0.5 /CA 0.25 /BM /Multiply >> >>");
        TextMark mark = run.Mark();

        Assert.AreEqual((new PdfRgb(255, 0, 0), new PdfRgb(0, 0, 255)), (mark.Fill!.Color, mark.Stroke!.Paint.Color));
        Assert.AreEqual((0.5, 0.25, 3d, PdfBlendMode.Multiply), (mark.Alpha, mark.Stroke.Alpha, mark.Stroke.Width, mark.BlendMode));
        Assert.AreEqual(new PdfRectangle(0, 0, 50, 60), mark.Clip!.Bounds);
        Assert.AreEqual((7, "de", false), (mark.Scope!.Mcid, mark.Scope.Language, mark.IsArtifact));
        Assert.AreEqual((2, 20d, 2d, 6d), (mark.Mode, mark.Size, mark.CharacterSpacing, mark.Rise));
        Assert.AreEqual("Unknown", mark.Font.Names.Family);
        Assert.AreEqual("A,B", run.Texts());
        Assert.AreEqual(new PdfPoint(12, 0), mark.Glyphs[0].Advance);
        Assert.AreEqual(0.6, mark.Glyphs[1].Width);
    }

    [TestMethod]
    public void HiddenText_MovesOnWithoutAMark()
    {
        (string, byte[]?)[] objects = PdfTestDocument.PageObjects(
            "BT /F 10 Tf /OC /Off BDC (AB) Tj EMC (C) Tj ET"u8.ToArray(), $"/Font << /F {TextRun.Font} >> /Properties << /Off 5 0 R >>", ("<< /Type /OCG >>", null));
        objects[0] = ("<< /Type /Catalog /Pages 2 0 R /OCProperties << /D << /OFF [5 0 R] >> >> >>", null);
        using var document = PdfTestDocument.Open(null, objects);
        PageContent content = new ContentInterpreter(document.Document).Interpret(document.Document.Pages.Pages.Single());

        Assert.AreEqual(new PdfPoint(11, 0), ((TextMark)content.Marks.Single()).Glyphs.Single().Origin);
        Assert.AreEqual(1, document.Count("PS3116"));
    }

    [TestMethod]
    public void TheBoxOfAGlyph_GoesFromTheDescentToTheAscent()
    {
        using PdfContentRun run = TextRun.Open("BT /F 10 Tf 0 1 -1 0 50 60 Tm (A) Tj ET");
        TextMark mark = run.Mark();
        var box = new PdfPoint[4];
        mark.GetBox(mark.Glyphs[0], box);
        Assert.AreEqual("52,60 52,65 42,65 42,60", string.Join(' ', box.Select(static p => FormattableString.Invariant($"{p.X:0.###},{p.Y:0.###}"))));
    }

    [TestMethod]
    [Requirement("FR-IMP-191")]
    public void Type3Glyphs_AreDrawnOnceInTheirOwnSpace()
    {
        using PdfContentRun run = TextRun.Open(
            "1 0 0 rg /G gs BT /T 10 Tf 5 5 Td (ABA) Tj ET", "/ExtGState << /G << /ca 0.5 >> >>", null,
            ("<< >>", "500 0 0 0 500 500 d1 0 1 0 rg 0 0 500 500 re f"u8.ToArray()), ("<< >>", "600 0 d0 0 1 0 rg 0 0 100 100 re f"u8.ToArray()), ("null", null), (Type3, null));
        TextMark mark = run.Mark();

        Assert.AreEqual("5,5 10,5 16,5", run.Origins());
        Assert.AreSame(mark.Glyphs[0].Drawing, mark.Glyphs[2].Drawing);
        var first = (PathMark)mark.Glyphs[0].Drawing!.Marks.Single();
        Assert.AreEqual((new PdfRectangle(0, 0, 0.5, 0.5), new PdfRgb(255, 0, 0), 1d), (first.Path.Bounds, first.Fill!.Color, first.Alpha));
        Assert.AreEqual(new PdfRgb(0, 255, 0), ((PathMark)mark.Glyphs[1].Drawing!.Marks.Single()).Fill!.Color);
        Assert.AreEqual(new PdfMatrix(10, 0, 0, 10, 16, 5), mark.GetGlyphMatrix(mark.Glyphs[2]));
        Assert.AreEqual(0.5, mark.Alpha);
    }
}
