// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;
using System;
using System.Linq;

namespace PowerSharp.Export.Pdf.Tests.Text;

/// <summary>T27.10.04: glyph 0 and restricted fonts as outlines with their text.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class GlyphOutlineFallbackTests
{
    [TestMethod]
    [DataRow(2, 0)]
    [DataRow(3, 0)]
    [DataRow(0, 1)]
    [Requirement("FR-PDF-192")]
    public void Notdef_IsDrawnAndNotShown(int pdfAPart, int pdfUaPart)
    {
        byte[] file = Write(new XmpIdentification { PdfAPart = pdfAPart, PdfAConformance = pdfAPart > 0 ? "B" : null, PdfUaPart = pdfUaPart });
        PageText page = TextFiles.Extract(file);
        Assert.AreEqual("1|2", string.Join('|', page.Codes.Select(static code => code.Code)));
        Assert.AreEqual("A?B", page.Text.Replace("\n", string.Empty, StringComparison.Ordinal));

        // The square (50, 0) to (450, 700) of glyph 0 at size 10 and x = 56: from (56.5, 93) to (60.5, 100), y down.
        Assert.Contains("BDC\n60.5 100 -4 -7 re\nf\nEMC", TextFiles.Content(file));

        Assert.AreEqual(62, page.Codes[1].X, 1e-3);
    }

    [TestMethod]
    public void Notdef_IsShownWithoutAProfile()
    {
        PageText page = TextFiles.Extract(Write(null));
        Assert.AreEqual("1|0|2", string.Join('|', page.Codes.Select(static code => code.Code)));
        Assert.AreEqual("A?B", page.Text.Trim());
    }

    [TestMethod]
    [Requirement("FR-PDF-197")]
    public void RestrictedFont_IsOutlinedWithItsText()
    {
        byte[] file = TextFiles.Write(TextFiles.Page(TextFiles.Run([1, 2], "AB", face: TextFiles.Load(fsType: 2))));
        PageText page = TextFiles.Extract(file);
        Assert.IsEmpty(page.Codes);
        Assert.AreEqual("AB", page.Text.Trim());
        Assert.DoesNotContain("/FontFile", TestDeck.ExportedPdfText(file));
    }

    private static byte[] Write(XmpIdentification? identification)
    {
        return TextFiles.Write(TextFiles.Page(TextFiles.Run([1, 0, 2], "A?B")), identification: identification);
    }
}
