// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paths;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-024")]
[Requirement("NFR-DLS-003")]
[Requirement("TR-DLS-003")]
public sealed class FlattenerTests
{
    private const int SamplesPerCurve = 1024;

    // ---- Wang's formula -------------------------------------------------------------------------------------------------

    [TestMethod]
    public void CubicSegmentCount_KnownValues()
    {
        // M = |(0,0) - 2(0,10) + (10,10)| = |(10,-10)| = 14.142..., 0.75 * M / 1 = 10.6 -> sqrt = 3.26 -> 4.
        Assert.AreEqual(4, Flattener.CubicSegmentCount(new Vector2(0, 0), new Vector2(0, 10), new Vector2(10, 10), new Vector2(10, 0), 1f));

        // A tolerance of 0.75 * M makes the square root exactly 1, so one segment; a tolerance just below needs two.
        var line = new Vector2[] { new(0, 0), new(0, 0), new(8, 0), new(8, 0) };

        // The second differences are (8,0) and (-8,0), so M = 8 and 0.75 * 8 / 6 = 1 exactly.
        Assert.AreEqual(1, Flattener.CubicSegmentCount(line[0], line[1], line[2], line[3], 6f));
        Assert.AreEqual(2, Flattener.CubicSegmentCount(line[0], line[1], line[2], line[3], 5.99f));
    }

    [TestMethod]
    public void QuadraticSegmentCount_KnownValues()
    {
        // M = |(0,0) - 2(5,10) + (10,0)| = 20; 0.25 * 20 / 0.3125 = 16 exactly -> 4 (not 5).
        Assert.AreEqual(4, Flattener.QuadraticSegmentCount(new Vector2(0, 0), new Vector2(5, 10), new Vector2(10, 0), 0.3125f));
        Assert.AreEqual(5, Flattener.QuadraticSegmentCount(new Vector2(0, 0), new Vector2(5, 10), new Vector2(10, 0), 0.3f));
        Assert.AreEqual(1, Flattener.QuadraticSegmentCount(new Vector2(0, 0), new Vector2(5, 10), new Vector2(10, 0), 5f));
    }

    [TestMethod]
    public void SegmentCounts_MatchWangsFormulaOnSeededRandomCurves()
    {
        var random = new Random(24);
        for (int i = 0; i < 2000; i++)
        {
            Vector2 p0 = RandomPoint(random, 500f);
            Vector2 p1 = RandomPoint(random, 500f);
            Vector2 p2 = RandomPoint(random, 500f);
            Vector2 p3 = RandomPoint(random, 500f);
            float tolerance = (float)Math.Pow(10, -2 + (3 * random.NextDouble()));

            double mq = Math.Sqrt(Math.Pow((double)p0.X - (2.0 * p1.X) + p2.X, 2) + Math.Pow((double)p0.Y - (2.0 * p1.Y) + p2.Y, 2));
            double mc = Math.Max(
                mq,
                Math.Sqrt(Math.Pow((double)p1.X - (2.0 * p2.X) + p3.X, 2) + Math.Pow((double)p1.Y - (2.0 * p2.Y) + p3.Y, 2)));

            Assert.AreEqual(Expected(0.25, mq, tolerance), Flattener.QuadraticSegmentCount(p0, p1, p2, tolerance));
            Assert.AreEqual(Expected(0.75, mc, tolerance), Flattener.CubicSegmentCount(p0, p1, p2, p3, tolerance));
        }
    }

    [TestMethod]
    public void SegmentCounts_GrowWithTheSquareRootOfTheSize()
    {
        int small = Flattener.CubicSegmentCount(new Vector2(0, 0), new Vector2(0, 10), new Vector2(10, 10), new Vector2(10, 0), 0.1f);
        int large = Flattener.CubicSegmentCount(new Vector2(0, 0), new Vector2(0, 40), new Vector2(40, 40), new Vector2(40, 0), 0.1f);

        // Four times the size, twice the segments (up to the rounding of the ceiling).
        Assert.IsTrue(large >= (2 * small) - 1 && large <= (2 * small) + 1, $"{small} -> {large}");
    }

