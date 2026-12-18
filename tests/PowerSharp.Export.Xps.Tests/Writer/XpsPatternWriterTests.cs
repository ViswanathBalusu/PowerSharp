// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>
/// Tests of the pattern brushes (T28.04.03, FR-XPS-045): the attributes of the tiled <c>VisualBrush</c> and <c>ImageBrush</c>, the natural size of an image, the tile of a sub-list drawn by the
/// page emitter, and the seam to the image registry.
/// </summary>
/// <remarks>
/// The expected values come from FR-XPS-045 and spec 28 section 6.5: the viewbox and the viewport are the tile rectangle for a sub-list; for an image the viewbox is the normalized crop times the natural size
/// in XPS units (pixels x 96 / dpi), and the viewport is the tile rectangle; the paint transform is the transform of the brush, left out for the identity.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XpsPatternWriterTests
{
    private const string PartName = "/Documents/1/Resources/Images/0123456789ABCDEF.png";

    private static string Written(XpsTileBrush brush)
    {
        using var stream = new MemoryStream();
        using (var xml = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
        {
            brush.WriteProperty(xml, XpsTestMarkup.MsXpsNamespace, "Path.Fill");
        }

        return XpsTestMarkup.Tree(XElement.Parse(Encoding.UTF8.GetString(stream.ToArray())));
    }

    private static ImageId AddImage(DisplayListBuilder builder, int width, int height, float dpi, RectangleF? crop = null)
    {
        return builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("tile"u8), ImageFormat.Png, new Size2I(width, height), dpi, dpi, crop: crop));
    }

    // ------------------------------------------------------------------ natural size

    [TestMethod]
    [Requirement("FR-XPS-045")]
    public void TheNaturalSize_IsThePixelsAtTheirResolution_In96thsOfAnInch()
    {
        var image = ImageResource.CreateRaster(BlobId.Compute("a"u8), ImageFormat.Png, new Size2I(300, 150), 300f, 150f);

        // 300 px at 300 dpi are one inch = 96 units; 150 px at 150 dpi are one inch too.
        Assert.AreEqual((96d, 96d), XpsPatternWriter.NaturalSize(image));
    }

    [TestMethod]
    [Requirement("FR-XPS-045")]
    public void AnImageWithoutAResolution_CountsAs96Dpi()
    {
        var image = ImageResource.CreateRaster(BlobId.Compute("a"u8), ImageFormat.Png, new Size2I(48, 24));

        Assert.AreEqual((48d, 24d), XpsPatternWriter.NaturalSize(image));
    }

    // ------------------------------------------------------------------ visual brush

    [TestMethod]
    [Requirement("FR-XPS-045")]
    public void ASubListTile_IsAVisualBrush_WithTheTileRectangleAsViewboxAndViewport()
    {
        var paint = PatternPaint.FromSubList(new SubListId(0), new RectangleF(2f, 3f, 10f, 12.5f));

        XpsTileBrush brush = XpsPatternWriter.PrepareVisual(paint, static (xml, ns) => xml.WriteElementString("Canvas", ns, null));

        Assert.AreEqual("VisualBrush", brush.Element);
        Assert.AreEqual(
            "Path.Fill(VisualBrush[Viewbox=2,3,10,12.5;Viewport=2,3,10,12.5;ViewboxUnits=Absolute;ViewportUnits=Absolute;TileMode=Tile](VisualBrush.Visual(Canvas)))",
            Written(brush));
    }

    [TestMethod]
    [Requirement("FR-XPS-045")]
    [Requirement("SR-XPS-023")]
    public void ThePaintTransform_IsTheTransformOfTheBrush_InRowVectorOrder()
    {
        var paint = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 10f, 10f), new Matrix3x2(2f, 0.5f, -0.25f, 3f, 4f, 5f));

        XpsTileBrush brush = XpsPatternWriter.PrepareVisual(paint, static (_, _) => { });

        Assert.AreEqual("Transform", brush.Attributes[^1].Key);
        Assert.AreEqual("2,0.5,-0.25,3,4,5", brush.Attributes[^1].Value);
    }

    [TestMethod]
    [Requirement("FR-XPS-045")]
    public void TheIdentityTransform_IsLeftOut()
    {
        XpsTileBrush brush = XpsPatternWriter.PrepareVisual(PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 10f, 10f)), static (_, _) => { });

        Assert.IsFalse(brush.Attributes.Any(static a => a.Key == "Transform"));
    }

    [TestMethod]
    [Requirement("FR-XPS-045")]
    public void ATileThatIsWrittenAsNothing_IsRefused_NotDrawnAsNothing()
    {
        var paint = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 0.00004f, 10f));

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => XpsPatternWriter.PrepareVisual(paint, static (_, _) => { }));

        Assert.Contains("FR-XPS-045", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-XPS-045")]
    public void APatternWhoseTransformCannotBeInverted_DrawsNothing()
    {
        Assert.IsTrue(XpsPatternWriter.IsVisible(PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 1f, 1f))));
        Assert.IsFalse(XpsPatternWriter.IsVisible(PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 1f, 1f), Matrix3x2.CreateScale(0f, 1f))));
    }

    // ------------------------------------------------------------------ image brush

    [TestMethod]
    [Requirement("FR-XPS-045")]
    public void AnImageTile_IsAnImageBrush_WithTheCropInNaturalSizeAsViewbox()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        ImageId id = AddImage(builder, 200, 100, 192f, new RectangleF(0.25f, 0f, 0.5f, 1f));
        var paint = PatternPaint.FromImage(id, new RectangleF(1f, 2f, 20f, 10f), Matrix3x2.CreateTranslation(3f, 4f));
        var image = (ImageResource)builder.Build().Resources[id];

        // Natural size 100 x 50 as the registry says; the crop is the middle half of the width: x 25, width 50, the whole height.
        XpsTileBrush brush = XpsPatternWriter.PrepareImage(paint, image, new XpsImageSource(PartName, 100d, 50d));

        Assert.AreEqual("ImageBrush", brush.Element);
        Assert.AreEqual(
            "Path.Fill(ImageBrush[Viewbox=25,0,50,50;Viewport=1,2,20,10;ViewboxUnits=Absolute;ViewportUnits=Absolute;TileMode=Tile;Transform=1,0,0,1,3,4;ImageSource=" + PartName + "])",
            Written(brush));
    }

    [TestMethod]
    [Requirement("FR-XPS-045")]
    public void AnImageTileWithAnUnknownNaturalSize_IsRefused()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        ImageId id = AddImage(builder, 20, 10, 96f);
        var image = (ImageResource)builder.Build().Resources[id];
        var paint = PatternPaint.FromImage(id, new RectangleF(0f, 0f, 20f, 10f));

        Assert.ThrowsExactly<ArgumentException>(() => XpsPatternWriter.PrepareImage(paint, image, new XpsImageSource(PartName, 0d, 10d)));
    }

    // ------------------------------------------------------------------ the page emitter

    [TestMethod]
    [Requirement("FR-XPS-045")]
    public void ASubListPatternFill_IsAPathWithAVisualBrushOfTheTileContent()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        DisplayListBuilder tile = builder.BeginSubList();
        XpsTestMarkup.Fill(tile, XpsTestMarkup.Rectangle(0f, 0f, 2f, 2f), new SolidPaint(XpsTestMarkup.Red));
        SubListId id = tile.EndSubList();
        XpsTestMarkup.Fill(builder, XpsTestMarkup.Rectangle(0f, 0f, 100f, 50f), PatternPaint.FromSubList(id, new RectangleF(0f, 0f, 10f, 10f)));

        Assert.AreEqual(
            "Path[Data=F1 M 0,0 L 100,0 L 100,50 L 0,50 Z](Path.Fill(VisualBrush[Viewbox=0,0,10,10;Viewport=0,0,10,10;ViewboxUnits=Absolute;ViewportUnits=Absolute;TileMode=Tile]"
            + "(VisualBrush.Visual(Canvas(Path[Data=F1 M 0,0 L 2,0 L 2,2 L 0,2 Z;Fill=#FF0000])))))",
            XpsTestMarkup.Content(XpsTestMarkup.Emit(builder.Build())));
    }

    [TestMethod]
    [Requirement("FR-XPS-045")]
    public void TheTransformsInsideTheTile_AreCanvasesInsideTheVisual()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        DisplayListBuilder tile = builder.BeginSubList();
        tile.PushTransform(Matrix3x2.CreateTranslation(1f, 1f));
        XpsTestMarkup.Fill(tile, XpsTestMarkup.Rectangle(0f, 0f, 2f, 2f), new SolidPaint(XpsTestMarkup.Blue));
        tile.PopTransform();
        SubListId id = tile.EndSubList();
        builder.PushTransform(Matrix3x2.CreateScale(2f));
        XpsTestMarkup.Fill(builder, XpsTestMarkup.Rectangle(0f, 0f, 5f, 5f), PatternPaint.FromSubList(id, new RectangleF(0f, 0f, 10f, 10f), Matrix3x2.CreateTranslation(3f, 0f)));
        builder.PopTransform();

        // The tile is drawn in tile space, whatever the transforms around the fill are: its own canvas, then the translation of the tile.
        Assert.AreEqual(
            "Canvas[RenderTransform=2,0,0,2,0,0](Path[Data=F1 M 0,0 L 5,0 L 5,5 L 0,5 Z](Path.Fill(VisualBrush[Viewbox=0,0,10,10;Viewport=0,0,10,10;ViewboxUnits=Absolute;ViewportUnits=Absolute;TileMode=Tile;Transform=1,0,0,1,3,0]"
            + "(VisualBrush.Visual(Canvas(Canvas[RenderTransform=1,0,0,1,1,1](Path[Data=F1 M 0,0 L 2,0 L 2,2 L 0,2 Z;Fill=#0000FF])))))))",
            XpsTestMarkup.Content(XpsTestMarkup.Emit(builder.Build())));
    }

    [TestMethod]
    [Requirement("FR-XPS-045")]
    public void APatternStroke_HasThePropertyElementAfterTheStrokeAttributes()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        DisplayListBuilder tile = builder.BeginSubList();
        XpsTestMarkup.Fill(tile, XpsTestMarkup.Rectangle(0f, 0f, 2f, 2f), new SolidPaint(XpsTestMarkup.Red));
        SubListId id = tile.EndSubList();
        builder.StrokePath(
            builder.AddPath(XpsTestMarkup.Rectangle(0f, 0f, 10f, 10f)),
            builder.AddStroke(new StrokeStyle(4f)),
            builder.AddPaint(PatternPaint.FromSubList(id, new RectangleF(0f, 0f, 4f, 4f))));

        XElement path = XpsTestMarkup.Emit(builder.Build()).Root!.Elements().Single().Elements().Single();

        Assert.AreEqual("4", (string?)path.Attribute("StrokeThickness"));
        Assert.IsNull(path.Attribute("Stroke"));
        Assert.AreEqual("VisualBrush", path.Element(XName.Get("Path.Stroke", XpsTestMarkup.MsXpsNamespace))!.Elements().Single().Name.LocalName);
    }

    [TestMethod]
    [Requirement("FR-XPS-045")]
    public void AnImagePattern_NeedsTheImageResolver_AndUsesItsPart()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        ImageId id = AddImage(builder, 200, 100, 192f);
        XpsTestMarkup.Fill(builder, XpsTestMarkup.Rectangle(0f, 0f, 60f, 30f), PatternPaint.FromImage(id, new RectangleF(0f, 0f, 20f, 10f)));
        DisplayList display = builder.Build();

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => XpsTestMarkup.Emit(display));
        Assert.Contains("T28.08.01", exception.Message);

        var asked = new List<ImageId>();
        string content = XpsTestMarkup.Content(XpsTestMarkup.Emit(display, images: (page, image) =>
        {
            Assert.AreSame(display, page);
            asked.Add(image);
            return new XpsImageSource(PartName, 100d, 50d);
        }));

        Assert.HasCount(1, asked);
        Assert.AreEqual(
            "Path[Data=F1 M 0,0 L 60,0 L 60,30 L 0,30 Z](Path.Fill(ImageBrush[Viewbox=0,0,100,50;Viewport=0,0,20,10;ViewboxUnits=Absolute;ViewportUnits=Absolute;TileMode=Tile;ImageSource=" + PartName + "]))",
            content);
    }

    [TestMethod]
    [Requirement("FR-XPS-045")]
    public void APatternWhoseTransformCannotBeInverted_WritesNothing()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        DisplayListBuilder tile = builder.BeginSubList();
        XpsTestMarkup.Fill(tile, XpsTestMarkup.Rectangle(0f, 0f, 2f, 2f), new SolidPaint(XpsTestMarkup.Red));
        SubListId id = tile.EndSubList();
        XpsTestMarkup.Fill(builder, XpsTestMarkup.Rectangle(0f, 0f, 10f, 10f), PatternPaint.FromSubList(id, new RectangleF(0f, 0f, 4f, 4f), Matrix3x2.CreateScale(0f, 1f)));

        Assert.AreEqual(string.Empty, XpsTestMarkup.Content(XpsTestMarkup.Emit(builder.Build())));
    }
}
