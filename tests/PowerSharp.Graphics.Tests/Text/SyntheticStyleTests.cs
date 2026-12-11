// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Text;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-063")]
public sealed class SyntheticStyleTests
{
    private const float Epsilon = 1e-5f;
    private const float PickTolerance = 1e-5f;

    // The union snaps to a grid of 2^-15 em (FR-DLS-100), which moves an edge by up to half a step.
    private const float GridTolerance = 2e-5f;

    private static Path Box(float left, float bottom, float right, float top, bool counterClockwise)
    {
        PathBuilder builder = new PathBuilder().MoveTo(new Vector2(left, bottom));
        if (counterClockwise)
        {
            builder.LineTo(new Vector2(right, bottom)).LineTo(new Vector2(right, top)).LineTo(new Vector2(left, top));
        }
        else
        {
            builder.LineTo(new Vector2(left, top)).LineTo(new Vector2(right, top)).LineTo(new Vector2(right, bottom));
        }

        return builder.Close().ToPath();
    }

    private static Path Concat(Path first, Path second)
    {
        var builder = new PathBuilder();
        foreach (Path path in new[] { first, second })
        {
            foreach (Subpath subpath in path.EnumerateSubpaths())
            {
                builder.MoveTo(subpath.Points[0]);
                for (int i = 1; i < subpath.Points.Length; i++)
                {
                    builder.LineTo(subpath.Points[i]);
                }

                builder.Close();
            }
        }

        return builder.ToPath();
    }

    private static bool Filled(Path path, float x, float y)
    {
        return HitTester.ContainsPoint(path, new Vector2(x, y), FillRule.NonZero, PickTolerance);
    }

    private static void AssertBounds(RectangleF bounds, float left, float top, float right, float bottom, float tolerance = Epsilon)
    {
        Assert.AreEqual(left, bounds.Left, tolerance, "left");
        Assert.AreEqual(top, bounds.Top, tolerance, "top");
        Assert.AreEqual(right, bounds.Right, tolerance, "right");
        Assert.AreEqual(bottom, bounds.Bottom, tolerance, "bottom");
    }

    [TestMethod]
    public void None_HasNoBoldAndNoSkew()
    {
        SyntheticStyle none = SyntheticStyle.None;

        Assert.AreEqual(0f, none.BoldWidth);
        Assert.AreEqual(0f, none.ObliqueAngle);
        Assert.IsTrue(none.IsNone);
        Assert.IsFalse(none.IsBold);
        Assert.IsFalse(none.IsOblique);
        Assert.AreEqual(default, none);
        Assert.AreEqual("none", none.ToString());
    }

    [TestMethod]
    public void Constructor_StoresBothValues()
    {
        var style = new SyntheticStyle(1f / 24f, 0.2f);

        Assert.AreEqual(1f / 24f, style.BoldWidth);
        Assert.AreEqual(0.2f, style.ObliqueAngle);
        Assert.IsTrue(style.IsBold);
        Assert.IsTrue(style.IsOblique);
        Assert.IsFalse(style.IsNone);
        Assert.AreEqual("bold 0.041666668 oblique 0.2", style.ToString());
    }

    [TestMethod]
    public void Equality_IsExactAndNegativeZeroIsZero()
    {
        var a = new SyntheticStyle(0.05f, 0.2f);
        var b = new SyntheticStyle(0.05f, 0.2f);
        var negativeZero = new SyntheticStyle(-0f, -0f);

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(a, new SyntheticStyle(0.05f, 0.21f));
        Assert.AreNotEqual(a, new SyntheticStyle(0.06f, 0.2f));
        Assert.AreEqual(SyntheticStyle.None, negativeZero);
        Assert.AreEqual(SyntheticStyle.None.GetHashCode(), negativeZero.GetHashCode());
        Assert.AreEqual(0, BitConverter.SingleToInt32Bits(negativeZero.BoldWidth));
        Assert.AreEqual(0, BitConverter.SingleToInt32Bits(negativeZero.ObliqueAngle));
    }

