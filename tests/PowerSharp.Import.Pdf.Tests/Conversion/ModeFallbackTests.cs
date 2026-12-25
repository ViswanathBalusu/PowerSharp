// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of the modes that pages fall back to, and of modes that need a rasterizer (T31.19.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-278")]
[Requirement("FR-IMP-279")]
public sealed class ModeFallbackTests
{
    // Three areas of different colors that do not become one shape.
    private const string Content = "1 0 0 rg 0 0 20 20 re f 0 1 0 rg 30 0 20 20 re f 0 0 1 rg 60 0 20 20 re f";

    private static readonly byte[] s_file = PdfPagesFile.Create(Content);

    [TestMethod]
    [DataRow(3, "editable", null, 3, 0)]
    [DataRow(2, "pictureWithText", "shapeLimit", 0, 1)]
    public void APageWithTooManyShapes_BecomesAPicture(int most, string mode, string? reason, int shapes, int pictures)
    {
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(
            presentation, s_file, new PdfImportOptions { MaxShapesPerSlide = most, Rasterizer = ListRun.CreateRasterizer });
        ImportedUnitReport unit = result.Report.Units.Single();
        Assert.AreEqual((mode, reason, shapes, pictures), (unit.ModeUsed, unit.FallbackReason, unit.Shapes, unit.Pictures));
        Assert.AreEqual(reason is null ? 0 : 1, result.Report.DiagnosticCounts.GetValueOrDefault("PS3114"));
        Assert.HasCount(shapes + pictures, result.Slides[0].Shapes.Shapes);
    }

