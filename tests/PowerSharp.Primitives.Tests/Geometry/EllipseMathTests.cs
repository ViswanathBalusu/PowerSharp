// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Geometry;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-095")]
public sealed class EllipseMathTests
{
    private const double Tight = 1e-14;

    private static void AssertPoint(float expectedX, float expectedY, PointF actual)
    {
        // Bits, so that a negative zero where a positive zero is expected is reported.
        Assert.AreEqual(BitConverter.SingleToInt32Bits(expectedX), BitConverter.SingleToInt32Bits(actual.X), $"X: expected {expectedX}, actual {actual.X}");
        Assert.AreEqual(BitConverter.SingleToInt32Bits(expectedY), BitConverter.SingleToInt32Bits(actual.Y), $"Y: expected {expectedY}, actual {actual.Y}");
    }

    [TestMethod]
    public void ParametricFromPolar_QuadrantBoundaries_StayOnTheBoundaries()
    {
        double rx = 6.0;
        double ry = 2.0;

        Assert.AreEqual(0.0, EllipseMath.ParametricFromPolar(rx, ry, 0.0));
        Assert.AreEqual(Math.PI / 2.0, EllipseMath.ParametricFromPolar(rx, ry, Math.PI / 2.0), Tight);
        Assert.AreEqual(Math.PI, EllipseMath.ParametricFromPolar(rx, ry, Math.PI), Tight);
        Assert.AreEqual(3.0 * Math.PI / 2.0, EllipseMath.ParametricFromPolar(rx, ry, 3.0 * Math.PI / 2.0), Tight);
        Assert.AreEqual(2.0 * Math.PI, EllipseMath.ParametricFromPolar(rx, ry, 2.0 * Math.PI), Tight);
        Assert.AreEqual(-Math.PI / 2.0, EllipseMath.ParametricFromPolar(rx, ry, -Math.PI / 2.0), Tight);
        Assert.AreEqual(-Math.PI, EllipseMath.ParametricFromPolar(rx, ry, -Math.PI), Tight);
    }

    [TestMethod]
    public void PolarFromParametric_QuadrantBoundaries_StayOnTheBoundaries()
    {
        double rx = 6.0;
        double ry = 2.0;

        Assert.AreEqual(0.0, EllipseMath.PolarFromParametric(rx, ry, 0.0));
        Assert.AreEqual(Math.PI / 2.0, EllipseMath.PolarFromParametric(rx, ry, Math.PI / 2.0), Tight);
        Assert.AreEqual(Math.PI, EllipseMath.PolarFromParametric(rx, ry, Math.PI), Tight);
        Assert.AreEqual(3.0 * Math.PI / 2.0, EllipseMath.PolarFromParametric(rx, ry, 3.0 * Math.PI / 2.0), Tight);
        Assert.AreEqual(-Math.PI / 2.0, EllipseMath.PolarFromParametric(rx, ry, -Math.PI / 2.0), Tight);
    }

    [TestMethod]
    public void ParametricFromPolar_EveryQuadrant_FollowsTheTangentRelationAndStaysInTheQuadrant()
    {
        // tan t = (rx / ry) tan theta. With rx = 4 and ry = 2 the factor is 2.
        double principal = Math.Atan(2.0);

        Assert.AreEqual(principal, EllipseMath.ParametricFromPolar(4.0, 2.0, Math.PI / 4.0), Tight);
        Assert.AreEqual(Math.PI - principal, EllipseMath.ParametricFromPolar(4.0, 2.0, 3.0 * Math.PI / 4.0), Tight);
        Assert.AreEqual(Math.PI + principal, EllipseMath.ParametricFromPolar(4.0, 2.0, 5.0 * Math.PI / 4.0), Tight);
        Assert.AreEqual((2.0 * Math.PI) - principal, EllipseMath.ParametricFromPolar(4.0, 2.0, 7.0 * Math.PI / 4.0), Tight);
        Assert.AreEqual(-principal, EllipseMath.ParametricFromPolar(4.0, 2.0, -Math.PI / 4.0), Tight);
        Assert.AreEqual(-(Math.PI - principal), EllipseMath.ParametricFromPolar(4.0, 2.0, -3.0 * Math.PI / 4.0), Tight);
    }