    [TestMethod]
    public void Constructor_RejectsInvalidValues()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SyntheticStyle(-0.01f, 0f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SyntheticStyle(float.NaN, 0f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SyntheticStyle(float.PositiveInfinity, 0f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SyntheticStyle(0f, float.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SyntheticStyle(0f, float.NegativeInfinity));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SyntheticStyle(0f, MathF.PI / 2f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SyntheticStyle(0f, -MathF.PI / 2f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SyntheticStyle(0f, 2f));

        // Just inside the open interval is accepted.
        Assert.IsTrue(new SyntheticStyle(0f, 1.57f).IsOblique);
        Assert.IsTrue(new SyntheticStyle(0f, -1.57f).IsOblique);
    }

    [TestMethod]
    public void ObliqueTransform_ZeroAngleIsTheIdentity()
    {
        Assert.AreEqual(Matrix3x2.Identity, SyntheticStyle.ObliqueTransform(new PointF(12f, 34f), 0f));
        Assert.AreEqual(Matrix3x2.Identity, SyntheticStyle.ObliqueTransform(new PointF(12f, 34f), -0f));
    }

    [TestMethod]
    public void ObliqueTransform_HasTheSkewValues()
    {
        float angle = 12f * MathF.PI / 180f;
        double tangent = DeterministicMath.Tan(angle);

        Matrix3x2 matrix = SyntheticStyle.ObliqueTransform(new PointF(100f, 50f), angle);

        Assert.AreEqual(1f, matrix.M11);
        Assert.AreEqual(0f, matrix.M12);
        Assert.AreEqual((float)-tangent, matrix.M21);
        Assert.AreEqual(1f, matrix.M22);
        Assert.AreEqual((float)(tangent * 50f), matrix.M31);
        Assert.AreEqual(0f, matrix.M32);
        Assert.AreEqual(0.21256f, -matrix.M21, 1e-4f, "tan 12 degrees");
    }

    [TestMethod]
    public void ObliqueTransform_KeepsTheBaselineAndLeansUpwardPointsToTheRight()
    {
        var origin = new PointF(100f, 50f);
        Matrix3x2 matrix = SyntheticStyle.ObliqueTransform(origin, MathF.PI / 4f);

        // Page space is y-down, so a point 10 above the baseline has y = 40.
        var onBaseline = Vector2.Transform(new Vector2(130f, 50f), matrix);
        var atOrigin = Vector2.Transform(new Vector2(100f, 50f), matrix);
        var above = Vector2.Transform(new Vector2(100f, 40f), matrix);
        var below = Vector2.Transform(new Vector2(100f, 60f), matrix);

        Assert.AreEqual(130f, onBaseline.X, Epsilon);
        Assert.AreEqual(50f, onBaseline.Y);
        Assert.AreEqual(100f, atOrigin.X, 1e-4f);
        Assert.AreEqual(50f, atOrigin.Y);
        Assert.AreEqual(110f, above.X, 1e-4f);
        Assert.AreEqual(40f, above.Y);
        Assert.AreEqual(90f, below.X, 1e-4f);
        Assert.AreEqual(60f, below.Y);
    }

    [TestMethod]
    public void ObliqueTransform_NegativeAngleLeansToTheLeft()
    {
        Matrix3x2 matrix = SyntheticStyle.ObliqueTransform(new PointF(0f, 0f), -MathF.PI / 4f);

        var above = Vector2.Transform(new Vector2(0f, -10f), matrix);

        Assert.AreEqual(-10f, above.X, 1e-4f);
        Assert.AreEqual(-10f, above.Y);
    }

    [TestMethod]
    public void ObliqueTransform_IsDeterministic()
    {
        Matrix3x2 first = SyntheticStyle.ObliqueTransform(new PointF(72.5f, 300.25f), 0.2094395f);
        Matrix3x2 second = SyntheticStyle.ObliqueTransform(new PointF(72.5f, 300.25f), 0.2094395f);

        Assert.AreEqual(first, second);
    }

    [TestMethod]
    public void ObliqueTransform_RejectsInvalidInput()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SyntheticStyle.ObliqueTransform(default, float.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SyntheticStyle.ObliqueTransform(default, MathF.PI / 2f));
        Assert.ThrowsExactly<ArgumentException>(() => SyntheticStyle.ObliqueTransform(new PointF(float.NaN, 0f), 0.2f));
        Assert.ThrowsExactly<ArgumentException>(() => SyntheticStyle.ObliqueTransform(new PointF(0f, float.PositiveInfinity), 0.2f));
    }

    [TestMethod]
    public void EmboldenOutline_ZeroWidthAndEmptyPathReturnTheSameInstance()
    {
        Path box = BoxGlyphFontFace.Default.GetOutline(0u);

        Assert.AreSame(box, SyntheticStyle.EmboldenOutline(box, 0f));
        Assert.AreSame(Path.Empty, SyntheticStyle.EmboldenOutline(Path.Empty, 0.1f));
    }

    [TestMethod]
    public void EmboldenOutline_BoxBoundsGrowByHalfTheWidthOnEachSide()
    {
        Path box = BoxGlyphFontFace.Default.GetOutline(0u);
        RectangleF before = box.Bounds;

        Path bold = SyntheticStyle.EmboldenOutline(box, 0.1f);

        AssertBounds(before, BoxGlyphFontFace.BoxLeft, BoxGlyphFontFace.BoxBottom, BoxGlyphFontFace.BoxRight, BoxGlyphFontFace.BoxTop);
        AssertBounds(
            bold.Bounds,
            BoxGlyphFontFace.BoxLeft - 0.05f,
            BoxGlyphFontFace.BoxBottom - 0.05f,
            BoxGlyphFontFace.BoxRight + 0.05f,
            BoxGlyphFontFace.BoxTop + 0.05f,
            GridTolerance);
    }

    [TestMethod]
    public void EmboldenOutline_NotchedGlyphGrowsTheSameWayAndFillsItsDents()
    {
        // 0x0F0F has dents in slots 4 to 7 and 12 to 15 of the top edge: there the edge sits NotchDepth lower than the box top.
        Path glyph = BoxGlyphFontFace.Default.GetOutline(0x0F0Fu);
        float width = 0.04f;

        Path bold = SyntheticStyle.EmboldenOutline(glyph, width);

        RectangleF original = glyph.Bounds;
        AssertBounds(bold.Bounds, original.Left - 0.02f, original.Top - 0.02f, original.Right + 0.02f, original.Bottom + 0.02f, GridTolerance);
        float slotWidth = (BoxGlyphFontFace.BoxRight - BoxGlyphFontFace.BoxLeft) / BoxGlyphFontFace.NotchSlots;
        float middle = BoxGlyphFontFace.BoxLeft + (5.5f * slotWidth);
        float dentFloor = BoxGlyphFontFace.BoxTop - BoxGlyphFontFace.NotchDepth;
        Assert.IsFalse(Filled(glyph, middle, dentFloor + 0.01f), "the dent is empty before emboldening");
        Assert.IsTrue(Filled(bold, middle, dentFloor + 0.01f), "the stroke covers the dent floor band");
    }

    [TestMethod]
    public void EmboldenOutline_ReturnsTheUnionOfTheGlyphAndItsStroke()
    {
        Path ring = Concat(Box(0f, 0f, 1f, 1f, counterClockwise: true), Box(0.3f, 0.3f, 0.7f, 0.7f, counterClockwise: false));
        var style = new StrokeStyle(0.1f, StrokeCap.Flat, StrokeJoin.Round);
        Path stroke = Stroker.Stroke(ring, style, SyntheticStyle.EmboldenTolerance);

        Path bold = SyntheticStyle.EmboldenOutline(ring, 0.1f);

        Assert.AreEqual(PathGeometry.Union([ring, stroke], SyntheticStyle.EmboldenTolerance), bold);
        Assert.AreEqual(2, bold.SubpathCount, "one outer contour and one hole");
        foreach (PathVerb verb in bold.Verbs)
        {
            Assert.IsTrue(verb is PathVerb.MoveTo or PathVerb.LineTo or PathVerb.Close, $"{verb}");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void EmboldenOutline_BoxGivesOneCanonicalContourOfWindingOne(bool counterClockwise)
    {
        // Whatever the direction of the glyph, the result is the same outline with the area on the left of its edges.
        Path bold = SyntheticStyle.EmboldenOutline(Box(0f, 0f, 1f, 1f, counterClockwise), 0.2f);

        Assert.AreEqual(1, bold.SubpathCount);
        Assert.AreEqual(bold, SyntheticStyle.EmboldenOutline(Box(0f, 0f, 1f, 1f, counterClockwise: true), 0.2f));
        Assert.IsTrue(Filled(bold, 0.5f, 0.5f));
        Assert.IsTrue(HitTester.ContainsPoint(bold, new Vector2(0.5f, 0.5f), FillRule.EvenOdd, PickTolerance), "winding 1 inside, so the even-odd rule agrees");
        Assert.IsTrue(HitTester.ContainsPoint(bold, new Vector2(-0.05f, 0.5f), FillRule.EvenOdd, PickTolerance), "winding 1 in the stroke band");
    }

    [TestMethod]
    public void EmboldenOutline_PutsEveryCoordinateOnTheGrid()
    {
        Path bold = SyntheticStyle.EmboldenOutline(BoxGlyphFontFace.Default.GetOutline(0x5A5Au), 1f / 24f);

        foreach (Vector2 point in bold.Points)
        {
            Assert.AreEqual(0f, point.X * 32768f % 1f, "x on the 2^-15 grid");
            Assert.AreEqual(0f, point.Y * 32768f % 1f, "y on the 2^-15 grid");
        }
    }

    [TestMethod]
    public void EmboldenOutlineOverlapping_ZeroWidthAndEmptyPathReturnTheSameInstance()
    {
        Path box = BoxGlyphFontFace.Default.GetOutline(0u);

        Assert.AreSame(box, SyntheticStyle.EmboldenOutlineOverlapping(box, 0f));
        Assert.AreSame(Path.Empty, SyntheticStyle.EmboldenOutlineOverlapping(Path.Empty, 0.1f));
    }

    [TestMethod]
    public void EmboldenOutlineOverlapping_KeepsTheGlyphContoursAndAddsTheStroke()
    {
        Path box = BoxGlyphFontFace.Default.GetOutline(0u);

        Path bold = SyntheticStyle.EmboldenOutlineOverlapping(box, 0.1f);

        Assert.IsTrue(bold.SubpathCount >= 2);
        Assert.IsTrue(bold.VerbCount > box.VerbCount);
        for (int i = 0; i < box.VerbCount; i++)
        {
            Assert.AreEqual(box.Verbs[i], bold.Verbs[i]);
        }

        for (int i = 0; i < box.PointCount; i++)
        {
            Assert.AreEqual(box.Points[i], bold.Points[i]);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void EmboldenOutlineOverlapping_CoversTheSameAreaAsTheUnion(bool counterClockwise)
    {
        Path ring = Concat(Box(0f, 0f, 1f, 1f, counterClockwise), Box(0.3f, 0.3f, 0.7f, 0.7f, !counterClockwise));
        Path union = SyntheticStyle.EmboldenOutline(ring, 0.1f);

        Path fallback = SyntheticStyle.EmboldenOutlineOverlapping(ring, 0.1f);

        // Probes keep clear of every edge, so grid snapping cannot matter.
        for (float y = -0.1f; y <= 1.1f; y += 0.05f)
        {
            for (float x = -0.1f; x <= 1.1f; x += 0.05f)
            {
                var point = new Vector2(x + 0.0123f, y + 0.0171f);
                Assert.AreEqual(Filled(union, point.X, point.Y), Filled(fallback, point.X, point.Y), FormattableString.Invariant($"({point.X}, {point.Y})"));
            }
        }
    }

    [TestMethod]
    public void EmboldenOutlineOverlapping_RejectsInvalidInput()
    {
        Path box = BoxGlyphFontFace.Default.GetOutline(0u);

        Assert.ThrowsExactly<ArgumentNullException>(() => SyntheticStyle.EmboldenOutlineOverlapping(null!, 0.1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SyntheticStyle.EmboldenOutlineOverlapping(box, -0.1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SyntheticStyle.EmboldenOutlineOverlapping(box, float.NaN));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void EmboldenOutline_FillsTheWholeSolidWithNonZeroWhateverTheDirectionOfTheOutline(bool counterClockwise)
    {
        // The stroke must not cancel the glyph in the overlap band: probe inside the original edge, in the band and outside it.
        Path box = Box(0f, 0f, 1f, 1f, counterClockwise);

        Path bold = SyntheticStyle.EmboldenOutline(box, 0.2f);

        Assert.IsTrue(Filled(bold, 0.5f, 0.5f), "center");
        Assert.IsTrue(Filled(bold, 0.05f, 0.5f), "inside the left edge, in the overlap band");
        Assert.IsTrue(Filled(bold, 0.95f, 0.5f), "inside the right edge");
        Assert.IsTrue(Filled(bold, 0.5f, 0.05f), "inside the bottom edge");
        Assert.IsTrue(Filled(bold, 0.5f, 0.95f), "inside the top edge");
        Assert.IsTrue(Filled(bold, -0.05f, 0.5f), "outside the left edge, in the stroke band");
        Assert.IsTrue(Filled(bold, 1.05f, 0.5f), "outside the right edge");
        Assert.IsTrue(Filled(bold, 0.5f, -0.05f), "below the bottom edge");
        Assert.IsTrue(Filled(bold, 0.5f, 1.05f), "above the top edge");
        Assert.IsFalse(Filled(bold, -0.15f, 0.5f), "beyond the stroke band");
        Assert.IsFalse(Filled(bold, 0.5f, 1.15f), "beyond the stroke band at the top");
    }

    [TestMethod]
    public void EmboldenOutline_JoinsAreRound()
    {
        Path bold = SyntheticStyle.EmboldenOutline(Box(0f, 0f, 1f, 1f, counterClockwise: true), 0.2f);

        // At the corner (0, 0): 0.07 along the diagonal is within the radius 0.1 (distance 0.099), 0.08 is not (0.113); a miter
        // join would fill the whole square corner.
        Assert.IsTrue(Filled(bold, -0.07f, -0.07f), "inside the round corner");
        Assert.IsFalse(Filled(bold, -0.09f, -0.09f), "the square miter corner stays empty");
    }

    [TestMethod]
    public void EmboldenOutline_HoleKeepsItsInteriorAndLosesAnEdgeBand()
    {
        // A ring: outer counter-clockwise, hole clockwise, as TrueType glyph "O" contours run in y-up space.
        Path ring = Concat(Box(0f, 0f, 1f, 1f, counterClockwise: true), Box(0.3f, 0.3f, 0.7f, 0.7f, counterClockwise: false));

        Path bold = SyntheticStyle.EmboldenOutline(ring, 0.1f);

        Assert.IsTrue(Filled(bold, 0.5f, 0.15f), "ring body");
        Assert.IsTrue(Filled(bold, 0.28f, 0.5f), "ring body next to the hole");
        Assert.IsTrue(Filled(bold, 0.33f, 0.5f), "the stroke reaches 0.05 into the hole");
        Assert.IsFalse(Filled(bold, 0.5f, 0.5f), "hole center");
        Assert.IsFalse(Filled(bold, 0.37f, 0.5f), "just beyond the stroke band inside the hole");
        Assert.IsTrue(Filled(bold, 0.02f, 0.5f), "outer edge band inside");
        Assert.IsTrue(Filled(bold, -0.03f, 0.5f), "outer edge band outside");
        AssertBounds(bold.Bounds, -0.05f, -0.05f, 1.05f, 1.05f, GridTolerance);
    }

    [TestMethod]
    public void EmboldenOutline_ClosesOpenSubpathsLikeAFill()
    {
        // A U shape drawn open; the closing edge runs from (0, 1) down to (0, 0).
        var open = new PathBuilder()
            .MoveTo(new Vector2(0f, 0f))
            .LineTo(new Vector2(1f, 0f))
            .LineTo(new Vector2(1f, 1f))
            .LineTo(new Vector2(0f, 1f))
            .ToPath();

        Path bold = SyntheticStyle.EmboldenOutline(open, 0.2f);

        AssertBounds(bold.Bounds, -0.1f, -0.1f, 1.1f, 1.1f);
        Assert.IsTrue(Filled(bold, -0.05f, 0.5f), "the stroke runs along the implicit closing edge");
    }

    [TestMethod]
    public void EmboldenOutline_CurvedOutlineGrowsByHalfTheWidth()
    {
        // A lens of two quadratic curves; its bounds are (0,0)-(1,0.5) for the upper curve control (0.5, 1).
        var lens = new PathBuilder()
            .MoveTo(new Vector2(0f, 0f))
            .QuadTo(new Vector2(0.5f, 1f), new Vector2(1f, 0f))
            .Close()
            .ToPath();
        RectangleF before = lens.Bounds;

        Path bold = SyntheticStyle.EmboldenOutline(lens, 0.1f);

        Assert.AreEqual(0f, before.Left, Epsilon);
        Assert.AreEqual(0.5f, before.Bottom, Epsilon);
        Assert.AreEqual(-0.05f, bold.Bounds.Left, 2e-3f);
        Assert.AreEqual(-0.05f, bold.Bounds.Top, 2e-3f);
        Assert.AreEqual(1.05f, bold.Bounds.Right, 2e-3f);
        Assert.AreEqual(0.55f, bold.Bounds.Bottom, 2e-3f);
        Assert.IsTrue(Filled(bold, 0.5f, 0.52f), "above the crest of the curve, inside the stroke band");
        Assert.IsFalse(Filled(bold, 0.5f, 0.58f), "beyond the band");
    }

    [TestMethod]
    public void EmboldenOutline_IsDeterministicAndDoesNotChangeItsInput()
    {
        Path glyph = BoxGlyphFontFace.Default.GetOutline(0x5A5Au);
        Path copy = BoxGlyphFontFace.Default.GetOutline(0x5A5Au);

        Path first = SyntheticStyle.EmboldenOutline(glyph, 1f / 24f);
        Path second = SyntheticStyle.EmboldenOutline(copy, 1f / 24f);

        Assert.AreEqual(first, second);
        Assert.AreEqual(glyph, copy);
        Assert.AreEqual(BoxGlyphFontFace.Default.GetOutline(0x5A5Au), glyph);
    }

    [TestMethod]
    public void EmboldenOutline_RejectsInvalidInput()
    {
        Path box = BoxGlyphFontFace.Default.GetOutline(0u);

        Assert.ThrowsExactly<ArgumentNullException>(() => SyntheticStyle.EmboldenOutline(null!, 0.1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SyntheticStyle.EmboldenOutline(box, -0.1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SyntheticStyle.EmboldenOutline(box, float.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SyntheticStyle.EmboldenOutline(box, float.PositiveInfinity));
    }
}
