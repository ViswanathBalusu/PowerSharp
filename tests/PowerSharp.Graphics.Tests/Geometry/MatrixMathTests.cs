// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Geometry;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-DLS-008")]
public sealed class MatrixMathTests
{
    private const float Epsilon = 1e-5f;

    private static Matrix3x2 Rotation30()
    {
        double radians = 30.0 * Math.PI / 180.0;
        float cos = (float)Math.Cos(radians);
        float sin = (float)Math.Sin(radians);
        return new Matrix3x2(cos, sin, -sin, cos, 0f, 0f);
    }

    [TestMethod]
    public void AxisScales_Identity_IsOne()
    {
        Vector2 scales = MatrixMath.AxisScales(Matrix3x2.Identity);

        Assert.AreEqual(new Vector2(1f, 1f), scales);
    }

    [TestMethod]
    public void AxisScales_RotationBy30Degrees_KeepsUnitScales()
    {
        Vector2 scales = MatrixMath.AxisScales(Rotation30());

        Assert.AreEqual(1f, scales.X, Epsilon);
        Assert.AreEqual(1f, scales.Y, Epsilon);
    }

    [TestMethod]
    public void AxisScales_NonUniformScaleWithTranslation_IgnoresTranslation()
    {
        var m = new Matrix3x2(2f, 0f, 0f, 3f, 100f, -50f);

        Assert.AreEqual(new Vector2(2f, 3f), MatrixMath.AxisScales(m));
    }

    [TestMethod]
    public void AxisScales_Reflection_ReportsPositiveLengths()
    {
        var m = new Matrix3x2(-2f, 0f, 0f, -0.5f, 0f, 0f);

        Assert.AreEqual(new Vector2(2f, 0.5f), MatrixMath.AxisScales(m));
    }

    [TestMethod]
    public void AxisScales_Skew_GivesLengthsOfTheImagedAxes()
    {
        // Horizontal shear: the y axis maps to (k, 1), whose length is sqrt(1 + k^2).
        var m = new Matrix3x2(1f, 0f, 0.75f, 1f, 0f, 0f);

        Vector2 scales = MatrixMath.AxisScales(m);

        Assert.AreEqual(1f, scales.X, Epsilon);
        Assert.AreEqual(1.25f, scales.Y, Epsilon);
    }

    [TestMethod]
    public void AxisScales_RotationScaleComposition_MatchesDecompositionMagnitudes()
    {
        Matrix3x2 m = Matrix3x2.CreateScale(4f, 0.25f) * Rotation30();
        AffineDecomposition parts = Affine.Decompose(m);

        Vector2 scales = MatrixMath.AxisScales(m);

        Assert.AreEqual((float)Math.Abs(parts.ScaleX), scales.X, Epsilon);
        Assert.AreEqual((float)Math.Abs(parts.ScaleY), scales.Y, Epsilon);
    }

    [TestMethod]
    public void AxisScales_SingularMatrix_CollapsedAxisIsZero()
    {
        var m = new Matrix3x2(3f, 0f, 0f, 0f, 1f, 1f);

        Assert.AreEqual(new Vector2(3f, 0f), MatrixMath.AxisScales(m));
    }

    [TestMethod]
    public void AxisScales_LargeEntries_DoNotOverflowInFloat()
    {
        var m = new Matrix3x2(3e30f, 4e30f, 0f, 1f, 0f, 0f);

        Assert.AreEqual(5e30f, MatrixMath.AxisScales(m).X, 5e24f);
    }

    [TestMethod]
    public void AxisScales_NanEntry_GivesNan()
    {
        var m = new Matrix3x2(float.NaN, 0f, 0f, 1f, 0f, 0f);

        Vector2 scales = MatrixMath.AxisScales(m);

        Assert.IsTrue(float.IsNaN(scales.X));
        Assert.AreEqual(1f, scales.Y);
    }

    [TestMethod]
    public void GeometricMeanScale_Identity_IsOne()
    {
        Assert.AreEqual(1f, MatrixMath.GeometricMeanScale(Matrix3x2.Identity));
    }

    [TestMethod]
    public void GeometricMeanScale_RotationBy30Degrees_IsOne()
    {
        Assert.AreEqual(1f, MatrixMath.GeometricMeanScale(Rotation30()), Epsilon);
    }

    [TestMethod]
    public void GeometricMeanScale_NonUniformScale_IsTheGeometricMean()
    {
        var m = new Matrix3x2(2f, 0f, 0f, 8f, 5f, 7f);

        Assert.AreEqual(4f, MatrixMath.GeometricMeanScale(m), Epsilon);
    }

    [TestMethod]
    public void GeometricMeanScale_Reflection_IsPositive()
    {
        var m = new Matrix3x2(-2f, 0f, 0f, 2f, 0f, 0f);

        Assert.AreEqual(2f, MatrixMath.GeometricMeanScale(m), Epsilon);
    }