    [TestMethod]
    public void PolarFromParametric_EveryQuadrant_FollowsTheTangentRelation()
    {
        // tan theta = (ry / rx) tan t. With rx = 4 and ry = 2 the factor is 1/2.
        double principal = Math.Atan(0.5);

        Assert.AreEqual(principal, EllipseMath.PolarFromParametric(4.0, 2.0, Math.PI / 4.0), Tight);
        Assert.AreEqual(Math.PI - principal, EllipseMath.PolarFromParametric(4.0, 2.0, 3.0 * Math.PI / 4.0), Tight);
        Assert.AreEqual(Math.PI + principal, EllipseMath.PolarFromParametric(4.0, 2.0, 5.0 * Math.PI / 4.0), Tight);
        Assert.AreEqual((2.0 * Math.PI) - principal, EllipseMath.PolarFromParametric(4.0, 2.0, 7.0 * Math.PI / 4.0), Tight);
    }

    [TestMethod]
    public void ParametricFromPolar_WideEllipse_PullsTheParametricAngleTowardTheMajorAxisEnds()
    {
        // For a wide ellipse a polar angle of 45 degrees corresponds to a larger parametric angle, and a tall one to a smaller one.
        Assert.IsTrue(EllipseMath.ParametricFromPolar(4.0, 2.0, Math.PI / 4.0) > Math.PI / 4.0);
        Assert.IsTrue(EllipseMath.ParametricFromPolar(2.0, 4.0, Math.PI / 4.0) < Math.PI / 4.0);
    }

    [TestMethod]
    public void Conversions_Circle_ReturnTheAngleUnchanged()
    {
        foreach (double angle in new[] { 0.0, 0.3, Math.PI / 2.0, Math.PI, -2.0, 3.0 * Math.PI, -7.5, 100.25 })
        {
            Assert.AreEqual(angle, EllipseMath.ParametricFromPolar(5.0, 5.0, angle), $"parametric {angle}");
            Assert.AreEqual(angle, EllipseMath.PolarFromParametric(5.0, 5.0, angle), $"polar {angle}");
        }

        Assert.AreEqual(1.25, EllipseMath.ParametricFromPolar(-5.0, 5.0, 1.25), "the sign of a radius is ignored");
    }

    [TestMethod]
    public void Conversions_KeepTheTurnOfTheInput()
    {
        double wide = EllipseMath.ParametricFromPolar(4.0, 2.0, (3.0 * Math.PI) + 0.5);
        double expected = (3.0 * Math.PI) + Math.Atan2(4.0 * Math.Sin(0.5), 2.0 * Math.Cos(0.5));

        Assert.AreEqual(expected, wide, 1e-12);
        Assert.IsTrue(Math.Abs(wide - ((3.0 * Math.PI) + 0.5)) < Math.PI / 2.0);

        double negative = EllipseMath.ParametricFromPolar(4.0, 2.0, (-5.0 * Math.PI) - 0.5);
        Assert.IsTrue(Math.Abs(negative - ((-5.0 * Math.PI) - 0.5)) < Math.PI / 2.0);
    }

    [TestMethod]
    public void Conversions_AreInverseToEachOther_ForRandomAnglesAndRadii()
    {
        var random = new Random(95_001);
        for (int i = 0; i < 5000; i++)
        {
            // The conversion amplifies rounding by up to the ratio of the radii, which is kept below 100 here.
            double rx = 1.0 + (random.NextDouble() * 99.0);
            double ry = 1.0 + (random.NextDouble() * 99.0);
            double polar = (random.NextDouble() * 40.0) - 20.0;

            double parametric = EllipseMath.ParametricFromPolar(rx, ry, polar);
            double back = EllipseMath.PolarFromParametric(rx, ry, parametric);

            Assert.AreEqual(polar, back, 1e-12, $"iteration {i}: rx={rx}, ry={ry}, polar={polar}");
            Assert.IsTrue(Math.Abs(parametric - polar) < Math.PI / 2.0, $"iteration {i}: the angles are in the same quadrant");
        }
    }

    [TestMethod]
    public void Conversions_SwappingTheRadii_SwapsTheDirections()
    {
        var random = new Random(123);
        for (int i = 0; i < 200; i++)
        {
            double rx = 0.5 + (random.NextDouble() * 10.0);
            double ry = 0.5 + (random.NextDouble() * 10.0);
            double angle = (random.NextDouble() * 12.0) - 6.0;

            Assert.AreEqual(EllipseMath.ParametricFromPolar(rx, ry, angle), EllipseMath.PolarFromParametric(ry, rx, angle));
        }
    }