    // ---- Tolerance against the true curve --------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(0.1f)]
    [DataRow(0.01f)]
    [DataRow(1f)]
    public void FlattenCubic_StaysWithinToleranceOfTheCurve(float tolerance)
    {
        var random = new Random(1000 + (int)(tolerance * 100));
        var writer = new ArrayBufferWriter<Vector2>();
        for (int i = 0; i < 400; i++)
        {
            Vector2 p0 = RandomPoint(random, 400f);
            Vector2 p1 = RandomPoint(random, 400f);
            Vector2 p2 = RandomPoint(random, 400f);
            Vector2 p3 = RandomPoint(random, 400f);

            writer.Clear();
            int count = Flattener.FlattenCubic(p0, p1, p2, p3, tolerance, writer);
            Assert.AreEqual(Flattener.CubicSegmentCount(p0, p1, p2, p3, tolerance), count);
            Assert.AreEqual(count, writer.WrittenCount);
            Assert.AreEqual(p3, writer.WrittenSpan[count - 1]);

            double deviation = MaxDeviation(p0, writer.WrittenSpan, t => EvaluateCubic(p0, p1, p2, p3, t));
            Assert.IsTrue(deviation <= tolerance, $"curve {i}: deviation {deviation} exceeds {tolerance} with {count} segments");
        }
    }

    [TestMethod]
    [DataRow(0.1f)]
    [DataRow(0.02f)]
    public void FlattenQuadratic_StaysWithinToleranceOfTheCurve(float tolerance)
    {
        var random = new Random(2000 + (int)(tolerance * 100));
        var writer = new ArrayBufferWriter<Vector2>();
        for (int i = 0; i < 400; i++)
        {
            Vector2 p0 = RandomPoint(random, 400f);
            Vector2 p1 = RandomPoint(random, 400f);
            Vector2 p2 = RandomPoint(random, 400f);

            writer.Clear();
            int count = Flattener.FlattenQuadratic(p0, p1, p2, tolerance, writer);
            Assert.AreEqual(Flattener.QuadraticSegmentCount(p0, p1, p2, tolerance), count);
            Assert.AreEqual(p2, writer.WrittenSpan[count - 1]);

            double deviation = MaxDeviation(p0, writer.WrittenSpan, t => EvaluateQuadratic(p0, p1, p2, t));
            Assert.IsTrue(deviation <= tolerance, $"curve {i}: deviation {deviation} exceeds {tolerance} with {count} segments");
        }
    }

    [TestMethod]
    public void FlattenCubic_BoundIsReasonablyTightOnAParabolaLikeCurve()
    {
        // A symmetric cubic whose second differences are equal in length is the worst case of the formula: the real deviation
        // must be a sizeable fraction of the tolerance, so the formula is not wasting segments by a large factor.
        var p0 = new Vector2(0, 0);
        var p1 = new Vector2(0, 100);
        var p2 = new Vector2(100, 100);
        var p3 = new Vector2(100, 0);
        var writer = new ArrayBufferWriter<Vector2>();
        Flattener.FlattenCubic(p0, p1, p2, p3, 0.1f, writer);

        double deviation = MaxDeviation(p0, writer.WrittenSpan, t => EvaluateCubic(p0, p1, p2, p3, t));

        Assert.IsTrue(deviation > 0.01 && deviation <= 0.1, $"deviation {deviation}");
    }

    // ---- Golden values -------------------------------------------------------------------------------------------------

    [TestMethod]
    public void FlattenCubic_GoldenPointsAreBitExact()
    {
        // x(t) = 10 (3t^2 - 2t^3), y(t) = 30 t (1 - t); at t = 1/4, 1/2, 3/4 every value is a dyadic rational that float holds exactly.
        var writer = new ArrayBufferWriter<Vector2>();
        Flattener.FlattenCubic(new Vector2(0, 0), new Vector2(0, 10), new Vector2(10, 10), new Vector2(10, 0), 1f, writer);

        AssertBits([1.5625f, 5.625f, 5f, 7.5f, 8.4375f, 5.625f, 10f, 0f], writer.WrittenSpan);
    }

