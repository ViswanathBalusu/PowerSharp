// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Geometry;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-089")]
[Requirement("FR-CORE-090")]
[Requirement("FR-CORE-091")]
[Requirement("FR-CORE-092")]
[Requirement("FR-CORE-094")]
public sealed class AffineTests
{
    private static readonly PointF s_origin = new(0f, 0f);

    private static void AssertExact(Matrix3x2 expected, Matrix3x2 actual)
    {
        // Compare the bits so that a negative zero where a positive zero is expected is reported.
        AssertBits(expected.M11, actual.M11, "M11");
        AssertBits(expected.M12, actual.M12, "M12");
        AssertBits(expected.M21, actual.M21, "M21");
        AssertBits(expected.M22, actual.M22, "M22");
        AssertBits(expected.M31, actual.M31, "M31");
        AssertBits(expected.M32, actual.M32, "M32");
    }

    private static void AssertBits(float expected, float actual, string entry)
    {
        Assert.AreEqual(BitConverter.SingleToInt32Bits(expected), BitConverter.SingleToInt32Bits(actual), $"{entry}: expected {expected}, actual {actual}.");
    }

    private static void AssertNear(Matrix3x2 expected, Matrix3x2 actual, float epsilon)
    {
        Assert.AreEqual(expected.M11, actual.M11, epsilon, "M11");
        Assert.AreEqual(expected.M12, actual.M12, epsilon, "M12");
        Assert.AreEqual(expected.M21, actual.M21, epsilon, "M21");
        Assert.AreEqual(expected.M22, actual.M22, epsilon, "M22");
        Assert.AreEqual(expected.M31, actual.M31, epsilon, "M31");
        Assert.AreEqual(expected.M32, actual.M32, epsilon, "M32");
    }

    [TestMethod]
    public void Rotation_QuarterTurnsAboutTheOrigin_HaveExactEntries()
    {
        AssertExact(new Matrix3x2(1f, 0f, 0f, 1f, 0f, 0f), Affine.Rotation(Angle.Zero, s_origin));
        AssertExact(new Matrix3x2(0f, 1f, -1f, 0f, 0f, 0f), Affine.Rotation(Angle.FromDegrees(90), s_origin));
        AssertExact(new Matrix3x2(-1f, 0f, 0f, -1f, 0f, 0f), Affine.Rotation(Angle.FromDegrees(180), s_origin));
        AssertExact(new Matrix3x2(0f, -1f, 1f, 0f, 0f, 0f), Affine.Rotation(Angle.FromDegrees(270), s_origin));
        AssertExact(new Matrix3x2(1f, 0f, 0f, 1f, 0f, 0f), Affine.Rotation(Angle.FromDegrees(360), s_origin));
        AssertExact(new Matrix3x2(0f, -1f, 1f, 0f, 0f, 0f), Affine.Rotation(Angle.FromDegrees(-90), s_origin));
        AssertExact(new Matrix3x2(0f, 1f, -1f, 0f, 0f, 0f), Affine.Rotation(Angle.FromDegrees(450), s_origin));
    }

    [TestMethod]
    public void Rotation_QuarterTurnsAboutACenter_HaveExactEntries()
    {
        PointF center = new(50f, 20f);

        AssertExact(new Matrix3x2(1f, 0f, 0f, 1f, 0f, 0f), Affine.Rotation(Angle.Zero, center));
        AssertExact(new Matrix3x2(0f, 1f, -1f, 0f, 70f, -30f), Affine.Rotation(Angle.FromDegrees(90), center));
        AssertExact(new Matrix3x2(-1f, 0f, 0f, -1f, 100f, 40f), Affine.Rotation(Angle.FromDegrees(180), center));
        AssertExact(new Matrix3x2(0f, -1f, 1f, 0f, 30f, 70f), Affine.Rotation(Angle.FromDegrees(270), center));
    }