    [TestMethod]
    public void ParametricFromPolar_MatchesTheDefinitionOfTheDirectionOfThePoint()
    {
        var random = new Random(88);
        for (int i = 0; i < 500; i++)
        {
            double rx = 1.0 + (random.NextDouble() * 20.0);
            double ry = 1.0 + (random.NextDouble() * 20.0);
            double polar = (random.NextDouble() * 6.0) - 3.0;

            double t = EllipseMath.ParametricFromPolar(rx, ry, polar);

            // The point at parametric angle t, seen from the center, lies in the direction of the polar angle.
            double direction = Math.Atan2(ry * Math.Sin(t), rx * Math.Cos(t));
            Assert.AreEqual(polar, direction, 1e-12, $"iteration {i}");
        }
    }

    [TestMethod]
    public void Conversions_ZeroRadii_ReturnTheAngleUnchanged()
    {
        Assert.AreEqual(1.5, EllipseMath.ParametricFromPolar(0.0, 0.0, 1.5));
        Assert.AreEqual(-4.0, EllipseMath.PolarFromParametric(0.0, 0.0, -4.0));
    }

    [TestMethod]
    public void Conversions_OneZeroRadius_CollapseToTheAxisOfTheSegment()
    {
        // Radius x zero: a vertical segment; parametric angles are 0 or pi.
        Assert.AreEqual(0.0, EllipseMath.ParametricFromPolar(0.0, 3.0, 0.5));
        Assert.AreEqual(Math.PI, EllipseMath.ParametricFromPolar(0.0, 3.0, 2.5), Tight);

        // Radius y zero: a horizontal segment; parametric angles are +-pi/2.
        Assert.AreEqual(Math.PI / 2.0, EllipseMath.ParametricFromPolar(3.0, 0.0, 0.5), Tight);
        Assert.AreEqual(-Math.PI / 2.0, EllipseMath.ParametricFromPolar(3.0, 0.0, -0.5), Tight);

        // The polar angle of a point of the horizontal segment (radius y zero) is 0 on its right half and pi on its left half.
        Assert.AreEqual(0.0, EllipseMath.PolarFromParametric(3.0, 0.0, 0.5));
        Assert.AreEqual(Math.PI, EllipseMath.PolarFromParametric(3.0, 0.0, 2.5), Tight);
    }

    [TestMethod]
    public void Conversions_NonFiniteInput_GiveNaN()
    {
        Assert.IsTrue(double.IsNaN(EllipseMath.ParametricFromPolar(double.NaN, 2.0, 1.0)));
        Assert.IsTrue(double.IsNaN(EllipseMath.ParametricFromPolar(2.0, double.PositiveInfinity, 1.0)));
        Assert.IsTrue(double.IsNaN(EllipseMath.ParametricFromPolar(2.0, 3.0, double.NaN)));
        Assert.IsTrue(double.IsNaN(EllipseMath.PolarFromParametric(2.0, 3.0, double.PositiveInfinity)));
    }

    [TestMethod]
    public void Conversions_NegativeRadii_BehaveLikeTheirAbsoluteValues()
    {
        Assert.AreEqual(EllipseMath.ParametricFromPolar(4.0, 2.0, 1.0), EllipseMath.ParametricFromPolar(-4.0, -2.0, 1.0));
        Assert.AreEqual(EllipseMath.PolarFromParametric(4.0, 2.0, 1.0), EllipseMath.PolarFromParametric(4.0, -2.0, 1.0));
    }

    [TestMethod]
    public void PointAt_AngleOverload_HasExactQuarterTurnPoints()
    {
        AssertPoint(10f, 0f, EllipseMath.PointAt(10f, 4f, Angle.Zero));
        AssertPoint(0f, 4f, EllipseMath.PointAt(10f, 4f, Angle.FromDegrees(90)));
        AssertPoint(-10f, 0f, EllipseMath.PointAt(10f, 4f, Angle.FromDegrees(180)));
        AssertPoint(0f, -4f, EllipseMath.PointAt(10f, 4f, Angle.FromDegrees(270)));
        AssertPoint(10f, 0f, EllipseMath.PointAt(10f, 4f, Angle.FromDegrees(360)));
        AssertPoint(0f, -4f, EllipseMath.PointAt(10f, 4f, Angle.FromDegrees(-90)));
    }

