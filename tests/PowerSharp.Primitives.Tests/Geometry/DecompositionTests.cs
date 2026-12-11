// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Geometry;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-093")]
public sealed class DecompositionTests
{
    private const double RecompositionTolerance = 1e-6;

    private static void AssertMatrixNear(Matrix3x2 expected, Matrix3x2 actual, double tolerance, string context)
    {
        Assert.AreEqual(expected.M11, actual.M11, tolerance, context + " M11");
        Assert.AreEqual(expected.M12, actual.M12, tolerance, context + " M12");
        Assert.AreEqual(expected.M21, actual.M21, tolerance, context + " M21");
        Assert.AreEqual(expected.M22, actual.M22, tolerance, context + " M22");
        Assert.AreEqual(expected.M31, actual.M31, tolerance, context + " M31");
        Assert.AreEqual(expected.M32, actual.M32, tolerance, context + " M32");
    }

    // Builds Scale(sx, sy) x Skew(k) x Rotation(r) + translation with double arithmetic, the definition used by the decomposition.
    private static Matrix3x2 Compose(double sx, double sy, double skew, double rotation, float tx, float ty)
    {
        double cos = Math.Cos(rotation);
        double sin = Math.Sin(rotation);
        return new Matrix3x2(
            (float)(sx * cos),
            (float)(sx * sin),
            (float)(sy * ((skew * cos) - sin)),
            (float)(sy * ((skew * sin) + cos)),
            tx,
            ty);
    }

    [TestMethod]
    public void Decompose_Identity_GivesUnitScaleAndNoRotationOrSkew()
    {
        AffineDecomposition parts = Affine.Decompose(Matrix3x2.Identity);

        Assert.AreEqual(AffineDecomposition.Identity, parts);
        Assert.AreEqual(new PointF(0f, 0f), parts.Translation);
        Assert.AreEqual(1.0, parts.ScaleX);
        Assert.AreEqual(1.0, parts.ScaleY);
        Assert.AreEqual(0.0, parts.RotationRadians);
        Assert.AreEqual(0.0, parts.SkewFactor);
        Assert.IsFalse(parts.IsReflection);
        Assert.AreEqual(Matrix3x2.Identity, parts.ToMatrix());
    }

    [TestMethod]
    public void Decompose_Translation_IsCopiedExactly()
    {
        AffineDecomposition parts = Affine.Decompose(new Matrix3x2(1f, 0f, 0f, 1f, 12.5f, -7.25f));

        Assert.AreEqual(new PointF(12.5f, -7.25f), parts.Translation);
        Assert.AreEqual(1.0, parts.ScaleX);
        Assert.AreEqual(1.0, parts.ScaleY);
    }

    [TestMethod]
    public void Decompose_ScaleOnly_ReturnsTheScalesWithNoRotation()
    {
        AffineDecomposition parts = Affine.Decompose(new Matrix3x2(2f, 0f, 0f, 3f, 0f, 0f));

        Assert.AreEqual(2.0, parts.ScaleX);
        Assert.AreEqual(3.0, parts.ScaleY);
        Assert.AreEqual(0.0, parts.RotationRadians);
        Assert.AreEqual(0.0, parts.SkewFactor);
        Assert.AreEqual(0.0, parts.SkewRadians);
    }

    [TestMethod]
    public void Decompose_QuarterTurnRotations_GiveExactRotationsAndUnitScales()
    {
        AffineDecomposition quarter = Affine.Decompose(Affine.Rotation(Angle.FromDegrees(90), default));
        AffineDecomposition half = Affine.Decompose(Affine.Rotation(Angle.FromDegrees(180), default));
        AffineDecomposition threeQuarters = Affine.Decompose(Affine.Rotation(Angle.FromDegrees(270), default));

        Assert.AreEqual(Math.PI / 2.0, quarter.RotationRadians);
        Assert.AreEqual(Math.PI, half.RotationRadians);
        Assert.AreEqual(-Math.PI / 2.0, threeQuarters.RotationRadians);
        Assert.AreEqual(Angle.FromDegrees(90), quarter.Rotation);
        Assert.AreEqual(Angle.FromDegrees(180), half.Rotation);
        Assert.AreEqual(Angle.FromDegrees(270), threeQuarters.Rotation);
        foreach (AffineDecomposition parts in new[] { quarter, half, threeQuarters })
        {
            Assert.AreEqual(1.0, parts.ScaleX);
            Assert.AreEqual(1.0, parts.ScaleY);
            Assert.AreEqual(0.0, parts.SkewFactor);
            Assert.IsFalse(parts.IsReflection);
        }
    }

