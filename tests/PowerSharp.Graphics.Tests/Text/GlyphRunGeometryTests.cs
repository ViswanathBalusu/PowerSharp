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
[Requirement("FR-DLS-060")]
[Requirement("FR-DLS-084")]
public sealed class GlyphRunGeometryTests
{
    // The box glyph of glyph ID 0 is the plain box 0.05..0.55 wide and 0..0.7 high in em units; at 10 points per em it is 5
    // points wide and 7 points high. Its face has ascender 0.8, descender -0.2, horizontal advance 0.6 em.
    private const float Size = 10f;
    private const float Tolerance = 1e-4f;

    private static readonly BoxGlyphFontFace s_face = BoxGlyphFontFace.Default;

    private static GlyphRun Make(
        GlyphOrientation orientation,
        PointF origin,
        float[] advances,
        VerticalGlyphForm[]? forms = null,
        PointF[]? offsets = null,
        uint[]? glyphIds = null,
        float emSize = Size,
        SyntheticStyle style = default)
    {
        int count = advances.Length;
        uint[] ids = glyphIds ?? new uint[count];
        GlyphPositions positions = offsets is null ? GlyphPositions.FromAdvances(advances) : GlyphPositions.Create(advances, offsets);
        var clusters = new GlyphCluster[count];
        for (int i = 0; i < count; i++)
        {
            clusters[i] = new GlyphCluster(i, 1);
        }

        return GlyphRun.Create(
            s_face,
            emSize,
            ids,
            positions,
            origin,
            orientation,
            0,
            null,
            new string('x', count),
            clusters,
            forms ?? new VerticalGlyphForm[count],
            style);
    }

    private static RectangleF BoxBounds(Matrix3x2 matrix)
    {
        return PathBounds.Compute(s_face.GetOutline(0), matrix);
    }

    private static void AssertBounds(RectangleF bounds, float left, float top, float right, float bottom, float tolerance = Tolerance)
    {
        Assert.AreEqual(left, bounds.Left, tolerance, "left");
        Assert.AreEqual(top, bounds.Top, tolerance, "top");
        Assert.AreEqual(right, bounds.Right, tolerance, "right");
        Assert.AreEqual(bottom, bounds.Bottom, tolerance, "bottom");
    }

    private static void AssertMatrix(Matrix3x2 expected, Matrix3x2 actual, float tolerance = Tolerance)
    {
        Assert.AreEqual(expected.M11, actual.M11, tolerance, "M11");
        Assert.AreEqual(expected.M12, actual.M12, tolerance, "M12");
        Assert.AreEqual(expected.M21, actual.M21, tolerance, "M21");
        Assert.AreEqual(expected.M22, actual.M22, tolerance, "M22");
        Assert.AreEqual(expected.M31, actual.M31, tolerance, "M31");
        Assert.AreEqual(expected.M32, actual.M32, tolerance, "M32");
    }

    [TestMethod]
    public void Horizontal_BoxGlyphsLandAtTheirPenPositions()
    {
        GlyphRun run = Make(GlyphOrientation.Horizontal, new PointF(100f, 50f), [6f, 6f, 6f]);

        Matrix3x2[] matrices = GlyphRunGeometry.GetGlyphTransforms(run);

        Assert.HasCount(3, matrices);
        Assert.AreEqual(new Matrix3x2(10f, 0f, 0f, -10f, 100f, 50f), matrices[0]);
        Assert.AreEqual(new Matrix3x2(10f, 0f, 0f, -10f, 106f, 50f), matrices[1]);
        Assert.AreEqual(new Matrix3x2(10f, 0f, 0f, -10f, 112f, 50f), matrices[2]);

        // y is flipped: the 7 point high box stands above the baseline at y = 50.
        AssertBounds(BoxBounds(matrices[0]), 100.5f, 43f, 105.5f, 50f);
        AssertBounds(BoxBounds(matrices[1]), 106.5f, 43f, 111.5f, 50f);
        AssertBounds(BoxBounds(matrices[2]), 112.5f, 43f, 117.5f, 50f);
    }

