// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Reuse;
using PowerSharp.Export.Pdf.Shading;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Shading;

/// <summary>
/// Tests of one soft mask under several gradients (FR-PDF-114 with RR-PDF-003): <see cref="AlphaGradientWriter.TryGetPaintedMaskState{TState}"/>,
/// the color and alpha channels of <see cref="GradientFillWriter.TryFill"/>, and rectangle gradients with transparent stops, whose wedges are
/// painted with opaque colors under one luminosity mask whose group paints the same coats in gray. The page content and the mask group are
/// replayed with <see cref="PaintedContent"/> and compared with the closed form t = max(t<sub>x</sub>, t<sub>y</sub>) of spec 03 section 6.5.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class PaintedMaskTests
{
    private const float ColorBound = 2f / 255f;

    private static readonly PdfContentWriterSettings s_lines = new() { OneOperatorPerLine = true };
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_halfBlue = new(0f, 0f, 1f, 0.5f);
    private static readonly GradientStops s_fading = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, s_halfBlue)]);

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

    private sealed record Filled(string Content, WrittenObjects Objects, PdfResourceScope Resources, int MaskCount);

    private static Filled FillRect(RectGradientPaint paint, Path path, int times = 1)
    {
        string content = string.Empty;
        PdfResourceScope resources = new();
        int masks = 0;
        var objects = WrittenObjects.Capture(writer =>
        {
            using PdfStreamWriter streams = new(writer);
            AlphaGradientWriter alpha = new(writer, streams, new ExtGStateRegistry(writer), PdfStreamFilter.None, s_lines);
            RectGradientWriter rects = new(new GradientFillWriter(writer, new StopFunctionBuilder(writer), alphaMasks: alpha));
            using PooledBufferWriter output = new(1);
            PdfContentWriter contentWriter = new(output, s_lines);
            for (int i = 0; i < times; i++)
            {
                Assert.IsTrue(rects.TryFill(contentWriter, resources, path, FillRule.NonZero, paint));
            }

            contentWriter.Finish();
            content = Encoding.ASCII.GetString(output.WrittenSpan);
            masks = alpha.MaskCount;
        });
        return new Filled(content, objects, resources, masks);
    }

    // The closed form of spec 03 section 6.5, written from the specification (as in RectGradientWriterTests).
    private static float ExpectedT(RectangleF focus, RectangleF bounds, Vector2 p)
    {
        return (float)Math.Max(Axis(p.X, focus.Left, focus.Right, bounds.Left, bounds.Right), Axis(p.Y, focus.Top, focus.Bottom, bounds.Top, bounds.Bottom));

        static double Axis(double v, double f0, double f1, double b0, double b1)
        {
            if (v >= f0 && v <= f1)
            {
                return 0;
            }

            double room = v < f0 ? f0 - b0 : b1 - f1;
            double distance = v < f0 ? f0 - v : v - f1;
            return room > 0 ? Math.Min(1, distance / room) : 1;
        }
    }

    // The group of the one mask dictionary: its content (filter None), its box and a resource scope that names its shadings as the group does.
    private static (string Content, string Box, PdfResourceScope Resources) MaskGroup(WrittenObjects objects)
    {
        int mask = objects.Order.Single(n => objects[n].StartsWith("<</Type/Mask/S/Luminosity/G ", StringComparison.Ordinal));
        int group = int.Parse(objects[mask]["<</Type/Mask/S/Luminosity/G ".Length..^">>".Length].Replace(" 0 R", string.Empty, StringComparison.Ordinal), CultureInfo.InvariantCulture);
        string body = objects[group];
        int start = body.IndexOf("stream\n", StringComparison.Ordinal) + "stream\n".Length;
        string content = body[start..body.LastIndexOf("\nendstream", StringComparison.Ordinal)];
        PdfResourceScope resources = new();
        foreach (Match entry in ShadingEntries().Matches(body).OrderBy(static m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)))
        {
            string name = resources.Use(PdfResourceKind.Shading, int.Parse(entry.Groups[2].Value, CultureInfo.InvariantCulture));
            Assert.AreEqual("Sh" + entry.Groups[1].Value, name);
        }

        return (content, BoxPattern().Match(body).Groups[1].Value, resources);
    }

    // A gray g of the group is the alpha 1 - t / 2 of the fading gradient at t = 2 (1 - g); PaintedContent reads t from a red-to-blue color.
    private static string GrayAsRedToBlue(string groupContent)
    {
        return GrayColor().Replace(groupContent, static m =>
        {
            float gray = float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            Assert.AreEqual(m.Groups[1].Value, m.Groups[2].Value);
            Assert.AreEqual(m.Groups[1].Value, m.Groups[3].Value);
            float t = 2f * (1f - gray);
            return string.Create(CultureInfo.InvariantCulture, $"{1f - t} 0 {t} rg");
        });
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    [Requirement("RR-PDF-003")]
    public void TransparentRectGradient_IsOpaqueCoatsUnderOneMaskOfTheSameCoatsInGray()
    {
        // No room on the left and at the top, so the background is painted too; the fill reaches past the bounds on every side.
        RectGradientPaint paint = new(new RectangleF(0, 0, 40, 20), new RectangleF(0, 0, 100, 50), s_fading, alphaInterpolation: AlphaInterpolation.Straight);
        Path path = Rect(-30, -30, 160, 110);

        Filled filled = FillRect(paint, path);
        WrittenObjects objects = filled.Objects;

        // One mask, one ExtGState, applied once after the clip and before every coat; the coats are those of an opaque gradient.
        Assert.AreEqual(1, filled.MaskCount);
        Assert.AreEqual(1, objects.Order.Count(n => objects[n].StartsWith("<</Type/ExtGState/SMask ", StringComparison.Ordinal)));
        StringAssert.StartsWith(filled.Content, "q\n-30 -30 160 110 re\nW\nn\n/GS1 gs\n0 0 1 rg\n-31 -31 162 112 re\nf\n1 0 0 rg\n0 0 40.05 20.05 re\nf\n");
        Assert.AreEqual(1, Regex.Count(filled.Content, " gs\n"));

        // The colors are opaque shadings and the alphas DeviceGray shadings of the same axes, with the functions of the colors and the alphas.
        string[] color = [.. objects.Order.Where(n => objects[n].Contains("/ColorSpace/DeviceRGB", StringComparison.Ordinal)).Select(n => objects[n])];
        string[] gray = [.. objects.Order.Where(n => objects[n].Contains("/ColorSpace/DeviceGray", StringComparison.Ordinal)).Select(n => objects[n])];
        Assert.HasCount(2, color);
        Assert.HasCount(2, gray);
        CollectionAssert.AreEqual(color.Select(Coords).ToArray(), gray.Select(Coords).ToArray());
        Assert.AreEqual(1, objects.Order.Count(n => objects[n] == "<</FunctionType 2/Domain[0 1]/C0[1 0 0]/C1[0 0 1]/N 1>>"));
        Assert.AreEqual(1, objects.Order.Count(n => objects[n] == "<</FunctionType 2/Domain[0 1]/C0[1]/C1[0.5]/N 1>>"));

        // The group covers the cover rectangle in paint space (the fill bounds and 1 unit) and paints the same coats in gray.
        (string groupContent, string box, PdfResourceScope groupResources) = MaskGroup(objects);
        Assert.AreEqual("-31 -31 131 81", box);
        StringAssert.StartsWith(groupContent, "0.5 0.5 0.5 rg\n-31 -31 162 112 re\nf\n1 1 1 rg\n0 0 40.05 20.05 re\nf\n");
        Assert.DoesNotContain(" gs\n", groupContent);

        // Every point of the fill: the color and the mask both read the closed-form t.
        var colors = PaintedContent.Read(filled.Content, objects, filled.Resources);
        var alphas = PaintedContent.Read(GrayAsRedToBlue(groupContent), objects, groupResources);
        int checkedPoints = 0;
        for (int i = 0; i < 41; i++)
        {
            for (int j = 0; j < 29; j++)
            {
                Vector2 point = new(-30f + ((i + 0.5f) * 160f / 41f), -30f + ((j + 0.5f) * 110f / 29f));
                float expected = ExpectedT(paint.Focus, paint.Bounds, point);
                string where = string.Create(CultureInfo.InvariantCulture, $"({point.X}, {point.Y})");
                Assert.AreEqual(expected, colors.T(point)!.Value, ColorBound, "color t at " + where);
                Assert.AreEqual(expected, alphas.T(point)!.Value, ColorBound, "alpha t at " + where);
                checkedPoints++;
            }
        }

        Assert.AreEqual(41 * 29, checkedPoints);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void TransparentRectGradient_UnderATransform_ReadsTheMaskInPaintSpace()
    {
        Matrix3x2 transform = Matrix3x2.CreateScale(2f, 1f) * Matrix3x2.CreateTranslation(30f, 10f);
        RectGradientPaint paint = new(new RectangleF(50, 25, 0, 0), new RectangleF(0, 0, 100, 50), s_fading, transform: transform);

        Filled filled = FillRect(paint, PathTransform.Transform(Rect(0, 0, 100, 50), transform));

        // The ExtGState follows the cm, and the box is the cover in paint space: the path bounds mapped back, and 1 unit.
        Assert.Contains("W\nn\nq\n2 0 0 1 30 10 cm\n/GS1 gs\n", filled.Content);
        Assert.AreEqual("-1 -1 101 51", MaskGroup(filled.Objects).Box);
    }

    [TestMethod]
    [Requirement("FR-PDF-120")]
    public void SameRectGradientTwice_SharesTheMask()
    {
        RectGradientPaint paint = new(new RectangleF(50, 25, 0, 0), new RectangleF(0, 0, 100, 50), s_fading);

        Filled filled = FillRect(paint, Rect(0, 0, 100, 50), times: 2);

        Assert.AreEqual(1, filled.MaskCount);
        Assert.AreEqual(2, Regex.Count(filled.Content, "/GS1 gs\n"));
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void OpaqueRectGradient_HasNoMask()
    {
        RectGradientPaint paint = new(new RectangleF(50, 25, 0, 0), new RectangleF(0, 0, 100, 50), GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, new ColorF(0, 0, 1, 1))]));

        Filled filled = FillRect(paint, Rect(0, 0, 100, 50));

        Assert.AreEqual(0, filled.MaskCount);
        Assert.DoesNotContain(" gs\n", filled.Content);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void Channels_PaintTheColorsOrTheAlphasAlone()
    {
        LinearGradientPaint fading = new(new PointF(0, 0), new PointF(10, 0), s_fading, alphaInterpolation: AlphaInterpolation.Straight);
        LinearGradientPaint point = new(new PointF(5, 5), new PointF(5, 5), s_fading);
        string color = string.Empty, alpha = string.Empty, solidColor = string.Empty, solidAlpha = string.Empty;
        var objects = WrittenObjects.Capture(writer =>
        {
            // Neither channel needs an AlphaGradientWriter.
            GradientFillWriter gradients = new(writer, new StopFunctionBuilder(writer));
            color = Paint(gradients, fading, GradientChannel.Color);
            alpha = Paint(gradients, fading, GradientChannel.Alpha);
            solidColor = Paint(gradients, point, GradientChannel.Color);
            solidAlpha = Paint(gradients, point, GradientChannel.Alpha);
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Paint(gradients, fading, (GradientChannel)3));
        });

        Assert.AreEqual("q\n0 0 10 10 re\nW\nn\n/Sh1 sh\nQ\n", color);
        Assert.AreEqual("q\n0 0 10 10 re\nW\nn\n/Sh2 sh\nQ\n", alpha);
        Assert.AreEqual("<</ShadingType 2/ColorSpace/DeviceRGB/Coords[0 0 10 0]/Domain[0 1]/Function 4 0 R/Extend[true true]>>", objects[3]);
        Assert.AreEqual("<</ShadingType 2/ColorSpace/DeviceGray/Coords[0 0 10 0]/Domain[0 1]/Function 6 0 R/Extend[true true]>>", objects[5]);

        // A gradient painted as its last color: that color opaque, or the gray of its alpha.
        Assert.AreEqual("0 0 1 rg\n0 0 10 10 re\nf\n", solidColor);
        Assert.AreEqual("0.5 0.5 0.5 rg\n0 0 10 10 re\nf\n", solidAlpha);

        static string Paint(GradientFillWriter gradients, Paint paint, GradientChannel channel)
        {
            using PooledBufferWriter output = new(1);
            PdfContentWriter content = new(output, s_lines);
            PdfResourceScope resources = new();
            if (channel == GradientChannel.Alpha)
            {
                _ = resources.Use(PdfResourceKind.Shading, 3);
            }

            Assert.IsTrue(gradients.TryFill(content, resources, Rect(0, 0, 10, 10), FillRule.NonZero, paint, channel));
            content.Finish();
            return Encoding.ASCII.GetString(output.WrittenSpan);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void PaintedMask_IsWrittenOnceForAKeyAndBox()
    {
        int calls = 0;
        int[] states = new int[3];
        var objects = WrittenObjects.Capture(writer =>
        {
            using PdfStreamWriter streams = new(writer);
            AlphaGradientWriter alpha = new(writer, streams, new ExtGStateRegistry(writer), PdfStreamFilter.None, s_lines);
            Func<PdfContentWriter, PdfResourceScope, string, bool> paint = (content, _, _) =>
            {
                calls++;
                content.FillPath(Rect(0, 0, 10, 10), FillRule.NonZero, new ColorF(0.25f, 0.25f, 0.25f, 1f));
                return true;
            };

            Assert.IsTrue(alpha.TryGetPaintedMaskState("key", new SubListBox(0, 0, 10, 10), "state", paint, out states[0]));
            Assert.IsTrue(alpha.TryGetPaintedMaskState("key", new SubListBox(0, 0, 10, 10), "state", paint, out states[1]));
            Assert.IsTrue(alpha.TryGetPaintedMaskState("key", new SubListBox(0, 0, 10, 20), "state", paint, out states[2]));
            Assert.AreEqual(2, alpha.MaskCount);
        });

        Assert.AreEqual(2, calls);
        Assert.AreEqual(states[0], states[1]);
        Assert.AreNotEqual(states[0], states[2]);

        // FR-PDF-022: the dictionary, then its group, then the ExtGState that names the dictionary.
        Assert.AreEqual("<</Type/Mask/S/Luminosity/G 4 0 R>>", objects[3]);
        Assert.AreEqual(
            "<</Type/XObject/Subtype/Form/BBox[0 0 10 10]/Group<</S/Transparency/I true/K false/CS/DeviceRGB>>/Resources<<>>/Length 33>>\nstream\n0.25 0.25 0.25 rg\n0 0 10 10 re\nf\n\nendstream",
            objects[4]);
        Assert.AreEqual("<</Type/ExtGState/SMask 3 0 R>>", objects[5]);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void PaintedMask_ThatHitsTheDepthLimit_IsWrittenButNotKept()
    {
        int calls = 0;
        _ = WrittenObjects.Capture(writer =>
        {
            using PdfStreamWriter streams = new(writer);
            AlphaGradientWriter alpha = new(writer, streams, new ExtGStateRegistry(writer), PdfStreamFilter.None, s_lines);
            Assert.IsFalse(alpha.TryGetPaintedMaskState("key", default, 0, (_, _, _) => ++calls < 0, out int state));
            Assert.AreEqual(0, state);
            Assert.IsFalse(alpha.TryGetPaintedMaskState("key", default, 0, (_, _, _) => ++calls < 0, out _));
            Assert.AreEqual(0, alpha.MaskCount);
        });

        Assert.AreEqual(2, calls);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void PaintedMask_ArgumentsAndPdfA1_AreChecked()
    {
        var objects = WrittenObjects.Capture(writer =>
        {
            using PdfStreamWriter streams = new(writer);
            AlphaGradientWriter pdfA1 = new(writer, streams, new ExtGStateRegistry(writer, pdfAPart: 1));
            _ = Assert.ThrowsExactly<InvalidOperationException>(() => pdfA1.TryGetPaintedMaskState("key", default, 0, static (_, _, _) => true, out _));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => pdfA1.TryGetPaintedMaskState(null!, default, 0, static (_, _, _) => true, out _));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => pdfA1.TryGetPaintedMaskState<int>("key", default, 0, null!, out _));

            // Under PDF/A-1 a rectangle gradient with transparent stops still reaches GradientFillWriter wedge by wedge, which refuses it.
            RectGradientWriter rects = new(new GradientFillWriter(writer, new StopFunctionBuilder(writer), alphaMasks: pdfA1));
            using PooledBufferWriter output = new(1);
            PdfContentWriter content = new(output, s_lines);
            RectGradientPaint paint = new(new RectangleF(50, 25, 0, 0), new RectangleF(0, 0, 100, 50), s_fading);
            _ = Assert.ThrowsExactly<NotSupportedException>(() => rects.TryFill(content, new PdfResourceScope(), Rect(0, 0, 100, 50), FillRule.NonZero, paint));
        });

        Assert.AreEqual(0, objects.Count);
    }

    private static string Coords(string shading)
    {
        return CoordsPattern().Match(shading).Groups[1].Value;
    }

    [GeneratedRegex("/Coords\\[([^\\]]*)\\]", RegexOptions.CultureInvariant)]
    private static partial Regex CoordsPattern();

    [GeneratedRegex("/BBox\\[([^\\]]*)\\]", RegexOptions.CultureInvariant)]
    private static partial Regex BoxPattern();

    [GeneratedRegex("/Sh(\\d+) (\\d+) 0 R", RegexOptions.CultureInvariant)]
    private static partial Regex ShadingEntries();

    [GeneratedRegex("^(\\S+) (\\S+) (\\S+) rg$", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex GrayColor();
}