    [TestMethod]
    public void PointAt_DoubleOverload_EvaluatesRadiusTimesCosineAndSine()
    {
        AssertPoint(10f, 0f, EllipseMath.PointAt(10f, 4f, 0.0));

        PointF quarter = EllipseMath.PointAt(10f, 4f, Math.PI / 2.0);
        Assert.AreEqual(0f, quarter.X, 1e-6f);
        Assert.AreEqual(4f, quarter.Y);

        PointF diagonal = EllipseMath.PointAt(10f, 4f, Math.PI / 4.0);
        Assert.AreEqual(10.0 * Math.Sqrt(0.5), diagonal.X, 1e-6);
        Assert.AreEqual(4.0 * Math.Sqrt(0.5), diagonal.Y, 1e-6);
    }

    [TestMethod]
    public void PointAt_EveryQuadrant_HasTheSignsOfClockwiseAnglesInYDownSpace()
    {
        PointF first = EllipseMath.PointAt(5f, 3f, Angle.FromDegrees(45));
        PointF second = EllipseMath.PointAt(5f, 3f, Angle.FromDegrees(135));
        PointF third = EllipseMath.PointAt(5f, 3f, Angle.FromDegrees(225));
        PointF fourth = EllipseMath.PointAt(5f, 3f, Angle.FromDegrees(315));

        Assert.IsTrue(first.X > 0f && first.Y > 0f, "below and right");
        Assert.IsTrue(second.X < 0f && second.Y > 0f, "below and left");
        Assert.IsTrue(third.X < 0f && third.Y < 0f, "above and left");
        Assert.IsTrue(fourth.X > 0f && fourth.Y < 0f, "above and right");
    }

    [TestMethod]
    public void PointAt_Points_LieOnTheEllipseAndInTheDirectionOfThePolarAngle()
    {
        var random = new Random(4_242);
        for (int i = 0; i < 500; i++)
        {
            float rx = 1f + (float)(random.NextDouble() * 50.0);
            float ry = 1f + (float)(random.NextDouble() * 50.0);
            double t = (random.NextDouble() * 12.0) - 6.0;

            PointF point = EllipseMath.PointAt(rx, ry, t);

            double equation = (((double)point.X * point.X) / ((double)rx * rx)) + (((double)point.Y * point.Y) / ((double)ry * ry));
            Assert.AreEqual(1.0, equation, 1e-5, $"iteration {i}");

            double polar = EllipseMath.PolarFromParametric(rx, ry, t);
            Assert.AreEqual(Math.Atan2(point.Y, point.X), Math.Atan2(Math.Sin(polar), Math.Cos(polar)), 1e-5, $"iteration {i}");
        }
    }

    [TestMethod]
    public void PointAt_DegenerateRadii_CollapseTheCoordinate()
    {
        AssertPoint(0f, 0f, EllipseMath.PointAt(0f, 0f, 1.0));
        AssertPoint(0f, 3f, EllipseMath.PointAt(0f, 3f, Angle.FromDegrees(90)));
        AssertPoint(7f, 0f, EllipseMath.PointAt(7f, 0f, Angle.Zero));
    }

    [TestMethod]
    public void PointAt_NonFiniteAngle_GivesNaNComponents()
    {
        PointF point = EllipseMath.PointAt(1f, 1f, double.NaN);

        Assert.IsTrue(float.IsNaN(point.X));
        Assert.IsTrue(float.IsNaN(point.Y));
    }

    [TestMethod]
    public void PointAt_ParametricAngleOfAPolarAngle_PutsThePointOnTheRay()
    {
        // The point of the ellipse in the direction of polar angle 30 degrees: its direction from the center is 30 degrees.
        double polar = Math.PI / 6.0;
        double t = EllipseMath.ParametricFromPolar(8.0, 3.0, polar);

        PointF point = EllipseMath.PointAt(8f, 3f, t);

        Assert.AreEqual(polar, Math.Atan2(point.Y, point.X), 1e-6);
    }
}