    [TestMethod]
    public void Horizontal_OffsetsMoveTheGlyphs()
    {
        GlyphRun run = Make(GlyphOrientation.Horizontal, new PointF(100f, 50f), [6f, 6f], offsets: [new PointF(0f, 0f), new PointF(1.5f, -2f)]);

        Matrix3x2[] matrices = GlyphRunGeometry.GetGlyphTransforms(run);

        Assert.AreEqual(new Matrix3x2(10f, 0f, 0f, -10f, 100f, 50f), matrices[0]);
        Assert.AreEqual(new Matrix3x2(10f, 0f, 0f, -10f, 107.5f, 48f), matrices[1]);
        for (int i = 0; i < 2; i++)
        {
            PointF origin = run.GetGlyphOrigin(i);
            Assert.AreEqual(origin.X, matrices[i].M31, "origin x " + i);
            Assert.AreEqual(origin.Y, matrices[i].M32, "origin y " + i);
        }
    }

    [TestMethod]
    public void TheOverloadsWithoutAStyle_UseTheSyntheticStyleOfTheRun()
    {
        var style = new SyntheticStyle(0.1f, 0.2f);
        GlyphRun styled = Make(GlyphOrientation.Horizontal, new PointF(100f, 50f), [6f, 6f], style: style);
        GlyphRun plain = Make(GlyphOrientation.Horizontal, new PointF(100f, 50f), [6f, 6f]);

        CollectionAssert.AreEqual(GlyphRunGeometry.GetGlyphTransforms(styled, style), GlyphRunGeometry.GetGlyphTransforms(styled));
        CollectionAssert.AreNotEqual(GlyphRunGeometry.GetGlyphTransforms(plain), GlyphRunGeometry.GetGlyphTransforms(styled));
        Assert.AreEqual(GlyphRunGeometry.GetOutline(styled, style), GlyphRunGeometry.GetOutline(styled));
        Assert.AreNotEqual(GlyphRunGeometry.GetOutline(plain), GlyphRunGeometry.GetOutline(styled));

        // The skew of 0.2 rad leans a point h points above the baseline h tan 0.2 to the right, so M21 is the em size times tan 0.2.
        Matrix3x2 matrix = GlyphRunGeometry.GetGlyphTransforms(styled)[0];
        Assert.AreEqual(10d * Math.Tan(0.2d), matrix.M21, 1e-4);

        // A style that is given overrides the one of the run.
        CollectionAssert.AreEqual(GlyphRunGeometry.GetGlyphTransforms(plain), GlyphRunGeometry.GetGlyphTransforms(styled, SyntheticStyle.None));
        Assert.AreEqual(GlyphRunGeometry.GetOutline(plain), GlyphRunGeometry.GetOutline(styled, SyntheticStyle.None));
    }

    [TestMethod]
    public void Horizontal_ObliqueSkewsAboutTheBaselineOfEachGlyph()
    {
        const float Angle = 0.2f;
        GlyphRun run = Make(GlyphOrientation.Horizontal, new PointF(100f, 50f), [6f, 6f]);
        var style = new SyntheticStyle(0f, Angle);
        double tangent = DeterministicMath.Tan(Angle);

        Matrix3x2[] matrices = GlyphRunGeometry.GetGlyphTransforms(run, style);

        Assert.AreEqual(10f, matrices[0].M11);
        Assert.AreEqual((float)(10d * tangent), matrices[0].M21);
        Assert.AreEqual(-10f, matrices[0].M22);

        // The bottom of the box stays where it is, the top moves right by 7 points x tan(angle).
        float shift = (float)(7d * tangent);
        AssertBounds(BoxBounds(matrices[0]), 100.5f, 43f, 105.5f + shift, 50f);
        AssertBounds(BoxBounds(matrices[1]), 106.5f, 43f, 111.5f + shift, 50f);
        var topLeft = Vector2.Transform(new Vector2(0.05f, 0.7f), matrices[0]);
        var bottomLeft = Vector2.Transform(new Vector2(0.05f, 0f), matrices[0]);
        Assert.AreEqual(100.5f + shift, topLeft.X, Tolerance);
        Assert.AreEqual(100.5f, bottomLeft.X, Tolerance);
    }

