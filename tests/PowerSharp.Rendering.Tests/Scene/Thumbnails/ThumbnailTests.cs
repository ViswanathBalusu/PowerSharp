// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Thumbnails;

/// <summary>Small pictures of slides (T24.14.03, FR-SCN-384).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ThumbnailTests
{
    [TestMethod]
    [Requirement("FR-SCN-384")]
    [DataRow(960, 540, 256, 256, 144)]
    [DataRow(540, 720, 100, 75, 100)]
    [DataRow(960, 540, 1, 1, 1)]
    public void TheLongEdge_IsAsAsked(int slideWidth, int slideHeight, int maxLongEdge, int width, int height)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        scene.Presentation.SetSlideSize(new SlideSize(Length.FromPoints(slideWidth), Length.FromPoints(slideHeight)), SlideSizeScaling.DoNotScale);

        using RenderedImage image = scene.Presentation.Slides[0].RenderThumbnail(maxLongEdge);

        Assert.AreEqual((width, height), (image.Width, image.Height));
    }

    /// <summary>Halves go to the even neighbor: 100 × 1.5 ÷ 100 and 100 × 2.5 ÷ 100.</summary>
    [TestMethod]
    [Requirement("FR-SCN-384")]
    [DataRow(1000f, 15f, 100, 2)]
    [DataRow(1000f, 25f, 100, 2)]
    [DataRow(1000f, 1f, 100, 1)]
    public void TheOtherEdge_IsRoundedHalfToEven(float pageWidth, float pageHeight, int maxLongEdge, int height)
    {
        Assert.AreEqual((maxLongEdge, height), ThumbnailRenderer.GetSize(new SizeF(pageWidth, pageHeight), maxLongEdge));
        Assert.AreEqual((height, maxLongEdge), ThumbnailRenderer.GetSize(new SizeF(pageHeight, pageWidth), maxLongEdge));
    }

    [TestMethod]
    [Requirement("FR-SCN-384")]
    public void TheSlide_IsDrawnAtTheSizeOfThePicture()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "right half", 480, 0, 480, 540).Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 0, 0));

        using RenderedImage image = slide.RenderThumbnail(160);

        ReadOnlySpan<byte> pixels = image.Pixels.GetRowSpan(45);
        Assert.AreEqual((byte)255, pixels[(4 * 40) + 1], "white");
        Assert.AreEqual((byte)0, pixels[(4 * 120) + 1], "red");
        Assert.AreEqual((byte)255, pixels[4 * 120]);
    }

    /// <summary>
    /// A line of three quarters of a point is a fifth of a pixel wide on 256 pixels. Drawn at that size it would be a whole pixel wide, five times too heavy. The slide is drawn on 1,024
    /// pixels, where the line is one pixel wide, so that a quarter of a pixel is left of it.
    /// </summary>
    [TestMethod]
    [Requirement("FR-SCN-384")]
    [Requirement("FR-PPTX-211")]
    public void AThinLine_KeepsItsWeight()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        AutoShape box = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "outline", 480, -50, 600, 640);
        box.Format.Fill = Fill.None;
        box.Format.Line = new LineProperties(Length.FromPoints(0.75), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)));

        using RenderedImage image = slide.RenderThumbnail();

        Assert.AreEqual((256, 144), (image.Width, image.Height));
        Assert.AreEqual(256 * 72 / 960f, image.Dpi, 1e-4f);
        Assert.AreEqual(0.25, Ink(image, 100, 156), 0.01);

        static double Ink(RenderedImage image, int left, int right)
        {
            double ink = 0;
            foreach (int x in Enumerable.Range(left, right - left))
            {
                ink += (255 - image.Pixels.GetRowSpan(72)[4 * x]) / 255.0;
            }

            return ink;
        }
    }

    [TestMethod]
    [Requirement("FR-SCN-384")]
    public void InvalidArguments_Throw()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => slide.RenderThumbnail(0));
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => RenderingExtensions.RenderThumbnail(null!));
    }
}

/// <summary>The thumbnail of a PPTX save (T24.14.04, FR-SCN-385, SR-SCN-017).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ThumbnailServiceTests
{
    [TestMethod]
    [Requirement("FR-SCN-385")]
    public async Task TheService_GivesABaselineJpeg()
    {
        using var scene = new TestSceneEnvironment(slides: 1);

        ReadOnlyMemory<byte> bytes = await RenderingLayoutServices.Default.Thumbnail!.RenderThumbnailAsync(scene.Presentation.Slides[0], new ThumbnailRequest(), CancellationToken.None);

        using var decoded = RasterImage.Decode(bytes.Span);
        Assert.AreEqual((256, 144), (decoded.Width, decoded.Height));
        Assert.IsGreaterThan(0, bytes.Span.IndexOf([(byte)0xFF, (byte)0xC0]), "The frame header of a baseline JPEG");
        Assert.AreEqual(-1, bytes.Span.IndexOf("ICC_PROFILE"u8));
        Assert.AreEqual(-1, bytes.Span.IndexOf("Exif"u8));
    }

    [TestMethod]
    [Requirement("SR-SCN-017")]
    public void ASave_StoresTheThumbnail()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        scene.Presentation.Slides[0].Hidden = true;
        TestSceneEnvironment.AddBox(scene.Presentation.Slides[1].Shapes.Shapes, "red", 0, 0, 960, 540).Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 0, 0));
        using var output = new MemoryStream();

        scene.Presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Layout = RenderingLayoutServices.Create(scene.Fonts), Pptx = new PptxSaveOptions { Thumbnail = ThumbnailPolicy.Regenerate } });

        output.Position = 0;
        using var archive = new System.IO.Compression.ZipArchive(output);
        using Stream part = archive.GetEntry("docProps/thumbnail.jpeg")!.Open();
        using var copy = new MemoryStream();
        part.CopyTo(copy);
        using var decoded = RasterImage.Decode(copy.ToArray());
        Assert.AreEqual((256, 144), (decoded.Width, decoded.Height));
        ReadOnlySpan<byte> middle = decoded.GetRowSpan(72)[(3 * 128)..];
        Assert.IsGreaterThan((byte)200, middle[0]);
        Assert.IsLessThan((byte)60, middle[1], "The first slide that is not hidden");
    }
}
