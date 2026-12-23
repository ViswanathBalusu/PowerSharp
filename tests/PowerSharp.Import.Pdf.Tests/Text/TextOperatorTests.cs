// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Text;

/// <summary>Tests of <see cref="TextOperators"/>, <see cref="TextPosition"/> and <see cref="VerticalText"/> (T31.13.01). The origins are computed by hand from section 9.4.4.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-220")]
[Requirement("FR-IMP-221")]
public sealed class TextOperatorTests
{
    [TestMethod]
    [DataRow("100 200 Td (AB) Tj", "100,200 105,200", DisplayName = "Td and Tj")]
    [DataRow("100 200 Td [(A) 100 (B) -50 (C)] TJ", "100,200 104,200 110.5,200", DisplayName = "Adjustments of TJ")]
    [DataRow("100 200 Td 50 Tz [(A) 100 (B)] TJ", "100,200 102,200", DisplayName = "Tz scales widths and adjustments")]
    [DataRow("100 200 Td 1 Tc 2 Tw (A B) Tj", "100,200 106,200 111.5,200", DisplayName = "Tc and Tw")]
    [DataRow("100 200 Td 12 TL (A) '", "100,188", DisplayName = "'")]
    [DataRow("100 200 Td 12 TL 2 1 (A B) \"", "100,188 106,188 111.5,188", DisplayName = "\"")]
    [DataRow("100 200 Td 5 -14 TD (AA) Tj T* (B) Tj", "105,186 110,186 | 105,172", DisplayName = "TD sets the leading")]
    [DataRow("2 0 0 2 5 6 Tm (AB) Tj 1 1 Td (A) Tj", "5,6 15,6 | 7,8", DisplayName = "Tm, and Td in its space")]
    [DataRow("0 1 -1 0 5 6 Tm (AB) Tj", "5,6 5,11", DisplayName = "Turned")]
    [DataRow("100 200 Td 3 Ts (A) Tj 0 Ts (B) Tj", "100,203 | 105,200", DisplayName = "Ts")]
    [DataRow("100 200 Td (A) Tj (B) Tj", "100,200 | 105,200", DisplayName = "Text goes on")]
    public void Origins_FollowTheOperators(string content, string expected)
    {
        using PdfContentRun run = TextRun.Open($"BT /F 10 Tf {content} ET");
        Assert.AreEqual(expected, run.Origins());
    }

    [TestMethod]
    public void TextObjects_ResetTheMatricesAndKeepTheState()
    {
        using PdfContentRun run = TextRun.Open("2 0 0 2 10 20 cm BT /F 10 Tf 1 Tc 5 5 Td (AB) Tj ET BT (AB) Tj ET q BT 3 Tc (AB) Tj ET Q BT (AB) Tj ET");
        Assert.AreEqual("20,30 32,30 | 10,20 22,20 | 10,20 26,20 | 10,20 22,20", run.Origins());
    }

    [TestMethod]
    public void Forms_HaveTheirOwnTextPosition()
    {
        using PdfContentRun run = TextRun.Open(
            "BT /F 10 Tf 5 5 Td /X Do (A) Tj ET", "/XObject << /X 5 0 R >>", null, ("<< /Subtype /Form >>", "BT 7 7 Td (B) Tj ET"u8.ToArray()));
        Assert.AreEqual("7,7 | 5,5", run.Origins());
    }

    [TestMethod]
    public void TextWithoutAFont_IsSkipped()
    {
        using PdfContentRun run = TextRun.Open("BT (A) Tj /Missing 5 Tf (A) Tj ET");
        Assert.IsEmpty(run.Page.Marks);
        run.AssertReported(("PS3104", 2), ("PS3107", 1));
    }

    [TestMethod]
    [Requirement("FR-IMP-503")]
    public void Glyphs_EndAtTheLimit()
    {
        using PdfContentRun run = TextRun.Open("BT /F 10 Tf (AAA) Tj (AAA) Tj (AAA) Tj ET 0 0 1 1 re f", limits: new PdfImportLimits { MaxGlyphsPerPage = 4 });
        Assert.AreEqual("A,A,A|A", run.Texts());
        Assert.IsTrue(run.Page.IsTruncated);
        Assert.AreEqual(1, run.Document.Count("PS3119"));
    }
}