    [TestMethod]
    public void FlattenQuadratic_GoldenPointsAreBitExact()
    {
        // x(t) = 10 t, y(t) = 20 t (1 - t).
        var writer = new ArrayBufferWriter<Vector2>();
        Flattener.FlattenQuadratic(new Vector2(0, 0), new Vector2(5, 10), new Vector2(10, 0), 0.3125f, writer);

        AssertBits([2.5f, 3.75f, 5f, 5f, 7.5f, 3.75f, 10f, 0f], writer.WrittenSpan);
    }

    [TestMethod]
    public void Flatten_IsRepeatableBitForBit()
    {
        Path path = Mixed();
        Matrix3x2 matrix = Matrix3x2.CreateRotation(0.3f) * Matrix3x2.CreateScale(1.7f, 0.9f) * Matrix3x2.CreateTranslation(12.3f, -4.5f);
        var first = new ArrayBufferWriter<Vector2>();
        var second = new ArrayBufferWriter<Vector2>();
        Flattener.Flatten(path, matrix, 0.1f, first, new ArrayBufferWriter<FlatSubpath>());
        Flattener.Flatten(path, matrix, 0.1f, second, new ArrayBufferWriter<FlatSubpath>());

        Assert.IsTrue(first.WrittenCount > 10);
        Assert.IsTrue(first.WrittenSpan.SequenceEqual(second.WrittenSpan));
        for (int i = 0; i < first.WrittenCount; i++)
        {
            Assert.AreEqual(BitConverter.SingleToInt32Bits(first.WrittenSpan[i].X), BitConverter.SingleToInt32Bits(second.WrittenSpan[i].X));
            Assert.AreEqual(BitConverter.SingleToInt32Bits(first.WrittenSpan[i].Y), BitConverter.SingleToInt32Bits(second.WrittenSpan[i].Y));
        }
    }

    // ---- Degenerate curves ---------------------------------------------------------------------------------------------

    [TestMethod]
    public void Degenerate_CoincidentPointsGiveOneSegmentToTheEnd()
    {
        var p = new Vector2(3.5f, -2f);
        var writer = new ArrayBufferWriter<Vector2>();

        Assert.AreEqual(1, Flattener.FlattenCubic(p, p, p, p, 0.1f, writer));
        Assert.AreEqual(1, Flattener.FlattenQuadratic(p, p, p, 0.1f, writer));
        Assert.AreEqual(2, writer.WrittenCount);
        Assert.AreEqual(p, writer.WrittenSpan[0]);
        Assert.AreEqual(p, writer.WrittenSpan[1]);
    }

    [TestMethod]
    public void Degenerate_EquallySpacedCollinearControlPointsGiveOneSegment()
    {
        // A straight line traversed at constant speed has zero second differences.
        var writer = new ArrayBufferWriter<Vector2>();

        int cubic = Flattener.FlattenCubic(new Vector2(0, 0), new Vector2(10, 5), new Vector2(20, 10), new Vector2(30, 15), 0.001f, writer);
        int quadratic = Flattener.FlattenQuadratic(new Vector2(0, 0), new Vector2(10, 5), new Vector2(20, 10), 0.001f, writer);

        Assert.AreEqual(1, cubic);
        Assert.AreEqual(1, quadratic);
    }

    [TestMethod]
    public void Degenerate_CollinearButUnevenlySpacedCurveStaysOnTheLine()
    {
        // Control points on a line but with a cusp-like overshoot: the parameterization is not uniform, so Wang's formula asks for
        // several segments; every output point still lies on the line and the tolerance holds.
        var p0 = new Vector2(0, 0);
        var p1 = new Vector2(100, 0);
        var p2 = new Vector2(-50, 0);
        var p3 = new Vector2(30, 0);
        var writer = new ArrayBufferWriter<Vector2>();

        int count = Flattener.FlattenCubic(p0, p1, p2, p3, 0.1f, writer);

        Assert.IsTrue(count > 10);
        foreach (Vector2 point in writer.WrittenSpan)
        {
            Assert.AreEqual(0f, point.Y);
        }

        Assert.IsTrue(MaxDeviation(p0, writer.WrittenSpan, t => EvaluateCubic(p0, p1, p2, p3, t)) <= 0.1);
    }