    [TestMethod]
    public void Decompose_RotationAboutACenter_RecoversAngleAndTranslation()
    {
        Matrix3x2 m = Affine.Rotation(Angle.FromDegrees(30), new PointF(100f, 50f));

        AffineDecomposition parts = Affine.Decompose(m);

        Assert.AreEqual(Angle.FromDegrees(30).Radians, parts.RotationRadians, 1e-7);
        Assert.AreEqual(1.0, parts.ScaleX, 1e-7);
        Assert.AreEqual(1.0, parts.ScaleY, 1e-7);
        Assert.AreEqual(0.0, parts.SkewFactor, 1e-6);
        Assert.AreEqual(m.M31, parts.Translation.X);
        Assert.AreEqual(m.M32, parts.Translation.Y);
        Assert.AreEqual(Angle.FromDegrees(30), parts.Rotation);
    }

    [TestMethod]
    public void Decompose_HorizontalFlip_IsANegativeScaleX()
    {
        AffineDecomposition parts = Affine.Decompose(Affine.Flip(true, false, new PointF(10f, 0f)));

        Assert.AreEqual(-1.0, parts.ScaleX);
        Assert.AreEqual(1.0, parts.ScaleY);
        Assert.AreEqual(0.0, parts.RotationRadians);
        Assert.AreEqual(0.0, parts.SkewFactor);
        Assert.AreEqual(new PointF(20f, 0f), parts.Translation);
        Assert.IsTrue(parts.IsReflection);
    }

    [TestMethod]
    public void Decompose_VerticalFlip_IsANegativeScaleXWithAHalfTurn()
    {
        AffineDecomposition parts = Affine.Decompose(Affine.Flip(false, true, default));

        Assert.AreEqual(-1.0, parts.ScaleX);
        Assert.AreEqual(1.0, parts.ScaleY);
        Assert.AreEqual(Math.PI, parts.RotationRadians);
        Assert.IsTrue(parts.IsReflection);
        AssertMatrixNear(Affine.Flip(false, true, default), parts.ToMatrix(), RecompositionTolerance, "vertical flip");
    }

    [TestMethod]
    public void Decompose_BothFlips_IsAProperHalfTurnRotation()
    {
        AffineDecomposition parts = Affine.Decompose(Affine.Flip(true, true, default));

        Assert.AreEqual(1.0, parts.ScaleX);
        Assert.AreEqual(1.0, parts.ScaleY);
        Assert.AreEqual(Math.PI, parts.RotationRadians);
        Assert.IsFalse(parts.IsReflection);
    }

    [TestMethod]
    public void Decompose_ScaleYIsNeverNegative_ForReflections()
    {
        var random = new Random(41_093);
        for (int i = 0; i < 200; i++)
        {
            Matrix3x2 m = RandomMatrix(random, 5.0);
            AffineDecomposition parts = Affine.Decompose(m);

            Assert.IsTrue(parts.ScaleY >= 0.0, $"ScaleY {parts.ScaleY}, iteration {i}");
            double det = ((double)m.M11 * m.M22) - ((double)m.M12 * m.M21);
            Assert.AreEqual(det < 0.0, parts.IsReflection, $"iteration {i}");
        }
    }

    [TestMethod]
    public void Decompose_ShearMatrix_ReportsTheSkewFactor()
    {
        // Row 2 = (0.5, 1): the y axis leans along the x axis by 0.5 per unit of scale Y.
        AffineDecomposition parts = Affine.Decompose(new Matrix3x2(1f, 0f, 0.5f, 1f, 0f, 0f));

        Assert.AreEqual(1.0, parts.ScaleX);
        Assert.AreEqual(1.0, parts.ScaleY);
        Assert.AreEqual(0.0, parts.RotationRadians);
        Assert.AreEqual(0.5, parts.SkewFactor);
        Assert.AreEqual(Math.Atan(0.5), parts.SkewRadians, 1e-15);
    }

    [TestMethod]
    public void Decompose_ScaleSkewAndRotation_RecoversEveryPart()
    {
        Matrix3x2 m = Compose(2.0, 3.0, 0.25, 0.4, 15f, -9f);

        AffineDecomposition parts = Affine.Decompose(m);

        Assert.AreEqual(2.0, parts.ScaleX, 1e-6);
        Assert.AreEqual(3.0, parts.ScaleY, 1e-6);
        Assert.AreEqual(0.25, parts.SkewFactor, 1e-6);
        Assert.AreEqual(0.4, parts.RotationRadians, 1e-6);
        Assert.AreEqual(new PointF(15f, -9f), parts.Translation);
    }

    [TestMethod]
    public void Decompose_ReflectionWithRotationAndSkew_UsesANegativeScaleXAndRecomposes()
    {
        Matrix3x2 m = Compose(-2.0, 1.5, -0.3, 2.0, 1f, 2f);

        AffineDecomposition parts = Affine.Decompose(m);

        Assert.IsTrue(parts.IsReflection);
        Assert.IsTrue(parts.ScaleX < 0.0);
        Assert.IsTrue(parts.ScaleY > 0.0);
        AssertMatrixNear(m, parts.ToMatrix(), RecompositionTolerance, "reflection");
    }