    [TestMethod]
    public void Rotation_PositiveAngle_TurnsClockwiseOnAYDownPage()
    {
        // A point to the right of the center moves down; a point below it moves left (clockwise on screen).
        Matrix3x2 quarter = Affine.Rotation(Angle.FromDegrees(90), new PointF(50f, 20f));

        Assert.AreEqual(new Vector2(50f, 30f), Vector2.Transform(new Vector2(60f, 20f), quarter));
        Assert.AreEqual(new Vector2(40f, 20f), Vector2.Transform(new Vector2(50f, 30f), quarter));
        Assert.AreEqual(new Vector2(50f, 20f), Vector2.Transform(new Vector2(50f, 20f), quarter));

        Matrix3x2 half = Affine.Rotation(Angle.FromDegrees(180), new PointF(50f, 20f));
        Assert.AreEqual(new Vector2(40f, 20f), Vector2.Transform(new Vector2(60f, 20f), half));

        var eighth = Vector2.Transform(new Vector2(1f, 0f), Affine.Rotation(Angle.FromDegrees(45), s_origin));
        Assert.AreEqual(MathF.Sqrt(0.5f), eighth.X, 1e-6f);
        Assert.AreEqual(MathF.Sqrt(0.5f), eighth.Y, 1e-6f);
    }

    [TestMethod]
    public void Rotation_OtherAngles_MatchSineAndCosine()
    {
        var angle = Angle.FromDegrees(30);
        Matrix3x2 m = Affine.Rotation(angle, s_origin);

        Assert.AreEqual(MathF.Cos(MathF.PI / 6f), m.M11, 1e-6f);
        Assert.AreEqual(MathF.Sin(MathF.PI / 6f), m.M12, 1e-6f);
        Assert.AreEqual(-m.M12, m.M21);
        Assert.AreEqual(m.M11, m.M22);
        Assert.AreEqual(0f, m.M31);
        Assert.AreEqual(0f, m.M32);

        PointF center = new(12.5f, -7.25f);
        Matrix3x2 about = Affine.Rotation(angle, center);
        var fixedPoint = Vector2.Transform(center.ToVector2(), about);
        Assert.AreEqual(center.X, fixedPoint.X, 1e-5f);
        Assert.AreEqual(center.Y, fixedPoint.Y, 1e-5f);
    }

    [TestMethod]
    public void Rotation_IsDeterministic_SameInputsGiveTheSameBits()
    {
        Matrix3x2 a = Affine.Rotation(Angle.FromDegrees(37.123456), new PointF(3.3f, 4.4f));
        Matrix3x2 b = Affine.Rotation(Angle.FromDegrees(37.123456), new PointF(3.3f, 4.4f));

        AssertExact(a, b);
    }

    [TestMethod]
    public void Flip_NoFlags_IsTheIdentity()
    {
        AssertExact(Matrix3x2.Identity, Affine.Flip(false, false, new PointF(100f, 50f)));
    }

    [TestMethod]
    public void Flip_Horizontal_MirrorsAboutTheVerticalLineThroughTheCenter()
    {
        Matrix3x2 m = Affine.Flip(true, false, new PointF(100f, 50f));

        AssertExact(new Matrix3x2(-1f, 0f, 0f, 1f, 200f, 0f), m);
        Assert.AreEqual(new Vector2(170f, 40f), Vector2.Transform(new Vector2(30f, 40f), m));
        Assert.AreEqual(new Vector2(100f, 77f), Vector2.Transform(new Vector2(100f, 77f), m));
    }

    [TestMethod]
    public void Flip_Vertical_MirrorsAboutTheHorizontalLineThroughTheCenter()
    {
        Matrix3x2 m = Affine.Flip(false, true, new PointF(100f, 50f));

        AssertExact(new Matrix3x2(1f, 0f, 0f, -1f, 0f, 100f), m);
        Assert.AreEqual(new Vector2(30f, 60f), Vector2.Transform(new Vector2(30f, 40f), m));
        Assert.AreEqual(new Vector2(31f, 50f), Vector2.Transform(new Vector2(31f, 50f), m));
    }

    [TestMethod]
    public void Flip_Both_EqualsAHalfTurnAboutTheSameCenter()
    {
        PointF center = new(100f, 50f);

        AssertExact(Affine.Rotation(Angle.FromDegrees(180), center), Affine.Flip(true, true, center));
    }