    [TestMethod]
    public void Degenerate_CurveWithEqualEndsAndLoopingControlPointsIsWithinTolerance()
    {
        // Start equals end (a loop): the chord is zero but the curve is not.
        var p0 = new Vector2(50, 50);
        var p1 = new Vector2(150, 0);
        var p2 = new Vector2(0, 150);
        var p3 = new Vector2(50, 50);
        var writer = new ArrayBufferWriter<Vector2>();

        Flattener.FlattenCubic(p0, p1, p2, p3, 0.1f, writer);

        Assert.IsTrue(MaxDeviation(p0, writer.WrittenSpan, t => EvaluateCubic(p0, p1, p2, p3, t)) <= 0.1);
    }

    // ---- Huge and tiny scales --------------------------------------------------------------------------------------------

    [TestMethod]
    public void HugeCoordinates_AreCappedAndStayFinite()
    {
        var writer = new ArrayBufferWriter<Vector2>();
        var p0 = new Vector2(-1e30f, 1e30f);
        var p1 = new Vector2(1e30f, 1e30f);
        var p2 = new Vector2(-1e30f, -1e30f);
        var p3 = new Vector2(1e30f, -1e30f);

        int count = Flattener.FlattenCubic(p0, p1, p2, p3, 0.1f, writer);

        Assert.AreEqual(Flattener.MaxSegmentsPerCurve, count);
        Assert.AreEqual(Flattener.MaxSegmentsPerCurve, writer.WrittenCount);
        Assert.AreEqual(p3, writer.WrittenSpan[count - 1]);
        foreach (Vector2 point in writer.WrittenSpan)
        {
            Assert.IsTrue(float.IsFinite(point.X) && float.IsFinite(point.Y));
        }
    }

    [TestMethod]
    public void MaximumFloatCoordinates_DoNotOverflowTheSecondDifference()
    {
        var writer = new ArrayBufferWriter<Vector2>();
        float big = float.MaxValue;

        int count = Flattener.FlattenCubic(new Vector2(-big, 0), new Vector2(big, 0), new Vector2(-big, 0), new Vector2(big, 0), 0.1f, writer);

        Assert.AreEqual(Flattener.MaxSegmentsPerCurve, count);
        foreach (Vector2 point in writer.WrittenSpan)
        {
            Assert.IsTrue(float.IsFinite(point.X));
        }
    }

    [TestMethod]
    public void Cap_AppliesToQuadraticsAndSmallTolerances()
    {
        Assert.AreEqual(
            Flattener.MaxSegmentsPerCurve,
            Flattener.QuadraticSegmentCount(new Vector2(0, 0), new Vector2(1e7f, 1e7f), new Vector2(2e7f, 0), 0.1f));
        Assert.AreEqual(
            Flattener.MaxSegmentsPerCurve,
            Flattener.CubicSegmentCount(new Vector2(0, 0), new Vector2(0, 10), new Vector2(10, 10), new Vector2(10, 0), 1e-20f));
    }

