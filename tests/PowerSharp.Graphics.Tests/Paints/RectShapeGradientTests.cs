// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paints.Evaluation;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paints;

// The expected values are written independently of the evaluator. Rect gradients: t is the smallest s for which the point lies
// in the rectangle that is s of the way from the focus rectangle to the bounds, found by bisection (the evaluator uses a
// per-axis ratio). Shape gradients: a brute-force distance to a polygon written with the cross-product form for the interior of
// an edge (the evaluator clamps a projection parameter), the closed forms of a circle and a square, and the radial gradient of
// the same circle. The grayscale ramp black to white makes the red component of the result equal to t.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-035")]
[Requirement("TR-DLS-005")]
public sealed class RectShapeGradientTests
{
    private const float Tolerance = 1e-6f;
    private const double Kappa = 0.55228474983079339840;

    private static readonly GradientStops s_blackToWhite = GradientStops.Create(
        [new GradientStop(0f, new ColorF(0f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(1f, 1f, 1f, 1f))]);

    // ---- Rect gradient ----

    [TestMethod]
    public void Rect_IsZeroInFocusOneOnBoundsAndBeyond()
    {
        var focus = new RectangleF(40f, 40f, 20f, 20f);
        var bounds = new RectangleF(0f, 0f, 100f, 100f);
        RectGradientPaint paint = Rect(focus, bounds);

        AssertT(0.0, paint, 50f, 50f);
        AssertT(0.0, paint, 40f, 40f);
        AssertT(0.0, paint, 60f, 60f);
        AssertT(0.0, paint, 40f, 55f);
        AssertT(1.0, paint, 0f, 50f);
        AssertT(1.0, paint, 100f, 50f);
        AssertT(1.0, paint, 50f, 0f);
        AssertT(1.0, paint, 50f, 100f);
        AssertT(1.0, paint, 0f, 0f);
        AssertT(1.0, paint, 100f, 100f);
        AssertT(1.0, paint, -500f, 50f);
        AssertT(1.0, paint, 50f, 1e9f);
    }

    [TestMethod]
    public void Rect_HasAnalyticMidpointsOnEachSide()
    {
        // Focus (10, 10)-(20, 20) in bounds (0, 0)-(100, 50): room 10 left, 80 right, 10 above, 30 below.
        RectGradientPaint paint = Rect(new RectangleF(10f, 10f, 10f, 10f), new RectangleF(0f, 0f, 100f, 50f));

        AssertT(0.5, paint, 60f, 15f);
        AssertT(0.5, paint, 5f, 15f);
        AssertT(0.5, paint, 15f, 5f);
        AssertT(0.5, paint, 15f, 35f);
        AssertT(0.25, paint, 40f, 15f);
        AssertT(5.0 / 30.0, paint, 15f, 25f);

        // The larger axis ratio wins: x gives 0.5 and y gives 5/30.
        AssertT(0.5, paint, 60f, 25f);

        // Past the focus corner on both axes: max(5 / 80, 10 / 30).
        AssertT(1.0 / 3.0, paint, 25f, 30f);
    }

    [TestMethod]
    public void Rect_MatchesTheScaledRectangleDefinition()
    {
        var focus = new RectangleF(30f, 20f, 40f, 10f);
        var bounds = new RectangleF(-10f, -20f, 150f, 120f);
        RectGradientPaint paint = Rect(focus, bounds);
        for (int i = 0; i <= 40; i++)
        {
            for (int j = 0; j <= 40; j++)
            {
                double x = -20.0 + (i * 4.0);
                double y = -30.0 + (j * 3.5);
                double expected = ScaledRectangleT(focus, bounds, x, y);
                double evaluated = RectGradient.T(focus, bounds, x, y);
                Assert.AreEqual(expected, evaluated, 1e-9, $"at ({x}, {y})");
                Assert.AreEqual((float)evaluated, PaintEvaluator.Evaluate(paint, new PointF((float)x, (float)y)).R, Tolerance);
            }
        }
    }

    [TestMethod]
    public void Rect_ZeroSizeFocusIsAMaxNormGradientFromThePoint()
    {
        RectGradientPaint paint = Rect(new RectangleF(50f, 50f, 0f, 0f), new RectangleF(0f, 0f, 100f, 100f));

        AssertT(0.0, paint, 50f, 50f);
        AssertT(0.5, paint, 75f, 50f);
        AssertT(0.5, paint, 75f, 75f);
        AssertT(0.5, paint, 25f, 75f);
        AssertT(0.8, paint, 10f, 30f);
        AssertT(1.0, paint, 0f, 50f);
    }

    [TestMethod]
    public void Rect_FocusEqualToBoundsIsZeroInsideAndOneOutside()
    {
        var area = new RectangleF(0f, 0f, 10f, 10f);
        RectGradientPaint paint = Rect(area, area);

        AssertT(0.0, paint, 5f, 5f);
        AssertT(0.0, paint, 10f, 10f);
        AssertT(1.0, paint, 10.001f, 5f);
        AssertT(1.0, paint, 5f, -0.001f);
    }

    [TestMethod]
    public void Rect_FocusPastTheBoundsHasNoRoomOnThatSide()
    {
        // The focus rectangle reaches 5 beyond the right edge of the bounds and 2 beyond the left edge.
        RectGradientPaint paint = Rect(new RectangleF(-2f, 40f, 107f, 20f), new RectangleF(0f, 0f, 100f, 100f));

        AssertT(0.0, paint, 50f, 50f);
        AssertT(0.0, paint, 104f, 50f);
        AssertT(1.0, paint, -2.5f, 50f);
        AssertT(1.0, paint, 105.5f, 50f);
        AssertT(0.5, paint, 50f, 20f);
        AssertT(1.0, paint, -3f, 20f);
    }

    [TestMethod]
    public void Rect_AppliesTheInversePaintTransform()
    {
        var focus = new RectangleF(40f, 40f, 20f, 20f);
        var bounds = new RectangleF(0f, 0f, 100f, 100f);
        Matrix3x2 transform = Matrix3x2.CreateScale(2f, 3f) * Matrix3x2.CreateTranslation(10f, 20f);
        RectGradientPaint paint = Rect(focus, bounds, transform);

        // Paint space (20, 50) lies 20 left of the focus: t = 20 / 40 = 0.5. Its page position is (50, 170).
        Assert.AreEqual(0.5f, PaintEvaluator.Evaluate(paint, new PointF(50f, 170f)).R, Tolerance);
        Assert.AreEqual(0f, PaintEvaluator.Evaluate(paint, new PointF(10f + 100f, 20f + 150f)).R, Tolerance);
        Assert.AreEqual(1f, PaintEvaluator.Evaluate(paint, new PointF(10f, 20f)).R, Tolerance);
    }

    [TestMethod]
    public void Rect_SingularTransformAndNonFinitePointsAreTransparent()
    {
        var focus = new RectangleF(40f, 40f, 20f, 20f);
        var bounds = new RectangleF(0f, 0f, 100f, 100f);
        RectGradientPaint singular = Rect(focus, bounds, new Matrix3x2(1f, 2f, 2f, 4f, 0f, 0f));
        RectGradientPaint plain = Rect(focus, bounds);

        Assert.AreEqual(default, PaintEvaluator.Evaluate(singular, new PointF(50f, 50f)));
        Assert.AreEqual(default, PaintEvaluator.Evaluate(plain, new PointF(float.NaN, 50f)));
        Assert.AreEqual(default, PaintEvaluator.Evaluate(plain, new PointF(50f, float.PositiveInfinity)));
        Assert.IsTrue(double.IsNaN(RectGradient.T(focus, bounds, double.NaN, 1.0)));
    }

    [TestMethod]
    public void Rect_UsesTheRecordedColorSpaceAndStops()
    {
        var stops = GradientStops.Create(
            [new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)), new GradientStop(0.5f, new ColorF(0f, 1f, 0f, 1f)), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))]);
        var paint = new RectGradientPaint(new RectangleF(40f, 40f, 20f, 20f), new RectangleF(0f, 0f, 100f, 100f), stops);

        ColorF atFocus = PaintEvaluator.Evaluate(paint, new PointF(50f, 50f));
        ColorF half = PaintEvaluator.Evaluate(paint, new PointF(20f, 50f));
        ColorF quarter = PaintEvaluator.Evaluate(paint, new PointF(30f, 50f));

        Assert.AreEqual(new ColorF(1f, 0f, 0f, 1f), atFocus);
        Assert.AreEqual(new ColorF(0f, 1f, 0f, 1f), half);
        Assert.AreEqual(0.5f, quarter.R, Tolerance);
        Assert.AreEqual(0.5f, quarter.G, Tolerance);
    }

    // ---- Shape gradient: exact distances ----

    [TestMethod]
    public void Shape_SquareHasAnalyticValues()
    {
        Path square = Polygon(new Vector2(0f, 0f), new Vector2(100f, 0f), new Vector2(100f, 100f), new Vector2(0f, 100f));
        var focus = new RectangleF(40f, 40f, 20f, 20f);
        var shape = new ShapeGradient(square, focus);

        Assert.AreEqual(0.0, shape.T(50.0, 50.0));
        Assert.AreEqual(0.0, shape.T(40.0, 55.0));

        // 20 left of the focus and 20 from the left edge: t = 20 / 40.
        Assert.AreEqual(0.5, shape.T(20.0, 50.0), 1e-12);

        // 10 left of the focus and 30 from the left edge: t = 10 / 40.
        Assert.AreEqual(0.25, shape.T(30.0, 50.0), 1e-12);
        Assert.AreEqual(0.75, shape.T(10.0, 50.0), 1e-12);
        Assert.AreEqual(1.0, shape.T(0.0, 50.0), 1e-12);
        Assert.AreEqual(1.0, shape.T(100.0, 30.0), 1e-12);
        Assert.AreEqual(1.0, shape.T(0.0, 0.0), 1e-12);

        // Diagonal from the focus corner (60, 60): d_focus = 10 sqrt 2 at (70, 70), d_boundary = 30.
        double diagonal = 10.0 * Math.Sqrt(2.0);
        Assert.AreEqual(diagonal / (diagonal + 30.0), shape.T(70.0, 70.0), 1e-12);
        Assert.AreEqual(30.0, shape.DistanceToBoundary(70.0, 70.0), 1e-12);
        Assert.AreEqual(diagonal, shape.DistanceToFocus(70.0, 70.0), 1e-12);
    }

    [TestMethod]
    public void Shape_IsZeroInTheFocusEvenOutsideTheShapeAndOnTheBoundary()
    {
        Path square = Polygon(new Vector2(0f, 0f), new Vector2(10f, 0f), new Vector2(10f, 10f), new Vector2(0f, 10f));

        // A focus rectangle that reaches across the boundary: t is 0 there, also exactly on the boundary (0 / 0 is defined as 0).
        var shape = new ShapeGradient(square, new RectangleF(8f, 4f, 10f, 2f));

        Assert.AreEqual(0.0, shape.T(10.0, 5.0));
        Assert.AreEqual(0.0, shape.T(15.0, 5.0));
        Assert.AreEqual(1.0, shape.T(0.0, 5.0), 1e-12);
    }

    [TestMethod]
    public void Shape_ClosesOpenSubpathsLikeAFill()
    {
        // An open polyline along three sides of a square: the missing fourth side counts as boundary.
        var path = new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(10f, 0f)).LineTo(new Vector2(10f, 10f)).LineTo(new Vector2(0f, 10f)).ToPath();
        var shape = new ShapeGradient(path, new RectangleF(5f, 5f, 0f, 0f));

        Assert.AreEqual(1.0, shape.DistanceToBoundary(0.5, 5.0) * 2.0, 1e-12);
        Assert.AreEqual(0.4, shape.T(3.0, 5.0), 1e-12);
    }

    [TestMethod]
    public void Shape_EmptyBoundaryGivesZeroEverywhere()
    {
        var shape = new ShapeGradient(Path.Empty, new RectangleF(0f, 0f, 1f, 1f));
        var singlePoints = new PathBuilder().MoveTo(new Vector2(3f, 3f)).Close().ToPath();
        var onlyPoints = new ShapeGradient(singlePoints, new RectangleF(0f, 0f, 1f, 1f));

        Assert.AreEqual(0.0, shape.T(50.0, 50.0));
        Assert.AreEqual(0.0, onlyPoints.T(50.0, 50.0));
        Assert.IsTrue(double.IsPositiveInfinity(shape.DistanceToBoundary(1.0, 1.0)));
    }

    [TestMethod]
    public void Shape_MatchesBruteForceOnAConcavePolygon()
    {
        Vector2[] polygon =
        [
            new Vector2(0f, 0f), new Vector2(80f, 0f), new Vector2(80f, 30f), new Vector2(30f, 30f), new Vector2(30f, 70f),
            new Vector2(80f, 70f), new Vector2(80f, 100f), new Vector2(0f, 100f),
        ];
        var focus = new RectangleF(5f, 40f, 10f, 20f);
        var shape = new ShapeGradient(Polygon(polygon), focus);

        var random = new Lcg(7);
        for (int i = 0; i < 2000; i++)
        {
            double x = -20.0 + (random.Next() * 130.0);
            double y = -20.0 + (random.Next() * 140.0);
            double expectedBoundary = BruteForceDistance(polygon, x, y);
            double expectedFocus = RectangleDistance(focus, x, y);
            double expected = expectedFocus == 0.0 ? 0.0 : expectedFocus / (expectedFocus + expectedBoundary);

            Assert.AreEqual(expectedBoundary, shape.DistanceToBoundary(x, y), 1e-9, $"boundary at ({x}, {y})");
            Assert.AreEqual(expected, shape.T(x, y), 1e-9, $"t at ({x}, {y})");
        }
    }

    [TestMethod]
    public void Shape_TreeQueryEqualsBruteForceOnManySegments()
    {
        Vector2[] star = Star(100f, 100f, 90f, 40f, 500);
        var shape = new ShapeGradient(Polygon(star), new RectangleF(95f, 95f, 10f, 10f));

        var random = new Lcg(11);
        for (int i = 0; i < 3000; i++)
        {
            double x = -50.0 + (random.Next() * 300.0);
            double y = -50.0 + (random.Next() * 300.0);
            Assert.AreEqual(BruteForceDistance(star, x, y), shape.DistanceToBoundary(x, y), 1e-9, $"at ({x}, {y})");
        }
    }

    [TestMethod]
    public void Shape_TreeHandlesOneSegmentCollinearAndDuplicatePoints()
    {
        // A two-point subpath is one segment out and one back; collinear points and a repeated point must not disturb the query.
        var line = new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(10f, 0f)).ToPath();
        var lineShape = new ShapeGradient(line, new RectangleF(0f, 5f, 0f, 0f));
        Assert.AreEqual(3.0, lineShape.DistanceToBoundary(4.0, 3.0), 1e-12);
        Assert.AreEqual(5.0, lineShape.DistanceToBoundary(15.0, 0.0), 1e-12);

        Vector2[] points = [new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(5f, 0f), new Vector2(10f, 0f), new Vector2(10f, 0f), new Vector2(10f, 10f)];
        var shape = new ShapeGradient(Polygon(points), new RectangleF(0f, 0f, 0f, 0f));
        var random = new Lcg(3);
        for (int i = 0; i < 500; i++)
        {
            double x = -5.0 + (random.Next() * 20.0);
            double y = -5.0 + (random.Next() * 20.0);
            Assert.AreEqual(BruteForceDistance(points, x, y), shape.DistanceToBoundary(x, y), 1e-9);
        }
    }

    [TestMethod]
    public void Shape_CircleDistanceIsWithinTheFlatteningTolerance()
    {
        Path circle = Circle(100f, 100f, 50f);
        var shape = new ShapeGradient(circle, new RectangleF(100f, 100f, 0f, 0f));

        // The control points span 100 units, so the flattening tolerance is 0.01; a four-piece cubic circle also departs from the true circle by up to 0.00027 of the radius (0.0135 here).
        for (int i = 0; i < 360; i += 7)
        {
            for (double r = 0.0; r <= 80.0; r += 8.0)
            {
                double x = 100.0 + (r * Math.Cos(i * Math.PI / 180.0));
                double y = 100.0 + (r * Math.Sin(i * Math.PI / 180.0));
                Assert.AreEqual(Math.Abs(50.0 - r), shape.DistanceToBoundary(x, y), 0.0245, $"r {r} angle {i}");
            }
        }
    }

    [TestMethod]
    public void Shape_CircleMatchesARadialGradientWithinOneThousandth()
    {
        Path circle = Circle(100f, 100f, 50f);
        var shapePaint = new ShapeGradientPaint(new PathId(0), new RectangleF(100f, 100f, 0f, 0f), s_blackToWhite);
        var radialPaint = new RadialGradientPaint(new PointF(100f, 100f), 0f, new PointF(100f, 100f), 50f, s_blackToWhite);

        for (int i = 0; i < 360; i += 5)
        {
            for (double r = 0.0; r < 50.0; r += 2.5)
            {
                var point = new PointF((float)(100.0 + (r * Math.Cos(i * Math.PI / 180.0))), (float)(100.0 + (r * Math.Sin(i * Math.PI / 180.0))));
                ColorF shape = PaintEvaluator.Evaluate(shapePaint, point, circle);
                ColorF radial = PaintEvaluator.Evaluate(radialPaint, point);
                Assert.AreEqual(radial.R, shape.R, 1e-3f, $"r {r} angle {i}");
                Assert.AreEqual(radial.G, shape.G, 1e-3f);
                Assert.AreEqual(1f, shape.A);
            }
        }
    }

    // ---- Shape gradient through the evaluator ----

    [TestMethod]
    public void Evaluator_ShapePaintNeedsTheBoundaryPath()
    {
        var paint = new ShapeGradientPaint(new PathId(0), new RectangleF(0f, 0f, 1f, 1f), s_blackToWhite);

        Assert.ThrowsExactly<NotSupportedException>(() => PaintEvaluator.Evaluate(paint, default));
        Assert.ThrowsExactly<ArgumentNullException>(() => PaintEvaluator.Evaluate(paint, default, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => PaintEvaluator.Evaluate(null!, default, Path.Empty));
        Assert.ThrowsExactly<NotSupportedException>(() => PaintEvaluator.Evaluate(new ImagePaint(new ImageId(1)), default, Path.Empty));
    }

    [TestMethod]
    public void Evaluator_ShapePaintGivesTheRampColorAtT()
    {
        Path square = Polygon(new Vector2(0f, 0f), new Vector2(100f, 0f), new Vector2(100f, 100f), new Vector2(0f, 100f));
        var paint = new ShapeGradientPaint(new PathId(2), new RectangleF(40f, 40f, 20f, 20f), s_blackToWhite);

        Assert.AreEqual(0f, PaintEvaluator.Evaluate(paint, new PointF(50f, 50f), square).R, Tolerance);
        Assert.AreEqual(0.5f, PaintEvaluator.Evaluate(paint, new PointF(20f, 50f), square).R, Tolerance);
        Assert.AreEqual(1f, PaintEvaluator.Evaluate(paint, new PointF(0f, 50f), square).R, Tolerance);
        Assert.AreEqual(default, PaintEvaluator.Evaluate(paint, new PointF(float.NaN, 0f), square));
    }

    [TestMethod]
    public void Evaluator_ShapePaintAppliesTheInverseTransformAndSingularDrawsNothing()
    {
        Path square = Polygon(new Vector2(0f, 0f), new Vector2(100f, 0f), new Vector2(100f, 100f), new Vector2(0f, 100f));
        var focus = new RectangleF(40f, 40f, 20f, 20f);
        Matrix3x2 transform = Matrix3x2.CreateScale(2f) * Matrix3x2.CreateTranslation(5f, 7f);
        var paint = new ShapeGradientPaint(new PathId(0), focus, s_blackToWhite, transform: transform);
        var singular = new ShapeGradientPaint(new PathId(0), focus, s_blackToWhite, transform: new Matrix3x2(1f, 1f, 1f, 1f, 0f, 0f));

        // Page (45, 107) is paint space (20, 50).
        Assert.AreEqual(0.5f, PaintEvaluator.Evaluate(paint, new PointF(45f, 107f), square).R, Tolerance);
        Assert.AreEqual(default, PaintEvaluator.Evaluate(singular, new PointF(45f, 107f), square));
    }

    [TestMethod]
    public void Evaluator_IsDeterministic()
    {
        Path circle = Circle(100f, 100f, 50f);
        var paint = new ShapeGradientPaint(new PathId(0), new RectangleF(90f, 95f, 20f, 10f), s_blackToWhite);
        var point = new PointF(61.3f, 77.7f);

        ColorF first = PaintEvaluator.Evaluate(paint, point, circle);
        ColorF second = PaintEvaluator.Evaluate(paint, point, Circle(100f, 100f, 50f));

        Assert.AreEqual(first, second);
        Assert.AreEqual(BitConverter.SingleToInt32Bits(first.R), BitConverter.SingleToInt32Bits(second.R));
    }

    // ---- Distance field ----

    [TestMethod]
    public void DistanceField_BilinearErrorBoundPeaksAtTheCellCenter()
    {
        // The proof of the error bound: sum of w_i |p - n_i| over a unit cell never exceeds sqrt(2) / 2.
        double worst = 0.0;
        const int Steps = 200;
        for (int i = 0; i <= Steps; i++)
        {
            for (int j = 0; j <= Steps; j++)
            {
                double a = i / (double)Steps;
                double b = j / (double)Steps;
                double sum = ((1 - a) * (1 - b) * Math.Sqrt((a * a) + (b * b)))
                    + (a * (1 - b) * Math.Sqrt(((1 - a) * (1 - a)) + (b * b)))
                    + ((1 - a) * b * Math.Sqrt((a * a) + ((1 - b) * (1 - b))))
                    + (a * b * Math.Sqrt(((1 - a) * (1 - a)) + ((1 - b) * (1 - b))));
                worst = Math.Max(worst, sum);
            }
        }

        Assert.IsLessThanOrEqualTo(Math.Sqrt(0.5) + 1e-12, worst);
        Assert.IsGreaterThan(Math.Sqrt(0.5) - 1e-3, worst);
        Assert.IsLessThan(0.5, DistanceField.InterpolationErrorInPixels);
    }

    [TestMethod]
    [DataRow(1.0f)]
    [DataRow(0.37f)]
    [DataRow(2.5f)]
    public void DistanceField_StaysWithinHalfAPixelOfTheExactDistanceOnThreeShapes(float pixelSize)
    {
        // Shape 1: a circle (curves, exact distance |R - r|). Shape 2: a 500-gon star with sharp tips and a medial axis.
        // Shape 3: a thin rotated sliver with two acute corners.
        Path circle = Circle(60f * pixelSize, 60f * pixelSize, 40f * pixelSize);
        Vector2[] star = Star(60f * pixelSize, 60f * pixelSize, 50f * pixelSize, 22f * pixelSize, 250);
        Vector2[] sliver =
        [
            new Vector2(10f * pixelSize, 10f * pixelSize), new Vector2(110f * pixelSize, 40f * pixelSize),
            new Vector2(112f * pixelSize, 43f * pixelSize), new Vector2(8f * pixelSize, 14f * pixelSize),
        ];
        var focus = new RectangleF(50f * pixelSize, 50f * pixelSize, 5f * pixelSize, 5f * pixelSize);

        var circleField = DistanceField.Build(circle, focus, pixelSize);
        var starField = DistanceField.Build(Polygon(star), focus, pixelSize);
        var sliverField = DistanceField.Build(Polygon(sliver), focus, pixelSize);

        double center = 60.0 * pixelSize;
        double radius = 40.0 * pixelSize;
        double circleError = MaxFieldError(circleField, pixelSize, (x, y) => Math.Abs(radius - Math.Sqrt(((x - center) * (x - center)) + ((y - center) * (y - center)))));
        double starError = MaxFieldError(starField, pixelSize, (x, y) => BruteForceDistance(star, x, y));
        double sliverError = MaxFieldError(sliverField, pixelSize, (x, y) => BruteForceDistance(sliver, x, y));

        Assert.IsLessThan(0.5 * pixelSize, circleError, "circle");
        Assert.IsLessThanOrEqualTo(DistanceField.InterpolationErrorInPixels * pixelSize + (1e-3 * pixelSize), starError, "star");
        Assert.IsLessThanOrEqualTo(DistanceField.InterpolationErrorInPixels * pixelSize + (1e-3 * pixelSize), sliverError, "sliver");
        Assert.IsLessThan(0.5 * pixelSize, starError);
        Assert.IsLessThan(0.5 * pixelSize, sliverError);

        // The bound is not vacuous: the interpolation does err on a shape with a medial axis.
        Assert.IsGreaterThan(0.01 * pixelSize, starError);
    }

    [TestMethod]
    public void DistanceField_TIsZeroInTheFocusAndCloseToTheExactT()
    {
        Vector2[] square = [new Vector2(0f, 0f), new Vector2(100f, 0f), new Vector2(100f, 100f), new Vector2(0f, 100f)];
        var focus = new RectangleF(40f, 40f, 20f, 20f);
        var field = DistanceField.Build(Polygon(square), focus, 1f);

        Assert.AreEqual(0.0, field.T(50.0, 50.0));
        Assert.AreEqual(0.5, field.T(20.0, 50.0), 0.01);
        Assert.AreEqual(1.0, field.T(0.0, 50.0), 1e-6);
        Assert.IsTrue(double.IsNaN(field.T(double.NaN, 0.0)));

        // The error of t follows from the error of the distance: |dt| <= d_focus * e / (d_focus + d_boundary)^2 <= e / d_focus.
        var random = new Lcg(5);
        for (int i = 0; i < 500; i++)
        {
            double x = random.Next() * 100.0;
            double y = random.Next() * 100.0;
            double focusDistance = RectangleDistance(focus, x, y);
            if (focusDistance < 1.0)
            {
                continue;
            }

            double exact = focusDistance / (focusDistance + BruteForceDistance(square, x, y));
            Assert.AreEqual(exact, field.T(x, y), DistanceField.InterpolationErrorInPixels / focusDistance + 1e-9);
        }
    }

    [TestMethod]
    public void DistanceField_OutsideTheCoverageIsAnUpperBoundOfTheExactDistance()
    {
        Vector2[] square = [new Vector2(0f, 0f), new Vector2(10f, 0f), new Vector2(10f, 10f), new Vector2(0f, 10f)];
        var field = DistanceField.Build(Polygon(square), new RectangleF(5f, 5f, 0f, 0f), 1f);

        Assert.IsLessThan(0.0, field.Left);
        Assert.IsGreaterThan(10.0, field.Left + field.Width);

        foreach ((double x, double y) in new[] { (-40.0, 5.0), (25.0, 25.0), (5.0, -100.0) })
        {
            double exact = BruteForceDistance(square, x, y);
            double value = field.DistanceToBoundary(x, y);
            Assert.IsGreaterThanOrEqualTo(exact - 1e-6, value);
            Assert.IsLessThanOrEqualTo(exact + 3.0, value);
        }
    }

    [TestMethod]
    public void DistanceField_ValidatesArgumentsAndHandlesAnEmptyBoundary()
    {
        Path square = Polygon(new Vector2(0f, 0f), new Vector2(10f, 0f), new Vector2(10f, 10f));
        var focus = new RectangleF(0f, 0f, 1f, 1f);

        Assert.ThrowsExactly<ArgumentNullException>(() => DistanceField.Build(null!, focus, 1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DistanceField.Build(square, focus, 0f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DistanceField.Build(square, focus, -1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DistanceField.Build(square, focus, float.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DistanceField.Build(square, new RectangleF(float.NaN, 0f, 1f, 1f), 1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DistanceField.Build(square, focus, 1e-4f));

        var empty = DistanceField.Build(Path.Empty, focus, 1f);
        Assert.IsTrue(empty.IsEmpty);
        Assert.AreEqual(0, empty.Values.Length);
        Assert.IsTrue(double.IsPositiveInfinity(empty.DistanceToBoundary(1.0, 1.0)));
        Assert.AreEqual(0.0, empty.T(5.0, 5.0));
    }

    [TestMethod]
    public void DistanceField_HasTheGridOfTheDocumentedSpacingAndIsDeterministic()
    {
        Vector2[] square = [new Vector2(0f, 0f), new Vector2(30f, 0f), new Vector2(30f, 20f), new Vector2(0f, 20f)];
        var focus = new RectangleF(10f, 10f, 5f, 5f);

        var a = DistanceField.Build(Polygon(square), focus, 2f);
        var b = DistanceField.Build(Polygon(square), focus, 2f);

        Assert.AreEqual(DistanceField.NodeSpacingInPixels * 2.0, a.Spacing, 1e-12);
        Assert.AreEqual(a.Columns * a.Rows, a.Values.Length);
        Assert.IsTrue(a.Values.SequenceEqual(b.Values));
        Assert.AreEqual(2.0, a.PixelSize);
        Assert.AreEqual(focus, a.Focus);

        // A node on the boundary has distance 0; the values are exact there.
        double x = a.Left + (a.Columns / 2 * a.Spacing);
        Assert.AreEqual(BruteForceDistance(square, x, a.Top), a.DistanceToBoundary(x, a.Top), 1e-4);
    }

    // ---- Helpers ----

    private static RectGradientPaint Rect(RectangleF focus, RectangleF bounds, Matrix3x2? transform = null)
    {
        return new RectGradientPaint(focus, bounds, s_blackToWhite, transform: transform);
    }

    private static void AssertT(double expected, RectGradientPaint paint, float x, float y)
    {
        Assert.AreEqual(expected, RectGradient.T(paint.Focus, paint.Bounds, x, y), 1e-6, $"T at ({x}, {y})");
        Assert.AreEqual((float)expected, PaintEvaluator.Evaluate(paint, new PointF(x, y)).R, 2e-6f, $"color at ({x}, {y})");
    }

    // The smallest s in [0, 1] for which the point lies in the rectangle that is s of the way from the focus to the bounds, by
    // bisection; 1 when the point lies outside the bounds.
    private static double ScaledRectangleT(RectangleF focus, RectangleF bounds, double x, double y)
    {
        if (Contains(focus, bounds, 0.0, x, y))
        {
            return 0.0;
        }

        if (!Contains(focus, bounds, 1.0, x, y))
        {
            return 1.0;
        }

        double low = 0.0;
        double high = 1.0;
        for (int i = 0; i < 80; i++)
        {
            double middle = (low + high) / 2.0;
            if (Contains(focus, bounds, middle, x, y))
            {
                high = middle;
            }
            else
            {
                low = middle;
            }
        }

        return high;
    }

    private static bool Contains(RectangleF focus, RectangleF bounds, double s, double x, double y)
    {
        double left = focus.Left + (s * (bounds.Left - (double)focus.Left));
        double right = focus.Right + (s * (bounds.Right - (double)focus.Right));
        double top = focus.Top + (s * (bounds.Top - (double)focus.Top));
        double bottom = focus.Bottom + (s * (bounds.Bottom - (double)focus.Bottom));
        return x >= left && x <= right && y >= top && y <= bottom;
    }

    private static double RectangleDistance(RectangleF rectangle, double x, double y)
    {
        double dx = x < rectangle.Left ? rectangle.Left - x : (x > rectangle.Right ? x - rectangle.Right : 0.0);
        double dy = y < rectangle.Top ? rectangle.Top - y : (y > rectangle.Bottom ? y - rectangle.Bottom : 0.0);
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    // The distance to a closed polygon: the perpendicular distance (cross product) inside the span of an edge and the distance
    // to the nearer end point beyond it.
    private static double BruteForceDistance(Vector2[] polygon, double px, double py)
    {
        double best = double.MaxValue;
        for (int i = 0; i < polygon.Length; i++)
        {
            Vector2 a = polygon[i];
            Vector2 b = polygon[(i + 1) % polygon.Length];
            double abx = (double)b.X - a.X;
            double aby = (double)b.Y - a.Y;
            double apx = px - a.X;
            double apy = py - a.Y;
            double lengthSquared = (abx * abx) + (aby * aby);
            double dot = (apx * abx) + (apy * aby);
            double distance;
            if (dot <= 0.0)
            {
                distance = Math.Sqrt((apx * apx) + (apy * apy));
            }
            else if (dot >= lengthSquared)
            {
                double bx = px - b.X;
                double by = py - b.Y;
                distance = Math.Sqrt((bx * bx) + (by * by));
            }
            else
            {
                distance = Math.Abs((abx * apy) - (aby * apx)) / Math.Sqrt(lengthSquared);
            }

            best = Math.Min(best, distance);
        }

        return best;
    }

    private static double MaxFieldError(DistanceField field, float pixelSize, Func<double, double, double> exact)
    {
        // Sample the covered rectangle on a grid that is out of phase with the nodes, plus the cell centers.
        double worst = 0.0;
        double step = field.Spacing * 0.37;
        for (double y = field.Top; y <= field.Top + field.Height; y += step)
        {
            for (double x = field.Left; x <= field.Left + field.Width; x += step)
            {
                worst = Math.Max(worst, Math.Abs(field.DistanceToBoundary(x, y) - exact(x, y)));
            }
        }

        for (int j = 0; j + 1 < field.Rows; j++)
        {
            for (int i = 0; i + 1 < field.Columns; i++)
            {
                double x = field.Left + ((i + 0.5) * field.Spacing);
                double y = field.Top + ((j + 0.5) * field.Spacing);
                worst = Math.Max(worst, Math.Abs(field.DistanceToBoundary(x, y) - exact(x, y)));
            }
        }

        Assert.IsGreaterThan(0.0, pixelSize);
        return worst;
    }

    private static Path Polygon(params Vector2[] points)
    {
        var builder = new PathBuilder();
        builder.MoveTo(points[0]);
        for (int i = 1; i < points.Length; i++)
        {
            builder.LineTo(points[i]);
        }

        return builder.Close().ToPath();
    }

    private static Path Circle(float cx, float cy, float r)
    {
        float k = (float)(Kappa * r);
        return new PathBuilder()
            .MoveTo(new Vector2(cx + r, cy))
            .CubicTo(new Vector2(cx + r, cy + k), new Vector2(cx + k, cy + r), new Vector2(cx, cy + r))
            .CubicTo(new Vector2(cx - k, cy + r), new Vector2(cx - r, cy + k), new Vector2(cx - r, cy))
            .CubicTo(new Vector2(cx - r, cy - k), new Vector2(cx - k, cy - r), new Vector2(cx, cy - r))
            .CubicTo(new Vector2(cx + k, cy - r), new Vector2(cx + r, cy - k), new Vector2(cx + r, cy))
            .Close()
            .ToPath();
    }

    private static Vector2[] Star(float cx, float cy, float outer, float inner, int points)
    {
        var result = new Vector2[points * 2];
        for (int i = 0; i < result.Length; i++)
        {
            double angle = i * Math.PI / points;
            float radius = (i & 1) == 0 ? outer : inner;
            result[i] = new Vector2(cx + (float)(radius * Math.Cos(angle)), cy + (float)(radius * Math.Sin(angle)));
        }

        return result;
    }

    // A small deterministic generator of values in [0, 1).
    private sealed class Lcg(uint seed)
    {
        private uint _state = seed;

        public double Next()
        {
            _state = unchecked((_state * 1664525u) + 1013904223u);
            return (_state >> 8) / (double)(1 << 24);
        }
    }
}
