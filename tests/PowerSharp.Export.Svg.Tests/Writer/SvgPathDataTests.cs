// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests.Writer;

/// <summary>
/// Tests of path data and rectangles (T29.03.01, FR-SVG-020, FR-SVG-021, SR-SVG-004): the absolute <c>M L Q C Z</c> commands, the <c>&lt;rect&gt;</c> of a closed
/// axis-aligned rectangle (and when a stroke must keep a <c>&lt;path&gt;</c>), and the fill rule. The expected text is written out by hand from the SVG path
/// grammar and the number rules of FR-SVG-018.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgPathDataTests
{
    private static Path Polygon(params ReadOnlySpan<Vector2> points)
    {
        PathBuilder builder = new PathBuilder().MoveTo(points[0]);
        for (int i = 1; i < points.Length; i++)
        {
            _ = builder.LineTo(points[i]);
        }

        return builder.Close().ToPath();
    }

    private static Path Rectangle(float left, float top, float right, float bottom)
    {
        // Clockwise on a y-down page, from the top-left corner and to the right first: the order of <rect>.
        return Polygon(new Vector2(left, top), new Vector2(right, top), new Vector2(right, bottom), new Vector2(left, bottom));
    }

    private static string Shape(Path path, FillRule rule = FillRule.NonZero, bool strokeOrder = false, int decimals = 3, string ruleAttribute = SvgPathData.FillRuleAttribute)
    {
        var buffer = new SvgPageBuffer(decimals);
        Assert.IsTrue(SvgPathData.StartShape(buffer, path, rule, strokeOrder, ruleAttribute));
        _ = buffer.EndElement();
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            buffer.ReplayTo(writer);
            writer.Finish();
        }

        return text.ToString();
    }

    // ------------------------------------------------------------------ path data (FR-SVG-020)

    [TestMethod]
    [Requirement("FR-SVG-020")]
    public void Format_WritesAbsoluteMoveLineQuadCubicAndClose()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(0f, 0f))
            .LineTo(new Vector2(10f, 0f))
            .QuadTo(new Vector2(10f, 5f), new Vector2(5f, 5f))
            .CubicTo(new Vector2(0f, 5f), new Vector2(0f, 2f), new Vector2(0f, 0f))
            .Close()
            .ToPath();

        Assert.AreEqual("M0 0L10 0Q10 5 5 5C0 5 0 2 0 0Z", SvgPathData.Format(path, 3));
    }

    [TestMethod]
    [Requirement("FR-SVG-020")]
    [Requirement("FR-SVG-018")]
    public void Format_UsesTheCoordinateDecimals_WithoutTrailingZerosOrNegativeZero()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(1.23456f, -0.0004f))
            .LineTo(new Vector2(2.5f, -7.125f))
            .ToPath();

        Assert.AreEqual("M1.235 0L2.5 -7.125", SvgPathData.Format(path, 3));
        Assert.AreEqual("M1.2 0L2.5 -7.1", SvgPathData.Format(path, 1));
        Assert.AreEqual("M1 0L3 -7", SvgPathData.Format(path, 0));
    }

    [TestMethod]
    [Requirement("FR-SVG-020")]
    public void Format_KeepsSubpathsAndZeroLengthSubpaths_InDrawingOrder()
    {
        // A zero-length subpath is kept because a stroke draws its caps (FR-DLS-022).
        var path = new PathBuilder()
            .MoveTo(new Vector2(5f, 5f)).Close()
            .MoveTo(new Vector2(1f, 1f)).LineTo(new Vector2(2f, 1f)).Close()
            .MoveTo(new Vector2(8f, 8f)).LineTo(new Vector2(9f, 9f))
            .ToPath();

        Assert.AreEqual("M5 5ZM1 1L2 1ZM8 8L9 9", SvgPathData.Format(path, 3));
    }

    [TestMethod]
    [Requirement("FR-SVG-020")]
    public void Format_OfTheEmptyPath_IsEmpty()
    {
        Assert.AreEqual(string.Empty, SvgPathData.Format(Path.Empty, 3));
    }

    [TestMethod]
    [Requirement("FR-SVG-020")]
    public void Format_RefusesNullAndDecimalsOutsideZeroToSix()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgPathData.Format(null!, 3));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgPathData.Format(Path.Empty, -1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgPathData.Format(Path.Empty, 7));
    }

    // ------------------------------------------------------------------ rectangles (FR-SVG-020)

    [TestMethod]
    [Requirement("FR-SVG-020")]
    [Requirement("SR-SVG-004")]
    public void ClosedAxisAlignedRectangle_IsARect()
    {
        string svg = Shape(Rectangle(10.5f, 20.25f, 110.5f, 70.25f));

        Assert.AreEqual("<rect x=\"10.5\" y=\"20.25\" width=\"100\" height=\"50\" />", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-020")]
    public void Rectangle_WithTheStartPointRepeatedBeforeTheClose_IsARect()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(4f, 0f)).LineTo(new Vector2(4f, 2f)).LineTo(new Vector2(0f, 2f)).LineTo(new Vector2(0f, 0f))
            .Close()
            .ToPath();

        Assert.AreEqual("<rect x=\"0\" y=\"0\" width=\"4\" height=\"2\" />", Shape(path));
    }

    [TestMethod]
    [Requirement("FR-SVG-020")]
    public void Rectangle_FromAnyCornerAndInEitherDirection_IsARectForAFill()
    {
        // Counter-clockwise from the top-left corner (down first), from the bottom-right corner, and the same two with the horizontal edge first.
        Vector2 tl = new(1f, 2f);
        Vector2 tr = new(5f, 2f);
        Vector2 br = new(5f, 4f);
        Vector2 bl = new(1f, 4f);
        Path[] paths =
        [
            Polygon(tl, bl, br, tr),
            Polygon(br, bl, tl, tr),
            Polygon(br, tr, tl, bl),
            Polygon(bl, br, tr, tl),
            Polygon(tr, tl, bl, br),
        ];

        foreach (Path path in paths)
        {
            Assert.AreEqual("<rect x=\"1\" y=\"2\" width=\"4\" height=\"2\" />", Shape(path), path.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-020")]
    public void Rectangle_ThatDoesNotHaveTheOrderOfRect_StaysAPathWhenStrokedWithDashes()
    {
        // A dash pattern starts at the first point and runs along the first edge; <rect> starts at the top-left corner and goes right. Only that order may become a <rect>.
        Vector2 tl = new(1f, 2f);
        Vector2 tr = new(5f, 2f);
        Vector2 br = new(5f, 4f);
        Vector2 bl = new(1f, 4f);

        Assert.AreEqual("<rect x=\"1\" y=\"2\" width=\"4\" height=\"2\" />", Shape(Polygon(tl, tr, br, bl), strokeOrder: true));
        Assert.AreEqual("<path d=\"M1 2L1 4L5 4L5 2Z\" />", Shape(Polygon(tl, bl, br, tr), strokeOrder: true));
        Assert.AreEqual("<path d=\"M5 4L5 2L1 2L1 4Z\" />", Shape(Polygon(br, tr, tl, bl), strokeOrder: true));
        Assert.AreEqual("<path d=\"M5 2L1 2L1 4L5 4Z\" />", Shape(Polygon(tr, tl, bl, br), strokeOrder: true));
    }

    [TestMethod]
    [Requirement("FR-SVG-020")]
    public void NonRectangles_StayPaths()
    {
        var open = new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(4f, 0f)).LineTo(new Vector2(4f, 2f)).LineTo(new Vector2(0f, 2f)).ToPath();
        Path trapezoid = Polygon(new Vector2(0f, 0f), new Vector2(4f, 0f), new Vector2(3f, 2f), new Vector2(1f, 2f));
        Path diamond = Polygon(new Vector2(2f, 0f), new Vector2(4f, 2f), new Vector2(2f, 4f), new Vector2(0f, 2f));
        Path triangle = Polygon(new Vector2(0f, 0f), new Vector2(4f, 0f), new Vector2(4f, 2f));
        var fifthElsewhere = new PathBuilder()
            .MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(4f, 0f)).LineTo(new Vector2(4f, 2f)).LineTo(new Vector2(0f, 2f)).LineTo(new Vector2(0f, 1f))
            .Close().ToPath();
        var curved = new PathBuilder()
            .MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(4f, 0f)).LineTo(new Vector2(4f, 2f)).QuadTo(new Vector2(2f, 3f), new Vector2(0f, 2f))
            .Close().ToPath();
        var twoSubpaths = new PathBuilder()
            .MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(4f, 0f)).LineTo(new Vector2(4f, 2f)).LineTo(new Vector2(0f, 2f)).Close()
            .MoveTo(new Vector2(1f, 1f)).LineTo(new Vector2(2f, 1f)).LineTo(new Vector2(2f, 1.5f)).LineTo(new Vector2(1f, 1.5f)).Close()
            .ToPath();

        foreach (Path path in new[] { open, trapezoid, diamond, triangle, fifthElsewhere, curved, twoSubpaths })
        {
            Assert.IsFalse(SvgPathData.TryGetRectangle(path, strokeOrder: false, out _), path.ToString());
            Assert.StartsWith("<path d=\"M", Shape(path), path.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-020")]
    public void RectangleWithoutAreaOrWhoseSizeRoundsToZero_StaysAPath()
    {
        // A <rect> with a zero width or height is not rendered, while a stroked line is, so a degenerate rectangle keeps its path.
        Path flat = Polygon(new Vector2(0f, 3f), new Vector2(4f, 3f), new Vector2(4f, 3f), new Vector2(0f, 3f));
        Path sliver = Rectangle(0f, 0f, 4f, 0.004f);

        Assert.AreEqual("<path d=\"M0 3L4 3L4 3L0 3Z\" />", Shape(flat));
        Assert.AreEqual("<path d=\"M0 0L4 0L4 0L0 0Z\" />", Shape(sliver, decimals: 2));
        Assert.AreEqual("<rect x=\"0\" y=\"0\" width=\"4\" height=\"0.004\" />", Shape(sliver, decimals: 3));
    }

    [TestMethod]
    [Requirement("FR-SVG-020")]
    public void TryGetRectangle_ReturnsTheSmallestCornerAndTheSize()
    {
        Path path = Polygon(new Vector2(9f, 8f), new Vector2(3f, 8f), new Vector2(3f, 1.5f), new Vector2(9f, 1.5f));

        Assert.IsTrue(SvgPathData.TryGetRectangle(path, strokeOrder: false, out RectangleF rectangle));
        Assert.AreEqual(new RectangleF(3f, 1.5f, 6f, 6.5f), rectangle);
        Assert.IsFalse(SvgPathData.TryGetRectangle(Path.Empty, strokeOrder: false, out RectangleF none));
        Assert.AreEqual(default, none);
    }

    // ------------------------------------------------------------------ fill rule (FR-SVG-021)

    [TestMethod]
    [Requirement("FR-SVG-021")]
    [Requirement("SR-SVG-004")]
    public void EvenOdd_SetsTheFillRule_AndNonZeroWritesNothing()
    {
        Path triangle = Polygon(new Vector2(0f, 0f), new Vector2(4f, 0f), new Vector2(2f, 3f));

        Assert.AreEqual("<path d=\"M0 0L4 0L2 3Z\" fill-rule=\"evenodd\" />", Shape(triangle, FillRule.EvenOdd));
        Assert.AreEqual("<path d=\"M0 0L4 0L2 3Z\" />", Shape(triangle, FillRule.NonZero));
    }

    [TestMethod]
    [Requirement("FR-SVG-021")]
    public void EvenOdd_IsAlsoWrittenOnARect()
    {
        Assert.AreEqual("<rect x=\"0\" y=\"0\" width=\"4\" height=\"2\" fill-rule=\"evenodd\" />", Shape(Rectangle(0f, 0f, 4f, 2f), FillRule.EvenOdd));
    }

    [TestMethod]
    [Requirement("FR-SVG-021")]
    [Requirement("FR-SVG-023")]
    public void TheRuleAttribute_CanBeClipRule()
    {
        Path triangle = Polygon(new Vector2(0f, 0f), new Vector2(4f, 0f), new Vector2(2f, 3f));

        Assert.AreEqual("<path d=\"M0 0L4 0L2 3Z\" clip-rule=\"evenodd\" />", Shape(triangle, FillRule.EvenOdd, ruleAttribute: SvgPathData.ClipRuleAttribute));
    }

    [TestMethod]
    [Requirement("FR-SVG-021")]
    public void FillRuleValue_IsEvenoddOrNull()
    {
        Assert.AreEqual("evenodd", SvgPathData.FillRuleValue(FillRule.EvenOdd));
        Assert.IsNull(SvgPathData.FillRuleValue(FillRule.NonZero));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgPathData.FillRuleValue((FillRule)7));
    }

    // ------------------------------------------------------------------ the element

    [TestMethod]
    [Requirement("SR-SVG-004")]
    public void StartShape_OfAnEmptyPath_WritesNothing()
    {
        var buffer = new SvgPageBuffer();

        Assert.IsFalse(SvgPathData.StartShape(buffer, Path.Empty, FillRule.EvenOdd));
        Assert.AreEqual(0, buffer.OperationCount);
    }

    [TestMethod]
    [Requirement("SR-SVG-004")]
    public void StartShape_LeavesTheStartTagOpenForThePaint()
    {
        var buffer = new SvgPageBuffer();
        Assert.IsTrue(SvgPathData.StartShape(buffer, Rectangle(0f, 0f, 4f, 2f), FillRule.NonZero));

        Assert.AreEqual(1, buffer.Depth);
        _ = buffer.Attribute("fill", "#ff0000").EndElement();
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            buffer.ReplayTo(writer);
            writer.Finish();
        }

        Assert.AreEqual("<rect x=\"0\" y=\"0\" width=\"4\" height=\"2\" fill=\"#ff0000\" />", text.ToString());
    }

    [TestMethod]
    [Requirement("SR-SVG-004")]
    public void StartShape_RefusesNullsAndAnUndefinedRule()
    {
        var buffer = new SvgPageBuffer();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgPathData.StartShape(null!, Path.Empty, FillRule.NonZero));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgPathData.StartShape(buffer, null!, FillRule.NonZero));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgPathData.StartShape(buffer, Path.Empty, (FillRule)5));
    }
}