    [TestMethod]
    public void Horizontal_ObliqueMatchesTheSyntheticStyleTransformOnTheFlippedGlyph()
    {
        const float Angle = 0.3f;
        var origin = new PointF(100f, 50f);
        GlyphRun run = Make(GlyphOrientation.Horizontal, origin, [6f]);

        Matrix3x2 plain = GlyphRunGeometry.GetGlyphTransforms(run)[0];
        Matrix3x2 oblique = GlyphRunGeometry.GetGlyphTransforms(run, new SyntheticStyle(0f, Angle))[0];
        var expected = Matrix3x2.Multiply(plain, SyntheticStyle.ObliqueTransform(origin, Angle));

        AssertMatrix(expected, oblique);
    }

    [TestMethod]
    public void Horizontal_NegativeObliqueAngleLeansLeft()
    {
        GlyphRun run = Make(GlyphOrientation.Horizontal, new PointF(100f, 50f), [6f]);

        Matrix3x2 matrix = GlyphRunGeometry.GetGlyphTransforms(run, new SyntheticStyle(0f, -MathF.PI / 4f))[0];

        var top = Vector2.Transform(new Vector2(0.05f, 0.7f), matrix);
        Assert.AreEqual(100.5f - 7f, top.X, 1e-3f);
        Assert.AreEqual(43f, top.Y, Tolerance);
    }

    [TestMethod]
    public void Vertical_UprightGlyphsAreCenteredOnTheColumnAndHangFromThePen()
    {
        GlyphRun run = Make(GlyphOrientation.Vertical, new PointF(100f, 50f), [10f, 10f]);

        Matrix3x2[] matrices = GlyphRunGeometry.GetGlyphTransforms(run);

        // Origin = (pen.X - size x advance / 2, pen.Y + size x ascender) = (100 - 3, 50 + 8).
        Assert.AreEqual(new Matrix3x2(10f, 0f, 0f, -10f, 97f, 58f), matrices[0]);
        Assert.AreEqual(new Matrix3x2(10f, 0f, 0f, -10f, 97f, 68f), matrices[1]);

        // The 5 point wide box is centered on x = 100 and sits inside the glyph's cell, 50 to 60.
        AssertBounds(BoxBounds(matrices[0]), 97.5f, 51f, 102.5f, 58f);
        AssertBounds(BoxBounds(matrices[1]), 97.5f, 61f, 102.5f, 68f);
    }

    [TestMethod]
    public void Vertical_RotatedGlyphsRunDownTheColumnWithTheirUpDirectionToTheRight()
    {
        GlyphRun run = Make(GlyphOrientation.Vertical, new PointF(100f, 50f), [6f, 6f], forms: [VerticalGlyphForm.Rotated90, VerticalGlyphForm.Rotated90]);

        Matrix3x2[] matrices = GlyphRunGeometry.GetGlyphTransforms(run);

        // Baseline x = center line - size x (ascender + descender) / 2 = 100 - 3.
        Assert.AreEqual(new Matrix3x2(0f, 10f, 10f, 0f, 97f, 50f), matrices[0]);
        Assert.AreEqual(new Matrix3x2(0f, 10f, 10f, 0f, 97f, 56f), matrices[1]);
        var alongBaseline = Vector2.Transform(new Vector2(1f, 0f), matrices[0]);
        var up = Vector2.Transform(new Vector2(0f, 1f), matrices[0]);
        Assert.AreEqual(97f, alongBaseline.X, Tolerance);
        Assert.AreEqual(60f, alongBaseline.Y, Tolerance);
        Assert.AreEqual(107f, up.X, Tolerance);
        Assert.AreEqual(50f, up.Y, Tolerance);

        // The box spans 0 to 0.7 em above its baseline, which is 7 points to the right of x = 97; its x range [0.05, 0.55] runs down.
        AssertBounds(BoxBounds(matrices[0]), 97f, 50.5f, 104f, 55.5f);
        AssertBounds(BoxBounds(matrices[1]), 97f, 56.5f, 104f, 61.5f);

        // The line height of the face, -0.2 to 0.8 em, is centered on x = 100.
        var lineBottom = Vector2.Transform(new Vector2(0f, -0.2f), matrices[0]);
        var lineTop = Vector2.Transform(new Vector2(0f, 0.8f), matrices[0]);
        Assert.AreEqual(95f, lineBottom.X, Tolerance);
        Assert.AreEqual(105f, lineTop.X, Tolerance);
    }