    [TestMethod]
    public void Flip_AppliedTwice_IsTheIdentity()
    {
        Matrix3x2 m = Affine.Flip(true, true, new PointF(12.5f, -3.75f));

        AssertNear(Matrix3x2.Identity, m * m, 0f);
    }

    [TestMethod]
    public void RectToRect_ScaleAndMove_MapsCornersOntoCorners()
    {
        RectangleF source = new(0f, 0f, 10f, 20f);
        RectangleF destination = new(100f, 200f, 50f, 40f);

        Matrix3x2 m = Affine.RectToRect(source, destination);

        AssertExact(new Matrix3x2(5f, 0f, 0f, 2f, 100f, 200f), m);
        Assert.AreEqual(new Vector2(100f, 200f), Vector2.Transform(new Vector2(0f, 0f), m));
        Assert.AreEqual(new Vector2(150f, 240f), Vector2.Transform(new Vector2(10f, 20f), m));
    }

    [TestMethod]
    public void RectToRect_OffsetSource_MapsAllFourCorners()
    {
        RectangleF source = new(10f, 20f, 40f, 80f);
        RectangleF destination = new(-5f, 7f, 8f, 16f);

        Matrix3x2 m = Affine.RectToRect(source, destination);

        AssertExact(new Matrix3x2(0.2f, 0f, 0f, 0.2f, -7f, 3f), m);
        AssertNear(new Vector2(-5f, 7f), Vector2.Transform(new Vector2(10f, 20f), m));
        AssertNear(new Vector2(3f, 23f), Vector2.Transform(new Vector2(50f, 100f), m));
        AssertNear(new Vector2(3f, 7f), Vector2.Transform(new Vector2(50f, 20f), m));
        AssertNear(new Vector2(-5f, 23f), Vector2.Transform(new Vector2(10f, 100f), m));
    }

    private static void AssertNear(Vector2 expected, Vector2 actual)
    {
        // Vector2.Transform may or may not fuse the multiply and add, so allow the last float digits.
        Assert.AreEqual(expected.X, actual.X, 1e-5f);
        Assert.AreEqual(expected.Y, actual.Y, 1e-5f);
    }

    [TestMethod]
    public void RectToRect_SameRectangle_IsTheIdentity()
    {
        RectangleF rect = new(3f, -4f, 5f, 6f);

        AssertExact(Matrix3x2.Identity, Affine.RectToRect(rect, rect));
    }

    [TestMethod]
    public void RectToRect_NegativeOrCollapsedDestination_MirrorsOrCollapses()
    {
        Matrix3x2 mirrored = Affine.RectToRect(new RectangleF(0f, 0f, 10f, 10f), new RectangleF(10f, 0f, -10f, 10f));
        Matrix3x2 collapsed = Affine.RectToRect(new RectangleF(0f, 0f, 10f, 10f), new RectangleF(5f, 5f, 0f, 0f));

        AssertExact(new Matrix3x2(-1f, 0f, 0f, 1f, 10f, 0f), mirrored);
        AssertExact(new Matrix3x2(0f, 0f, 0f, 0f, 5f, 5f), collapsed);
    }

    [TestMethod]
    public void RectToRect_SourceWithZeroWidthOrHeight_ThrowsArgumentException()
    {
        RectangleF destination = new(0f, 0f, 1f, 1f);

        Assert.ThrowsExactly<ArgumentException>(() => Affine.RectToRect(new RectangleF(0f, 0f, 0f, 5f), destination));
        Assert.ThrowsExactly<ArgumentException>(() => Affine.RectToRect(new RectangleF(0f, 0f, 5f, 0f), destination));
        Assert.ThrowsExactly<ArgumentException>(() => Affine.RectToRect(default, destination));
        Assert.ThrowsExactly<ArgumentException>(() => Affine.RectToRect(new RectangleF(0f, 0f, float.NaN, 5f), destination));
        Assert.ThrowsExactly<ArgumentException>(() => Affine.RectToRect(new RectangleF(0f, 0f, 5f, float.PositiveInfinity), destination));
    }

