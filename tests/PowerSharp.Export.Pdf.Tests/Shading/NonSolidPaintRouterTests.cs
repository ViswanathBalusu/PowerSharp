// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Shading;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Shading;

/// <summary>
/// Tests of the routing of gradient paints (T27.06.06, spec 27 FR-PDF-118, FR-PDF-119, SR-PDF-044, section 6.5 step 7): fills to the shading
/// writers, strokes as their outline filled with the shading, glyph fills through a text clip of rendering mode 7, shape and sweep gradients
/// refused (the planner makes them fill-only raster islands), and the wiring into the page emitter and the document writer, where shadings
/// are interned across pages (FR-PDF-120). Expected operators are written by hand from ISO 32000-2 sections 8.5, 8.7.4.5 and 9.3.6.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class NonSolidPaintRouterTests
{
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);
    private static readonly string[] s_twice = ["Sh1", "Sh1"];
    private static readonly GradientStops s_redToBlue = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, s_blue)]);
    private static readonly LinearGradientPaint s_linear = new(new PointF(0, 0), new PointF(100, 0), s_redToBlue);
    private static readonly PdfContentWriterSettings s_lines = new() { OneOperatorPerLine = true };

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

    private static (string Content, WrittenObjects Objects, PdfResourceScope Resources) Write(Func<NonSolidPaintRouter, PdfContentWriter, PdfResourceScope, bool> write)
    {
        string content = string.Empty;
        PdfResourceScope resources = new();
        var objects = WrittenObjects.Capture(writer =>
        {
            NonSolidPaintRouter router = new(new GradientFillWriter(writer, new StopFunctionBuilder(writer)));
            using PooledBufferWriter output = new(1);
            PdfContentWriter contentWriter = new(output, s_lines);
            Assert.IsTrue(write(router, contentWriter, resources));
            contentWriter.Finish();
            content = Encoding.ASCII.GetString(output.WrittenSpan);
        });
        return (content, objects, resources);
    }

    // Fills -----------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-110")]
    public void LinearFill_IsAnAxialShadingInsideThePathClip()
    {
        (string content, WrittenObjects objects, _) = Write((r, c, s) => r.TryFill(c, s, Rect(0, 0, 100, 50), FillRule.EvenOdd, s_linear));

        Assert.AreEqual("q\n0 0 100 50 re\nW*\nn\n/Sh1 sh\nQ\n", content);
        StringAssert.StartsWith(objects[3], "<</ShadingType 2/ColorSpace/DeviceRGB/Coords[0 0 100 0]");
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void RectFill_GoesToTheRectangleWriter()
    {
        RectGradientPaint rect = new(new RectangleF(50, 25, 0, 0), new RectangleF(0, 0, 100, 50), s_redToBlue);
        (string content, _, _) = Write((r, c, s) => r.TryFill(c, s, Rect(0, 0, 100, 50), FillRule.NonZero, rect));

        Assert.AreEqual(4, ShadingPaints().Count(content));
    }

    [TestMethod]
    [Requirement("FR-PDF-118")]
    [Requirement("SR-PDF-044")]
    public void ShapeAndSweepGradients_AreLeftToThePlannersFillIslands()
    {
        SweepGradientPaint sweep = new(new PointF(50, 25), 0f, 6.2832f, s_redToBlue);
        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Write((r, c, s) => r.TryFill(c, s, Rect(0, 0, 100, 50), FillRule.NonZero, sweep)));
        StringAssert.Contains(exception.Message, "FR-PDF-118");
        _ = Assert.ThrowsExactly<NotSupportedException>(() => Write((r, c, s) => r.TryStroke(c, s, Rect(0, 0, 100, 50), new StrokeStyle(2f), sweep)));
        Assert.IsTrue(NonSolidPaintRouter.Handles(sweep));
        Assert.IsFalse(NonSolidPaintRouter.Handles(new SolidPaint(s_red)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Write((r, c, s) => r.TryFill(c, s, Rect(0, 0, 100, 50), FillRule.NonZero, new SolidPaint(s_red))));
    }

    // Strokes ---------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-119")]
    public void GradientStroke_IsItsOutlineFilledWithTheShading()
    {
        // A horizontal line of width 10 with flat caps: its outline is the band 0 <= x <= 100, 20 <= y <= 30.
        var line = new PathBuilder().MoveTo(new Vector2(0, 25)).LineTo(new Vector2(100, 25)).ToPath();
        (string content, WrittenObjects objects, PdfResourceScope resources) = Write((r, c, s) => r.TryStroke(c, s, line, new StrokeStyle(10f), s_linear));

        Assert.DoesNotContain("\nS\n", content);
        Assert.DoesNotContain(" w\n", content);
        StringAssert.Contains(content, "W\nn\n/Sh1 sh\nQ\n");
        var painted = PaintedContent.Read(content, objects, resources);
        foreach (float x in new[] { 0.5f, 25f, 50f, 99.5f })
        {
            Assert.AreEqual(x / 100f, painted.T(new Vector2(x, 21f))!.Value, 1e-4f);
            Assert.AreEqual(x / 100f, painted.T(new Vector2(x, 29f))!.Value, 1e-4f);
            Assert.IsNull(painted.T(new Vector2(x, 31f)));
            Assert.IsNull(painted.T(new Vector2(x, 19f)));
        }

        Assert.IsNull(painted.T(new Vector2(101f, 25f)));
    }

    [TestMethod]
    [Requirement("FR-PDF-119")]
    public void HairlineGradientStroke_IsRefused()
    {
        var line = new PathBuilder().MoveTo(new Vector2(0, 25)).LineTo(new Vector2(100, 25)).ToPath();
        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Write((r, c, s) => r.TryStroke(c, s, line, StrokeStyle.Hairline, s_linear)));
        StringAssert.Contains(exception.Message, "hairline");
    }

    // Glyphs ----------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-119")]
    public void GlyphFill_ClipsWithRenderingMode7ThenPaintsTheShading()
    {
        (string content, _, _) = Write((r, c, s) => r.TryFillGlyphs(c, s, s_linear, new RectangleF(0, 0, 100, 50), 12, static (writer, size) =>
        {
            writer.WriteNameOperand("F1"u8);
            writer.WriteIntegerOperand(size);
            writer.WriteOperator("Tf"u8);
        }));

        Assert.AreEqual("q\nBT\n7 Tr\n/F1 12 Tf\nET\nq\n0 0 100 50 re\nW\nn\n/Sh1 sh\nQ\nQ\n", content);
    }

    [TestMethod]
    [Requirement("FR-PDF-119")]
    public void GlyphFill_WithEmptyBounds_WritesNothing()
    {
        (string content, _, _) = Write((r, c, s) => r.TryFillGlyphs(c, s, s_linear, new RectangleF(10, 10, 0, 0), 0, static (_, _) => Assert.Fail("No glyph is shown.")));
        Assert.AreEqual(string.Empty, content);
    }

    // Opacity ---------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void WithOpacity_ScalesTheStopAlphas()
    {
        Assert.AreSame(s_linear, NonSolidPaintRouter.WithOpacity(s_linear, 1f));
        var scaled = (LinearGradientPaint)NonSolidPaintRouter.WithOpacity(s_linear, 0.5f);
        Assert.AreEqual(0.5f, scaled.Stops[0].Color.A);
        Assert.AreEqual(0.5f, scaled.Stops[1].Color.A);
        Assert.AreEqual(s_linear.Start, scaled.Start);
        Assert.AreEqual(s_linear.End, scaled.End);

        RectGradientPaint rect = new(new RectangleF(50, 25, 0, 0), new RectangleF(0, 0, 100, 50), s_redToBlue);
        Assert.AreEqual(0.25f, ((RectGradientPaint)NonSolidPaintRouter.WithOpacity(rect, 0.25f)).Stops[1].Color.A);
        RadialGradientPaint radial = new(new PointF(5, 5), 0f, new PointF(5, 5), 10f, s_redToBlue);
        Assert.AreEqual(0.75f, ((RadialGradientPaint)NonSolidPaintRouter.WithOpacity(radial, 0.75f)).Stops[0].Color.A);
        _ = Assert.ThrowsExactly<ArgumentException>(() => NonSolidPaintRouter.WithOpacity(new SolidPaint(s_red), 0.5f));
    }

    [TestMethod]
    public void ZeroOpacity_DrawsNothing()
    {
        (string content, WrittenObjects objects, _) = Write((r, c, s) => r.TryFill(c, s, Rect(0, 0, 100, 50), FillRule.NonZero, s_linear, opacity: 0f));
        Assert.AreEqual(string.Empty, content);
        Assert.AreEqual(0, objects.Count);
    }

    // The page emitter and the document -------------------------------------------------------------------------------------------------------

    private const string Header = "psdl-text 1\npage Slide 0 \"gradients\"\nsize 200 100\nbackground none\n" +
        "path1 = M 10 10 L 110 10 L 110 60 L 10 60 Z\n" +
        "paint1 = LinearGradient start (10 0) end (110 0) stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1)\n" +
        "paint2 = RectGradient focus (60 35 0 0) bounds (10 10 100 50) stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1)\n" +
        "stroke1 = width 4\n";

    [TestMethod]
    [Requirement("FR-PDF-110")]
    [Requirement("FR-PDF-119")]
    public void Emitter_WithARouter_WritesGradientFillsAndStrokes()
    {
        DisplayList page = ExportedPdf.Read(Header + "FillPath path1 paint1 NonZero\nStrokePath path1 stroke1 paint1\n");
        string content = string.Empty;
        PdfResourceScope resources = new();
        _ = WrittenObjects.Capture(writer =>
        {
            NonSolidPaintRouter router = new(new GradientFillWriter(writer, new StopFunctionBuilder(writer)));
            using PooledBufferWriter output = new(1);
            new PdfPageEmitter(new PdfContentWriter(output, s_lines), resources, paints: router).EmitPage(page);
            content = Encoding.ASCII.GetString(output.WrittenSpan);
        });

        StringAssert.StartsWith(content, "1 0 0 -1 0 100 cm\nq\n10 10 100 50 re\nW\nn\n/Sh1 sh\nQ\n");

        // The stroke is its outline filled with the same, interned, shading.
        CollectionAssert.AreEqual(s_twice, ShadingPaints().Matches(content).Select(static m => m.Groups[1].Value).ToArray());
        Assert.DoesNotContain("\nS\n", content);
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    [Requirement("FR-PDF-120")]
    public void Document_WritesRectangleAndLinearGradientsAsShadingsInternedAcrossPages()
    {
        DisplayList first = ExportedPdf.Read(Header + "FillPath path1 paint1 NonZero\nFillPath path1 paint2 NonZero\n");
        DisplayList second = ExportedPdf.Read(Header.Replace("\"gradients\"", "\"again\"", StringComparison.Ordinal) + "FillPath path1 paint2 NonZero\nFillPath path1 paint1 NonZero\n");
        byte[] file = ExportedPdf.Export([first, second], ExportedPdf.PlainClassic);
        string text = ExportedPdf.Latin1(file);

        // One linear shading and four wedge shadings, written once for both pages; one function serves them all.
        Assert.AreEqual(5, ShadingDictionaries().Count(text));
        Assert.AreEqual(1, FunctionDictionaries().Count(text));
        List<string> contents = ExportedPdf.ContentStreams(file);
        Assert.HasCount(2, contents);
        foreach (string content in contents)
        {
            Assert.AreEqual(5, ShadingPaints().Count(content));
            Assert.DoesNotContain(" Do\n", content, "A rectangle gradient is not a raster island any more.");
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-119")]
    public void Document_WritesGradientsInsideTransparencyGroups()
    {
        // Two fills under an opacity of 0.5 make a group; its content routes the gradients through the same router.
        DisplayList page = ExportedPdf.Read(Header + "PushLayer opacity 0.5\n  FillPath path1 paint1 NonZero\n  FillPath path1 paint2 NonZero\nPopLayer\n");
        byte[] file = ExportedPdf.Export([page], ExportedPdf.PlainClassic);

        string group = ExportedPdf.TopLevelStreams(file)
            .Where(static s => s.Dictionary.Contains("/Group", StringComparison.Ordinal))
            .Select(static s => Encoding.ASCII.GetString(s.Data))
            .Single();
        Assert.AreEqual(5, ShadingPaints().Count(group));
    }

    [GeneratedRegex("/(Sh\\d+) sh", RegexOptions.CultureInvariant)]
    private static partial Regex ShadingPaints();

    [GeneratedRegex("<</ShadingType 2", RegexOptions.CultureInvariant)]
    private static partial Regex ShadingDictionaries();

    [GeneratedRegex("<</FunctionType 2", RegexOptions.CultureInvariant)]
    private static partial Regex FunctionDictionaries();
}