    [TestMethod]
    public void Decompose_1000RandomMatrices_RecomposeWithin1EMinus6PerEntry()
    {
        var random = new Random(20_261_211);
        int reflections = 0;
        for (int i = 0; i < 1000; i++)
        {
            Matrix3x2 m = RandomMatrix(random, 8.0);
            AffineDecomposition parts = Affine.Decompose(m);
            if (parts.IsReflection)
            {
                reflections++;
            }

            AssertMatrixNear(m, parts.ToMatrix(), RecompositionTolerance, $"matrix {i} {m}");
        }

        // The random matrices include both orientations (the half and half split is not exact, but both are well represented).
        Assert.IsTrue(reflections > 300 && reflections < 700, $"{reflections} reflections");
    }

    [TestMethod]
    public void Decompose_RandomMatricesOfLargeAndSmallMagnitude_RecomposeWithinOneRelativePart_PerMillion()
    {
        var random = new Random(77_005);
        for (int i = 0; i < 1000; i++)
        {
            double magnitude = Math.Pow(10.0, (random.NextDouble() * 8.0) - 3.0);
            Matrix3x2 m = RandomMatrix(random, magnitude);
            Matrix3x2 recomposed = Affine.Decompose(m).ToMatrix();

            AssertEntryNear(m.M11, recomposed.M11, magnitude, i);
            AssertEntryNear(m.M12, recomposed.M12, magnitude, i);
            AssertEntryNear(m.M21, recomposed.M21, magnitude, i);
            AssertEntryNear(m.M22, recomposed.M22, magnitude, i);
            AssertEntryNear(m.M31, recomposed.M31, magnitude, i);
            AssertEntryNear(m.M32, recomposed.M32, magnitude, i);
        }
    }

    [TestMethod]
    public void Decompose_ComposedFromRandomParts_RecoversThePartsOfAProperDecomposition()
    {
        var random = new Random(31_415);
        for (int i = 0; i < 1000; i++)
        {
            double sx = 0.1 + (random.NextDouble() * 9.0);
            double sy = 0.1 + (random.NextDouble() * 9.0);
            double skew = (random.NextDouble() * 4.0) - 2.0;
            double rotation = (random.NextDouble() * 6.0) - 3.0;
            Matrix3x2 m = Compose(sx, sy, skew, rotation, 0f, 0f);

            AffineDecomposition parts = Affine.Decompose(m);

            Assert.AreEqual(sx, parts.ScaleX, 1e-5 * sx, $"ScaleX {i}");
            Assert.AreEqual(sy, parts.ScaleY, 1e-5 * sy, $"ScaleY {i}");
            Assert.AreEqual(skew, parts.SkewFactor, 1e-4, $"SkewFactor {i}");
            Assert.AreEqual(rotation, parts.RotationRadians, 1e-5, $"RotationRadians {i}");
        }
    }

    [TestMethod]
    public void Decompose_RowOneZero_TakesTheRotationFromRowTwo()
    {
        // The x axis collapses; the y axis image is (c, d) = (-sin r, cos r) · 5 for r = 30 degrees.
        double r = Math.PI / 6.0;
        var m = new Matrix3x2(0f, 0f, (float)(-5.0 * Math.Sin(r)), (float)(5.0 * Math.Cos(r)), 3f, 4f);

        AffineDecomposition parts = Affine.Decompose(m);

        Assert.AreEqual(0.0, parts.ScaleX);
        Assert.AreEqual(5.0, parts.ScaleY, 1e-6);
        Assert.AreEqual(r, parts.RotationRadians, 1e-7);
        Assert.AreEqual(0.0, parts.SkewFactor);
        AssertMatrixNear(m, parts.ToMatrix(), RecompositionTolerance, "row one zero");
    }

    [TestMethod]
    public void Decompose_ZeroMatrix_HasZeroScalesAndKeepsTheTranslation()
    {
        AffineDecomposition parts = Affine.Decompose(new Matrix3x2(0f, 0f, 0f, 0f, 8f, 9f));

        Assert.AreEqual(0.0, parts.ScaleX);
        Assert.AreEqual(0.0, parts.ScaleY);
        Assert.AreEqual(0.0, parts.RotationRadians);
        Assert.AreEqual(0.0, parts.SkewFactor);
        Assert.AreEqual(new PointF(8f, 9f), parts.Translation);
        Assert.AreEqual(new Matrix3x2(0f, 0f, 0f, 0f, 8f, 9f), parts.ToMatrix());
    }

