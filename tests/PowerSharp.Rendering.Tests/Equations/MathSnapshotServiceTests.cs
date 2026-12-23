// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.IO.Compression;
using System.Linq;
using PowerSharp.Equations;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>The fallback picture of an equation (T19.04.04, spec 19 FR-MTH-212).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-212")]
public sealed class MathSnapshotServiceTests
{
    private static AutoShape Equation(Presentation presentation, string text)
    {
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var bounds = new Rect2D(Length.FromPoints(50), Length.FromPoints(50), Length.FromPoints(300), Length.FromPoints(80));
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, bounds, "x");
        TextBody body = shape.TextBody!;
        var zone = new MathZone();
        zone.Add(new MathRun(text));
        body.Paragraphs[0].RemoveItemAt(0);
        body.Paragraphs[0].InsertMath(0, MathItem.FromContent(zone));
        return shape;
    }

    [TestMethod]
    public void TheDefaultServices_HaveTheMathSnapshotService()
    {
        Assert.IsInstanceOfType<MathSnapshotService>(RenderingLayoutServices.Default.MathSnapshot);
    }

    [TestMethod]
    public void ThePictureOfAShape_HasItsBoundsAt192Dpi_AndATransparentGround()
    {
        using var presentation = Presentation.Create();
        AutoShape shape = Equation(presentation, "a+b");

        byte[] png = RenderingLayoutServices.Default.MathSnapshot!.RenderPicture(shape, 192, default).ToArray();

        using RenderedImage fresh = shape.RenderToImage(new ShapeImageOptions(ShapeImageBounds.Shape, Raster: new RasterOptions { Dpi = 192 }));
        Assert.AreEqual((800, 213), (fresh.Pixels.Width, fresh.Pixels.Height));
        using var encoded = new MemoryStream();
        fresh.Pixels.Encode(encoded, new Imaging.PngEncoderOptions(), default);
        CollectionAssert.AreEqual(encoded.ToArray(), png);
    }

    [TestMethod]
    public void ASaveOfAnEditedEquation_WritesTheFreshPictureAsTheFallback()
    {
        using var presentation = Presentation.Create();
        AutoShape shape = Equation(presentation, "a+b");
        var run = (MathRun)((MathZone)shape.TextBody!.Paragraphs[0].Items.OfType<MathItem>().Single().Content).Nodes[0];
        run.Text = "c+d";
        byte[] fresh = RenderingLayoutServices.Default.MathSnapshot!.RenderPicture(shape, 192, default).ToArray();

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Layout = RenderingLayoutServices.Default });

        output.Position = 0;
        using var package = new ZipArchive(output, ZipArchiveMode.Read);
        bool found = package.Entries.Where(static entry => entry.FullName.StartsWith("ppt/media/", System.StringComparison.Ordinal)).Any(entry =>
        {
            using Stream part = entry.Open();
            using var bytes = new MemoryStream();
            part.CopyTo(bytes);
            return bytes.ToArray().SequenceEqual(fresh);
        });
        Assert.IsTrue(found, "No picture of the package is the fresh render.");
    }
}
