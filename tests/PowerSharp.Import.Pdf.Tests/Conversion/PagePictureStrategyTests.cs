// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Conversion;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Tests.Text;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of <see cref="PagePictureStrategy"/> and <see cref="PageRenderer"/> (T31.15.04). The page has 200 by 100 points.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PagePictureStrategyTests
{
    private static PagePicture Render(string content, PagePictureOptions options, double slide = 200)
    {
        using var run = new ListRun(content);
        PdfMatrix toSlide = ListRun.ToList * new PdfMatrix(slide / 200, 0, 0, slide / 200, 30, 40);
        return new PageRenderer(run.CreateRasterizer(), run.Images, run.Run.Document.Store.Guard, options).Render(run.Run.Page.Marks, toSlide, new PdfRectangle(30, 40, 30 + slide, 40 + (slide / 2)));
    }

    [TestMethod]
    [Requirement("RR-IMP-002")]
    [DataRow(720.0, 360.0, 150, 16_000_000L, 1500, 750, 150.0)]
    [DataRow(720.0, 360.0, 150, 281_250L, 750, 375, 75.0)]
    [DataRow(0.1, 0.1, 72, 100L, 1, 1, 72.0)]
    [DataRow(100_000.0, 1.0, 72, 16_000_000L, 65_500, 1, 47.16)]
    public void TheSize_FollowsTheResolutionAndTheLimit(double width, double height, int dpi, long maximum, int expectedWidth, int expectedHeight, double expectedDpi)
    {
        (int w, int h, double actual) = PageRenderer.GetSize(width, height, new PagePictureOptions(dpi, MaxPixels: maximum));
        Assert.AreEqual((expectedWidth, expectedHeight, expectedDpi), (w, h, Math.Round(actual, 2)));
        Assert.IsLessThanOrEqualTo(maximum, (long)w * h);
    }

    [TestMethod]
    [Requirement("RR-IMP-012")]
    public void APngPicture_IsRgbOnWhiteWithItsResolution()
    {
        PagePicture picture = Render("1 0 0 rg 0 0 100 50 re f", new PagePictureOptions(144));
        byte[] file = picture.Data.ToArray();
        Assert.AreEqual((400, 200, 144.0), (picture.Width, picture.Height, picture.Dpi));

        // IHDR: width, height, 8 bits, color type 2 without alpha.
        Assert.AreEqual((400, 200, (byte)8, (byte)2), (BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(20)), file[24], file[25]));
        Assert.IsGreaterThan(0, file.AsSpan().IndexOf("sRGB"u8));
        int physical = file.AsSpan().IndexOf("pHYs"u8);
        Assert.AreEqual((5669, (byte)1), (BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(physical + 4)), file[physical + 12])); // 144 / 0.0254
        using var image = RasterImage.Decode(new MemoryStream(file));
        Assert.AreEqual("FF0000 FFFFFF FFFFFF", string.Join(' ', new[] { (5, 195), (5, 95), (205, 195) }.Select(p => Convert.ToHexString(image.GetRowSpan(p.Item2).Slice(3 * p.Item1, 3)))));
    }

    [TestMethod]
    [Requirement("RR-IMP-012")]
    public void AJpegPicture_HasItsQualityAndResolution()
    {
        byte[] good = Render("1 0 0 rg 0 0 100 50 re f", new PagePictureOptions(96, PagePictureFormat.Jpeg, 95)).Data.ToArray();
        byte[] bad = Render("1 0 0 rg 0 0 100 50 re f", new PagePictureOptions(96, PagePictureFormat.Jpeg, 10)).Data.ToArray();
        Assert.IsTrue(good.AsSpan().StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }));
        Assert.IsLessThan(good.Length, bad.Length);
        int header = good.AsSpan().IndexOf("JFIF\0"u8);
        Assert.AreEqual((1, 96, 96), (good[header + 7], BinaryPrimitives.ReadInt16BigEndian(good.AsSpan(header + 8)), BinaryPrimitives.ReadInt16BigEndian(good.AsSpan(header + 10))));
    }

    [TestMethod]
    [Requirement("FR-IMP-275")]
    public void APage_BecomesAPictureWithItsLinks()
    {
        using PdfContentRun run = TextRun.Open("BT /F 10 Tf 5 5 Td (AB) Tj 30 0 Td (C) Tj ET");
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.Name == "Blank"));
        Slide other = presentation.Slides.Add(slide.Layout!);
        var geometry = PageGeometry.Read(run.Page.Page!, run.Document.Store);
        PdfMatrix toSlide = PageToSlideTransform.Create(geometry, 400, 300, PageFit.Contain);
        using var blobs = new BlobStore();
        var images = new ImageStore(run.Document.Document, run.Interpreter.Spaces, blobs);
        var renderer = new PageRenderer(ListRun.CreateRasterizer(blobs), images, run.Document.Store.Guard, new PagePictureOptions(72));

        PdfLink[] links =
        [
            new(new PdfRectangle(0, 0, 50, 50), [], PdfLinkKind.External, "https://example.com/"),
            new(new PdfRectangle(0, 0, 90, 90), [new(60, 0), new(70, 0), new(70, 10), new(60, 10), new(80, 0), new(90, 0), new(90, 10), new(80, 10)], PdfLinkKind.Page, PageIndex: 1),
            new(new PdfRectangle(0, 0, 9, 9), [], PdfLinkKind.Page, PageIndex: 7),
            new(new PdfRectangle(500, 0, 509, 9), [], PdfLinkKind.NextPage),
        ];
        PictureFrame picture = new PagePictureStrategy(renderer, presentation.Images, run.Document.Store.Guard).Add(slide, run.Page, geometry, toSlide, links, page => page == 1 ? other : null);

        Assert.AreEqual("AB C", picture.AltText);
        Assert.AreEqual(Rect(0, 50, 400, 200), Bounds(picture));
        Shape[] shapes = [.. slide.Shapes.Shapes];
        Assert.HasCount(4, shapes);
        Assert.AreEqual("https://example.com/", shapes[1].ClickAction!.Url);
        Assert.AreEqual(Rect(0, 150, 100, 100), Bounds(shapes[1]));
        Assert.AreSame(other, shapes[2].ClickAction!.TargetSlide);
        Assert.AreEqual(Rect(120, 230, 20, 20), Bounds(shapes[2]));
        Assert.AreEqual(Rect(160, 230, 20, 20), Bounds(shapes[3]));
        Assert.AreEqual(1, run.Document.Count("PS3115"));
    }

    private static Rect2D Bounds(Shape shape)
    {
        return new Rect2D(shape.Transform!.Offset!.Value, shape.Transform.Extent!.Value);
    }

    private static Rect2D Rect(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }

    [TestMethod]
    [Requirement("FR-IMP-275")]
    public void TheAlternativeText_IsTheBeginningOfThePage()
    {
        var content = new StringBuilder("BT /F 10 Tf 12 TL ( A  B ) Tj (C) ' ET /Artifact BMC BT /F 10 Tf (AAA) Tj ET EMC ");
        using PdfContentRun page = TextRun.Open(content.ToString());
        Assert.AreEqual("A B C", PagePictureStrategy.CreateAltText(page.Page, 3));

        using PdfContentRun empty = TextRun.Open("0 0 9 9 re f");
        Assert.AreEqual("Page 3", PagePictureStrategy.CreateAltText(empty.Page, 3));

        // The cut would separate the halves of a pair of surrogates.
        using PdfContentRun full = TextRun.Open($"/Span << /ActualText ({new string('x', 249)}) >> BDC BT /F 10 Tf (A) Tj ET EMC /Span << /ActualText <FEFFD83DDE00> >> BDC BT 6 0 Td /F 10 Tf (B) Tj ET EMC");
        Assert.AreEqual(new string('x', 249), PagePictureStrategy.CreateAltText(full.Page, 1));
        using PdfContentRun longer = TextRun.Open($"/Span << /ActualText ({new string('x', 400)}) >> BDC BT /F 10 Tf (A) Tj ET EMC");
        Assert.AreEqual(new string('x', PagePictureStrategy.AltTextLength), PagePictureStrategy.CreateAltText(longer.Page, 1));
    }
}