    [TestMethod]
    public void GeometricMeanScale_Skew_PreservesArea()
    {
        var m = new Matrix3x2(1f, 0f, 0.75f, 1f, 0f, 0f);

        Assert.AreEqual(1f, MatrixMath.GeometricMeanScale(m), Epsilon);
    }

    [TestMethod]
    public void GeometricMeanScale_RotationAndScale_IsTheProductOfTheScalesRoot()
    {
        Matrix3x2 m = Matrix3x2.CreateScale(3f, 12f) * Rotation30();

        Assert.AreEqual(6f, MatrixMath.GeometricMeanScale(m), 1e-4f);
    }

    [TestMethod]
    public void GeometricMeanScale_SingularMatrix_IsZero()
    {
        var rowsEqual = new Matrix3x2(1f, 2f, 2f, 4f, 9f, 9f);

        Assert.AreEqual(0f, MatrixMath.GeometricMeanScale(rowsEqual));
        Assert.AreEqual(0f, MatrixMath.GeometricMeanScale(default));
        Assert.IsFalse(Affine.TryInvert(rowsEqual, out _), "Affine.TryInvert agrees that the matrix is singular.");
    }

    [TestMethod]
    public void GeometricMeanScale_NanEntry_GivesNan()
    {
        Assert.IsTrue(float.IsNaN(MatrixMath.GeometricMeanScale(new Matrix3x2(float.NaN, 0f, 0f, 1f, 0f, 0f))));
    }

    [TestMethod]
    public void IsAxisAligned_ScaleFlipAndTranslation_IsTrue()
    {
        Assert.IsTrue(MatrixMath.IsAxisAligned(Matrix3x2.Identity));
        Assert.IsTrue(MatrixMath.IsAxisAligned(new Matrix3x2(2f, 0f, 0f, 3f, 10f, 20f)));
        Assert.IsTrue(MatrixMath.IsAxisAligned(Affine.Flip(true, false, new PointF(5f, 5f))));
    }

    [TestMethod]
    public void IsAxisAligned_QuarterTurns_IsTrue()
    {
        for (int quarter = 1; quarter <= 4; quarter++)
        {
            Matrix3x2 m = Affine.Rotation(Angle.FromDegrees(90.0 * quarter), new PointF(10f, 20f));

            Assert.IsTrue(MatrixMath.IsAxisAligned(m), $"{quarter * 90} degrees");
        }
    }

    [TestMethod]
    public void IsAxisAligned_ScaledQuarterTurn_IsTrue()
    {
        Assert.IsTrue(MatrixMath.IsAxisAligned(new Matrix3x2(0f, 2f, -3f, 0f, 0f, 0f)));
    }

    [TestMethod]
    public void IsAxisAligned_RotationBy30Degrees_IsFalse()
    {
        Assert.IsFalse(MatrixMath.IsAxisAligned(Rotation30()));
    }

    [TestMethod]
    public void IsAxisAligned_Skew_IsFalse()
    {
        Assert.IsFalse(MatrixMath.IsAxisAligned(new Matrix3x2(1f, 0f, 0.5f, 1f, 0f, 0f)));
        Assert.IsFalse(MatrixMath.IsAxisAligned(new Matrix3x2(1f, 0.5f, 0f, 1f, 0f, 0f)));
    }

    [TestMethod]
    public void IsAxisAligned_NearlyZeroEntry_IsFalseBecauseTheTestIsExact()
    {
        Assert.IsFalse(MatrixMath.IsAxisAligned(new Matrix3x2(1f, 1e-9f, 0f, 1f, 0f, 0f)));
    }

    [TestMethod]
    public void IsAxisAligned_NanInDecidingEntry_IsFalse()
    {
        Assert.IsFalse(MatrixMath.IsAxisAligned(new Matrix3x2(1f, float.NaN, 0f, 1f, 0f, 0f)));
    }

    [TestMethod]
    public void IsAxisAligned_ZeroMatrix_IsTrue()
    {
        Assert.IsTrue(MatrixMath.IsAxisAligned(default));
    }

    [TestMethod]
    public void IsAxisAligned_AgreesWithTransformedRectangleBeingAxisAlignedForQuarterTurnsOnly()
    {
        // A quarter turn maps the corners of a rectangle onto a rectangle with the same width and height swapped.
        Matrix3x2 quarter = Affine.Rotation(Angle.FromDegrees(90.0), new PointF(0f, 0f));
        RectangleF bounds = Affine.TransformBounds(new RectangleF(0f, 0f, 10f, 4f), quarter);

        Assert.IsTrue(MatrixMath.IsAxisAligned(quarter));
        Assert.AreEqual(4f, bounds.Width, Epsilon);
        Assert.AreEqual(10f, bounds.Height, Epsilon);
    }
}
