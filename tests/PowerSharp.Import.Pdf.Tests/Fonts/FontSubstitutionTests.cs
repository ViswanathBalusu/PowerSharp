// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>The fonts that stand for those of a document (T31.12.08).</summary>
[TestClass]
[Requirement("FR-IMP-201")]
[Requirement("FR-IMP-202")]
public sealed class FontSubstitutionTests
{
    private static readonly ListFontProvider s_provider = new(
        Face("Arial"), Face("Times New Roman"), Face("Courier New"), Face("Comic Sans MS"), Face("Gill Sans MT"), Face("Segoe UI Symbol"));

    [TestMethod]
    [DataRow("GillSansMT", "", "Gill Sans MT", true)]
    [DataRow("ABCDEF+GillSansMT-Bold", "", "Gill Sans MT", true)]
    [DataRow("F1", "/FontFamily (Gill Sans MT)", "Gill Sans MT", true)]
    [DataRow("Unknown", "/Flags 32", "Arial", false)]
    [DataRow("Unknown", "/Flags 34", "Times New Roman", false)]
    [DataRow("Unknown", "/Flags 33", "Courier New", false)]
    [DataRow("Unknown", "/Flags 40", "Comic Sans MS", false)]
    [DataRow("Times-Roman", "", "Times New Roman", false)]
    [DataRow("ZapfDingbats", "", "Segoe UI Symbol", false)]
    public void Find_PrefersTheFamily_ThenTheClass(string name, string entries, string family, bool isSame)
    {
        using var fonts = new FontTestDocument(s_provider, $"<< /Type /Font /Subtype /TrueType /BaseFont /{name} /FontDescriptor << /FontName /{name} {entries} >> >>");

        SubstituteFont substitute = fonts.Get(3).Substitute!;

        Assert.AreEqual(family, substitute.Family);
        Assert.AreEqual(isSame, substitute.IsSameFamily);
        Assert.AreEqual(isSame ? 0 : 1, fonts.Document.Count("PS3108"));
        Assert.HasCount(isSame ? 0 : 1, fonts.Factory.Substitutions);
    }

    // PANOSE: family kind, serif style, weight, proportion.
    [TestMethod]
    [DataRow(new byte[] { 2, 11, 6, 4 }, "Arial")]
    [DataRow(new byte[] { 2, 2, 6, 3 }, "Times New Roman")]
    [DataRow(new byte[] { 2, 7, 3, 9 }, "Courier New")]
    [DataRow(new byte[] { 3, 1, 1, 1 }, "Comic Sans MS")]
    [DataRow(new byte[] { 5, 1, 1, 1 }, "Segoe UI Symbol")]
    [DataRow(new byte[] { 0, 0, 0, 0 }, "Arial")]
    public void EditableText_UsesThePanoseNumbersOfTheProgram(byte[] panose, string family)
    {
        using var fonts = new FontTestDocument(
            s_provider,
            null,
            ("<< /Type /Font /Subtype /TrueType /BaseFont /ABCDEF+Own /FontDescriptor 4 0 R >>", null),
            ("<< /Type /FontDescriptor /FontName /ABCDEF+Own /Flags 4 /FontFile2 5 0 R >>", null),
            ("<< >>", new TrueTypeFontWriter { Panose = [.. panose, 0, 0, 0, 0, 0, 0] }.Map(3, 1, ('A', 1)).Write()));

        PdfFont font = fonts.Get(3);
        Assert.IsNull(font.Substitute);
        Assert.AreEqual(0, fonts.Document.Count("PS3108"));

        Assert.AreEqual(family, fonts.Factory.FindEditable(font).Family);
        Assert.AreEqual(family, fonts.Factory.FindEditable(font).Family);
        Assert.AreEqual(1, fonts.Document.Count("PS3108"));
        Assert.AreEqual("Own", fonts.Factory.Substitutions.Single().RequestedFont);
        Assert.AreEqual("notAvailable", fonts.Factory.Substitutions.Single().Reason);
    }

    [TestMethod]
    public void EachFont_IsReportedOnce()
    {
        using var fonts = new FontTestDocument(
            s_provider,
            "<< /Type /Font /Subtype /TrueType /BaseFont /ABCDEF+Unknown >>",
            "<< /Type /Font /Subtype /TrueType /BaseFont /GHIJKL+Unknown >>",
            "<< /Type /Font /Subtype /TrueType /BaseFont /Unknown-Bold >>");

        _ = fonts.Get(3);
        _ = fonts.Get(4);
        _ = fonts.Get(5);

        Assert.AreEqual(2, fonts.Document.Count("PS3108"));
        Assert.AreEqual("Unknown Unknown-Bold", string.Join(' ', fonts.Factory.Substitutions.Select(s => s.RequestedFont)));
    }

    // The substitute has the widths 0.2 for A and 0.3 for B: the mean deviation is |a - 0.2| + |b - 0.3| over a + b.
    [TestMethod]
    [DataRow(200, 300, true)]
    [DataRow(206, 309, true)]
    [DataRow(194, 306, true)]
    [DataRow(192, 308, false)]
    [DataRow(200, 400, false)]
    public void Hybrid_KeepsTextWithinThreePercent(int first, int second, bool keeps)
    {
        using var fonts = new FontTestDocument(s_provider, $"<< /Type /Font /Subtype /TrueType /BaseFont /Arial /FirstChar 65 /Widths [{first} {second}] >>");
        PdfFont font = fonts.Get(3);

        Assert.AreEqual(keeps, font.Substitute!.KeepsWidths(FontTestDocument.Show(font, 65, 66)));
    }

    [TestMethod]
    public void Hybrid_CountsMissingGlyphs()
    {
        using var fonts = new FontTestDocument(s_provider, "<< /Type /Font /Subtype /TrueType /BaseFont /Arial /FirstChar 65 /Widths [200 300 500] >>");
        PdfFont font = fonts.Get(3);

        Assert.AreEqual(0.5, font.Substitute!.GetWidthDeviation(FontTestDocument.Show(font, 65, 66, 67)), 1e-6);
        Assert.AreEqual(0, font.Substitute.GetWidthDeviation([]));
    }

    private static FontFace Face(string family)
    {
        return new TrueTypeFontWriter { Family = family }.Map(3, 1, ('A', 1), ('B', 2), (0x2701, 3)).Load();
    }
}
