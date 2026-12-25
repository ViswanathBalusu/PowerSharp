// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Conversion;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of the choice of a mode for each page (T31.20.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-277")]
public sealed class AutoModeSelectorTests
{
    private const string Shapes = "1 0 0 rg 0 0 20 20 re f 0 1 0 rg 30 0 20 20 re f 0 0 1 rg 60 0 20 20 re f";
    private const string Pattern = "/Resources << /Pattern << /T 3 0 R >> /Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >>";

    private static string Image(int width, int height)
    {
        return $"q {width} 0 0 {height} 0 0 cm BI /W 1 /H 1 /BPC 8 /CS /G ID x EI Q ";
    }

    private static ImportedUnitReport Import(string content, int most = 5000, bool hasRasterizer = true)
    {
        byte[] pdf = PdfPagesFile.Create(
            string.Empty, [(content, Pattern)],
            ("<< /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 4 4] /XStep 4 /YStep 4 /Resources << >> >>", "1 0 0 rg 0 0 2 2 re f"u8.ToArray()));
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(
            presentation, pdf, new PdfImportOptions { Mode = PdfImportMode.Auto, MaxShapesPerSlide = most, Rasterizer = hasRasterizer ? ListRun.CreateRasterizer : null });
        Assert.IsFalse(result.Report.DiagnosticCounts.ContainsKey("PS3114"), "A choice is no fallback.");
        return result.Report.Units.Single();
    }

    [TestMethod]
    [DataRow(3, "editable", null)]
    [DataRow(2, "pictureWithText", "shapeLimit")]
    public void TooManyShapes_MakeAPicture(int most, string mode, string? reason)
    {
        ImportedUnitReport unit = Import(Shapes, most);
        Assert.AreEqual((mode, reason), (unit.ModeUsed, unit.FallbackReason));
    }

    // The page has 200 by 100 points. The two areas of the third row are the same, so they count once.
    [TestMethod]
    [DataRow("/Pattern cs /T scn 0 0 48 100 re f", "editable", null)]
    [DataRow("/Pattern cs /T scn 0 0 52 100 re f", "pictureWithText", "rasterArea")]
    [DataRow("/Pattern cs /T scn 0 0 30 100 re f 0 0 30 99 re f", "editable", null)]
    [DataRow("/Pattern cs /T scn 0 0 30 100 re f 100 0 30 100 re f", "pictureWithText", "rasterArea")]
    [DataRow("0 0 20 100 re W n /Pattern cs /T scn 0 0 200 100 re f", "editable", null)]
    public void MuchThatHasToBeDrawn_MakesAPicture(string content, string mode, string? reason)
    {
        ImportedUnitReport unit = Import(content);
        Assert.AreEqual((mode, reason), (unit.ModeUsed, unit.FallbackReason));
    }

    [TestMethod]
    [DataRow(104, "", "pictureWithText", "imageOnly")]
    [DataRow(96, "", "editable", null)]
    [DataRow(200, "BT /F 10 Tf 10 10 Td (A) Tj ET", "editable", null)]
    [DataRow(200, "BT /F 10 Tf 3 Tr 10 10 Td (A) Tj ET", "editable", null)]
    public void AScan_IsAPicture(int width, string more, string mode, string? reason)
    {
        ImportedUnitReport unit = Import(Image(width, 100) + more);
        Assert.AreEqual((mode, reason), (unit.ModeUsed, unit.FallbackReason));
    }

    [TestMethod]
    [DataRow("q 200 0 0 100 0 0 cm BI /W 1 /H 1 /BPC 8 /CS /G ID x EI Q")]
    [DataRow("/Pattern cs /T scn 0 0 200 100 re f")]
    [DataRow(Shapes)]
    public void WithoutARasterizer_PagesAreEditable(string content)
    {
        ImportedUnitReport unit = Import(content, 2, hasRasterizer: false);
        Assert.AreEqual(("editable", null), (unit.ModeUsed, unit.FallbackReason));
    }

    [TestMethod]
    public void TheGrid_MeasuresTheUnion()
    {
        var grid = new CoverageGrid(new PdfRectangle(100, 100, 300, 200));
        Assert.AreEqual(0, grid.Fraction);
        grid.Add(new PdfRectangle(0, 0, 200, 150));
        Assert.AreEqual(0.25, grid.Fraction);
        grid.Add(new PdfRectangle(150, 100, 200, 150));
        grid.Add(new PdfRectangle(400, 100, 500, 200));
        Assert.AreEqual(0.25, grid.Fraction);
        grid.Add(new PdfRectangle(150, 0, 250, 500));
        Assert.AreEqual(0.625, grid.Fraction);
        grid.Add(new PdfRectangle(-1e30, -1e30, 1e30, 1e30));
        Assert.AreEqual(1, grid.Fraction);
        var empty = new CoverageGrid(default);
        empty.Add(new PdfRectangle(0, 0, 9, 9));
        Assert.AreEqual(0, empty.Fraction);
    }
}