    [TestMethod]
    public void TransformBounds_Identity_ReturnsTheSameRectangle()
    {
        RectangleF rect = new(10f, 20f, 100f, 50f);

        Assert.AreEqual(rect, Affine.TransformBounds(rect, Matrix3x2.Identity));
    }

    [TestMethod]
    public void TransformBounds_QuarterTurnAboutTheCenter_SwapsTheExtentsExactly()
    {
        RectangleF rect = new(10f, 20f, 100f, 50f);
        PointF center = rect.Center;

        Assert.AreEqual(new RectangleF(35f, -5f, 50f, 100f), Affine.TransformBounds(rect, Affine.Rotation(Angle.FromDegrees(90), center)));
        Assert.AreEqual(new RectangleF(35f, -5f, 50f, 100f), Affine.TransformBounds(rect, Affine.Rotation(Angle.FromDegrees(270), center)));
        Assert.AreEqual(rect, Affine.TransformBounds(rect, Affine.Rotation(Angle.FromDegrees(180), center)));
        Assert.AreEqual(rect, Affine.TransformBounds(rect, Affine.Rotation(Angle.Zero, center)));
    }

    [TestMethod]
    public void TransformBounds_EighthTurnOfASquare_GrowsByTheSquareRootOfTwo()
    {
        RectangleF square = new(0f, 0f, 100f, 100f);

        RectangleF bounds = Affine.TransformBounds(square, Affine.Rotation(Angle.FromDegrees(45), square.Center));

        float side = 100f * MathF.Sqrt(2f);
        Assert.AreEqual(side, bounds.Width, 1e-3f);
        Assert.AreEqual(side, bounds.Height, 1e-3f);
        Assert.AreEqual(50f - (side / 2f), bounds.X, 1e-3f);
        Assert.AreEqual(50f - (side / 2f), bounds.Y, 1e-3f);
    }

    [TestMethod]
    public void TransformBounds_ScaleTranslationAndMirror_AreAxisAlignedAndNormalized()
    {
        RectangleF rect = new(1f, 2f, 3f, 4f);

        Assert.AreEqual(new RectangleF(12f, 24f, 6f, 16f), Affine.TransformBounds(rect, new Matrix3x2(2f, 0f, 0f, 4f, 10f, 16f)));
        Assert.AreEqual(new RectangleF(-4f, 2f, 3f, 4f), Affine.TransformBounds(rect, Affine.Flip(true, false, s_origin)));
        Assert.AreEqual(new RectangleF(0f, 0f, 0f, 0f), Affine.TransformBounds(rect, new Matrix3x2(0f, 0f, 0f, 0f, 0f, 0f)));
    }

    [TestMethod]
    public void TransformBounds_NegativeExtents_GiveTheBoundsOfTheNormalizedRectangle()
    {
        RectangleF negative = new(110f, 70f, -100f, -50f);
        Matrix3x2 m = Affine.Rotation(Angle.FromDegrees(33), new PointF(60f, 45f));

        Assert.AreEqual(Affine.TransformBounds(negative.Normalize(), m), Affine.TransformBounds(negative, m));
    }

    [TestMethod]
    public void TransformBounds_ShearedRectangle_ContainsAllTransformedCorners()
    {
        RectangleF rect = new(0f, 0f, 10f, 10f);
        Matrix3x2 shear = new(1f, 0f, 1f, 1f, 0f, 0f);

        Assert.AreEqual(new RectangleF(0f, 0f, 20f, 10f), Affine.TransformBounds(rect, shear));
    }

    [TestMethod]
    public void TryInvert_Identity_InvertsToIdentity()
    {
        Assert.IsTrue(Affine.TryInvert(Matrix3x2.Identity, out Matrix3x2 inverse));
        AssertExact(Matrix3x2.Identity, inverse);
    }

    [TestMethod]
    public void TryInvert_TranslationAndScale_HaveExactInverses()
    {
        Assert.IsTrue(Affine.TryInvert(Matrix3x2.CreateTranslation(3f, -4f), out Matrix3x2 translation));
        AssertExact(Matrix3x2.CreateTranslation(-3f, 4f), translation);

        Assert.IsTrue(Affine.TryInvert(new Matrix3x2(2f, 0f, 0f, 4f, 10f, 8f), out Matrix3x2 scale));
        AssertExact(new Matrix3x2(0.5f, 0f, 0f, 0.25f, -5f, -2f), scale);
    }

