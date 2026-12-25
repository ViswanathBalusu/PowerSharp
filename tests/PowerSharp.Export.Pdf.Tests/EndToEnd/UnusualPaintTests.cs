// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Tests.Images;
using PowerSharp.Export.Pdf.Tests.Text;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.EndToEnd;

/// <summary>Combinations of paints and shapes that the fuzzing of display lists into PDF (T27.24.05) found to fail an export.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PDF-026")]
public sealed class UnusualPaintTests
{
    private static readonly GradientStops s_stops = GradientStops.Create([new GradientStop(0f, new ColorF(1, 0, 0, 1)), new GradientStop(1f, new ColorF(0, 0, 1, 1))]);

    /// <summary>A shading would need a stop for each copy, so the fill is an image in the clip of the shape.</summary>
    [TestMethod]
    [Requirement("FR-PDF-115")]
    [DataRow(1f, false)]
    [DataRow(0.01f, true)]
    public void GradientThatRepeatsTooOften_IsAnImage(float period, bool isImage)
    {
        var sink = new CollectingDiagnosticsSink();
        var paint = new LinearGradientPaint(new PointF(0, 0), new PointF(period, 0), s_stops, ExtendMode.Repeat);

        string text = Export(builder => builder.FillPath(builder.AddPath(Rect(20, 10, 60, 40)), builder.AddPaint(paint)), sink);

        Assert.AreEqual(isImage, text.Contains("/Subtype/Image", StringComparison.Ordinal));
        Assert.AreEqual(!isImage, text.Contains("/ShadingType", StringComparison.Ordinal));
        Assert.AreEqual(isImage ? 1 : 0, sink.Diagnostics.Count(static item => item.Code.ToString() == "PS2711"));
    }

    /// <summary>The thinnest line of a device has no outline that a shading could fill.</summary>
    [TestMethod]
    [Requirement("FR-PDF-119")]
    public void GradientOnAHairline_IsAnImage()
    {
        string text = Export(static builder => builder.StrokePath(
            builder.AddPath(new PathBuilder().MoveTo(new Vector2(20, 50)).LineTo(new Vector2(120, 50)).ToPath()),
            builder.AddStroke(new StrokeStyle(0f)),
            builder.AddPaint(new LinearGradientPaint(new PointF(20, 0), new PointF(120, 0), s_stops))));

        Assert.Contains("/Subtype/Image", text);
        Assert.DoesNotContain("/ShadingType", text);
    }

    /// <summary>Content that is drawn again is not cut at the page, so its island can be far longer than a page.</summary>
    [TestMethod]
    [Requirement("FR-PDF-103")]
    public void LongHairlineInSharedContent_HasFewerPixels()
    {
        var sink = new CollectingDiagnosticsSink();
        string text = Export(
            static builder =>
            {
                DisplayListBuilder content = builder.BeginSubList();
                content.StrokePath(
                    builder.AddPath(new PathBuilder().MoveTo(new Vector2(-300_000, 5)).LineTo(new Vector2(318_037.6f, 5)).ToPath()),
                    builder.AddStroke(new StrokeStyle(0f)),
                    builder.AddPaint(new LinearGradientPaint(new PointF(0, 0), new PointF(100, 0), s_stops)));
                SubListId id = content.EndSubList();
                builder.DrawList(id, Matrix3x2.Identity);
                builder.DrawList(id, Matrix3x2.CreateTranslation(0, 20));
            },
            sink);

        Assert.Contains("/Subtype/Image", text);
        Assert.AreEqual(1, sink.Diagnostics.Count(static item => item.Code.ToString() == "PS2710"));
    }