    [TestMethod]
    public void JustBelowTheCap_ToleranceStillHolds()
    {
        // About 2000 segments for this curve: below the cap, so the guarantee applies. The float output grid at 40000 is 0.004,
        // which adds up to half a grid step per axis to the measured distance.
        var p0 = new Vector2(0, 0);
        var p1 = new Vector2(0, 40000);
        var p2 = new Vector2(40000, 40000);
        var p3 = new Vector2(40000, 0);
        var writer = new ArrayBufferWriter<Vector2>();

        int count = Flattener.FlattenCubic(p0, p1, p2, p3, 0.01f, writer);

        Assert.IsTrue(count > 1000 && count < Flattener.MaxSegmentsPerCurve, count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.IsTrue(MaxDeviation(p0, writer.WrittenSpan, t => EvaluateCubic(p0, p1, p2, p3, t)) <= 0.01 + 0.004);
    }

    [TestMethod]
    public void NonFiniteControlPoints_GiveASingleSegment()
    {
        Assert.AreEqual(1, Flattener.CubicSegmentCount(new Vector2(0, 0), new Vector2(float.PositiveInfinity, 0), new Vector2(1, 1), new Vector2(2, 2), 0.1f));
        Assert.AreEqual(1, Flattener.QuadraticSegmentCount(new Vector2(0, 0), new Vector2(float.NaN, 0), new Vector2(2, 2), 0.1f));
    }

    // ---- Transform-aware tolerance ---------------------------------------------------------------------------------------

    [TestMethod]
    public void Flatten_WithTransform_MeetsToleranceInTargetSpace()
    {
        var random = new Random(77);
        var points = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();
        for (int i = 0; i < 100; i++)
        {
            Vector2 p0 = RandomPoint(random, 50f);
            Vector2 p1 = RandomPoint(random, 50f);
            Vector2 p2 = RandomPoint(random, 50f);
            Vector2 p3 = RandomPoint(random, 50f);
            var path = new PathBuilder().MoveTo(p0).CubicTo(p1, p2, p3).ToPath();
            var matrix = new Matrix3x2(
                (float)((random.NextDouble() * 6) - 3),
                (float)((random.NextDouble() * 6) - 3),
                (float)((random.NextDouble() * 6) - 3),
                (float)((random.NextDouble() * 6) - 3),
                (float)((random.NextDouble() * 200) - 100),
                (float)((random.NextDouble() * 200) - 100));

            points.Clear();
            subpaths.Clear();
            Flattener.Flatten(path, matrix, 0.1f, points, subpaths);

            Vector2 start = points.WrittenSpan[0];
            double deviation = MaxDeviation(start, points.WrittenSpan[1..], t => Transform(matrix, EvaluateCubic(p0, p1, p2, p3, t)));
            Assert.IsTrue(deviation <= 0.1 + 1e-3, $"curve {i}: deviation {deviation}");
        }
    }

    [TestMethod]
    public void Flatten_WithLargerScale_UsesMoreSegments()
    {
        var path = new PathBuilder().MoveTo(new Vector2(0, 0)).CubicTo(new Vector2(0, 10), new Vector2(10, 10), new Vector2(10, 0)).ToPath();
        var one = new ArrayBufferWriter<Vector2>();
        var ten = new ArrayBufferWriter<Vector2>();

        Flattener.Flatten(path, Matrix3x2.Identity, 0.1f, one, new ArrayBufferWriter<FlatSubpath>());
        Flattener.Flatten(path, Matrix3x2.CreateScale(10f), 0.1f, ten, new ArrayBufferWriter<FlatSubpath>());

        Assert.IsTrue(ten.WrittenCount > 2 * one.WrittenCount, $"{one.WrittenCount} vs {ten.WrittenCount}");
        Assert.AreEqual(new Vector2(100, 0), ten.WrittenSpan[^1]);
    }

    [TestMethod]
    public void UserSpaceTolerance_DividesByTheLargestStretch()
    {
        Assert.AreEqual(0.1f, Flattener.UserSpaceTolerance(Matrix3x2.Identity, 0.1f));
        Assert.AreEqual(0.025f, Flattener.UserSpaceTolerance(Matrix3x2.CreateScale(3f, 4f), 0.1f), 1e-7f);
        Assert.AreEqual(0.05f, Flattener.UserSpaceTolerance(Matrix3x2.CreateRotation(0.7f) * Matrix3x2.CreateScale(2f), 0.1f), 1e-6f);
        Assert.AreEqual(0.1f, Flattener.UserSpaceTolerance(Matrix3x2.CreateTranslation(1000f, 1000f), 0.1f));

        // A shear [[1, 0], [1, 1]] stretches the vector (1, 1)/sqrt(2) by the golden ratio (singular values phi and 1/phi).
        double phi = (1.0 + Math.Sqrt(5.0)) / 2.0;
        Assert.AreEqual(0.1 / phi, Flattener.UserSpaceTolerance(new Matrix3x2(1, 0, 1, 1, 0, 0), 0.1f), 1e-6);

        // Singular and non-finite matrices keep the tolerance.
        Assert.AreEqual(0.1f, Flattener.UserSpaceTolerance(Matrix3x2.CreateScale(0f), 0.1f));
        Assert.AreEqual(0.1f, Flattener.UserSpaceTolerance(new Matrix3x2(float.NaN, 0, 0, 1, 0, 0), 0.1f));
    }

    [TestMethod]
    public void UserSpaceTolerance_FlatteningInUserSpaceThenTransformingMeetsTheTargetTolerance()
    {
        var random = new Random(5);
        var writer = new ArrayBufferWriter<Vector2>();
        for (int i = 0; i < 100; i++)
        {
            Vector2 p0 = RandomPoint(random, 30f);
            Vector2 p1 = RandomPoint(random, 30f);
            Vector2 p2 = RandomPoint(random, 30f);
            Vector2 p3 = RandomPoint(random, 30f);
            Matrix3x2 matrix = Matrix3x2.CreateScale((float)(0.2 + (random.NextDouble() * 5)), (float)(0.2 + (random.NextDouble() * 5)))
                * Matrix3x2.CreateRotation((float)(random.NextDouble() * Math.PI))
                * new Matrix3x2(1f, 0f, (float)((random.NextDouble() * 2) - 1), 1f, 0f, 0f);

            writer.Clear();
            Flattener.FlattenCubic(p0, p1, p2, p3, Flattener.UserSpaceTolerance(matrix, 0.1f), writer);

            // The polyline's deviation in user space, scaled by the largest stretch, bounds the deviation after the transform.
            double deviationInTarget = MaxDeviation(
                Transform(matrix, p0),
                MapAll(matrix, writer.WrittenSpan),
                t => Transform(matrix, EvaluateCubic(p0, p1, p2, p3, t)));
            Assert.IsTrue(deviationInTarget <= 0.1 + 1e-3, $"curve {i}: {deviationInTarget}");
        }
    }

    // ---- Paths ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Flatten_Path_ReportsSubpathsWithClosedFlags()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(0, 0)).LineTo(new Vector2(10, 0)).LineTo(new Vector2(10, 10)).Close()
            .MoveTo(new Vector2(20, 20)).QuadTo(new Vector2(25, 30), new Vector2(30, 20))
            .MoveTo(new Vector2(50, 50)).Close()
            .MoveTo(new Vector2(60, 60)).LineTo(new Vector2(70, 60))
            .ToPath();
        var points = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();

        Flattener.Flatten(path, 5f, points, subpaths);

        int quadSegments = Flattener.QuadraticSegmentCount(new Vector2(20, 20), new Vector2(25, 30), new Vector2(30, 20), 5f);
        Assert.AreEqual(4, subpaths.WrittenCount);
        Assert.AreEqual(new FlatSubpath(0, 3, true), subpaths.WrittenSpan[0]);
        Assert.AreEqual(new FlatSubpath(3, 1 + quadSegments, false), subpaths.WrittenSpan[1]);
        Assert.AreEqual(new FlatSubpath(4 + quadSegments, 1, true), subpaths.WrittenSpan[2]);
        Assert.AreEqual(new FlatSubpath(5 + quadSegments, 2, false), subpaths.WrittenSpan[3]);
        Assert.AreEqual(7 + quadSegments, points.WrittenCount);
        Assert.AreEqual(new Vector2(50, 50), points.WrittenSpan[4 + quadSegments]);
        Assert.AreEqual(new Vector2(30, 20), points.WrittenSpan[3 + quadSegments]);
    }

