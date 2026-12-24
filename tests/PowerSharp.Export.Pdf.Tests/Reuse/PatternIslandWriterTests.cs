// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Images;
using PowerSharp.Export.Pdf.Tests.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Reuse;

/// <summary>
/// What a file holds for patterns over the limits (T27.07.04, FR-PDF-134): an image in the clip of the shape instead of a tiling pattern, and
/// <c>PS2712</c>. The tiles are half blue and half white, so an island of tiny tiles is light blue wherever it is looked at.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class PatternIslandWriterTests
{
    private static readonly SizeF s_page = new(200, 100);

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void TinyTiles_AreAnImageInTheClipOfTheShape()
    {
        (byte[] file, List<Diagnostic> reported) = Export(builder =>
            builder.FillPath(builder.AddPath(Rect(20, 10, 60, 40)), Pattern(builder, 0.25f)));

        Diagnostic diagnostic = reported.Single();
        Assert.AreEqual("PS2712", diagnostic.Code.ToString());
        Assert.AreEqual("TileTooSmall", diagnostic.Arguments.Single(static a => a.Key == "reason").Value);
        Assert.DoesNotContain("/PatternType", ExportedPdf.Latin1(file));
        string content = ExportedPdf.ContentStreams(file).Single();
        Assert.Contains("20 10 60 40 re\nW\nn", content);
        AssertAverage(file);

        // Two pixels of 300 per inch around the shape, in the space of the page: 0.48 points.
        (double left, double top, double right, double bottom) = Placement(content);
        Assert.AreEqual(19.52, left, 0.25);
        Assert.AreEqual(9.52, top, 0.25);
        Assert.AreEqual(80.48, right, 0.25);
        Assert.AreEqual(50.48, bottom, 0.25);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void TooManyTiles_AreAnImage_AndOneTileLessIsAPattern()
    {
        // 1,000 rows of tiles of 1 point; 1,000 and 1,001 columns.
        var size = new SizeF(1200, 1000);
        (byte[] within, List<Diagnostic> quiet) = Export(static builder => builder.FillPath(builder.AddPath(Rect(0, 0, 1000, 1000)), Pattern(builder, 1f)), size);
        (byte[] over, List<Diagnostic> reported) = Export(static builder => builder.FillPath(builder.AddPath(Rect(0, 0, 1001, 1000)), Pattern(builder, 1f)), size);

        Assert.IsEmpty(quiet);
        Assert.Contains("/PatternType 1", ExportedPdf.Latin1(within));
        Assert.AreEqual("TooManyTiles", reported.Single(static d => d.Code.ToString() == "PS2712").Arguments.Single(static a => a.Key == "reason").Value);
        Assert.DoesNotContain("/PatternType", ExportedPdf.Latin1(over));
        AssertAverage(over);
    }

    /// <summary>A shape far beyond the page costs no more pixels than the page.</summary>
    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void Island_StopsAtTheEdgeOfThePage()
    {
        (byte[] file, _) = Export(static builder => builder.FillPath(builder.AddPath(Rect(-50_000, -50_000, 100_000, 100_000)), Pattern(builder, 0.25f)));

        (double left, double top, double right, double bottom) = Placement(ExportedPdf.ContentStreams(file).Single());
        Assert.AreEqual(0, left, 1);
        Assert.AreEqual(0, top, 1);
        Assert.AreEqual(200, right, 1);
        Assert.AreEqual(100, bottom, 1);
    }

    /// <summary>The size of a page with a larger unit is not that in points.</summary>
    [TestMethod]
    [Requirement("FR-PDF-013")]
    [Requirement("FR-PDF-134")]
    public void Island_OnAPageWithALargerUnit_ReachesItsEdge()
    {
        var builder = new DisplayListBuilder(s_page);
        builder.FillPath(builder.AddPath(Rect(-1000, -1000, 4000, 4000)), Pattern(builder, 0.1f));
        using var output = new System.IO.MemoryStream();
        using (var writer = new PdfDocumentWriter(output, ExportedPdf.PlainClassic))
        {
            writer.BeginDocument(Graphics.Backends.DocumentInfo.Default);
            writer.RenderScaledPage(builder.Build(), 2, default);
            writer.EndDocument();
        }

        (double left, double top, double right, double bottom) = Placement(ExportedPdf.ContentStreams(output.ToArray()).Single());
        Assert.AreEqual(0, left, 1);
        Assert.AreEqual(0, top, 1);
        Assert.AreEqual(200, right, 1);
        Assert.AreEqual(100, bottom, 1);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    [DataRow(false)]
    [DataRow(true)]
    public void Stroke_IsAnImageOfTheStroke(bool isHairline)
    {
        (byte[] file, List<Diagnostic> reported) = Export(builder => builder.StrokePath(
            builder.AddPath(new PathBuilder().MoveTo(new Vector2(20, 50)).LineTo(new Vector2(120, 50)).ToPath()),
            builder.AddStroke(new StrokeStyle(isHairline ? 0f : 10f)),
            Pattern(builder, 0.25f)));

        Assert.AreEqual("PS2712", reported.Single().Code.ToString());
        Assert.HasCount(1, Pictures(file));
        Assert.DoesNotContain("/PatternType", ExportedPdf.Latin1(file));
    }

    /// <summary>The size of the tile on the page decides, not its size in the sub-list; and a turned shape keeps its place.</summary>
    [TestMethod]
    [Requirement("FR-PDF-134")]
    [DataRow(0.01f, 20f, true)]
    [DataRow(100f, 0.02f, false)]
    public void TheScaleOfTheContentAround_IsPartOfTheSize(float scale, float tile, bool isOver)
    {
        (byte[] file, List<Diagnostic> reported) = Export(builder =>
        {
            DisplayListBuilder content = builder.BeginSubList();
            content.FillPath(builder.AddPath(Rect(0, 0, 50 / scale, 50 / scale)), Pattern(builder, tile));
            SubListId id = content.EndSubList();
            builder.DrawList(id, Matrix3x2.CreateScale(scale) * Matrix3x2.CreateRotation(0.3f) * Matrix3x2.CreateTranslation(40, 10));
            builder.DrawList(id, Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(120, 10));
        });

        Assert.AreEqual(isOver, reported.Any(static d => d.Code.ToString() == "PS2712"));
        Assert.AreEqual(!isOver, ExportedPdf.Latin1(file).Contains("/PatternType 1", StringComparison.Ordinal));
        if (isOver)
        {
            AssertAverage(file);

            // 50 points at 300 per inch, although the space of the sub-list is a hundred times larger.
            Assert.IsTrue(Pictures(file).All(static p => (double)p.Dictionary["Width"]! is > 200 and < 320));
        }
    }

    /// <summary>A vector picture is a Form XObject, whose content has a space of its own.</summary>
    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void PatternInAVectorPicture_IsMeasuredWhereThePictureIs()
    {
        using var pictures = new PictureDeck();
        var sink = new CollectingDiagnosticsSink();
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder content = builder.BeginSubList();
        content.FillPath(builder.AddPath(Rect(0, 0, 1000, 1000)), Pattern(builder, 4f));
        var image = ImageResource.CreateVector(BlobId.Compute([1]), ImageFormat.Svg, content.EndSubList(), new SizeF(1000, 1000));
        builder.DrawImage(builder.AddImage(image), new Matrix3x2(50, 0, 0, 50, 10, 10), new RectangleF(0, 0, 1, 1));

        byte[] file = ExportedPdf.Export([builder.Build()], pictures.Settings(null) with { Diagnostics = new DiagnosticsReporter(sink) });

        Assert.AreEqual("PS2712", sink.Diagnostics.Single().Code.ToString());
        Assert.DoesNotContain("/PatternType", ExportedPdf.Latin1(file));
        AssertAverage(file);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void PatternInATranslucentLayer_IsInItsGroup()
    {
        (byte[] file, List<Diagnostic> reported) = Export(static builder =>
        {
            builder.PushLayer(new LayerParams(0.5f));
            builder.FillPath(builder.AddPath(Rect(20, 10, 60, 40)), Pattern(builder, 0.25f));
            builder.PopLayer();
        });

        Assert.AreEqual("PS2712", reported.Single().Code.ToString());
        AssertAverage(file);
        Assert.Contains("/ca 0.5", ExportedPdf.Latin1(file));
    }

    /// <summary>A picture that tiles a shape is a pattern as well; mirrored tiles repeat after two of them.</summary>
    [TestMethod]
    [Requirement("FR-PDF-133")]
    [Requirement("FR-PDF-134")]
    [DataRow(ImageTileMode.Tile, 0.3f, true)]
    [DataRow(ImageTileMode.FlipXY, 0.3f, false)]
    [DataRow(ImageTileMode.FlipXY, 0.2f, true)]
    [DataRow(ImageTileMode.None, 0.1f, false)]
    public void ImagePaint_WithTinyTiles_IsAnImageOfTheShape(ImageTileMode mode, float scale, bool isOver)
    {
        using var pictures = new PictureDeck();
        var sink = new CollectingDiagnosticsSink();

        ImageResource pixel = pictures.Png(1, 1, static (x, y) => (128, 128, 255, 255));
        var natural = new SizeF(72f / pixel.DpiX, 72f / pixel.DpiY);
        var builder = new DisplayListBuilder(s_page);
        builder.FillPath(
            builder.AddPath(Rect(20, 10, 60, 40)),
            builder.AddPaint(new ImagePaint(builder.AddImage(pixel), mode, scaleX: scale / natural.Width, scaleY: scale / natural.Height)));

        byte[] file = ExportedPdf.Export([builder.Build()], pictures.Settings(null) with { Diagnostics = new DiagnosticsReporter(sink) });

        Assert.AreEqual(isOver, sink.Diagnostics.Any(static d => d.Code.ToString() == "PS2712"));
        Assert.AreEqual(!isOver && mode != ImageTileMode.None, ExportedPdf.Latin1(file).Contains("/PatternType 1", StringComparison.Ordinal));
        if (isOver)
        {
            AssertAverage(file);
        }
    }

    /// <summary>PDF/A-1 has no soft mask, so the island is one of the opaque ones of the flattening.</summary>
    [TestMethod]
    [Requirement("FR-PDF-102")]
    [Requirement("FR-PDF-134")]
    [DataRow(1)]
    [DataRow(2)]
    public void PdfA_HasTheIslandToo(int part)
    {
        var sink = new CollectingDiagnosticsSink();
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with
        {
            MajorVersion = 1,
            MinorVersion = part == 1 ? 4 : 7,
            Xmp = new XmpMetadata { Identification = new XmpIdentification { PdfAPart = part, PdfAConformance = "B" } },
            Diagnostics = new DiagnosticsReporter(sink),
        };
        var builder = new DisplayListBuilder(s_page);
        builder.PushTransform(Matrix3x2.CreateScale(0.5f));
        builder.FillPath(builder.AddPath(Rect(40, 20, 120, 80)), Pattern(builder, 0.8f));
        builder.PopTransform();
        builder.FillPath(builder.AddPath(Rect(150, 10, 40, 40)), Pattern(builder, 8f));
        using var output = new System.IO.MemoryStream();
        using (var writer = new PdfDocumentWriter(output, settings))
        {
            writer.BeginDocument(Graphics.Backends.DocumentInfo.Default);
            writer.RenderPage(writer.PrepareForProfile(builder.Build(), 300, null, default), default);
            writer.EndDocument();
        }

        byte[] file = output.ToArray();
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.ToString() == "PS2712"));
        Assert.HasCount(1, Pictures(file));
        Assert.AreEqual(1, PatternPattern().Count(ExportedPdf.Latin1(file)));
        Assert.AreEqual(part != 1, ExportedPdf.Latin1(file).Contains("/SMask", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void TransformWithoutArea_DrawsNothing()
    {
        (byte[] file, List<Diagnostic> reported) = Export(static builder =>
        {
            builder.PushTransform(new Matrix3x2(1, 0, 0, 0, 0, 0));
            builder.FillPath(builder.AddPath(Rect(20, 10, 60, 40)), Pattern(builder, 0.1f));
            builder.PopTransform();
        });

        Assert.IsEmpty(reported);
        Assert.IsEmpty(Pictures(file));
    }

    private static (byte[] File, List<Diagnostic> Reported) Export(Action<DisplayListBuilder> draw, SizeF? size = null)
    {
        var sink = new CollectingDiagnosticsSink();
        var builder = new DisplayListBuilder(size ?? s_page);
        draw(builder);
        byte[] file = ExportedPdf.Export([builder.Build()], ExportedPdf.PlainClassic with { Diagnostics = new DiagnosticsReporter(sink) });
        return (file, [.. sink.Diagnostics]);
    }

    // White tiles whose upper half is blue.
    private static PaintId Pattern(DisplayListBuilder builder, float side)
    {
        DisplayListBuilder tile = builder.BeginSubList();
        tile.FillPath(builder.AddPath(Rect(0, 0, side, side)), builder.AddPaint(new SolidPaint(new ColorF(1, 1, 1, 1))));
        tile.FillPath(builder.AddPath(Rect(0, 0, side, side / 2)), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 1, 1))));
        return builder.AddPaint(PatternPaint.FromSubList(tile.EndSubList(), new RectangleF(0, 0, side, side)));
    }

    private static Path Rect(float x, float y, float width, float height)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(x, y))
            .LineTo(new Vector2(x + width, y))
            .LineTo(new Vector2(x + width, y + height))
            .LineTo(new Vector2(x, y + height))
            .Close()
            .ToPath();
    }

    // The pictures without their soft masks.
    private static List<(Dictionary<string, object?> Dictionary, byte[] Data)> Pictures(byte[] file)
    {
        return PdfTextExtractor.Images(file).FindAll(static p => p.Data.Length == 3 * (int)(double)p.Dictionary["Width"]! * (int)(double)p.Dictionary["Height"]!);
    }

    // The middle of the island has the mean of the tile, whatever tile a pixel falls on: (128, 128, 255) within the grid of the pixels.
    private static void AssertAverage(byte[] file)
    {
        (Dictionary<string, object?> picture, byte[] pixels) = Pictures(file)[0];
        int width = (int)(double)picture["Width"]!;
        int height = (int)(double)picture["Height"]!;
        double[] sum = new double[3];
        int count = 0;
        for (int y = height / 4; y < height * 3 / 4; y++)
        {
            for (int x = width / 4; x < width * 3 / 4; x++, count++)
            {
                for (int channel = 0; channel < 3; channel++)
                {
                    sum[channel] += pixels[(3 * ((y * width) + x)) + channel];
                }
            }
        }

        Assert.AreEqual(128, sum[0] / count, 12);
        Assert.AreEqual(128, sum[1] / count, 12);
        Assert.AreEqual(255, sum[2] / count, 2);
    }

    // The box of the only image of a content stream in the space of the page, y down.
    private static (double Left, double Top, double Right, double Bottom) Placement(string content)
    {
        Match match = ImagePattern().Match(content);
        Assert.IsTrue(match.Success, content);
        double[] m = [.. match.Groups[1].Value.Split(' ').Select(static v => double.Parse(v, CultureInfo.InvariantCulture))];
        double x = m[4] + m[0];
        double y = m[5] + m[3];
        return (Math.Min(m[4], x), Math.Min(m[5], y), Math.Max(m[4], x), Math.Max(m[5], y));
    }

    [GeneratedRegex(@"([-0-9. ]+) cm\n/Im\d+ Do")]
    private static partial Regex ImagePattern();

    [GeneratedRegex("/PatternType 1")]
    private static partial Regex PatternPattern();
}
