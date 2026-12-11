// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Effects;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Effects;

// Expected lengths are products worked out by hand; expected directions are built with System.Math and System.Numerics (the
// image of a unit vector under Vector2.TransformNormal, wrapped with Atan2 of its sine and cosine), not with the arithmetic of
// EffectSpace. Matrices are row-vector matrices (p' = p x M): Matrix3x2.CreateRotation turns x toward y, which is clockwise on the
// y-down page.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-046")]
public sealed class EffectSpaceTests
{
    private const float Epsilon = 1e-5f;

    private static float Wrap(double radians)
    {
        return (float)Math.Atan2(Math.Sin(radians), Math.Cos(radians));
    }

    private static float AngleOfImage(float angle, Matrix3x2 transform)
    {
        var image = Vector2.TransformNormal(new Vector2(MathF.Cos(angle), MathF.Sin(angle)), transform);
        return MathF.Atan2(image.Y, image.X);
    }

    private static void AssertAngle(float expected, float actual, string message = "")
    {
        // Compare on the circle so that +pi and -pi count as the same direction.
        double difference = Math.Atan2(Math.Sin((double)expected - actual), Math.Cos((double)expected - actual));
        Assert.AreEqual(0.0, difference, Epsilon, message + " expected " + expected + " actual " + actual);
    }

    [TestMethod]
    public void ToPageLength_Identity_KeepsTheLength()
    {
        Assert.AreEqual(7.5f, EffectSpace.ToPageLength(7.5f, Matrix3x2.Identity));
        Assert.AreEqual(0f, EffectSpace.ToPageLength(0f, Matrix3x2.Identity));
    }

    [TestMethod]
    public void ToPageLength_UniformScale_MultipliesByTheScale()
    {
        Assert.AreEqual(15f, EffectSpace.ToPageLength(5f, Matrix3x2.CreateScale(3f)), Epsilon);
        Assert.AreEqual(2.5f, EffectSpace.ToPageLength(5f, Matrix3x2.CreateScale(0.5f)), Epsilon);
    }

    [TestMethod]
    public void ToPageLength_NonUniformScale_MultipliesByTheGeometricMean()
    {
        // sqrt(4 * 1) = 2 and sqrt(2 * 8) = 4.
        Assert.AreEqual(10f, EffectSpace.ToPageLength(5f, Matrix3x2.CreateScale(4f, 1f)), Epsilon);
        Assert.AreEqual(12f, EffectSpace.ToPageLength(3f, Matrix3x2.CreateScale(2f, 8f)), Epsilon);
        Assert.AreEqual(12f, EffectSpace.ToPageLength(3f, Matrix3x2.CreateScale(8f, 2f)), Epsilon);
    }

    [TestMethod]
    public void ToPageLength_Rotation_DoesNotChangeTheLength()
    {
        foreach (float degrees in new[] { 0f, 30f, 90f, 135f, 180f, -45f })
        {
            float radians = degrees * MathF.PI / 180f;

            Assert.AreEqual(6f, EffectSpace.ToPageLength(6f, Matrix3x2.CreateRotation(radians)), Epsilon, degrees + " degrees");
        }
    }

    [TestMethod]
    public void ToPageLength_RotatedNonUniformScale_UsesTheScalesNotTheRotation()
    {
        // Scale (4, 1) and then rotate by 30 degrees: the axis scales stay 4 and 1, the mean is 2.
        Matrix3x2 transform = Matrix3x2.CreateScale(4f, 1f) * Matrix3x2.CreateRotation(MathF.PI / 6f);

        Assert.AreEqual(10f, EffectSpace.ToPageLength(5f, transform), Epsilon);
    }

    [TestMethod]
    public void ToPageLength_Flip_KeepsThePositiveLength()
    {
        Assert.AreEqual(10f, EffectSpace.ToPageLength(5f, Matrix3x2.CreateScale(-2f, 2f)), Epsilon);
        Assert.AreEqual(10f, EffectSpace.ToPageLength(5f, Matrix3x2.CreateScale(2f, -2f)), Epsilon);
        Assert.AreEqual(10f, EffectSpace.ToPageLength(5f, Matrix3x2.CreateScale(-2f, -2f)), Epsilon);
        Assert.AreEqual(10f, EffectSpace.ToPageLength(5f, Matrix3x2.CreateScale(-4f, 1f)), Epsilon);
    }

    [TestMethod]
    public void ToPageLength_Translation_DoesNotTakePart()
    {
        Matrix3x2 transform = Matrix3x2.CreateScale(2f) * Matrix3x2.CreateTranslation(500f, -300f);

        Assert.AreEqual(8f, EffectSpace.ToPageLength(4f, transform), Epsilon);
    }