    [TestMethod]
    public void Vertical_MixedFormsAccumulateTheVerticalAdvances()
    {
        VerticalGlyphForm[] forms = [VerticalGlyphForm.Upright, VerticalGlyphForm.Rotated90, VerticalGlyphForm.Rotated90, VerticalGlyphForm.Upright];
        GlyphRun run = Make(GlyphOrientation.Vertical, new PointF(100f, 50f), [10f, 6f, 6f, 10f], forms: forms);

        Matrix3x2[] matrices = GlyphRunGeometry.GetGlyphTransforms(run);

        Assert.AreEqual(new Matrix3x2(10f, 0f, 0f, -10f, 97f, 58f), matrices[0]);
        Assert.AreEqual(new Matrix3x2(0f, 10f, 10f, 0f, 97f, 60f), matrices[1]);
        Assert.AreEqual(new Matrix3x2(0f, 10f, 10f, 0f, 97f, 66f), matrices[2]);
        Assert.AreEqual(new Matrix3x2(10f, 0f, 0f, -10f, 97f, 80f), matrices[3]);
    }

    [TestMethod]
    public void Vertical_OffsetsMoveTheGlyphsFromTheCenterLine()
    {
        GlyphRun run = Make(GlyphOrientation.Vertical, new PointF(100f, 50f), [10f, 10f], offsets: [new PointF(2f, 0f), new PointF(0f, -1f)]);

        Matrix3x2[] matrices = GlyphRunGeometry.GetGlyphTransforms(run);

        Assert.AreEqual(99f, matrices[0].M31);
        Assert.AreEqual(58f, matrices[0].M32);
        Assert.AreEqual(97f, matrices[1].M31);
        Assert.AreEqual(67f, matrices[1].M32);
    }

    [TestMethod]
    public void Vertical_ObliqueSkewsInTheGlyphsOwnFrame()
    {
        const float Angle = 0.25f;
        double tangent = DeterministicMath.Tan(Angle);
        VerticalGlyphForm[] forms = [VerticalGlyphForm.Upright, VerticalGlyphForm.Rotated90];
        GlyphRun run = Make(GlyphOrientation.Vertical, new PointF(100f, 50f), [10f, 6f], forms: forms);

        Matrix3x2[] matrices = GlyphRunGeometry.GetGlyphTransforms(run, new SyntheticStyle(0f, Angle));

        // The upright glyph leans to the right of its up direction (page up), the baseline stays.
        Assert.AreEqual(10f, matrices[0].M11);
        Assert.AreEqual((float)(10d * tangent), matrices[0].M21);
        Assert.AreEqual(-10f, matrices[0].M22);
        var uprightTop = Vector2.Transform(new Vector2(0.05f, 0.7f), matrices[0]);
        Assert.AreEqual(97.5f + (float)(7d * tangent), uprightTop.X, Tolerance);
        Assert.AreEqual(51f, uprightTop.Y, Tolerance);

        // The turned glyph leans toward the page-down end of its own up direction: its top edge, 7 points right of the baseline, slides down.
        Assert.AreEqual(0f, matrices[1].M11);
        Assert.AreEqual(10f, matrices[1].M12);
        Assert.AreEqual(10f, matrices[1].M21);
        Assert.AreEqual((float)(10d * tangent), matrices[1].M22);
        var turnedTop = Vector2.Transform(new Vector2(0f, 0.7f), matrices[1]);
        Assert.AreEqual(104f, turnedTop.X, Tolerance);
        Assert.AreEqual(60f + (float)(7d * tangent), turnedTop.Y, Tolerance);
        var turnedBase = Vector2.Transform(new Vector2(0f, 0f), matrices[1]);
        Assert.AreEqual(60f, turnedBase.Y, Tolerance);
    }

