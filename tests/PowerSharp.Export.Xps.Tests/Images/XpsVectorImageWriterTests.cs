// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Xml.Linq;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Images;

/// <summary>Vector images as inline canvases (T28.08.03, FR-XPS-085), and metafiles as pixels.</summary>
[TestClass]
public sealed class XpsVectorImageWriterTests
{
    [TestMethod]
    public void VectorImage_IsAnInlineCanvasOfItsContent()
    {
        // The content is 10 x 10 units; it goes onto the unit square and then onto 100 x 100 at (30, 40).
        XpsExported result = XpsTestExport.Run((builder, presentation) => builder.DrawImage(
            builder.AddImage(XpsTestExport.Vector(builder, presentation)), new Matrix3x2(100f, 0f, 0f, 100f, 30f, 40f), new RectangleF(0f, 0f, 1f, 1f)));

        // The first canvas is the page's own scale from points to units of 1/96 inch.
        XElement canvas = result.All("Canvas")[1];
        Assert.AreEqual("10,0,0,10,30,40", (string?)canvas.Attribute("RenderTransform"));
        Assert.AreEqual("#FF0000", (string?)result.One("Path").Attribute("Fill"));
        Assert.AreEqual(0, result.ImageParts().Length);
        Assert.AreEqual(0, result.Result.Statistics.RasterIslands);
    }

    [TestMethod]
    public void VectorImage_WithOpacity_IsOneGroup()
    {
        XpsExported result = XpsTestExport.Run((builder, presentation) => builder.DrawImage(
            builder.AddImage(XpsTestExport.Vector(builder, presentation)), Matrix3x2.CreateScale(100f, 100f), new RectangleF(0f, 0f, 1f, 1f), opacity: 0.5f));

        Assert.AreEqual(1, result.All("Canvas").Count(c => (string?)c.Attribute("Opacity") == "0.5"));
    }

    /// <summary>A slide with an EMF of 72 x 36 points in a frame of 100 x 50 at (20, 30), exported in both ways.</summary>
    [TestMethod]
    [Requirement("FR-XPS-085")]
    public void MetafileOfASlide_IsVectorsOrPixels()
    {
        XpsExported vectors = Export(new XpsImageOptions());
        Assert.AreEqual(0, vectors.ImageParts().Length);
        string?[] fills = [.. vectors.All("Path").Select(p => (string?)p.Attribute("Fill"))];
        CollectionAssert.Contains(fills, "#00FF00");
        CollectionAssert.Contains(fills, "#0000FF");

        // 100 x 50 points at 144 DPI are 200 x 100 pixels.
        XpsExported pixels = Export(new XpsImageOptions { MetafilesAsPng = true, MetafileRasterDpi = 144f });
        using var image = RasterImage.Decode(pixels.ImageParts().Single());
        Assert.AreEqual(200, image.Width, 2);
        Assert.AreEqual(100, image.Height, 2);
        Assert.AreEqual("0 255 0", Pixel(image, 50));
        Assert.AreEqual("0 0 255", Pixel(image, 150));
        Assert.AreEqual(1, pixels.All("ImageBrush").Length);
    }

    private static string Pixel(RasterImage image, int x)
    {
        ReadOnlySpan<byte> row = image.GetRowSpan(50);
        int size = image.PixelFormat == PixelFormat.Rgb24 ? 3 : 4;
        return $"{row[x * size]} {row[(x * size) + 1]} {row[(x * size) + 2]}";
    }

    private static XpsExported Export(XpsImageOptions images)
    {
        using Presentation presentation = XpsTestPackage.Deck(1);
        ImageReference picture = presentation.Images.Add(TestMetafile.Create()).Reference;
        var box = new Rect2D(Length.FromPoints(20), Length.FromPoints(30), Length.FromPoints(100), Length.FromPoints(50));
        _ = presentation.Slides[0].Shapes.Shapes.AddPicture(picture, box, PictureFit.Stretch);
        using var output = new MemoryStream();
        var options = new XpsExportOptions { Thumbnail = null, Images = images };
        XpsExportResult result = XpsExportPipeline.Export(presentation, output, options, options.Variant, extensionMismatch: false, default);
        return new XpsExported(result, XpsTestPackage.Read(output.ToArray()));
    }
}