    [TestMethod]
    [Requirement("FR-PDF-206")]
    [DataRow(false, ImageTileMode.None)]
    [DataRow(false, ImageTileMode.Tile)]
    [DataRow(true, ImageTileMode.None)]
    [DataRow(true, ImageTileMode.Tile)]
    public void PictureInText_IsDrawn(bool isStroke, ImageTileMode mode)
    {
        using var pictures = new PictureDeck();
        var builder = new DisplayListBuilder(new SizeF(200, 200));
        Paint picture = new ImagePaint(builder.AddImage(pictures.Png(8, 8, static (x, y) => ((byte)(30 * x), (byte)(30 * y), 0, 255))), mode);
        TextFiles.Draw(builder, TextFiles.Run([1, 2], "ab"), isStroke ? null : picture, isStroke ? new StrokeStyle(4f) : null, isStroke ? picture : null);

        byte[] file = ExportedPdf.Export([builder.Build()], pictures.Settings(null));

        ReachabilityCheck.AssertAllReachable(file);
        Assert.Contains("/Subtype/Image", ExportedPdf.Latin1(file));
        Assert.AreEqual("ab", TextFiles.Extract(file).Text.Trim());
    }

    /// <summary>What PDF does not have is an island in the content of a picture as well.</summary>
    [TestMethod]
    [Requirement("FR-PDF-155")]
    [Requirement("FR-PDF-096")]
    [DataRow(false)]
    [DataRow(true)]
    public void VectorPictureWithAShapeGradient_IsAnImage(bool asPaint)
    {
        using var pictures = new PictureDeck();
        var builder = new DisplayListBuilder(new SizeF(200, 200));
        DisplayListBuilder content = builder.BeginSubList();
        PathId square = builder.AddPath(Rect(0, 0, 10, 10));
        content.FillPath(square, builder.AddPaint(new ShapeGradientPaint(square, new RectangleF(4, 4, 2, 2), s_stops)));
        content.FillPath(square, builder.AddPaint(new SweepGradientPaint(new PointF(5, 5), 0f, 360f, s_stops)));
        ImageId image = builder.AddImage(ImageResource.CreateVector(BlobId.Compute([1]), ImageFormat.Svg, content.EndSubList(), new SizeF(10, 10)));
        if (asPaint)
        {
            builder.FillPath(builder.AddPath(Rect(20, 20, 100, 100)), builder.AddPaint(new ImagePaint(image)));
        }
        else
        {
            builder.DrawImage(image, new Matrix3x2(100, 0, 0, 100, 20, 20), new RectangleF(0, 0, 1, 1));
        }

        byte[] file = ExportedPdf.Export([builder.Build()], pictures.Settings(null));

        ReachabilityCheck.AssertAllReachable(file);
        Assert.Contains("/Subtype/Image", ExportedPdf.Latin1(file));
    }

    /// <summary>PDF/A-1 has no opacity, and what is under the background of a page is white paper.</summary>
    [TestMethod]
    [Requirement("FR-PDF-102")]
    public void TranslucentBackgroundInPdfA1_IsBlendedWithWhite()
    {
        DisplayList page = new DisplayListBuilder(new SizeF(200, 100), background: new ColorF(1f, 0f, 0f, 0.5f)).Build();
        byte[] file = ExportedPdf.Export(
            [page],
            ExportedPdf.PlainClassic with { MajorVersion = 1, MinorVersion = 4, Xmp = new XmpMetadata { Identification = new XmpIdentification { PdfAPart = 1, PdfAConformance = "B" } } });

        Assert.Contains("1 0.5 0.5 rg", ExportedPdf.ContentStreams(file).Single());
        Assert.DoesNotContain("/ca ", ExportedPdf.Latin1(file));
        Assert.Contains("/ca 0.5", ExportedPdf.Latin1(ExportedPdf.Export([page], ExportedPdf.PlainClassic)));
    }

    private static string Export(Action<DisplayListBuilder> draw, CollectingDiagnosticsSink? sink = null)
    {
        var builder = new DisplayListBuilder(new SizeF(200, 100));
        draw(builder);
        byte[] file = ExportedPdf.Export([builder.Build()], ExportedPdf.PlainClassic with { Diagnostics = sink is null ? null : new DiagnosticsReporter(sink) });
        ReachabilityCheck.AssertAllReachable(file);
        return ExportedPdf.Latin1(file);
    }

    private static Path Rect(float x, float y, float width, float height)
    {
        return new PathBuilder().MoveTo(new Vector2(x, y)).LineTo(new Vector2(x + width, y)).LineTo(new Vector2(x + width, y + height)).LineTo(new Vector2(x, y + height)).Close().ToPath();
    }
}