    [TestMethod]
    public void Flatten_Path_AppendsAfterExistingContentAndCountsFromTheCall()
    {
        var path = new PathBuilder().MoveTo(new Vector2(1, 1)).LineTo(new Vector2(2, 2)).ToPath();
        var points = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();

        Flattener.Flatten(path, 0.1f, points, subpaths);
        Flattener.Flatten(path, 0.1f, points, subpaths);

        Assert.AreEqual(4, points.WrittenCount);
        Assert.AreEqual(new FlatSubpath(0, 2, false), subpaths.WrittenSpan[0]);
        Assert.AreEqual(new FlatSubpath(0, 2, false), subpaths.WrittenSpan[1]);
    }

    [TestMethod]
    public void Flatten_EmptyPath_WritesNothing()
    {
        var points = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();

        Flattener.Flatten(Path.Empty, 0.1f, points, subpaths);

        Assert.AreEqual(0, points.WrittenCount);
        Assert.AreEqual(0, subpaths.WrittenCount);
    }

    [TestMethod]
    public void Flatten_Path_PointsMatchTheCurveFunctions()
    {
        var p0 = new Vector2(3, 4);
        var c1 = new Vector2(30, 80);
        var c2 = new Vector2(90, -20);
        var c3 = new Vector2(120, 40);
        var path = new PathBuilder().MoveTo(p0).CubicTo(c1, c2, c3).ToPath();
        var fromPath = new ArrayBufferWriter<Vector2>();
        var fromCurve = new ArrayBufferWriter<Vector2>();

        Flattener.Flatten(path, 0.1f, fromPath, new ArrayBufferWriter<FlatSubpath>());
        Flattener.FlattenCubic(p0, c1, c2, c3, 0.1f, fromCurve);

        Assert.AreEqual(p0, fromPath.WrittenSpan[0]);
        Assert.IsTrue(fromPath.WrittenSpan[1..].SequenceEqual(fromCurve.WrittenSpan));
    }

