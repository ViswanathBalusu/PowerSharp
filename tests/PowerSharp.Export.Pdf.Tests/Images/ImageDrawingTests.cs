// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf.Images;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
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

namespace PowerSharp.Export.Pdf.Tests.Images;

[TestClass]
public sealed class ImagePaintWriterTests
{
    [TestMethod]
    [Requirement("FR-PDF-133")]
    [DataRow(ImageTileMode.Tile, "/BBox[0 0 7.5 7.5]/XStep 7.5/YStep 7.5", 1)]
    [DataRow(ImageTileMode.FlipX, "/BBox[0 0 15 7.5]/XStep 15/YStep 7.5", 2)]
    [DataRow(ImageTileMode.FlipXY, "/BBox[0 0 15 15]/XStep 15/YStep 15", 4)]
    public void TiledPaint_IsAPatternWithOneTwoOrFourCopies(ImageTileMode mode, string cell, int copies)
    {
        using var pictures = new PictureDeck();

        // 10 x 10 pixels at 96 dpi are 7.5 x 7.5 points.
        byte[] file = Fill(pictures, mode);

        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains("/PatternType 1", text);
        Assert.Contains(cell, text);
        string tile = ExportedPdf.TopLevelStreams(file).Where(static s => s.Dictionary.Contains("/PatternType 1", StringComparison.Ordinal))
            .Select(static s => System.Text.Encoding.ASCII.GetString(s.Data)).Single();
        Assert.AreEqual(copies, tile.Split("Do\n").Length - 1);
    }

    [TestMethod]
    [Requirement("FR-PDF-133")]
    public void PaintThatDoesNotTile_IsOneClippedDo()
    {
        using var pictures = new PictureDeck();

        byte[] file = Fill(pictures, ImageTileMode.None);

        Assert.DoesNotContain("/PatternType", TestDeck.ExportedPdfText(file));
        string content = ExportedPdf.ContentStreams(file).Single();
        Assert.Contains("W\nn\n", content);
        Assert.Contains("/Im1 Do\n", content);
    }

    private static byte[] Fill(PictureDeck pictures, ImageTileMode mode)
    {
        var builder = new DisplayListBuilder(new SizeF(200, 200));
        ImageId image = builder.AddImage(pictures.Png(10, 10, static (x, y) => ((byte)(25 * x), (byte)(25 * y), 0, 255)));
        PaintId paint = builder.AddPaint(new ImagePaint(image, mode));
        PathId path = builder.AddPath(new PathBuilder().MoveTo(new Vector2(20, 20)).LineTo(new Vector2(120, 20)).LineTo(new Vector2(120, 90)).Close().ToPath());
        builder.FillPath(path, paint);
        return ExportedPdf.Export([builder.Build()], pictures.Settings(null));
    }
}

[TestClass]
public sealed class VectorImageWriterTests
{
    [TestMethod]
    [Requirement("FR-PDF-155")]
    [DataRow(1f, false)]
    [DataRow(0.5f, true)]
    public void VectorPicture_IsAFormOrAGroup_WithoutAnImage(float opacity, bool group)
    {
        var builder = new DisplayListBuilder(new SizeF(200, 200));
        DisplayListBuilder content = builder.BeginSubList();
        PathId path = content.AddPath(new PathBuilder().MoveTo(Vector2.Zero).LineTo(new Vector2(10, 0)).LineTo(new Vector2(10, 10)).Close().ToPath());
        content.FillPath(path, content.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
        ImageId image = builder.AddImage(ImageResource.CreateVector(BlobId.Compute([1]), ImageFormat.Svg, content.EndSubList(), new SizeF(10, 10)));
        builder.DrawImage(image, new Matrix3x2(100, 0, 0, 100, 0, 0), new RectangleF(0, 0, 1, 1), opacity: opacity);
        using var pictures = new PictureDeck();

        byte[] file = ExportedPdf.Export([builder.Build()], pictures.Settings(300f));

        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains("/Subtype/Form", text);
        Assert.DoesNotContain("/Subtype/Image", text);
        Assert.AreEqual(group, text.Contains("/ca 0.5", StringComparison.Ordinal));
    }
}

[TestClass]
public sealed class ImageRuleTests
{
    [TestMethod]
    [Requirement("FR-PDF-151")]
    public void ColorKey_IsAMaskArray_OfAnOpaqueImage()
    {
        using var pictures = new PictureDeck();
        var builder = new DisplayListBuilder(new SizeF(200, 200));
        ImageId image = builder.AddImage(pictures.Png(8, 8, static (x, y) => ((byte)(30 * x), (byte)(30 * y), 9, 255)));
        builder.DrawImage(image, new Matrix3x2(80, 0, 0, 80, 0, 0), new RectangleF(0, 0, 1, 1));

        byte[] file = ExportedPdf.Export([builder.Build()], pictures.Settings(null, new PdfImageSettings { TransparentColor = new ColorKeyMask(new ColorF(0f, 0f, 0f, 1f), 3) }));

        Assert.Contains("/Mask[0 3 0 3 0 3]", TestDeck.ExportedPdfText(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-158")]
    public void PictureSmallerThanAPixel_IsLeftOut()
    {
        using var pictures = new PictureDeck();
        ImageResource image = pictures.Png(8, 8, static (x, y) => (1, 2, 3, 255));

        byte[] file = pictures.Export(72f, image, new Matrix3x2(0.5f, 0, 0, 80, 0, 0));

        Assert.DoesNotContain("/Subtype/Image", TestDeck.ExportedPdfText(file));
    }
}