    [TestMethod]
    public void Decompose_SingularMatrixWithRowsOnOneLine_HasZeroScaleYAndDropsTheParallelPart()
    {
        // Row 2 = 2 · row 1: the determinant is zero, so ScaleY is 0 and the skew cannot be expressed.
        var m = new Matrix3x2(3f, 4f, 6f, 8f, 1f, 2f);

        AffineDecomposition parts = Affine.Decompose(m);

        Assert.AreEqual(5.0, parts.ScaleX, 1e-12);
        Assert.AreEqual(0.0, parts.ScaleY);
        Assert.AreEqual(0.0, parts.SkewFactor);
        Assert.AreEqual(Math.Atan2(4.0, 3.0), parts.RotationRadians, 1e-15);
        Assert.IsFalse(parts.IsReflection);
        Matrix3x2 recomposed = parts.ToMatrix();
        Assert.AreEqual(3f, recomposed.M11, 1e-6f);
        Assert.AreEqual(4f, recomposed.M12, 1e-6f);
        Assert.AreEqual(0f, recomposed.M21);
        Assert.AreEqual(0f, recomposed.M22);
    }

    [TestMethod]
    public void Decompose_NegativeZeroInputs_GiveNoNegativeZeroResults()
    {
        AffineDecomposition parts = Affine.Decompose(new Matrix3x2(1f, -0f, -0f, 1f, 0f, 0f));

        Assert.AreEqual(0L, BitConverter.DoubleToInt64Bits(parts.RotationRadians));
        Assert.AreEqual(0L, BitConverter.DoubleToInt64Bits(parts.SkewFactor));
        Assert.AreEqual(0L, BitConverter.DoubleToInt64Bits(Affine.Decompose(new Matrix3x2(-0f, -0f, -0f, -0f, 0f, 0f)).ScaleX));
    }

    [TestMethod]
    public void Decompose_NonFiniteEntry_GivesNaNPartsAndKeepsTheTranslation()
    {
        AffineDecomposition parts = Affine.Decompose(new Matrix3x2(float.NaN, 0f, 0f, 1f, 5f, 6f));
        AffineDecomposition infinite = Affine.Decompose(new Matrix3x2(1f, 0f, float.PositiveInfinity, 1f, 5f, 6f));

        Assert.IsTrue(double.IsNaN(parts.ScaleX));
        Assert.IsTrue(double.IsNaN(parts.ScaleY));
        Assert.IsTrue(double.IsNaN(parts.RotationRadians));
        Assert.IsTrue(double.IsNaN(parts.SkewFactor));
        Assert.AreEqual(new PointF(5f, 6f), parts.Translation);
        Assert.IsTrue(double.IsNaN(infinite.ScaleY));
    }

    [TestMethod]
    public void Decompose_SameMatrix_GivesBitIdenticalResults()
    {
        Matrix3x2 m = Compose(2.5, 1.25, 0.125, 0.7, 3f, 4f);

        AffineDecomposition first = Affine.Decompose(m);
        AffineDecomposition second = Affine.Decompose(m);

        Assert.AreEqual(BitConverter.DoubleToInt64Bits(first.RotationRadians), BitConverter.DoubleToInt64Bits(second.RotationRadians));
        Assert.AreEqual(first, second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
    }

    [TestMethod]
    public void Rotation_OfADecomposition_IsNormalizedToAFullTurn()
    {
        AffineDecomposition parts = Affine.Decompose(Affine.Rotation(Angle.FromDegrees(-45), default));

        Assert.AreEqual(Angle.FromDegrees(315), parts.Rotation);
    }

    [TestMethod]
    public void ToString_UsesTheInvariantCulture()
    {
        string text = Affine.Decompose(new Matrix3x2(2f, 0f, 0f, 3f, 1.5f, -2f)).ToString();

        Assert.AreEqual("translate(1.5, -2) scale(2, 3) rotate(0 rad) skew(0)", text);
    }

    private static void AssertEntryNear(float expected, float actual, double magnitude, int iteration)
    {
        // One part per million of the largest entry magnitude of the matrix (float rounding alone is 6e-8 relative).
        Assert.AreEqual(expected, actual, 1e-6 * magnitude, $"iteration {iteration}, magnitude {magnitude}");
    }

    private static Matrix3x2 RandomMatrix(Random random, double magnitude)
    {
        return new Matrix3x2(
            (float)(((random.NextDouble() * 2.0) - 1.0) * magnitude),
            (float)(((random.NextDouble() * 2.0) - 1.0) * magnitude),
            (float)(((random.NextDouble() * 2.0) - 1.0) * magnitude),
            (float)(((random.NextDouble() * 2.0) - 1.0) * magnitude),
            (float)(((random.NextDouble() * 2.0) - 1.0) * magnitude),
            (float)(((random.NextDouble() * 2.0) - 1.0) * magnitude));
    }
}
