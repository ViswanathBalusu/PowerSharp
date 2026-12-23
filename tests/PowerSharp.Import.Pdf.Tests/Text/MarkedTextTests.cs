// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Text;

/// <summary>Tests of <see cref="MarkedText"/> and of vertical fonts (T31.13.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MarkedTextTests
{
    [TestMethod]
    [Requirement("FR-IMP-224")]
    [DataRow("/Span << /ActualText (xyz) >> BDC [(A) 5 (B)] TJ (C) Tj EMC (A) Tj", "xyz,||A", DisplayName = "Over the parts of TJ and the next operator")]
    [DataRow("/Span << /ActualText () >> BDC (A) Tj EMC (B) Tj", "|B", DisplayName = "Empty")]
    [DataRow("/Span << /ActualText (x) >> BDC (A) Tj /Span << /ActualText (y) >> BDC (B) Tj EMC (C) Tj EMC", "x||", DisplayName = "The outer text replaces the inner one")]
    [DataRow("/Span << /ActualText (x) >> BDC (A) Tj EMC /Span << /ActualText (x) >> BDC (B) Tj EMC", "x|x", DisplayName = "Two sequences")]
    public void ActualText_ReplacesTheTextOfItsSequence(string content, string expected)
    {
        using PdfContentRun run = TextRun.Open($"BT /F 10 Tf {content} ET");
        Assert.AreEqual(expected, run.Texts());
    }

    [TestMethod]
    [Requirement("FR-IMP-226")]
    public void Artifacts_AreFlagged()
    {
        using PdfContentRun run = TextRun.Open("BT /F 10 Tf /Artifact BMC /Span BMC (A) Tj EMC EMC (B) Tj ET");
        Assert.AreEqual((true, false), (run.Mark().IsArtifact, run.Mark(1).IsArtifact));
    }

    [TestMethod]
    [Requirement("FR-IMP-225")]
    public void VerticalText_GoesDown()
    {
        // Hiragana a and i in UTF-16. The default vertical metrics are 1 em down, from an origin at half the width and 0.88 em up.
        using PdfContentRun run = TextRun.Open(
            "BT /V 10 Tf 100 200 Td 0 Tc [<3042> 100 <3044>] TJ -2 Tc (\\060\\102) Tj (\\060\\102) Tj ET", string.Empty, null,
            ("null", null), ("null", null), ("null", null), ("null", null),
            ("<< /Type /Font /Subtype /Type0 /BaseFont /Unknown /Encoding /UniJIS-UTF16-V /DescendantFonts [<< /Type /Font /Subtype /CIDFontType0 /BaseFont /Unknown /DW 1000"
            + " /CIDSystemInfo << /Registry (Adobe) /Ordering (Japan1) /Supplement 6 >> >>] >>", null));

        // 200 - 8.8; then 10 down and 1 for the adjustment; then 10; then 12 because of the spacing.
        Assert.AreEqual("95,191.2 95,180.2 | 95,170.2 | 95,158.2", run.Origins());
        Assert.AreEqual("\u3042,\u3044|\u3042|\u3042", run.Texts());
        Assert.IsTrue(run.Mark().IsVertical);
        PdfPoint advance = run.Mark().Glyphs[0].Advance;
        Assert.AreEqual((0d, -10d), (advance.X, Math.Round(advance.Y, 9)));
    }
}
