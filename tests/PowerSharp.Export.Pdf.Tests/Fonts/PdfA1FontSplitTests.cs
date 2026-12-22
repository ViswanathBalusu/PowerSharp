// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Tests.Text;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using System;
using System.Linq;

namespace PowerSharp.Export.Pdf.Tests.Fonts;

/// <summary>T27.10.07: under PDF/A-1 a font whose <c>/W</c> array would be too long is written in parts.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PdfA1FontSplitTests
{
    [TestMethod]
    [DataRow(1, 2)]
    [DataRow(2, 1)]
    [Requirement("FR-PDF-210")]
    public void ManyGlyphs_AreSplitUnderPdfA1Only(int part, int fonts)
    {
        // Every other glyph of 6,400, each width different from the ones beside it: three elements for each of 3,199 glyphs.
        SyntheticGlyph[] glyphs = [.. Enumerable.Range(0, 6400).Select(static i => new SyntheticGlyph(300 + (i % 500), [SyntheticTrueTypeFont.Square(50, 0, 250, 700)]))];
        FontFace face = FontFace.Load(SyntheticTrueTypeFont.Build(glyphs: glyphs)).Single();
        uint[] ids = [.. Enumerable.Range(1, 3199).Select(static i => (uint)(i * 2))];
        string text = new([.. ids.Select(static id => (char)(0x4E00 + id))]);
        GlyphRun run = TextFiles.Run(ids, text, [.. ids.Select(static id => (300 + (id % 500)) / 100f)], face: face);

        byte[] file = TextFiles.Write(TextFiles.Page(run), identification: new XmpIdentification { PdfAPart = part, PdfAConformance = "B" });
        PageText page = TextFiles.Extract(file);
        Assert.AreEqual(text, page.Text.Trim());
        Assert.HasCount(fonts, PdfTextExtractor.WidthElements(file));
        Assert.AreEqual(fonts, page.Codes.Select(static code => code.Font).Distinct().Count());
        if (part == 1)
        {
            Assert.IsTrue(PdfTextExtractor.WidthElements(file).All(static count => count <= 8191));
        }

        double x = 50;
        foreach ((ShownCode code, uint id) in page.Codes.Zip(ids))
        {
            Assert.AreEqual((int)id, code.Code);
            Assert.AreEqual(x, code.X, 0.01);
            x += (300 + (id % 500)) / 100f;
        }
    }
}