    [TestMethod]
    public void TryInvert_QuarterTurn_IsTheOppositeQuarterTurnExactly()
    {
        PointF center = new(50f, 20f);

        Assert.IsTrue(Affine.TryInvert(Affine.Rotation(Angle.FromDegrees(90), center), out Matrix3x2 inverse));

        AssertExact(Affine.Rotation(Angle.FromDegrees(270), center), inverse);
    }

    [TestMethod]
    public void TryInvert_RandomInvertibleMatrices_MultiplyBackToTheIdentity()
    {
        Random random = new(20261211);
        for (int i = 0; i < 1000; i++)
        {
            Matrix3x2 m = Affine.Rotation(
                Angle.FromDegrees((random.NextDouble() * 720.0) - 360.0),
                new PointF((float)((random.NextDouble() * 200.0) - 100.0), (float)((random.NextDouble() * 200.0) - 100.0)));
            m *= Matrix3x2.CreateScale(0.5f + (float)random.NextDouble(), 0.5f + (float)random.NextDouble());
            m *= Matrix3x2.CreateTranslation((float)(random.NextDouble() * 50.0), (float)(random.NextDouble() * 50.0));

            Assert.IsTrue(Affine.TryInvert(m, out Matrix3x2 inverse));
            AssertNear(Matrix3x2.Identity, m * inverse, 1e-4f);
            AssertNear(Matrix3x2.Identity, inverse * m, 1e-4f);
        }
    }

    [TestMethod]
    public void TryInvert_DegenerateMatrix_ReturnsFalseWithoutInfinityOrNaN()
    {
        Assert.IsFalse(Affine.TryInvert(new Matrix3x2(0f, 0f, 0f, 0f, 5f, 6f), out Matrix3x2 zero));
        AssertExact(default, zero);

        Assert.IsFalse(Affine.TryInvert(new Matrix3x2(1f, 2f, 2f, 4f, 0f, 0f), out Matrix3x2 rankOne));
        AssertExact(default, rankOne);

        Assert.IsFalse(Affine.TryInvert(new Matrix3x2(1f, 0f, 0f, 0f, 3f, 3f), out _));
        Assert.IsFalse(Affine.TryInvert(default, out _));
    }

    [TestMethod]
    public void TryInvert_DeterminantAroundTheThreshold_UsesOneEMinusTwelve()
    {
        const float Below = 1f / 1_048_576f; // 2^-20: determinant 2^-40, about 9.09e-13
        const float Above = 1f / 524_288f; // 2^-19: determinant 2^-38, about 3.64e-12

        Assert.IsFalse(Affine.TryInvert(new Matrix3x2(Below, 0f, 0f, Below, 0f, 0f), out _));
        Assert.IsFalse(Affine.TryInvert(new Matrix3x2(Below, 0f, 0f, -Below, 0f, 0f), out _));
        Assert.IsTrue(Affine.TryInvert(new Matrix3x2(Above, 0f, 0f, Above, 0f, 0f), out Matrix3x2 inverse));
        Assert.AreEqual(524_288f, inverse.M11);
        Assert.AreEqual(1e-12, Affine.SingularDeterminantThreshold);
    }

    [TestMethod]
    public void TryInvert_NonFiniteOrOverflowingMatrix_ReturnsFalse()
    {
        Assert.IsFalse(Affine.TryInvert(new Matrix3x2(float.NaN, 0f, 0f, 1f, 0f, 0f), out _));
        Assert.IsFalse(Affine.TryInvert(new Matrix3x2(float.PositiveInfinity, 0f, 0f, 1f, 0f, 0f), out _));
        Assert.IsFalse(Affine.TryInvert(new Matrix3x2(1f, 0f, 0f, 1f, float.NaN, 0f), out _));

        // The inverse translation does not fit in a float.
        Assert.IsFalse(Affine.TryInvert(new Matrix3x2(1e-5f, 0f, 0f, 1e-5f, 1e34f, 0f), out _));
    }
}
