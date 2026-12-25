// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Transparency;

/// <summary>
/// Tests of the raster islands of the PDF backend (T27.05.05, spec 27 section 6.17, FR-PDF-096, FR-PDF-097, FR-PDF-100, FR-PDF-101,
/// FR-PDF-103): the capabilities per profile, the image and soft mask of an island, un-premultiplication, placement at the island bounds,
/// resolution and pixel-limit reduction with <c>PS2710</c>, sharing of identical islands, PDF/A-1, and invisible text. The unit tests render with
/// a renderer of their own that fills the island with one premultiplied color, so the expected samples are worked out by hand from the
/// definition of premultiplied alpha; the end-to-end tests use the managed rasterizer and look only at the structure of the file.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class RasterIslandWriterTests
{
    private const string Flip = "1 0 0 -1 0 100 cm\n";

    private static readonly SizeF s_pageSize = new(200, 100);
    private static readonly PdfContentWriterSettings s_lines = new() { OneOperatorPerLine = true };
    private static readonly ResourceBudget s_budget = new(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);

    // A renderer that fills the grid cells of the requested bounds with one premultiplied RGBA color and records the requests.
    private sealed class SolidRenderer(byte red, byte green, byte blue, byte alpha, Action<Span<byte>>? paint = null) : IRasterIslandRenderer
    {
        public List<IslandRequest> Requests { get; } = [];

        public RasterIsland Render(IslandRequest request, CancellationToken ct)
        {
            Requests.Add(request);
            double scale = request.Dpi / 72.0;
            double left = Math.Floor(request.Bounds.Left * scale);
            double top = Math.Floor(request.Bounds.Top * scale);
            double right = Math.Ceiling(request.Bounds.Right * scale);
            double bottom = Math.Ceiling(request.Bounds.Bottom * scale);
            int width = (int)(right - left);
            int height = (int)(bottom - top);
            RentedBuffer<byte> buffer = s_budget.Buffers.Rent<byte>(4 * width * height);
            Span<byte> pixels = buffer.Span;
            for (int i = 0; i < width * height; i++)
            {
                pixels[4 * i] = red;
                pixels[(4 * i) + 1] = green;
                pixels[(4 * i) + 2] = blue;
                pixels[(4 * i) + 3] = alpha;
            }

            paint?.Invoke(pixels[..(4 * width * height)]);
            var image = new MaterializedImage(buffer, new Size2I(width, height), 4 * width);
            var placement = RectangleF.FromEdges((float)(left / scale), (float)(top / scale), (float)(right / scale), (float)(bottom / scale));
            return new RasterIsland(image, placement, request.Dpi);
        }
    }

    private sealed record Emitted(string Content, WrittenObjects Objects, PdfResourceScope Resources, RasterIslandWriter Islands, bool Transparent);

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

    private static void Fill(DisplayListBuilder builder, float x, float y, float width, float height)
    {
        builder.FillPath(builder.AddPath(Rect(x, y, width, height)), builder.AddPaint(new SolidPaint(new ColorF(1, 0, 0, 1))));
    }

    private static LayerParams Blurred()
    {
        return new LayerParams(1f, effects: EffectStack.Create([new BlurEffect(2f, growBounds: true)]));
    }

    // One blurred layer with a red rectangle at (x, y), 30 x 20.
    private static DisplayList BlurredRect(float x = 10, float y = 10)
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(Blurred());
        Fill(builder, x, y, 30, 20);
        builder.PopLayer();
        return builder.Build();
    }

    // The page as the planner gives it to a backend with the capabilities of the PDF writer, with islands at 72 DPI so that their edges are whole points.
    private static DisplayList Planned(DisplayList page, PlannerOptions? options = null)
    {
        return FallbackRewriter.Rewrite(FallbackPlanner.Plan(page, PdfBackendCapabilities.For(0)), options ?? new PlannerOptions { IslandDpi = 72f });
    }

    private static Emitted Emit(DisplayList page, IRasterIslandRenderer renderer, RasterIslandWriterSettings? settings = null, Action<RasterIslandWriter>? configure = null)
    {
        string content = string.Empty;
        PdfResourceScope scope = new();
        RasterIslandWriter? islands = null;
        bool transparent = false;
        var objects = WrittenObjects.Capture(writer =>
        {
            using PdfStreamWriter streams = new(writer);
            PageTransparencyTracker tracker = new();
            islands = new RasterIslandWriter(writer, streams, renderer, settings, tracker);
            configure?.Invoke(islands);
            using PooledBufferWriter output = new(initialCapacity: 1);
            PdfPageEmitter emitter = new(new PdfContentWriter(output, s_lines), scope, islands: islands);
            emitter.EmitPage(Planned(page));
            content = Encoding.ASCII.GetString(output.WrittenSpan);
            transparent = tracker.Uses(scope);
        });
        return new Emitted(content, objects, scope, islands!, transparent);
    }

    private static string Number(float value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    // The decoded data of a stream object read back by WrittenObjects.
    private static byte[] StreamData(string body)
    {
        int start = body.IndexOf(">>\nstream\n", StringComparison.Ordinal) + ">>\nstream\n".Length;
        int end = body.LastIndexOf("\nendstream", StringComparison.Ordinal);
        byte[] data = Encoding.Latin1.GetBytes(body[start..end]);
        using ZLibStream inflate = new(new MemoryStream(data), CompressionMode.Decompress);
        using MemoryStream decoded = new();
        inflate.CopyTo(decoded);
        return decoded.ToArray();
    }

    private static string Dictionary(string body)
    {
        return body[..(body.IndexOf(">>\nstream\n", StringComparison.Ordinal) + 2)];
    }

    // Capabilities --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-101")]
    public void ProfileCapabilities_AreThoseOfTheSpecification()
    {
        BackendCapabilities full = BackendCapabilities.BlendModes | BackendCapabilities.SoftMasks | BackendCapabilities.RectGradients
            | BackendCapabilities.PatternPaint | BackendCapabilities.ImageTiling | BackendCapabilities.TextAsGlyphs | BackendCapabilities.Links
            | BackendCapabilities.StructureTags | BackendCapabilities.Isolation;
        BackendCapabilities pdfA1 = BackendCapabilities.PatternPaint | BackendCapabilities.ImageTiling | BackendCapabilities.TextAsGlyphs
            | BackendCapabilities.Links | BackendCapabilities.StructureTags;

        Assert.AreEqual(full, PdfBackendCapabilities.ForProfile(0));
        Assert.AreEqual(full, PdfBackendCapabilities.ForProfile(2));
        Assert.AreEqual(full, PdfBackendCapabilities.ForProfile(4));
        Assert.AreEqual(pdfA1, PdfBackendCapabilities.ForProfile(1));
        foreach (int part in new[] { 0, 1, 2, 3, 4 })
        {
            BackendCapabilities declared = PdfBackendCapabilities.ForProfile(part);
            Assert.AreEqual(BackendCapabilities.None, declared & (BackendCapabilities.Effects | BackendCapabilities.ShapeGradients | BackendCapabilities.SweepGradients | BackendCapabilities.CompositeOperators));
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-101")]
    public void WriterCapabilities_AreTheProfileSetLimitedToTheWritersThatExist()
    {
        BackendCapabilities today = BackendCapabilities.BlendModes | BackendCapabilities.SoftMasks | BackendCapabilities.Isolation
            | BackendCapabilities.RectGradients | BackendCapabilities.PatternPaint | BackendCapabilities.ImageTiling | BackendCapabilities.TextAsGlyphs | BackendCapabilities.Links | BackendCapabilities.StructureTags;
        using (PdfDocumentWriter writer = new(new MemoryStream()))
        {
            Assert.AreEqual(today, writer.Capabilities);
        }

        PdfDocumentWriterSettings pdfA1 = new() { Xmp = new PowerSharp.Export.Pdf.Metadata.XmpMetadata { Identification = new PowerSharp.Export.Pdf.Metadata.XmpIdentification { PdfAPart = 1 } } };
        using (PdfDocumentWriter writer = new(new MemoryStream(), pdfA1))
        {
            Assert.AreEqual(BackendCapabilities.PatternPaint | BackendCapabilities.ImageTiling | BackendCapabilities.TextAsGlyphs | BackendCapabilities.Links | BackendCapabilities.StructureTags, writer.Capabilities);
        }

        PdfDocumentWriterSettings pdfA2 = new() { Xmp = new PowerSharp.Export.Pdf.Metadata.XmpMetadata { Identification = new PowerSharp.Export.Pdf.Metadata.XmpIdentification { PdfAPart = 2 } } };
        using (PdfDocumentWriter writer = new(new MemoryStream(), pdfA2))
        {
            Assert.AreEqual(today, writer.Capabilities);
        }
    }

    // The image, its soft mask and its placement -------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-096")]
    public void EffectLayer_IsAnImageWithASoftMask_DrawnAtTheIslandBounds()
    {
        SolidRenderer renderer = new(64, 32, 0, 128);
        Emitted emitted = Emit(BlurredRect(), renderer);

        // One island, confined to the layer: the bounds hold the rectangle grown by the blur and lie on the 72-DPI grid within the page.
        IslandRequest request = renderer.Requests.Single();
        RectangleF bounds = request.Bounds;
        Assert.AreEqual(72f, request.Dpi);
        Assert.IsTrue(bounds.Left < 10 && bounds.Top < 10 && bounds.Right > 40 && bounds.Bottom > 30, bounds.ToString());
        Assert.IsTrue(bounds.Left >= 0 && bounds.Top >= 0 && bounds.Right <= 200 && bounds.Bottom <= 100, bounds.ToString());
        Assert.IsTrue(bounds.Right - bounds.Left < 60, "The island is confined to the layer bounds, not the page.");
        foreach (float edge in new[] { bounds.Left, bounds.Top, bounds.Right, bounds.Bottom })
        {
            Assert.AreEqual(MathF.Round(edge), edge, "The edges of a 72-DPI island are whole points.");
        }

        // Section 6.4: the unit square of image space goes to the bounds with the first row at the top: W 0 0 -H X Y+H.
        string matrix = string.Join(' ', Number(bounds.Width), "0 0", Number(-bounds.Height), Number(bounds.X), Number(bounds.Y + bounds.Height));
        Assert.AreEqual(Flip + "q\n" + matrix + " cm\n/Im1 Do\nQ\n", emitted.Content);

        // The image (3) is named first and names its soft mask (4); both are 8-bit, Flate compressed and as large as the island in pixels.
        int width = (int)bounds.Width;
        int height = (int)bounds.Height;
        Assert.AreEqual("3,4", string.Join(',', emitted.Objects.Order));
        StringAssert.StartsWith(
            Dictionary(emitted.Objects[3]),
            "<</Type/XObject/Subtype/Image/Width " + width + "/Height " + height + "/ColorSpace/DeviceRGB/BitsPerComponent 8/SMask 4 0 R/Filter/FlateDecode/Length ");
        StringAssert.StartsWith(
            Dictionary(emitted.Objects[4]),
            "<</Type/XObject/Subtype/Image/Width " + width + "/Height " + height + "/ColorSpace/DeviceGray/BitsPerComponent 8/Filter/FlateDecode/Length ");
        Assert.IsTrue(emitted.Resources.TryGetName(PdfResourceKind.Image, 3, out string? name));
        Assert.AreEqual("Im1", name);
        Assert.IsFalse(emitted.Resources.TryGetName(PdfResourceKind.Image, 4, out _), "The soft mask is named by the image, not by the page.");

        // FR-PDF-098: an image with a soft mask is transparency.
        Assert.IsTrue(emitted.Transparent);
        Assert.AreEqual(1, emitted.Islands.IslandCount);
        Assert.AreEqual(1, emitted.Islands.ImageCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-096")]
    public void Pixels_AreUnpremultiplied_AndTheAlphaIsTheSoftMask()
    {
        // Premultiplied (64, 32, 0) at alpha 128 is the straight color (64 × 255 / 128, 32 × 255 / 128, 0) = (127.5, 63.75, 0), rounded (128, 64, 0).
        Emitted emitted = Emit(BlurredRect(), new SolidRenderer(64, 32, 0, 128));
        byte[] color = StreamData(emitted.Objects[3]);
        byte[] alpha = StreamData(emitted.Objects[4]);

        Assert.AreEqual(alpha.Length * 3, color.Length);
        for (int i = 0; i < alpha.Length; i++)
        {
            Assert.AreEqual(128, alpha[i]);
            Assert.AreEqual(128, color[3 * i]);
            Assert.AreEqual(64, color[(3 * i) + 1]);
            Assert.AreEqual(0, color[(3 * i) + 2]);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-096")]
    public void OpaqueIsland_HasNoSoftMask_AndIsNoTransparency()
    {
        Emitted emitted = Emit(BlurredRect(), new SolidRenderer(10, 20, 30, 255));

        Assert.AreEqual("3", string.Join(',', emitted.Objects.Order));
        StringAssert.StartsWith(Dictionary(emitted.Objects[3]), "<</Type/XObject/Subtype/Image/Width ");
        Assert.IsFalse(Dictionary(emitted.Objects[3]).Contains("/SMask", StringComparison.Ordinal));
        CollectionAssert.AreEqual(new byte[] { 10, 20, 30 }, StreamData(emitted.Objects[3])[..3]);
        Assert.IsFalse(emitted.Transparent);
    }

    [TestMethod]
    [Requirement("FR-PDF-096")]
    public void IslandWithoutVisiblePixels_DrawsNothing()
    {
        Emitted emitted = Emit(BlurredRect(), new SolidRenderer(0, 0, 0, 0));

        Assert.AreEqual(Flip, emitted.Content);
        Assert.AreEqual(0, emitted.Objects.Count);
        Assert.AreEqual(0, emitted.Islands.IslandCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-096")]
    public void IslandInsideATransform_MapsTheUnitSquareToItsPageBounds()
    {
        // The island is drawn in the space of the transform; the cm operators after the page flip, combined (each later one first, as cm
        // premultiplies), must be the image flip times unit-to-bounds in page space, however the emitter folds the transform into them.
        Matrix3x2 transform = new(2f, 0f, 0f, 2f, 10f, 5f);
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushTransform(transform);
        builder.PushLayer(Blurred());
        Fill(builder, 5, 5, 20, 10);
        builder.PopLayer();
        builder.PopTransform();
        SolidRenderer renderer = new(0, 0, 0, 200);
        Emitted emitted = Emit(builder.Build(), renderer);

        MatchCollection matrices = CmPattern().Matches(emitted.Content);
        Assert.IsGreaterThan(1, matrices.Count, emitted.Content);
        Matrix3x2 actual = Matrix3x2.Identity;
        foreach (Match match in matrices.Skip(1))
        {
            float[] values = [.. match.Groups[1].Value.Split(' ').Select(static v => float.Parse(v, CultureInfo.InvariantCulture))];
            actual = new Matrix3x2(values[0], values[1], values[2], values[3], values[4], values[5]) * actual;
        }

        RectangleF bounds = renderer.Requests.Single().Bounds;
        Matrix3x2 expected = new Matrix3x2(1f, 0f, 0f, -1f, 0f, 1f) * new Matrix3x2(bounds.Width, 0f, 0f, bounds.Height, bounds.X, bounds.Y);
        Assert.IsTrue(bounds.Left <= 20 && bounds.Top <= 15 && bounds.Right >= 60 && bounds.Bottom >= 35, "The island holds the transformed rectangle: " + bounds);
        Assert.AreEqual(expected.M11, actual.M11, 1e-3f);
        Assert.AreEqual(expected.M12, actual.M12, 1e-3f);
        Assert.AreEqual(expected.M21, actual.M21, 1e-3f);
        Assert.AreEqual(expected.M22, actual.M22, 1e-3f);
        Assert.AreEqual(expected.M31, actual.M31, 1e-3f);
        Assert.AreEqual(expected.M32, actual.M32, 1e-3f);
    }

    // Sharing ------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-100")]
    public void IslandsWithTheSamePixels_ShareOneImage()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(Blurred());
        Fill(builder, 10, 10, 30, 20);
        builder.PopLayer();
        builder.PushLayer(Blurred());
        Fill(builder, 110, 50, 30, 20);
        builder.PopLayer();
        Emitted emitted = Emit(builder.Build(), new SolidRenderer(64, 32, 0, 128));

        Assert.AreEqual(2, emitted.Islands.IslandCount);
        Assert.AreEqual(1, emitted.Islands.ImageCount);
        Assert.AreEqual("3,4", string.Join(',', emitted.Objects.Order));
        Assert.AreEqual(2, Regex.Count(emitted.Content, "/Im1 Do"));
    }

    [TestMethod]
    [Requirement("FR-PDF-100")]
    public void IslandsWithOtherPixels_AreTwoImages()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(Blurred());
        Fill(builder, 10, 10, 30, 20);
        builder.PopLayer();
        builder.PushLayer(Blurred());
        Fill(builder, 110, 50, 40, 20);
        builder.PopLayer();
        Emitted emitted = Emit(builder.Build(), new SolidRenderer(64, 32, 0, 128));

        Assert.AreEqual(2, emitted.Islands.ImageCount);
        StringAssert.Contains(emitted.Content, "/Im1 Do");
        StringAssert.Contains(emitted.Content, "/Im2 Do");
    }

    [TestMethod]
    [Requirement("FR-PDF-100")]
    public void TheSameIslandOnTwoPages_SharesOneImageObject()
    {
        // The managed rasterizer renders the outer-shadow scene; the second page draws the image objects of the first.
        DisplayList scene = ConformanceScenes.Load("effects-outer-shadow").List;
        using MemoryStream output = new();
        int islands;
        int images;
        using (PdfDocumentWriter writer = new(output, ExportedPdf.Packed))
        {
            BackendRunner.Render(writer, DocumentInfo.Default, [scene, scene]);
            islands = writer.RasterIslandCount;
            images = writer.RasterIslandImageCount;
        }

        Assert.AreEqual(10, islands, "The scene has five shadowed layers, on each of two pages.");
        Assert.AreEqual(5, images);
        string text = ExportedPdf.Latin1(output.ToArray());
        Assert.AreEqual(5, Regex.Count(text, "/Subtype/Image/Width \\d+/Height \\d+/ColorSpace/DeviceRGB/BitsPerComponent 8/SMask"));
        List<string> contents = ExportedPdf.ContentStreams(output.ToArray());
        Assert.HasCount(2, contents);
        Assert.AreEqual(contents[0], contents[1]);
    }

    // Resolution ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-103")]
    public void RasterIslandDpi_IsTheResolutionOfTheIsland()
    {
        CollectingDiagnosticsSink sink = new();
        SolidRenderer renderer = new(0, 0, 0, 255);
        Emitted emitted = Emit(BlurredRect(), renderer, new RasterIslandWriterSettings { Dpi = 144f, Diagnostics = new DiagnosticsReporter(sink) });

        IslandRequest request = renderer.Requests.Single();
        Assert.AreEqual(144f, request.Dpi);
        Assert.IsEmpty(sink.Diagnostics);
        Assert.AreEqual(0, emitted.Islands.ReducedCount);

        // Twice the resolution of the planner's 72-DPI grid: the image has twice the pixels per axis.
        int width = (int)Math.Round(request.Bounds.Width * 2);
        StringAssert.Contains(Dictionary(emitted.Objects[3]), "/Width " + width.ToString(CultureInfo.InvariantCulture) + "/");
    }

    [TestMethod]
    [Requirement("FR-PDF-103")]
    public void PixelLimit_LowersTheResolution_WithPS2710()
    {
        CollectingDiagnosticsSink sink = new();
        SolidRenderer renderer = new(0, 0, 0, 255);
        Emitted emitted = Emit(
            BlurredRect(),
            renderer,
            new RasterIslandWriterSettings { Dpi = 300f, PixelLimit = 400, Diagnostics = new DiagnosticsReporter(sink) });

        IslandRequest request = renderer.Requests.Single();
        Assert.IsLessThan(300f, request.Dpi);
        long pixels = (long)Math.Ceiling(request.Bounds.Right * request.Dpi / 72.0) - (long)Math.Floor(request.Bounds.Left * request.Dpi / 72.0);
        pixels *= (long)Math.Ceiling(request.Bounds.Bottom * request.Dpi / 72.0) - (long)Math.Floor(request.Bounds.Top * request.Dpi / 72.0);
        Assert.IsLessThanOrEqualTo(400L, pixels);
        Assert.AreEqual(1, emitted.Islands.ReducedCount);
        Diagnostic reported = sink.Diagnostics.Single();
        Assert.AreEqual("PS2710", reported.Code.ToString());
        Assert.AreEqual(DiagnosticSeverity.Info, reported.Severity);
    }

    [TestMethod]
    [Requirement("FR-PDF-103")]
    public void IslandThatThePlannerReduced_IsReportedAsPS2710()
    {
        CollectingDiagnosticsSink sink = new();
        SolidRenderer renderer = new(0, 0, 0, 255);
        DisplayList planned = FallbackRewriter.Rewrite(
            FallbackPlanner.Plan(BlurredRect(), PdfBackendCapabilities.For(0)),
            new PlannerOptions { IslandDpi = 300f, Limits = ResourceLimits.Server with { MaxRasterIslandPixels = 400 } });
        string content = string.Empty;
        _ = WrittenObjects.Capture(writer =>
        {
            using PdfStreamWriter streams = new(writer);
            RasterIslandWriter islands = new(writer, streams, renderer, new RasterIslandWriterSettings { Diagnostics = new DiagnosticsReporter(sink) });
            using PooledBufferWriter output = new(initialCapacity: 1);
            new PdfPageEmitter(new PdfContentWriter(output, s_lines), new PdfResourceScope(), islands: islands).EmitPage(planned);
            content = Encoding.ASCII.GetString(output.WrittenSpan);
        });

        Assert.IsLessThan(300f, renderer.Requests.Single().Dpi);
        Assert.AreEqual("PS2710", sink.Diagnostics.Single().Code.ToString());
        StringAssert.Contains(content, "/Im1 Do");
    }

    [TestMethod]
    [Requirement("FR-PDF-103")]
    public void Settings_OutsideTheirRange_AreRejected()
    {
        _ = WrittenObjects.Capture(writer =>
        {
            using PdfStreamWriter streams = new(writer);
            SolidRenderer renderer = new(0, 0, 0, 255);
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RasterIslandWriter(writer, streams, renderer, new RasterIslandWriterSettings { Dpi = 71f }));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RasterIslandWriter(writer, streams, renderer, new RasterIslandWriterSettings { Dpi = 1201f }));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RasterIslandWriter(writer, streams, renderer, new RasterIslandWriterSettings { PixelLimit = 15 }));
        });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PdfDocumentWriter(new MemoryStream(), new PdfDocumentWriterSettings { RasterIslandDpi = 50f }));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PdfDocumentWriter(new MemoryStream(), new PdfDocumentWriterSettings { RasterIslandPixelLimit = 1 }));
    }

    // The samples are written some rows at a time; an island of several such blocks, no two rows alike, has to be the same as one that is converted at once.
    [TestMethod]
    [Requirement("NFR-PDF-006")]
    [DataRow(false)]
    [DataRow(true)]
    public void IslandOfManyBlocks_HasEverySample(bool opaque)
    {
        byte[] source = [];
        SolidRenderer renderer = new(0, 0, 0, 0, pixels =>
        {
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int a = i / 4 % 251;
                pixels[i] = (byte)(a * (i / 1021 % 256) / 255);
                pixels[i + 1] = (byte)(a / 2);
                pixels[i + 2] = (byte)a;
                pixels[i + 3] = (byte)a;
            }

            source = pixels.ToArray();
        });
        Emitted emitted = Emit(BlurredRect(), renderer, new RasterIslandWriterSettings { Dpi = 600f, Opaque = opaque });

        int count = source.Length / 4;
        byte[] color = new byte[3 * count];
        byte[] alpha = new byte[count];
        _ = RasterIslandWriter.Unpremultiply(source, count, 1, source.Length, color, alpha);
        Assert.IsGreaterThan(3 * 65536, color.Length);
        if (opaque)
        {
            for (int i = 0; i < color.Length; i++)
            {
                color[i] = (byte)(((color[i] * alpha[i / 3]) + (255 * (255 - alpha[i / 3])) + 127) / 255);
            }
        }

        Assert.IsTrue(color.AsSpan().SequenceEqual(StreamData(emitted.Objects[3])));
        Assert.AreEqual(opaque ? 1 : 2, emitted.Objects.Count);
        if (!opaque)
        {
            Assert.IsTrue(alpha.AsSpan().SequenceEqual(StreamData(emitted.Objects[4])));
        }
    }

    // PDF/A-1 ------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-102")]
    public void PdfA1_IslandWithTransparency_IsPaintedOnWhite_AndOpaqueIslandsHaveNoMask()
    {
        Emitted half = Emit(BlurredRect(), new SolidRenderer(64, 32, 0, 128), new RasterIslandWriterSettings { Opaque = true });
        Assert.AreEqual(1, half.Objects.Count);
        Assert.IsFalse(half.Objects[3].Contains("/SMask", StringComparison.Ordinal));

        Emitted opaque = Emit(BlurredRect(), new SolidRenderer(10, 20, 30, 255), new RasterIslandWriterSettings { Opaque = true });
        Assert.AreEqual(1, opaque.Objects.Count);
        Assert.IsFalse(opaque.Objects[3].Contains("/SMask", StringComparison.Ordinal));
    }

    // Invisible text -----------------------------------------------------------------------------------------------------------------------

    private static GlyphRun Run(float x, float y)
    {
        return GlyphRun.Create(
            BoxGlyphFontFace.Default,
            10f,
            [5u, 6u],
            GlyphPositions.FromAdvances([6f, 6f]),
            new PointF(x, y),
            GlyphOrientation.Horizontal,
            0,
            "en",
            "Hi",
            [new GlyphCluster(0, 1), new GlyphCluster(1, 1)]);
    }

    private static DisplayList TextInBlurredLayer()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(Blurred());
        Fill(builder, 10, 10, 30, 20);
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(12, 25)), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1))));
        builder.PopLayer();
        return builder.Build();
    }

    [TestMethod]
    [Requirement("FR-PDF-097")]
    public void GlyphRunsInsideAnIsland_AreWrittenOverItWithRenderingMode3()
    {
        List<GlyphRun> named = [];
        Emitted emitted = Emit(
            TextInBlurredLayer(),
            new SolidRenderer(0, 0, 0, 255),
            configure: islands => islands.TextWriter = (content, run, toPage, resources) =>
            {
                named.Add(run);
                Assert.AreEqual(Matrix3x2.Identity, toPage);
                content.WriteOperator("BT"u8);
                content.WriteOperator("ET"u8);
                return true;
            });

        StringAssert.EndsWith(emitted.Content, "/Im1 Do\nQ\nBT\nET\n");
        Assert.HasCount(1, named);
        Assert.AreEqual("Hi", named[0].SourceText);
        Assert.AreEqual(1, emitted.Islands.InvisibleRunCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-097")]
    public void InvisibleText_IsLeftOutWhenDisabledOrWithoutAFont()
    {
        Emitted disabled = Emit(
            TextInBlurredLayer(),
            new SolidRenderer(0, 0, 0, 255),
            new RasterIslandWriterSettings { InvisibleText = false },
            islands => islands.TextWriter = static (_, _, _, _) => throw new InvalidOperationException());
        Assert.DoesNotContain("BT", disabled.Content);

        Emitted noFont = Emit(TextInBlurredLayer(), new SolidRenderer(0, 0, 0, 255), configure: islands => islands.TextWriter = static (_, _, _, _) => false);
        Assert.DoesNotContain("BT", noFont.Content);
        StringAssert.EndsWith(noFont.Content, "/Im1 Do\nQ\n");

        Emitted unset = Emit(TextInBlurredLayer(), new SolidRenderer(0, 0, 0, 255));
        Assert.DoesNotContain("BT", unset.Content);
    }

    [TestMethod]
    [Requirement("FR-PDF-097")]
    public void FindGlyphRuns_FollowsTheTransforms()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushTransform(Matrix3x2.CreateTranslation(100f, 0f));
        builder.PushLayer(Blurred());
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(1, 2)), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1))));
        builder.PushTransform(Matrix3x2.CreateScale(2f));
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(3, 4)), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1))));
        builder.PopTransform();
        builder.PopLayer();
        builder.PopTransform();
        DisplayList page = builder.Build();

        var request = IslandRequest.ForCommandRange(page, 1, page.CommandCount - 2, new RectangleF(0, 0, 200, 100), 72f);
        List<(GlyphRun Run, Matrix3x2 ToPage)> runs = RasterIslandWriter.FindGlyphRuns(request);

        Assert.HasCount(2, runs);
        Assert.AreEqual(Matrix3x2.CreateTranslation(100f, 0f), runs[0].ToPage);
        Assert.AreEqual(Matrix3x2.CreateScale(2f) * Matrix3x2.CreateTranslation(100f, 0f), runs[1].ToPage);
    }

    // End to end ---------------------------------------------------------------------------------------------------------------------------

    public static IEnumerable<object[]> EffectScenes => ConformanceScenes.All
        .Where(static s => s.Category == "effects")
        .Select(static s => new object[] { s.Name });

    [TestMethod]
    [Requirement("FR-PDF-096")]
    [DynamicData(nameof(EffectScenes))]
    public void EffectScene_ExportsItsLayersAsIslands_AndKeepsTheRestVector(string name)
    {
        DisplayList scene = ConformanceScenes.Load(name).List;
        byte[] file = ExportedPdf.Export([scene], ExportedPdf.PlainClassic);
        string text = ExportedPdf.Latin1(file);
        string content = ExportedPdf.ContentStreams(file).Single();

        // Shadow, glow, soft edge, reflection and the rest are images with soft masks; the page backgrounds and the panels stay paths.
        Assert.IsTrue(Regex.IsMatch(content, "/Im\\d+ Do"), content);
        Assert.IsTrue(content.Contains("\nf\n", StringComparison.Ordinal), "The fills outside the islands stay vector.");
        StringAssert.Contains(text, "/Subtype/Image/");
        Assert.IsTrue(PageGroupFiles.PageHasGroup(text, 0) == text.Contains("/SMask", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-101")]
    public void BlendLayer_ReachesTheLayerWriter_AsAGroupAndNotAnIsland()
    {
        DisplayListBuilder builder = new(s_pageSize);
        Fill(builder, 0, 0, 100, 100);
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        builder.FillPath(builder.AddPath(Rect(20, 20, 50, 50)), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 1, 1))));
        builder.PopLayer();

        using MemoryStream output = new();
        using (PdfDocumentWriter writer = new(output, ExportedPdf.PlainClassic))
        {
            BackendRunner.Render(writer, DocumentInfo.Default, [builder.Build()]);
            Assert.AreEqual(0, writer.RasterIslandCount);
        }

        string text = ExportedPdf.Latin1(output.ToArray());
        StringAssert.Contains(text, "/BM/Multiply");
        StringAssert.Contains(text, "/Group<</S/Transparency/I false/K false/CS/DeviceRGB>>");
        Assert.DoesNotContain("/Subtype/Image", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-101")]
    public void CompositeOperatorLayer_IsARasterIsland()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(1f, isolated: true));
        Fill(builder, 0, 0, 100, 100);
        builder.PushLayer(new LayerParams(1f, composite: CompositeOperator.Xor));
        builder.FillPath(builder.AddPath(Rect(20, 20, 50, 50)), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 1, 1))));
        builder.PopLayer();
        builder.PopLayer();

        using MemoryStream output = new();
        using (PdfDocumentWriter writer = new(output, ExportedPdf.PlainClassic))
        {
            BackendRunner.Render(writer, DocumentInfo.Default, [builder.Build()]);
            Assert.AreEqual(1, writer.RasterIslandCount);
        }

        StringAssert.Contains(ExportedPdf.Latin1(output.ToArray()), "/Subtype/Image/");
    }

    [GeneratedRegex("([-\\d. ]+) cm\\n")]
    private static partial Regex CmPattern();
}
