// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Shading;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Shading;

/// <summary>
/// Tests of the rectangle gradients (T27.06.05, spec 27 FR-PDF-117, SR-PDF-043, RR-PDF-003, section 6.6): the axial shadings of the wedges with
/// the axes of the table of section 6.6, written by hand; and, in place of a viewer, a replay of the content stream (<see cref="PaintedContent"/>)
/// at a grid of points of the fill, compared with the closed form t = max(t<sub>x</sub>, t<sub>y</sub>) of spec 03 section 6.5 within RR-PDF-002
/// (2/255), which also shows that every point of the fill is painted (no seam or hole between the wedges, the focus and the background).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class RectGradientWriterTests
{
    private const float ColorBound = 2f / 255f;

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);
    private static readonly string[] s_pointFocusAxes = ["50 25 0 25", "50 25 100 25", "50 25 50 0", "50 25 50 50"];
    private static readonly string[] s_twoSideAxes = ["40 10 100 10", "20 20 20 50"];
    private static readonly string[] s_fourNames = ["Sh1", "Sh2", "Sh3", "Sh4"];
    private static readonly string[] s_fourNamesTwice = ["Sh1", "Sh2", "Sh3", "Sh4", "Sh1", "Sh2", "Sh3", "Sh4"];
    private static readonly GradientStops s_redToBlue = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, s_blue)]);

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

    private static (string Content, WrittenObjects Objects, PdfResourceScope Resources) Fill(Paint paint, Path path, PdfContentWriterSettings? settings = null, int times = 1)
    {
        string content = string.Empty;
        PdfResourceScope resources = new();
        var objects = WrittenObjects.Capture(writer =>
        {
            RectGradientWriter rects = new(new GradientFillWriter(writer, new StopFunctionBuilder(writer)));
            using PooledBufferWriter output = new(1);
            PdfContentWriter contentWriter = new(output, settings ?? new PdfContentWriterSettings { OneOperatorPerLine = true });
            for (int i = 0; i < times; i++)
            {
                Assert.IsTrue(rects.TryFill(contentWriter, resources, path, FillRule.NonZero, (RectGradientPaint)paint));
            }

            contentWriter.Finish();
            content = Encoding.ASCII.GetString(output.WrittenSpan);
        });
        return (content, objects, resources);
    }

    // The closed form of spec 03 section 6.5, written from the specification: 0 inside the focus, the distance past a focus edge over the
    // room on that side, 1 where there is no room, the larger of the two axes, at most 1.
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

    // Every point of a grid over the fill rectangle (paint space mapped by the transform) is painted, with the color of the closed form.
    private static void AssertMatchesClosedForm(RectGradientPaint paint, RectangleF fill, Matrix3x2 transform)
    {
        Path path = Rect(fill.X, fill.Y, fill.Width, fill.Height);
        Path user = PathTransform.Transform(path, transform);
        (string content, WrittenObjects objects, PdfResourceScope resources) = Fill(paint, user);
        var painted = PaintedContent.Read(content, objects, resources);
        Assert.IsTrue(Matrix3x2.Invert(transform, out Matrix3x2 toPaint));
        int checkedPoints = 0;
        for (int i = 0; i < 41; i++)
        {
            for (int j = 0; j < 29; j++)
            {
                Vector2 local = new(fill.X + ((i + 0.5f) * fill.Width / 41f), fill.Y + ((j + 0.5f) * fill.Height / 29f));
                var point = Vector2.Transform(local, transform);
                float? actual = painted.T(point);
                Assert.IsNotNull(actual, "Nothing paints (" + local.X + ", " + local.Y + ").");
                float expected = ExpectedT(paint.Focus, paint.Bounds, Vector2.Transform(point, toPaint));
                Assert.AreEqual(expected, actual.Value, ColorBound, "t at (" + local.X + ", " + local.Y + ")");
                checkedPoints++;
            }
        }

        Assert.AreEqual(41 * 29, checkedPoints);
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    [Requirement("SR-PDF-043")]
    public void PointFocus_IsFourAxialShadingsWithTheAxesOfTheWedgeTable()
    {
        RectGradientPaint paint = new(new RectangleF(50, 25, 0, 0), new RectangleF(0, 0, 100, 50), s_redToBlue);

        (string content, WrittenObjects objects, PdfResourceScope resources) = Fill(paint, Rect(0, 0, 100, 50));

        // Spec 27 section 6.6: the axes run from the focus (t = 0) to the bounds (t = 1): left, right, top, bottom; the function is shared.
        string[] coords = [.. objects.Order.Where(n => objects[n].StartsWith("<</ShadingType 2", StringComparison.Ordinal)).Select(n => CoordsOf(objects[n]))];
        CollectionAssert.AreEqual(s_pointFocusAxes, coords);
        Assert.AreEqual(1, objects.Order.Count(n => objects[n].StartsWith("<</FunctionType 2", StringComparison.Ordinal)));
        Assert.AreEqual(5, objects.Count);
        foreach (int number in objects.Order.Where(n => objects[n].StartsWith("<</ShadingType", StringComparison.Ordinal)))
        {
            StringAssert.Contains(objects[number], "/Extend[true true]");
            Assert.IsTrue(resources.TryGetName(PdfResourceKind.Shading, number, out _));
        }

        // The path is the clip; the focus point grown by the overlap on each side is painted red below the four wedge shadings.
        StringAssert.StartsWith(content, "q\n0 0 100 50 re\nW\nn\n1 0 0 rg\n49.95 24.95 0.1 0.1 re\nf\n");
        Assert.AreEqual(4, ShadingPaints().Count(content));
        CollectionAssert.AreEqual(s_fourNames, ShadingPaints().Matches(content).Select(static m => m.Groups[1].Value).ToArray());
        StringAssert.EndsWith(content, "Q\n");
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    [Requirement("RR-PDF-003")]
    public void PointFocus_PaintsEveryPointWithTheClosedFormColor()
    {
        RectGradientPaint paint = new(new RectangleF(50, 25, 0, 0), new RectangleF(0, 0, 100, 50), s_redToBlue);
        AssertMatchesClosedForm(paint, new RectangleF(0, 0, 100, 50), Matrix3x2.Identity);
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    [Requirement("RR-PDF-003")]
    public void OffCenterFocus_WithAFillBeyondTheBounds_PaintsTheClosedForm()
    {
        RectGradientPaint paint = new(new RectangleF(20, 10, 30, 15), new RectangleF(0, 0, 100, 50), s_redToBlue);
        AssertMatchesClosedForm(paint, new RectangleF(-20, -10, 140, 70), Matrix3x2.Identity);
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void FocusOnTwoSidesOfTheBounds_PaintsTheBackgroundBeyondThem()
    {
        // No room on the left and at the top: beyond those sides t is 1, which only the background paints.
        RectGradientPaint paint = new(new RectangleF(0, 0, 40, 20), new RectangleF(0, 0, 100, 50), s_redToBlue);
        (string content, WrittenObjects objects, _) = Fill(paint, Rect(-30, -30, 160, 110));

        Assert.AreEqual(2, ShadingPaints().Count(content));
        CollectionAssert.AreEqual(
            s_twoSideAxes,
            objects.Order.Where(n => objects[n].StartsWith("<</ShadingType 2", StringComparison.Ordinal)).Select(n => CoordsOf(objects[n])).ToArray());

        // The background is the whole cover (the fill bounds and 1 unit) in blue, painted first.
        StringAssert.StartsWith(content, "q\n-30 -30 160 110 re\nW\nn\n0 0 1 rg\n-31 -31 162 112 re\nf\n1 0 0 rg\n0 0 40.05 20.05 re\nf\n");
        AssertMatchesClosedForm(paint, new RectangleF(-30, -30, 160, 110), Matrix3x2.Identity);
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void FocusThatFillsTheBounds_IsTheFocusAndTheBackgroundOnly()
    {
        RectGradientPaint paint = new(new RectangleF(10, 10, 80, 30), new RectangleF(10, 10, 80, 30), s_redToBlue);
        (string content, WrittenObjects objects, _) = Fill(paint, Rect(0, 0, 100, 50));

        Assert.AreEqual(0, objects.Count);
        Assert.AreEqual("q\n0 0 100 50 re\nW\nn\n0 0 1 rg\n-1 -1 102 52 re\nf\n1 0 0 rg\n10 10 80 30 re\nf\nQ\n", content);
        AssertMatchesClosedForm(paint, new RectangleF(0, 0, 100, 50), Matrix3x2.Identity);
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void RotatedAndScaledPaint_IsWrittenInPaintSpaceUnderTheTransform()
    {
        Matrix3x2 transform = Matrix3x2.CreateScale(2f, 1f) * Matrix3x2.CreateRotation(0.4f) * Matrix3x2.CreateTranslation(30f, 10f);
        RectGradientPaint paint = new(new RectangleF(30, 20, 20, 5), new RectangleF(0, 0, 100, 50), s_redToBlue, transform: transform);
        (string content, _, _) = Fill(paint, PathTransform.Transform(Rect(0, 0, 100, 50), transform));

        // The transform follows the clip in a q of its own, so the wedges are polygons of paint space.
        StringAssert.Contains(content, "W\nn\nq\n1.8421 0.7788 -0.3894 0.9211 30 10 cm\n");
        AssertMatchesClosedForm(paint, new RectangleF(0, 0, 100, 50), transform);
    }

    [TestMethod]
    [Requirement("FR-PDF-120")]
    public void SameGradientTwice_NamesTheSameShadings()
    {
        RectGradientPaint paint = new(new RectangleF(50, 25, 0, 0), new RectangleF(0, 0, 100, 50), s_redToBlue);
        (string content, WrittenObjects objects, _) = Fill(paint, Rect(0, 0, 100, 50), times: 2);

        Assert.AreEqual(5, objects.Count);
        CollectionAssert.AreEqual(
            s_fourNamesTwice,
            ShadingPaints().Matches(content).Select(static m => m.Groups[1].Value).ToArray());
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void PaintsWithoutAGradient_AreASolidFillOrNothing()
    {
        Path path = Rect(0, 0, 100, 50);
        RectGradientPaint single = new(new RectangleF(50, 25, 0, 0), new RectangleF(0, 0, 100, 50), GradientStops.Solid(s_blue));
        Assert.AreEqual("0 0 1 rg\n0 0 100 50 re\nf\n", Fill(single, path).Content);

        var clear = GradientStops.Create([new GradientStop(0f, new ColorF(1, 0, 0, 0)), new GradientStop(1f, new ColorF(0, 0, 1, 0))]);
        Assert.AreEqual(string.Empty, Fill(new RectGradientPaint(new RectangleF(50, 25, 0, 0), new RectangleF(0, 0, 100, 50), clear), path).Content);

        RectGradientPaint singular = new(new RectangleF(50, 25, 0, 0), new RectangleF(0, 0, 100, 50), s_redToBlue, transform: new Matrix3x2(1, 2, 2, 4, 0, 0));
        Assert.AreEqual(string.Empty, Fill(singular, path).Content);
        Assert.AreEqual(string.Empty, Fill(new RectGradientPaint(new RectangleF(50, 25, 0, 0), new RectangleF(0, 0, 100, 50), s_redToBlue), Path.Empty).Content);
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void TransparentFocusColor_WithoutOpacityStates_IsRefused()
    {
        var stops = GradientStops.Create([new GradientStop(0f, new ColorF(1, 0, 0, 0.5f)), new GradientStop(1f, new ColorF(0, 0, 1, 0.5f))]);
        RectGradientPaint paint = new(new RectangleF(10, 10, 80, 30), new RectangleF(10, 10, 80, 30), stops);
        _ = Assert.ThrowsExactly<NotSupportedException>(() => Fill(paint, Rect(0, 0, 100, 50)));
    }

    [TestMethod]
    public void DepthLimit_ReturnsFalseAndLeavesTheScopesBalanced()
    {
        RectGradientPaint paint = new(new RectangleF(50, 25, 0, 0), new RectangleF(0, 0, 100, 50), s_redToBlue);
        _ = WrittenObjects.Capture(writer =>
        {
            RectGradientWriter rects = new(new GradientFillWriter(writer, new StopFunctionBuilder(writer)));
            using PooledBufferWriter output = new(1);
            PdfContentWriter content = new(output, new PdfContentWriterSettings { OneOperatorPerLine = true, MaxSaveDepth = 1 });
            Assert.IsFalse(rects.TryFill(content, new PdfResourceScope(), Rect(0, 0, 100, 50), FillRule.NonZero, paint));
            Assert.AreEqual(0, content.ScopeDepth);
            content.Finish();
        });
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new RectGradientWriter(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => RectGradientWriter.WedgePath(null!));
    }

    private static string CoordsOf(string shading)
    {
        return CoordsPattern().Match(shading).Groups[1].Value;
    }

    [GeneratedRegex("/Coords\\[([^\\]]*)\\]", RegexOptions.CultureInvariant)]
    private static partial Regex CoordsPattern();

    [GeneratedRegex("/(Sh\\d+) sh", RegexOptions.CultureInvariant)]
    private static partial Regex ShadingPaints();
}