    // ---- Validation ----------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(0f)]
    [DataRow(-0.1f)]
    [DataRow(float.NaN)]
    [DataRow(float.PositiveInfinity)]
    public void InvalidTolerance_Throws(float tolerance)
    {
        var writer = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();
        var p = new Vector2(1, 1);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Flattener.CubicSegmentCount(p, p, p, p, tolerance));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Flattener.QuadraticSegmentCount(p, p, p, tolerance));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Flattener.FlattenCubic(p, p, p, p, tolerance, writer));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Flattener.FlattenQuadratic(p, p, p, tolerance, writer));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Flattener.Flatten(Path.Empty, tolerance, writer, subpaths));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Flattener.UserSpaceTolerance(Matrix3x2.Identity, tolerance));
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        var writer = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();
        var p = new Vector2(1, 1);

        Assert.ThrowsExactly<ArgumentNullException>(() => Flattener.FlattenCubic(p, p, p, p, 0.1f, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => Flattener.FlattenQuadratic(p, p, p, 0.1f, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => Flattener.Flatten(null!, 0.1f, writer, subpaths));
        Assert.ThrowsExactly<ArgumentNullException>(() => Flattener.Flatten(Path.Empty, 0.1f, null!, subpaths));
        Assert.ThrowsExactly<ArgumentNullException>(() => Flattener.Flatten(Path.Empty, 0.1f, writer, null!));
    }

    // ---- Allocation ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Flatten_WithSuppliedBuffers_AllocatesNothingAfterWarmUp()
    {
        Path path = Mixed();
        Matrix3x2 matrix = Matrix3x2.CreateRotation(0.4f) * Matrix3x2.CreateScale(2f);
        var points = new ArrayBufferWriter<Vector2>(4096);
        var subpaths = new ArrayBufferWriter<FlatSubpath>(16);

        for (int i = 0; i < 3; i++)
        {
            points.ResetWrittenCount();
            subpaths.ResetWrittenCount();
            Flattener.Flatten(path, matrix, 0.1f, points, subpaths);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            points.ResetWrittenCount();
            subpaths.ResetWrittenCount();
            Flattener.Flatten(path, matrix, 0.1f, points, subpaths);
            points.ResetWrittenCount();
            Flattener.FlattenCubic(new Vector2(0, 0), new Vector2(0, 10), new Vector2(10, 10), new Vector2(10, 0), 0.1f, points);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);
    }

    // ---- Helpers -------------------------------------------------------------------------------------------------------

    private static int Expected(double factor, double m, float tolerance)
    {
        double n = Math.Ceiling(Math.Sqrt(factor * m / tolerance));
        return n < 1 ? 1 : (int)Math.Min(n, Flattener.MaxSegmentsPerCurve);
    }

    private static Vector2 RandomPoint(Random random, float range)
    {
        return new Vector2(
            (float)(((random.NextDouble() * 2) - 1) * range),
            (float)(((random.NextDouble() * 2) - 1) * range));
    }

    private static Path Mixed()
    {
        return new PathBuilder()
            .MoveTo(new Vector2(0, 0))
            .LineTo(new Vector2(50, 0))
            .CubicTo(new Vector2(80, 0), new Vector2(100, 30), new Vector2(100, 60))
            .QuadTo(new Vector2(100, 100), new Vector2(60, 100))
            .Close()
            .MoveTo(new Vector2(200, 200))
            .CubicTo(new Vector2(300, 100), new Vector2(100, 300), new Vector2(260, 260))
            .ToPath();
    }

    private static void AssertBits(float[] expected, ReadOnlySpan<Vector2> actual)
    {
        Assert.AreEqual(expected.Length / 2, actual.Length);
        for (int i = 0; i < actual.Length; i++)
        {
            Assert.AreEqual(BitConverter.SingleToInt32Bits(expected[2 * i]), BitConverter.SingleToInt32Bits(actual[i].X), $"x of point {i}");
            Assert.AreEqual(BitConverter.SingleToInt32Bits(expected[(2 * i) + 1]), BitConverter.SingleToInt32Bits(actual[i].Y), $"y of point {i}");
        }
    }

    private static Vector2 EvaluateQuadratic(Vector2 p0, Vector2 p1, Vector2 p2, double t)
    {
        double mt = 1.0 - t;
        double x = (mt * mt * p0.X) + (2 * mt * t * p1.X) + (t * t * p2.X);
        double y = (mt * mt * p0.Y) + (2 * mt * t * p1.Y) + (t * t * p2.Y);
        return new Vector2((float)x, (float)y);
    }

    private static Vector2 EvaluateCubic(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, double t)
    {
        double mt = 1.0 - t;
        double a = mt * mt * mt;
        double b = 3 * mt * mt * t;
        double c = 3 * mt * t * t;
        double d = t * t * t;
        return new Vector2((float)((a * p0.X) + (b * p1.X) + (c * p2.X) + (d * p3.X)), (float)((a * p0.Y) + (b * p1.Y) + (c * p2.Y) + (d * p3.Y)));
    }

    private static Vector2 Transform(Matrix3x2 m, Vector2 p)
    {
        return Vector2.Transform(p, m);
    }

    private static Vector2[] MapAll(Matrix3x2 m, ReadOnlySpan<Vector2> points)
    {
        var result = new Vector2[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            result[i] = Transform(m, points[i]);
        }

        return result;
    }

    // The largest distance from the sampled curve points to the polyline start -> points[0] -> points[1] -> ...
    private static double MaxDeviation(Vector2 start, ReadOnlySpan<Vector2> points, Func<double, Vector2> curve)
    {
        double worst = 0;
        for (int i = 0; i <= SamplesPerCurve; i++)
        {
            Vector2 sample = curve(i / (double)SamplesPerCurve);
            double best = double.MaxValue;
            Vector2 previous = start;
            foreach (Vector2 next in points)
            {
                best = Math.Min(best, DistanceToSegment(sample, previous, next));
                previous = next;
            }

            worst = Math.Max(worst, best);
        }

        return worst;
    }

    private static double DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        double abx = (double)b.X - a.X;
        double aby = (double)b.Y - a.Y;
        double apx = (double)p.X - a.X;
        double apy = (double)p.Y - a.Y;
        double lengthSquared = (abx * abx) + (aby * aby);
        double t = lengthSquared == 0 ? 0 : Math.Clamp(((apx * abx) + (apy * aby)) / lengthSquared, 0, 1);
        double dx = apx - (t * abx);
        double dy = apy - (t * aby);
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}
