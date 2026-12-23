// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Document;

/// <summary>Tests of <see cref="PageGeometry"/> (T31.06.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-101")]
[Requirement("FR-IMP-102")]
[Requirement("FR-IMP-103")]
public sealed class PageGeometryTests
{
    private static PageGeometry Read(string entries, object box, int recovered)
    {
        using var document = PdfTestDocument.Open("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] >>", $"<< /Type /Page {entries} >>");
        var result = PageGeometry.Read(document.Document.Pages.Pages.Single(), document.Store, (PdfPageBox)box);
        Assert.AreEqual(recovered, document.Count("PS3104"));
        return result;
    }

    [TestMethod]
    [DataRow("/MediaBox [10 20 110 220]", PdfPageBox.CropBox, 10, 20, 110, 220, 0)]
    [DataRow("/MediaBox [110 20 10 220]", PdfPageBox.MediaBox, 10, 20, 110, 220, 0)]
    [DataRow("/MediaBox [110 220 10 20]", PdfPageBox.MediaBox, 10, 20, 110, 220, 0)]
    [DataRow("/MediaBox [0 0 100 200] /CropBox [90 50 -10 20]", PdfPageBox.CropBox, 0, 20, 90, 50, 0)]
    [DataRow("/MediaBox [0 0 100 200] /CropBox [90 50 -10 20]", PdfPageBox.MediaBox, 0, 0, 100, 200, 0)]
    [DataRow("/MediaBox [0 0 100 200] /CropBox [10 10 90 90] /TrimBox [20 20 80 300]", PdfPageBox.TrimBox, 20, 20, 80, 200, 0)]
    [DataRow("/MediaBox [0 0 100 200] /CropBox [10 10 90 90] /BleedBox [1 1 2 2]", PdfPageBox.BleedBox, 1, 1, 2, 2, 0)]
    [DataRow("/MediaBox [0 0 100 200] /CropBox [10 10 90 90] /ArtBox [1 1 2 3]", PdfPageBox.ArtBox, 1, 1, 2, 3, 0)]
    [DataRow("/MediaBox [0 0 100 200] /CropBox [10 10 90 90]", PdfPageBox.ArtBox, 10, 10, 90, 90, 0)]
    [DataRow("/MediaBox [0 0 100 200] /CropBox [10 10 90 90] /ArtBox [5 5 5 9]", PdfPageBox.ArtBox, 10, 10, 90, 90, 1)]
    [DataRow("/MediaBox [0 0 100 200] /CropBox [300 0 400 10]", PdfPageBox.CropBox, 0, 0, 100, 200, 0)]
    [DataRow("/MediaBox [0 0 100 200] /CropBox [1 2 3]", PdfPageBox.CropBox, 0, 0, 100, 200, 1)]
    [DataRow("/CropBox [0 0 100 100]", PdfPageBox.CropBox, 0, 0, 100, 100, 1)]
    [DataRow("", PdfPageBox.CropBox, 0, 0, 612, 792, 1)]
    [DataRow("/MediaBox [0 0 0 0]", PdfPageBox.CropBox, 0, 0, 612, 792, 2)]
    [DataRow("/MediaBox [0 0 1e300 10]", PdfPageBox.CropBox, 0, 0, 612, 792, 3)]
    public void Boxes_FallBack(string entries, object box, double x0, double y0, double x1, double y1, int recovered)
    {
        Assert.AreEqual(new PdfRectangle(x0, y0, x1, y1), Read(entries, box, recovered).Box);
    }

    [TestMethod]
    [DataRow("0", 0, 0)]
    [DataRow("90", 90, 0)]
    [DataRow("-90", 270, 0)]
    [DataRow("450", 90, 0)]
    [DataRow("180.0", 180, 0)]
    [DataRow("-3600000000000000", 0, 0)]
    [DataRow("44", 0, 1)]
    [DataRow("46", 90, 1)]
    [DataRow("-100", 270, 1)]
    [DataRow("359", 0, 1)]
    [DataRow("(90)", 0, 1)]
    public void Rotation_IsNormalized(string rotate, int expected, int recovered)
    {
        PageGeometry geometry = Read("/MediaBox [0 0 100 200] /Rotate " + rotate, PdfPageBox.CropBox, recovered);
        Assert.AreEqual(expected, geometry.Rotation);
        Assert.AreEqual(expected is 90 or 270 ? (200.0, 100.0) : (100.0, 200.0), (geometry.Width, geometry.Height));
    }

    [TestMethod]
    [DataRow("2.5", 2.5, 0)]
    [DataRow("0", 1, 1)]
    [DataRow("-1", 1, 1)]
    [DataRow("1000000", 1, 1)]
    [DataRow("/x", 1, 1)]
    public void UserUnit_ScalesTheSize(string unit, double expected, int recovered)
    {
        PageGeometry geometry = Read("/MediaBox [0 0 100 200] /UserUnit " + unit, PdfPageBox.CropBox, recovered);
        Assert.AreEqual(expected, geometry.UserUnit);
        Assert.AreEqual((100 * expected, 200 * expected), (geometry.Width, geometry.Height));
    }
}