    [TestMethod]
    public void Transforms_HaveNoNegativeZeroAndAreRepeatable()
    {
        GlyphRun run = Make(GlyphOrientation.Horizontal, new PointF(-0f, 0f), [6f]);
        GlyphRun rotated = Make(GlyphOrientation.Vertical, new PointF(3f, 0f), [6f], forms: [VerticalGlyphForm.Rotated90]);

        Matrix3x2 first = GlyphRunGeometry.GetGlyphTransforms(run, new SyntheticStyle(0f, -0f))[0];
        Matrix3x2 second = GlyphRunGeometry.GetGlyphTransforms(run, SyntheticStyle.None)[0];
        Matrix3x2 turned = GlyphRunGeometry.GetGlyphTransforms(rotated)[0];

        Assert.AreEqual(first, second);
        foreach (float value in new[] { first.M12, first.M21, first.M31, first.M32, turned.M11, turned.M22, turned.M32 })
        {
            Assert.AreEqual(0, BitConverter.SingleToInt32Bits(value), "a zero entry is +0");
        }

        Assert.AreEqual(first, GlyphRunGeometry.GetGlyphTransforms(run)[0]);
    }

    [TestMethod]
    public void Transforms_OfAnEmptyRunAreEmpty()
    {
        GlyphRun run = Make(GlyphOrientation.Horizontal, new PointF(1f, 2f), []);

        Assert.IsEmpty(GlyphRunGeometry.GetGlyphTransforms(run));
        Assert.AreSame(Path.Empty, GlyphRunGeometry.GetOutline(run));
    }

    [TestMethod]
    public void CopyGlyphTransforms_AgreesWithGetGlyphTransformsAndLeavesTheRestAlone()
    {
        // 100 glyphs take the rented-array path, 3 the stack path.
        foreach (int count in new[] { 3, 100 })
        {
            float[] advances = new float[count];
            Array.Fill(advances, 7.25f);
            GlyphRun run = Make(GlyphOrientation.Horizontal, new PointF(10f, 20f), advances);
            var style = new SyntheticStyle(0f, 0.1f);
            Matrix3x2[] expected = GlyphRunGeometry.GetGlyphTransforms(run, style);
            var destination = new Matrix3x2[count + 2];
            Array.Fill(destination, new Matrix3x2(9f, 9f, 9f, 9f, 9f, 9f));

            GlyphRunGeometry.CopyGlyphTransforms(run, style, destination);

            for (int i = 0; i < count; i++)
            {
                Assert.AreEqual(expected[i], destination[i], "glyph " + i);
                PointF origin = run.GetGlyphOrigin(i);
                Assert.AreEqual(origin.X, destination[i].M31, "origin x " + i);
            }

            Assert.AreEqual(new Matrix3x2(9f, 9f, 9f, 9f, 9f, 9f), destination[count]);
            Assert.AreEqual(new Matrix3x2(9f, 9f, 9f, 9f, 9f, 9f), destination[count + 1]);
        }
    }

