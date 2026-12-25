// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Conversion.Tests.Import;

/// <summary>Tests of the comparison of imported slides with their pages (T31.20.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-282")]
public sealed class RenderingFidelityProbeTests
{
    // Shapes in three colors over the page of 200 by 100 points.
    private const string Shapes = "1 0 0 rg 10 10 60 30 re f 0 0 1 rg 80 40 50 50 re f 0 0.5 0 RG 4 w 140 10 m 190 90 l S";

    // A function of the place, which no gradient of a slide can show; without a rasterizer it is lost, here there are too many shapes.
    private static byte[] CreatePdf(string content)
    {
        var file = new StringBuilder("%PDF-1.7\n");
        int[] offsets = new int[5];
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Contents 4 0 R >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
        ];
        for (int i = 0; i < objects.Length; i++)
        {
            offsets[i + 1] = file.Length;
            _ = file.Append(System.Globalization.CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        int table = file.Length;
        _ = file.Append("xref\n0 5\n0000000000 65535 f \n");
        foreach (int offset in offsets.Skip(1))
        {
            _ = file.Append(System.Globalization.CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        return Encoding.ASCII.GetBytes(file.Append(System.Globalization.CultureInfo.InvariantCulture, $"trailer << /Size 5 /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n").ToString());
    }

    private static PdfImportOptions Options()
    {
        return new PdfImportOptions
        {
            Rasterizer = static blobs => new ManagedRasterBackend(
                new RasterBackendOptions { ImageMaterializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs }) }),
            FidelityProbe = new RenderingFidelityProbe(),
        };
    }

    [TestMethod]
    public void AnExactPageScoresHigherThanADegradedOne()
    {
        using var presentation = Presentation.Create();
        byte[] pdf = CreatePdf(Shapes);
        double exact = PdfImporter.ImportPages(presentation, pdf, Options()).Report.Units[0].FidelityScore!.Value;
        Assert.IsGreaterThan(0.98, exact);
        Assert.IsLessThanOrEqualTo(1, exact);

        // A picture of ten pixels for each inch.
        double coarse = PdfImporter.ImportPages(presentation, pdf, Options() with { Mode = PdfImportMode.Picture, Picture = new PagePictureOptions(10) }).Report.Units[0].FidelityScore!.Value;
        Assert.IsLessThan(exact - 0.05, coarse);
        Assert.IsGreaterThan(0, coarse);
    }

    // The page lies in the middle of a slide of another shape.
    [TestMethod]
    [DataRow(PageFit.Contain)]
    [DataRow(PageFit.Cover)]
    [DataRow(PageFit.Stretch)]
    [DataRow(PageFit.None)]
    public void TheComparison_IsOfThePartWithThePage(PageFit fit)
    {
        using var presentation = Presentation.Create();
        presentation.SetSlideSize(new SlideSize(Primitives.Length.FromPoints(150), Primitives.Length.FromPoints(150)));
        PdfImportOptions options = Options() with { Fit = fit, ResizeSlides = false };
        Assert.IsGreaterThan(0.97, PdfImporter.ImportPages(presentation, CreatePdf(Shapes), options).Report.Units[0].FidelityScore!.Value);
    }

    [TestMethod]
    public void AnAreaThatCannotBeCompared_HasNoScore()
    {
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, CreatePdf(Shapes));
        using RenderedImage picture = result.Slides[0].RenderToImage();
        using var file = new System.IO.MemoryStream();
        picture.Save(file);
        var probe = new RenderingFidelityProbe();
        Assert.IsNull(probe.Measure(result.Slides[0], file.ToArray(), default, CancellationToken.None));
        Assert.IsNull(probe.Measure(result.Slides[0], file.ToArray(), new RectangleF(199, 0, 200, 100), CancellationToken.None));
        Assert.AreEqual(1, probe.Measure(result.Slides[0], file.ToArray(), new RectangleF(0, 0, 200, 100), CancellationToken.None)!.Value, 1e-9);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => probe.Measure(null!, file.ToArray(), default, CancellationToken.None));
    }

    // The library has its own code for the index, because that of the tests is not shipped.
    [TestMethod]
    [Requirement("FR-TST-141")]
    public void TheIndex_IsThatOfTheTests()
    {
        const int Width = 37;
        const int Height = 23;
        var random = new Random(7);
        double[] first = [.. Enumerable.Range(0, Width * Height).Select(_ => (double)random.Next(256))];
        double[] second = [.. first.Select(value => Math.Clamp(value + random.Next(-40, 40), 0, 255))];
        double expected = Ssim.Compute(first, second, Width, Height);
        Assert.IsGreaterThan(0, expected);
        Assert.IsLessThan(1, expected);
        Assert.AreEqual(expected, StructuralSimilarity.Compute(first, second, Width, Height), 1e-12);
        Assert.AreEqual(1, StructuralSimilarity.Compute(first, first, Width, Height), 1e-12);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StructuralSimilarity.Compute(new double[100], new double[100], 10, 10));
        _ = Assert.ThrowsExactly<ArgumentException>(() => StructuralSimilarity.Compute(first, new double[5], Width, Height));
    }
}