    [TestMethod]
    public void WithoutARasterizer_TheFirstShapesAreKept()
    {
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, s_file, new PdfImportOptions { MaxShapesPerSlide = 2 });
        ImportedUnitReport unit = result.Report.Units.Single();
        Assert.AreEqual(("editable", null, 2), (unit.ModeUsed, unit.FallbackReason, unit.Shapes));
        Assert.AreEqual(1, result.Report.DiagnosticCounts["PS3119"]);
        Assert.IsFalse(result.Report.DiagnosticCounts.ContainsKey("PS3114"));
        Assert.HasCount(2, result.Slides[0].Shapes.Shapes);
    }

    [TestMethod]
    [DataRow(PdfImportMode.Picture)]
    [DataRow(PdfImportMode.PictureWithText)]
    public void APictureModeWithoutARasterizer_FailsBeforeChanges(PdfImportMode mode)
    {
        using var presentation = Presentation.Create();
        long version = presentation.Version;
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => PdfImporter.ImportPages(presentation, s_file, new PdfImportOptions { Mode = mode }));
        Assert.AreEqual(version, presentation.Version);
        Assert.IsEmpty(presentation.Slides);
    }

    [TestMethod]
    [Requirement("FR-IMP-229")]
    [Requirement("FR-IMP-282")]
    [DataRow(true)]
    [DataRow(false)]
    public void ARecognizerOrAProbeWithoutARasterizer_FailsBeforeChanges(bool isRecognizer)
    {
        using var presentation = Presentation.Create();
        long version = presentation.Version;
        PdfImportOptions options = isRecognizer
            ? new PdfImportOptions { TextRecognizer = new FakeRecognizer() }
            : new PdfImportOptions { FidelityProbe = new FakeProbe(1) };
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => PdfImporter.ImportPages(presentation, s_file, options));
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    [Requirement("FR-IMP-282")]
    [DataRow(PdfImportMode.Editable)]
    [DataRow(PdfImportMode.Picture)]
    public void TheProbe_GetsTheCompleteSlideAndThePage(PdfImportMode mode)
    {
        using var presentation = Presentation.Create();
        var probe = new FakeProbe(0.5);
        PdfImportResult result = PdfImporter.ImportPages(
            presentation, PdfPagesFile.Create(Content, "0 0 9 9 re f"), new PdfImportOptions { Mode = mode, Rasterizer = ListRun.CreateRasterizer, FidelityProbe = probe });
        Assert.AreSequenceEqual(new double?[] { 0.5, 0.5 }, result.Report.Units.Select(static unit => unit.FidelityScore));
        Assert.AreSequenceEqual([mode == PdfImportMode.Editable ? 3 : 1, 1], probe.Shapes);
        Assert.AreEqual(new Primitives.Geometry.RectangleF(0, 0, 200, 100), probe.Area);
        using var page = Imaging.RasterImage.Decode(probe.Page);
        Assert.AreEqual((267, 133), (page.Width, page.Height));
        Assert.IsNull(PdfImporter.ImportPages(presentation, s_file).Report.Units[0].FidelityScore);
        probe.Score = double.NaN;
        PdfImportResult invalid = PdfImporter.ImportPages(presentation, s_file, new PdfImportOptions { Rasterizer = ListRun.CreateRasterizer, FidelityProbe = probe });
        Assert.IsNull(invalid.Report.Units[0].FidelityScore);
    }

    [TestMethod]
    [DataRow(PdfImportMode.Picture, "picture")]
    [DataRow(PdfImportMode.PictureWithText, "pictureWithText")]
    public void APictureMode_MakesOnePictureOfThePage(PdfImportMode mode, string token)
    {
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, s_file, new PdfImportOptions { Mode = mode, Rasterizer = ListRun.CreateRasterizer });
        var picture = (PictureFrame)result.Slides[0].Shapes.Shapes.Single();
        Assert.AreEqual(Primitives.Length.FromPoints(200), picture.Transform!.Extent!.Value.Width);
        Assert.AreEqual(token, result.Report.Units[0].ModeUsed);
    }

    // The page is twice as wide as high and the slide is square, so the picture would be twice as wide as the slide.
    [TestMethod]
    [Requirement("FR-IMP-273")]
    [DataRow(PageFit.Cover, 100, 100)]
    [DataRow(PageFit.Contain, 100, 50)]
    [DataRow(PageFit.Stretch, 100, 100)]
    [DataRow(PageFit.None, 200, 100)]
    public void ThePicture_HasItsFitAndIsCutToTheSlideWhenItCovers(PageFit fit, double width, double height)
    {
        using var presentation = Presentation.Create();
        presentation.SetSlideSize(new SlideSize(Primitives.Length.FromPoints(100), Primitives.Length.FromPoints(100)));
        PdfImportResult result = PdfImporter.ImportPages(
            presentation, s_file, new PdfImportOptions { Mode = PdfImportMode.Picture, Fit = fit, ResizeSlides = false, Rasterizer = ListRun.CreateRasterizer });
        Primitives.Geometry.Size2D size = result.Slides[0].Shapes.Shapes.Single().Transform!.Extent!.Value;
        Assert.AreEqual((width, height), (size.Width.Emu / 12_700.0, size.Height.Emu / 12_700.0));
    }

    [TestMethod]
    public void TheRasterizer_IsMadeOnceAndDisposed()
    {
        using var presentation = Presentation.Create();
        int made = 0;
        DisposableRasterizer? rasterizer = null;
        var options = new PdfImportOptions
        {
            Mode = PdfImportMode.Picture,
            Rasterizer = blobs =>
            {
                Assert.AreSame(presentation.Blobs, blobs);
                made++;
                return rasterizer = new DisposableRasterizer(ListRun.CreateRasterizer(blobs));
            },
        };
        _ = PdfImporter.ImportPages(presentation, PdfPagesFile.Create(Content, Content), options);
        Assert.AreEqual((1, true), (made, rasterizer!.IsDisposed));
    }

    private sealed class FakeRecognizer : ITextRecognizer
    {
        public System.Threading.Tasks.ValueTask<System.Collections.Generic.IReadOnlyList<RecognizedLine>> RecognizeAsync(
            ReadOnlyMemory<byte> pagePng, Primitives.Geometry.SizeF pageSizePoints, string? languageHint, System.Threading.CancellationToken ct)
        {
            throw new InvalidOperationException("No page is only a picture.");
        }
    }

    private sealed class FakeProbe(double? score) : IImportFidelityProbe
    {
        public double? Score { get; set; } = score;

        public System.Collections.Generic.List<int> Shapes { get; } = [];

        public Primitives.Geometry.RectangleF Area { get; private set; }

        public byte[] Page { get; private set; } = [];

        public double? Measure(Slide slide, ReadOnlyMemory<byte> pagePng, Primitives.Geometry.RectangleF area, System.Threading.CancellationToken ct)
        {
            Shapes.Add(slide.Shapes.Shapes.Count);
            Area = area;
            Page = pagePng.ToArray();
            return Score;
        }
    }

    private sealed class DisposableRasterizer(Graphics.Backends.IRasterIslandRenderer inner) : Graphics.Backends.IRasterIslandRenderer, IDisposable
    {
        public bool IsDisposed { get; private set; }

        public Graphics.Backends.RasterIsland Render(Graphics.Backends.IslandRequest request, System.Threading.CancellationToken cancellationToken)
        {
            return inner.Render(request, cancellationToken);
        }

        public void Dispose()
        {
            IsDisposed = true;
        }
    }
}