    [TestMethod]
    public void ToPageLength_Skew_UsesTheLengthsOfTheImagesOfTheUnitVectors()
    {
        // Row lengths: sqrt(1 + 0) = 1 and sqrt(1 + 1) = sqrt 2; the mean is 2^(1/4).
        var transform = new Matrix3x2(1f, 0f, 1f, 1f, 0f, 0f);
        float expected = 3f * MathF.Pow(2f, 0.25f);

        Assert.AreEqual(expected, EffectSpace.ToPageLength(3f, transform), Epsilon);
    }

    [TestMethod]
    public void ToPageLength_CollapsedAxis_GivesZero()
    {
        Assert.AreEqual(0f, EffectSpace.ToPageLength(5f, Matrix3x2.CreateScale(0f, 3f)));
        Assert.AreEqual(0f, EffectSpace.ToPageLength(5f, default));
    }

    [TestMethod]
    public void ToPageLength_TransformWithNaN_GivesNaN()
    {
        Assert.IsTrue(float.IsNaN(EffectSpace.ToPageLength(5f, new Matrix3x2(float.NaN, 0f, 0f, 1f, 0f, 0f))));
    }

    [TestMethod]
    public void ToPageLength_AgreesWithTheBoundsOfAScaledSquare()
    {
        // A square of side s under scale (sx, sy) has area s * s * sx * sy; a square of side s * mean has the same area.
        Matrix3x2 transform = Matrix3x2.CreateScale(3f, 12f) * Matrix3x2.CreateRotation(1.1f);
        float mean = EffectSpace.ToPageLength(1f, transform);

        Assert.AreEqual(3f * 12f, mean * mean, 1e-3f);
    }

    [TestMethod]
    public void ToPageDirection_Identity_KeepsADirectionInRange()
    {
        foreach (float angle in new[] { 0.5f, -0.5f, 1.5f, -2.5f, 3f })
        {
            Assert.AreEqual(angle, EffectSpace.ToPageDirection(angle, Matrix3x2.Identity), Epsilon);
        }
    }

    [TestMethod]
    public void ToPageDirection_Identity_WrapsAnAngleOutsideTheRange()
    {
        Assert.AreEqual(Wrap(4.0), EffectSpace.ToPageDirection(4f, Matrix3x2.Identity), Epsilon);
        Assert.AreEqual(Wrap(-7.0), EffectSpace.ToPageDirection(-7f, Matrix3x2.Identity), Epsilon);
        Assert.AreEqual(Wrap(100.0), EffectSpace.ToPageDirection(100f, Matrix3x2.Identity), Epsilon);
    }

    [TestMethod]
    public void ToPageDirection_AlongThePositiveXAxis_IsPositiveZero()
    {
        // Both terms of the image's y component are -0, so the sum is -0 and Atan2(-0, 1) is -0 before the normalization.
        var transform = new Matrix3x2(1f, -0f, 0f, -1f, 0f, 0f);

        float result = EffectSpace.ToPageDirection(0f, transform);

        Assert.AreEqual(0, BitConverter.SingleToInt32Bits(result), "-0 must not be returned.");
    }

    [TestMethod]
    public void ToPageDirection_UniformPositiveScale_KeepsTheDirection()
    {
        foreach (float scale in new[] { 0.25f, 1f, 3f, 100f })
        {
            Assert.AreEqual(0.7f, EffectSpace.ToPageDirection(0.7f, Matrix3x2.CreateScale(scale)), Epsilon, "scale " + scale);
        }
    }

    [TestMethod]
    public void ToPageDirection_NonUniformScale_BendsTheDirectionTowardTheLargerScale()
    {
        // Direction 45 degrees: (cos, sin) = (c, c). Scale (2, 1): (2c, c), angle atan(1/2).
        Assert.AreEqual(MathF.Atan(0.5f), EffectSpace.ToPageDirection(MathF.PI / 4f, Matrix3x2.CreateScale(2f, 1f)), Epsilon);

        // Scale (1, 3): (c, 3c), angle atan(3).
        Assert.AreEqual(MathF.Atan(3f), EffectSpace.ToPageDirection(MathF.PI / 4f, Matrix3x2.CreateScale(1f, 3f)), Epsilon);

        // Axes stay put: 0 stays 0 and pi/2 stays pi/2.
        Assert.AreEqual(0f, EffectSpace.ToPageDirection(0f, Matrix3x2.CreateScale(2f, 5f)), Epsilon);
        Assert.AreEqual(MathF.PI / 2f, EffectSpace.ToPageDirection(MathF.PI / 2f, Matrix3x2.CreateScale(2f, 5f)), Epsilon);
    }

    [TestMethod]
    public void ToPageDirection_Rotation_AddsTheRotationAngle()
    {
        foreach (float degrees in new[] { 30f, 90f, 135f, -60f, 270f })
        {
            float rotation = degrees * MathF.PI / 180f;
            foreach (float angle in new[] { 0f, 0.4f, 1.6f, -2f })
            {
                float expected = Wrap((double)angle + rotation);

                AssertAngle(expected, EffectSpace.ToPageDirection(angle, Matrix3x2.CreateRotation(rotation)), degrees + " degrees, angle " + angle);
            }
        }
    }