    [TestMethod]
    public void Transforms_RejectBadArguments()
    {
        GlyphRun run = Make(GlyphOrientation.Horizontal, new PointF(0f, 0f), [6f, 6f]);

        Assert.ThrowsExactly<ArgumentNullException>(() => GlyphRunGeometry.GetGlyphTransforms(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => GlyphRunGeometry.GetGlyphTransforms(null!, SyntheticStyle.None));
        Assert.ThrowsExactly<ArgumentNullException>(() => GlyphRunGeometry.GetOutline(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => GlyphRunGeometry.GetOutline(null!, SyntheticStyle.None));
        Assert.ThrowsExactly<ArgumentNullException>(() => GlyphRunGeometry.CopyGlyphTransforms(null!, SyntheticStyle.None, new Matrix3x2[2]));
        Assert.ThrowsExactly<ArgumentException>(() => GlyphRunGeometry.CopyGlyphTransforms(run, SyntheticStyle.None, new Matrix3x2[1]));
    }

    [TestMethod]
    public void Transforms_RejectEntriesOutsideTheFloatRange()
    {
        GlyphRun run = Make(
            GlyphOrientation.Horizontal,
            new PointF(3e38f, 0f),
            [1f],
            offsets: [new PointF(3e38f, 0f)]);

        Assert.ThrowsExactly<ArgumentException>(() => GlyphRunGeometry.GetGlyphTransforms(run));
    }

    [TestMethod]
    public void Outline_ConcatenatesTheGlyphsInPageSpace()
    {
        uint[] ids = [0u, 0b101u, 0xFFFFu];
        GlyphRun run = Make(GlyphOrientation.Horizontal, new PointF(100f, 50f), [6f, 6f, 6f], glyphIds: ids);

        Path outline = GlyphRunGeometry.GetOutline(run);

        Assert.AreEqual(3, outline.SubpathCount);
        AssertBounds(outline.Bounds, 100.5f, 43f, 117.5f, 50f);

        // Each subpath is exactly the glyph's outline under the glyph's matrix.
        Matrix3x2[] matrices = GlyphRunGeometry.GetGlyphTransforms(run);
        int pointAt = 0;
        for (int i = 0; i < 3; i++)
        {
            Path expected = PathTransform.Transform(s_face.GetOutline(ids[i]), matrices[i]);
            Assert.IsTrue(expected.Points.SequenceEqual(outline.Points.Slice(pointAt, expected.PointCount)), "glyph " + i);
            pointAt += expected.PointCount;
        }

        Assert.AreEqual(pointAt, outline.PointCount);
        Assert.AreEqual(GlyphRunGeometry.GetOutline(run), outline);
    }

    [TestMethod]
    public void Outline_PlacesVerticalAndRotatedGlyphs()
    {
        VerticalGlyphForm[] forms = [VerticalGlyphForm.Upright, VerticalGlyphForm.Rotated90];
        GlyphRun run = Make(GlyphOrientation.Vertical, new PointF(100f, 50f), [10f, 6f], forms: forms);

        Path outline = GlyphRunGeometry.GetOutline(run);

        Assert.AreEqual(2, outline.SubpathCount);
        AssertBounds(outline.Bounds, 97f, 51f, 104f, 65.5f);
    }

    [TestMethod]
    public void Outline_ObliqueMovesTopsRightOfTheBaseline()
    {
        const float Angle = 0.2f;
        GlyphRun run = Make(GlyphOrientation.Horizontal, new PointF(100f, 50f), [6f]);

        Path outline = GlyphRunGeometry.GetOutline(run, new SyntheticStyle(0f, Angle));

        float shift = (float)(7d * DeterministicMath.Tan(Angle));
        AssertBounds(outline.Bounds, 100.5f, 43f, 105.5f + shift, 50f);
    }

    [TestMethod]
    public void Outline_BoldGrowsEachGlyphByHalfTheWidthOnEverySide()
    {
        GlyphRun run = Make(GlyphOrientation.Horizontal, new PointF(100f, 50f), [6f, 6f]);

        // 0.1 em at 10 points is 1 point of stroke width, so each box grows by 0.5 point on each side.
        Path outline = GlyphRunGeometry.GetOutline(run, new SyntheticStyle(0.1f, 0f));

        AssertBounds(outline.Bounds, 100f, 42.5f, 112f, 50.5f, 2e-3f);
        Assert.AreEqual(2, outline.SubpathCount, "one union contour per glyph");
    }

    [TestMethod]
    public void Outline_BoldOfRepeatedGlyphsRepeatsOneEmboldenedOutline()
    {
        GlyphRun run = Make(GlyphOrientation.Horizontal, new PointF(100f, 50f), [6f, 6f]);
        var style = new SyntheticStyle(0.1f, 0f);

        Path outline = GlyphRunGeometry.GetOutline(run, style);

        Path one = PathTransform.Transform(SyntheticStyle.EmboldenOutline(s_face.GetOutline(0), 0.1f), GlyphRunGeometry.GetGlyphTransforms(run)[1]);
        int half = outline.PointCount / 2;
        Assert.AreEqual(0, outline.PointCount % 2);
        Assert.IsTrue(one.Points.SequenceEqual(outline.Points.Slice(half, half)));
    }

    [TestMethod]
    public void Outline_BoldAndObliqueCombine()
    {
        const float Angle = 0.2f;
        GlyphRun run = Make(GlyphOrientation.Horizontal, new PointF(100f, 50f), [6f]);

        Path plain = GlyphRunGeometry.GetOutline(run, new SyntheticStyle(0.1f, 0f));
        Path both = GlyphRunGeometry.GetOutline(run, new SyntheticStyle(0.1f, Angle));

        // The skew x' = x + t y acts on the emboldened outline in em space, whose corners are rounded with radius 0.05 em: the
        // extreme points of a round corner at (cx, cy) in the direction (1, t) are c + r (1, t) / sqrt(1 + t^2).
        double t = DeterministicMath.Tan(Angle);
        double round = 0.05d * Math.Sqrt(1d + (t * t));
        Assert.AreEqual(100d + (10d * (0.55d + (0.7d * t) + round)), both.Bounds.Right, 1e-2d);
        Assert.AreEqual(100d + (10d * (0.05d - round)), both.Bounds.Left, 1e-2d);
        Assert.AreEqual(plain.Bounds.Top, both.Bounds.Top, 2e-3f);
        Assert.AreEqual(plain.Bounds.Bottom, both.Bounds.Bottom, 2e-3f);
    }

    [TestMethod]
    public void Outline_OfGlyphsThatDrawNothingIsEmpty()
    {
        var run = GlyphRun.Create(
            new BlankFace(),
            Size,
            [0u, 1u],
            GlyphPositions.FromAdvances([5f, 5f]),
            new PointF(0f, 0f),
            GlyphOrientation.Horizontal,
            0,
            null,
            "  ",
            [new GlyphCluster(0, 1), new GlyphCluster(1, 1)]);

        Assert.AreSame(Path.Empty, GlyphRunGeometry.GetOutline(run));
        Assert.AreSame(Path.Empty, GlyphRunGeometry.GetOutline(run, new SyntheticStyle(0.1f, 0.1f)));
        Assert.HasCount(2, GlyphRunGeometry.GetGlyphTransforms(run));
    }

    private sealed class BlankFace : IFontFaceRef
    {
        public FontFaceIdentity Identity => s_face.Identity;

        public int UnitsPerEm => 1000;

        public int GlyphCount => 2;

        public FontFaceMetrics Metrics => s_face.Metrics;

        public FontProgram Program => s_face.Program;

        public Path GetOutline(uint glyphId)
        {
            return Path.Empty;
        }

        public float GetHorizontalAdvance(uint glyphId)
        {
            return 0.5f;
        }

        public float GetVerticalAdvance(uint glyphId)
        {
            return 1f;
        }
    }
}