    [TestMethod]
    public void ToPageDirection_HorizontalFlip_MirrorsTheDirectionAboutTheYAxis()
    {
        // Mirror about the y axis: angle a becomes pi - a.
        foreach (float angle in new[] { 0.3f, 1.2f, -0.9f, 2.8f })
        {
            AssertAngle(Wrap(Math.PI - angle), EffectSpace.ToPageDirection(angle, Matrix3x2.CreateScale(-1f, 1f)), "angle " + angle);
        }
    }

    [TestMethod]
    public void ToPageDirection_VerticalFlip_NegatesTheDirection()
    {
        foreach (float angle in new[] { 0.3f, 1.2f, -0.9f, 2.8f })
        {
            AssertAngle(-angle, EffectSpace.ToPageDirection(angle, Matrix3x2.CreateScale(1f, -1f)), "angle " + angle);
        }
    }

    [TestMethod]
    public void ToPageDirection_FlipOnBothAxes_TurnsTheDirectionByHalfATurn()
    {
        foreach (float angle in new[] { 0.3f, -0.9f, 2.8f })
        {
            AssertAngle(Wrap((double)angle + Math.PI), EffectSpace.ToPageDirection(angle, Matrix3x2.CreateScale(-2f, -2f)), "angle " + angle);
        }
    }

    [TestMethod]
    public void ToPageDirection_Translation_DoesNotTakePart()
    {
        var transform = Matrix3x2.CreateTranslation(400f, -90f);

        Assert.AreEqual(1.1f, EffectSpace.ToPageDirection(1.1f, transform), Epsilon);
    }

    [TestMethod]
    public void ToPageDirection_Skew_FollowsTheImageOfTheUnitVector()
    {
        // x' = x + y for the unit vector at 90 degrees (0, 1): (1, 1), angle 45 degrees.
        var shear = new Matrix3x2(1f, 0f, 1f, 1f, 0f, 0f);

        Assert.AreEqual(MathF.PI / 4f, EffectSpace.ToPageDirection(MathF.PI / 2f, shear), Epsilon);
        Assert.AreEqual(0f, EffectSpace.ToPageDirection(0f, shear), Epsilon);
    }

    [TestMethod]
    public void ToPageDirection_RandomTransforms_MatchTheImageOfTheUnitVector()
    {
        var random = new Random(1211);
        for (int iteration = 0; iteration < 500; iteration++)
        {
            var transform = new Matrix3x2(
                Next(random), Next(random), Next(random), Next(random), Next(random) * 100f, Next(random) * 100f);
            float angle = (Next(random) * 4f) + 0.01f;
            float expected = AngleOfImage(angle, transform);

            AssertAngle(expected, EffectSpace.ToPageDirection(angle, transform), "iteration " + iteration);
        }
    }

    [TestMethod]
    public void ToPageDirection_SingularTransform_KeepsTheAngleWhenTheDirectionCollapses()
    {
        // Scale (0, 1) maps direction 0 to the zero vector.
        Assert.AreEqual(0f, EffectSpace.ToPageDirection(0f, Matrix3x2.CreateScale(0f, 1f)));
        Assert.AreEqual(2f, EffectSpace.ToPageDirection(2f, default));

        // The same transform maps pi/2 to (0, 1).
        Assert.AreEqual(MathF.PI / 2f, EffectSpace.ToPageDirection(MathF.PI / 2f, Matrix3x2.CreateScale(0f, 1f)), Epsilon);
    }

    [TestMethod]
    public void ToPageDirection_NonFiniteAngleOrTransform_GivesNaN()
    {
        Assert.IsTrue(float.IsNaN(EffectSpace.ToPageDirection(float.NaN, Matrix3x2.Identity)));
        Assert.IsTrue(float.IsNaN(EffectSpace.ToPageDirection(float.PositiveInfinity, Matrix3x2.Identity)));
        Assert.IsTrue(float.IsNaN(EffectSpace.ToPageDirection(1f, new Matrix3x2(float.NaN, 0f, 0f, 1f, 0f, 0f))));
    }

    [TestMethod]
    public void PageValues_OfAShapeUnderATransform_BuildValidEffects()
    {
        // A shadow of distance 6 at 90 degrees in a shape that is scaled (2, 8) and flipped vertically: length 6 * 4, direction up.
        var transform = Matrix3x2.CreateScale(2f, -8f);
        float distance = EffectSpace.ToPageLength(6f, transform);
        float direction = EffectSpace.ToPageDirection(MathF.PI / 2f, transform);

        Assert.AreEqual(24f, distance, Epsilon);
        Assert.AreEqual(-MathF.PI / 2f, direction, Epsilon);
        Assert.AreEqual(distance, new InnerShadowEffect(new(0f, 0f, 0f, 1f), 0f, distance, direction).Distance);
    }

    private static float Next(Random random)
    {
        return (float)((random.NextDouble() * 4.0) - 2.0);
    }
}
