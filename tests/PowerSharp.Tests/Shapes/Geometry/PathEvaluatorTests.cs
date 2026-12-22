// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// Path evaluation and <c>arcTo</c> conversion (T09.03.05, spec 09 sections 6.4 and 6.7): arc end points against closed-form ellipse
/// points for 24 start and swing combinations at three radius ratios, the direction and piece size of every arc, arcs at quadrant
/// boundaries, full turns and large sweeps, zero radii, path scaling, implied moves, golden paths of several presets computed by
/// hand from ECMA-376 <c>presetShapeDefinitions.xml</c>, tight bounds, and paths that are not finite (<c>PS0910</c>).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-130")]
[Requirement("FR-SHP-131")]
[Requirement("FR-SHP-132")]
[Requirement("FR-SHP-133")]
[Requirement("FR-SHP-134")]
[Requirement("FR-SHP-139")]
[Requirement("FR-SHP-140")]
[Requirement("IR-SHP-007")]
public sealed class PathEvaluatorTests
{
    private const string NonFinite = "PS0910";
    private const double FullTurn = 21_600_000;
    private const double Tolerance = 1e-6;

    // The control distance of a quarter circle, (4/3)·tan(π/8).
    private static readonly double s_kappa = 4.0 / 3.0 * Math.Tan(Math.PI / 8.0);

    private static readonly double[] s_starts = [0, 2_700_000, 5_400_000, 10_800_000, 16_200_000, 20_000_000];

    private static readonly double[] s_swings = [5_400_000, -5_400_000, 13_000_000, -19_000_000];

    private static readonly (double W, double H)[] s_radii = [(1_000_000, 1_000_000), (2_000_000, 1_000_000), (500_000, 1_500_000)];

    // ------------------------------------------------------------------ helpers written out independently of the library

    private static double Radians(double units)
    {
        return units * Math.PI / 10_800_000.0;
    }

    private static double Wrap(double radians)
    {
        while (radians > Math.PI)
        {
            radians -= 2 * Math.PI;
        }

        while (radians <= -Math.PI)
        {
            radians += 2 * Math.PI;
        }

        return radians;
    }

    // The parametric angle of the point of the ellipse in a geometric direction.
    private static double Parametric(double wR, double hR, double units)
    {
        return Math.Atan2(wR * Math.Sin(Radians(units)), hR * Math.Cos(Radians(units)));
    }

    private static (double X, double Y) Point(double wR, double hR, double t)
    {
        return (wR * Math.Cos(t), hR * Math.Sin(t));
    }

    private static (double X, double Y) Cubic(EvaluatedSegment s, double x0, double y0, double t)
    {
        double u = 1 - t;
        return (
            (u * u * u * x0) + (3 * u * u * t * s.X1) + (3 * u * t * t * s.X2) + (t * t * t * s.X3),
            (u * u * u * y0) + (3 * u * u * t * s.Y1) + (3 * u * t * t * s.Y2) + (t * t * t * s.Y3));
    }

    private static void AreClose(double expected, double actual, string what, double tolerance = Tolerance)
    {
        Assert.IsTrue(
            Math.Abs(expected - actual) <= tolerance,
            string.Create(CultureInfo.InvariantCulture, $"{what}: expected {expected:R} but was {actual:R}."));
    }

    private static void IsSegment(EvaluatedSegment actual, SegmentKind kind, params double[] coordinates)
    {
        Assert.AreEqual(kind, actual.Kind);
        double[] values = [actual.X1, actual.Y1, actual.X2, actual.Y2, actual.X3, actual.Y3];
        for (int i = 0; i < coordinates.Length; i++)
        {
            AreClose(coordinates[i], values[i], string.Create(CultureInfo.InvariantCulture, $"{kind} coordinate {i}"));
        }
    }

    private static EvaluatedGeometry Evaluate(PresetShape preset, long width, long height, CollectingDiagnosticsSink? sink = null)
    {
        sink ??= new CollectingDiagnosticsSink();
        EvaluatedGeometry geometry = GeometryEvaluator.Evaluate(PresetGeometry.Create(preset), new Length(width), new Length(height), new DiagnosticsReporter(sink));
        Assert.IsEmpty(sink.Diagnostics, string.Join("; ", sink.Diagnostics.Select(static d => d.Message)));
        return geometry;
    }

    private static GuideOperand L(long value)
    {
        return GuideOperand.Of(value);
    }

    private static CompiledPath Path(long width, long height, params (PathCommandKind Kind, GuideOperand[] Operands)[] commands)
    {
        return new CompiledPath(width, height, PathFillMode.Normal, true, true, [.. commands.Select(static c => c.Kind)], [.. commands.SelectMany(static c => c.Operands)]);
    }

    private static EvaluatedSegment[] Run(CompiledPath path, double width, double height)
    {
        Span<double> slots = stackalloc double[BuiltInGuides.Count];
        BuiltInGuides.Seed(slots, width, height);
        return PathEvaluator.EvaluatePath(path, slots, width, height);
    }

    // ------------------------------------------------------------------ arcTo: closed-form end points, direction and pieces

    [TestMethod]
    public void Arc_EndPointsMatchTheClosedFormEllipse_For24StartSwingCombinationsAndThreeRadiusRatios()
    {
        const double X0 = 3_000_000;
        const double Y0 = 2_000_000;
        int cases = 0;
        foreach ((double wR, double hR) in s_radii)
        {
            foreach (double start in s_starts)
            {
                foreach (double swing in s_swings)
                {
                    string name = string.Create(CultureInfo.InvariantCulture, $"wR {wR}, hR {hR}, stAng {start}, swAng {swing}");
                    var segments = new List<EvaluatedSegment>();
                    (double endX, double endY) = ArcConverter.Append(segments, X0, Y0, wR, hR, start, swing);

                    // Section 6.7 with the platform functions: centre, end point and parametric sweep.
                    double t1 = Parametric(wR, hR, start);
                    double t2 = Parametric(wR, hR, start + swing);
                    (double px, double py) = Point(wR, hR, t1);
                    double cx = X0 - px;
                    double cy = Y0 - py;
                    (double qx, double qy) = Point(wR, hR, t2);
                    AreClose(cx + qx, endX, name + ": end x");
                    AreClose(cy + qy, endY, name + ": end y");
                    double sweep = Radians(swing) + Wrap(t2 - Radians(start + swing)) - Wrap(t1 - Radians(start));
                    int pieces = (int)Math.Ceiling((Math.Abs(sweep) / (Math.PI / 2)) - 1e-9);
                    Assert.HasCount(pieces, segments, name);
                    Assert.IsTrue(segments.All(static s => s.Kind == SegmentKind.CubicTo), name);
                    Assert.AreEqual(endX, segments[^1].X3, name);
                    Assert.AreEqual(endY, segments[^1].Y3, name);

                    // Every piece runs along the ellipse in the direction of the swing, by the same parametric angle of at most 90 degrees.
                    double x = X0;
                    double y = Y0;
                    double traversed = 0;
                    foreach (EvaluatedSegment s in segments)
                    {
                        double a = Math.Atan2((y - cy) / hR, (x - cx) / wR);
                        double b = Math.Atan2((s.Y3 - cy) / hR, (s.X3 - cx) / wR);
                        double step = Wrap(b - a);
                        Assert.IsLessThanOrEqualTo((Math.PI / 2) + 1e-9, Math.Abs(step), name);
                        traversed += step;
                        for (double t = 0.25; t < 1; t += 0.25)
                        {
                            (double mx, double my) = Cubic(s, x, y, t);
                            double radius = Math.Sqrt((((mx - cx) / wR) * ((mx - cx) / wR)) + (((my - cy) / hR) * ((my - cy) / hR)));
                            AreClose(1.0, radius, name + ": a point of a piece lies on the ellipse", 3e-4);
                        }

                        (x, y) = (s.X3, s.Y3);
                    }

                    AreClose(sweep, traversed, name + ": parametric sweep", 1e-9);
                    cases++;
                }
            }
        }

        Assert.AreEqual(72, cases);
    }

    [TestMethod]
    [DataRow(0.0, 1_000_000.0, 0.0)]
    [DataRow(5_400_000.0, 0.0, 1_000_000.0)]
    [DataRow(10_800_000.0, -1_000_000.0, 0.0)]
    [DataRow(16_200_000.0, 0.0, -1_000_000.0)]
    public void Arc_AtAQuadrantBoundary_IsExact(double start, double dx, double dy)
    {
        // A quarter circle of radius 1,000,000 that starts at the geometric angle start, measured from its centre (0, 0).
        var segments = new List<EvaluatedSegment>();
        (double endX, double endY) = ArcConverter.Append(segments, dx, dy, 1_000_000, 1_000_000, start, 5_400_000);

        double t = Radians(start);
        double ex = Math.Round(1_000_000 * Math.Cos(t + (Math.PI / 2)));
        double ey = Math.Round(1_000_000 * Math.Sin(t + (Math.PI / 2)));
        Assert.HasCount(1, segments);
        Assert.AreEqual(ex + 0.0, endX);
        Assert.AreEqual(ey + 0.0, endY);
        EvaluatedSegment s = segments[0];
        Assert.AreEqual(dx + (-dy * s_kappa), s.X1, 1e-9);
        Assert.AreEqual(dy + (dx * s_kappa), s.Y1, 1e-9);
        Assert.AreEqual(ex + (ey * s_kappa), s.X2, 1e-9);
        Assert.AreEqual(ey - (ex * s_kappa), s.Y2, 1e-9);
    }

    [TestMethod]
    [DataRow(1.0)]
    [DataRow(-1.0)]
    public void Arc_FullTurn_DrawsFourPiecesAndEndsWhereItStarted(double sign)
    {
        var segments = new List<EvaluatedSegment>();
        (double endX, double endY) = ArcConverter.Append(segments, 100, 200, 2_000_000, 1_000_000, 2_700_000, sign * FullTurn);

        Assert.HasCount(4, segments);
        Assert.AreEqual(100.0, endX, 1e-9);
        Assert.AreEqual(200.0, endY, 1e-9);
        Assert.AreEqual((endX, endY), (segments[^1].X3, segments[^1].Y3));
    }

    [TestMethod]
    public void Arc_TurnsPlusRemainder_DrawsEveryTurnAndEndsAtTheRemainder()
    {
        // Two and a half turns clockwise from the right-hand point of a circle centred at (0, 0).
        var segments = new List<EvaluatedSegment>();
        (double endX, double endY) = ArcConverter.Append(segments, 1_000_000, 0, 1_000_000, 1_000_000, 0, 2.5 * FullTurn);

        Assert.HasCount(10, segments);
        Assert.AreEqual(-1_000_000.0, endX);
        Assert.AreEqual(0.0, endY);
    }

    [TestMethod]
    [DataRow(100.0, 4 * ArcConverter.MaxFullTurns)]
    [DataRow(101.0, 4 * (ArcConverter.MaxFullTurns - 1))]
    [DataRow(-100.0, 4 * ArcConverter.MaxFullTurns)]
    public void Arc_ManyTurns_AreBoundedAndKeepTheParityOfTheTurnCount(double turns, int pieces)
    {
        var segments = new List<EvaluatedSegment>();
        (double endX, double endY) = ArcConverter.Append(segments, 1_000_000, 0, 1_000_000, 500_000, 0, turns * FullTurn);

        Assert.HasCount(pieces, segments);
        Assert.IsLessThanOrEqualTo(ArcConverter.MaxPieces, segments.Count);
        Assert.AreEqual(1_000_000.0, endX);
        Assert.AreEqual(0.0, endY);
    }

    [TestMethod]
    public void Arc_LargestSwingAndStartLiterals_AreBounded()
    {
        var segments = new List<EvaluatedSegment>();
        (double endX, double endY) = ArcConverter.Append(segments, 0, 0, 1_000_000, 1_000_000, -GeometryValue.MaxLiteralMagnitude, GeometryValue.MaxLiteralMagnitude);

        Assert.IsLessThanOrEqualTo(ArcConverter.MaxPieces, segments.Count);
        Assert.IsTrue(double.IsFinite(endX) && double.IsFinite(endY));
    }

    [TestMethod]
    public void Arc_BothRadiiZero_EmitsNothing()
    {
        var segments = new List<EvaluatedSegment>();
        (double endX, double endY) = ArcConverter.Append(segments, 5, 7, 0, 0, 0, 5_400_000);

        Assert.IsEmpty(segments);
        Assert.AreEqual((5.0, 7.0), (endX, endY));
    }

    [TestMethod]
    [DataRow(0.0, 1_000_000.0)]
    [DataRow(1_000_000.0, 0.0)]
    public void Arc_OneRadiusZero_IsALineToTheComputedEndPoint(double wR, double hR)
    {
        // On a degenerate ellipse every direction maps to the centre, which is the current point (section 6.7, step 5).
        var segments = new List<EvaluatedSegment>();
        (double endX, double endY) = ArcConverter.Append(segments, 5, 7, wR, hR, 2_700_000, 5_400_000);

        Assert.HasCount(1, segments);
        IsSegment(segments[0], SegmentKind.LineTo, 5, 7);
        Assert.AreEqual((5.0, 7.0), (endX, endY));
    }

    [TestMethod]
    public void Arc_ZeroSwing_EmitsNothing()
    {
        var segments = new List<EvaluatedSegment>();
        (double endX, double endY) = ArcConverter.Append(segments, 5, 7, 100, 100, 2_700_000, 0);

        Assert.IsEmpty(segments);
        Assert.AreEqual((5.0, 7.0), (endX, endY));
    }

    [TestMethod]
    [DataRow(double.PositiveInfinity, 1.0, 0.0, 1.0)]
    [DataRow(1.0, double.NaN, 0.0, 1.0)]
    [DataRow(1.0, 1.0, double.NegativeInfinity, 1.0)]
    [DataRow(1.0, 1.0, 0.0, double.PositiveInfinity)]
    public void Arc_OperandThatIsNotFinite_GivesAPointThatIsNotFinite(double wR, double hR, double start, double swing)
    {
        var segments = new List<EvaluatedSegment>();
        (double endX, _) = ArcConverter.Append(segments, 0, 0, wR, hR, start, swing);

        Assert.IsTrue(double.IsNaN(endX));
        Assert.IsTrue(double.IsNaN(segments.Single().X1));
    }

    [TestMethod]
    public void Arc_IsDeterministic()
    {
        var first = new List<EvaluatedSegment>();
        var second = new List<EvaluatedSegment>();
        ArcConverter.Append(first, 123.5, -77.25, 654_321, 123_456, 1_234_567, -17_654_321);
        ArcConverter.Append(second, 123.5, -77.25, 654_321, 123_456, 1_234_567, -17_654_321);

        CollectionAssert.AreEqual(first, second);
    }

    // ------------------------------------------------------------------ paths: scaling, commands and implied moves

    [TestMethod]
    public void Path_WithItsOwnSize_ScalesCoordinatesAndRadii()
    {
        // w = 100, h = 50 in a 1,000 × 1,000 shape: x is scaled by 10, y by 20, wR by 10 and hR by 20.
        CompiledPath path = Path(
            100,
            50,
            (PathCommandKind.MoveTo, [L(0), L(10)]),
            (PathCommandKind.LineTo, [L(50), L(10)]),
            (PathCommandKind.ArcTo, [L(10), L(5), L(16_200_000), L(5_400_000)]),
            (PathCommandKind.QuadraticBezierTo, [L(70), L(30), L(80), L(40)]),
            (PathCommandKind.CubicBezierTo, [L(1), L(2), L(3), L(4), L(5), L(6)]));

        EvaluatedSegment[] segments = Run(path, 1_000, 1_000);

        IsSegment(segments[0], SegmentKind.MoveTo, 0, 200);
        IsSegment(segments[1], SegmentKind.LineTo, 500, 200);

        // The arc starts at the top of an ellipse with radii 100 and 100 (scaled), centre (500, 300), and ends at its right.
        IsSegment(segments[2], SegmentKind.CubicTo, 500 + (100 * s_kappa), 200, 600, 300 - (100 * s_kappa), 600, 300);
        IsSegment(segments[3], SegmentKind.QuadTo, 700, 600, 800, 800);
        IsSegment(segments[4], SegmentKind.CubicTo, 10, 40, 30, 80, 50, 120);
    }

    /// <summary>
    /// The angles belong to the path space: a quarter turn from 45 to 135 degrees on a circle of radius 10 ends √2 · 10 to the left of its
    /// start, whatever the shape does to the path. Angles of the stretched ellipse would end elsewhere.
    /// </summary>
    [TestMethod]
    [DataRow(1_000.0, 1_000.0)]
    [DataRow(2_000.0, 1_000.0)]
    [DataRow(500.0, 4_000.0)]
    public void Path_WithItsOwnSize_KeepsTheAnglesOfArcs(double width, double height)
    {
        CompiledPath path = Path(100, 100, (PathCommandKind.MoveTo, [L(50), L(50)]), (PathCommandKind.ArcTo, [L(10), L(10), L(2_700_000), L(5_400_000)]));

        EvaluatedSegment end = Run(path, width, height)[^1];

        Assert.AreEqual((50 - (10 * Math.Sqrt(2))) * width / 100, end.X3, Tolerance);
        Assert.AreEqual(50 * height / 100, end.Y3, Tolerance);
    }

    /// <summary>The arcs of the outline of a cloud meet where it started, at every ratio of its sides; its path is 43,200 wide and high.</summary>
    [TestMethod]
    [DataRow(PresetShape.Cloud, 2_000_000, 1_000_000)]
    [DataRow(PresetShape.Cloud, 500_000, 2_000_000)]
    [DataRow(PresetShape.CloudCallout, 5_000_000, 1_000_000)]
    public void Preset_Cloud_IsClosedAtEveryRatio(PresetShape preset, long width, long height)
    {
        IReadOnlyList<EvaluatedSegment> outline = Evaluate(preset, width, height).Paths[0].Segments;

        // The rounded numbers of the definition leave a gap of 36 by 135 of 43,200 units, whatever the ratio.
        Assert.AreEqual(SegmentKind.Close, outline[^1].Kind);
        Assert.AreEqual(outline[0].X1, outline[^2].X3, width * 140 / 43_200.0);
        Assert.AreEqual(outline[0].Y1, outline[^2].Y3, height * 140 / 43_200.0);
    }

    [TestMethod]
    public void Path_WithoutASize_IsInShapeCoordinates()
    {
        CompiledPath path = Path(0, 0, (PathCommandKind.MoveTo, [L(10), L(20)]), (PathCommandKind.LineTo, [L(30), L(40)]));

        EvaluatedSegment[] segments = Run(path, 1_000, 500);

        IsSegment(segments[0], SegmentKind.MoveTo, 10, 20);
        IsSegment(segments[1], SegmentKind.LineTo, 30, 40);
    }

    [TestMethod]
    public void Path_ThatDrawsBeforeMoving_StartsAtTheOrigin()
    {
        CompiledPath path = Path(0, 0, (PathCommandKind.LineTo, [L(10), L(0)]), (PathCommandKind.LineTo, [L(10), L(10)]), (PathCommandKind.Close, []));

        EvaluatedSegment[] segments = Run(path, 100, 100);

        Assert.HasCount(4, segments);
        IsSegment(segments[0], SegmentKind.MoveTo, 0, 0);
        IsSegment(segments[1], SegmentKind.LineTo, 10, 0);
        Assert.AreEqual(SegmentKind.Close, segments[3].Kind);
    }

    [TestMethod]
    public void Path_ThatDrawsAfterClose_StartsAFigureAtTheStartOfTheClosedOne()
    {
        CompiledPath path = Path(
            0,
            0,
            (PathCommandKind.MoveTo, [L(5), L(5)]),
            (PathCommandKind.LineTo, [L(10), L(5)]),
            (PathCommandKind.Close, []),
            (PathCommandKind.Close, []),
            (PathCommandKind.ArcTo, [L(5), L(5), L(10_800_000), L(5_400_000)]));

        EvaluatedSegment[] segments = Run(path, 100, 100);

        // The second close has no open figure and is ignored; the arc starts a figure at (5, 5).
        Assert.HasCount(5, segments);
        Assert.AreEqual(SegmentKind.Close, segments[2].Kind);
        IsSegment(segments[3], SegmentKind.MoveTo, 5, 5);
        IsSegment(segments[4], SegmentKind.CubicTo, 5, 5 - (5 * s_kappa), 10 - (5 * s_kappa), 0, 10, 0);
    }

    [TestMethod]
    public void Path_ArcThatEmitsNothingBeforeAMove_AddsNoMove()
    {
        CompiledPath path = Path(0, 0, (PathCommandKind.ArcTo, [L(0), L(0), L(0), L(5_400_000)]), (PathCommandKind.MoveTo, [L(1), L(1)]));

        EvaluatedSegment[] segments = Run(path, 100, 100);

        Assert.HasCount(1, segments);
        IsSegment(segments[0], SegmentKind.MoveTo, 1, 1);
    }

    // ------------------------------------------------------------------ golden paths of presets

    [TestMethod]
    public void Preset_Rect_IsItsFrame()
    {
        EvaluatedGeometry g = Evaluate(PresetShape.Rectangle, 2_743_200, 914_400);

        EvaluatedPath path = g.Paths.Single();
        Assert.AreEqual(new EvaluatedPath(PathFillMode.Normal, true, true, path.Segments), path);
        Assert.HasCount(5, path.Segments);
        IsSegment(path.Segments[0], SegmentKind.MoveTo, 0, 0);
        IsSegment(path.Segments[1], SegmentKind.LineTo, 2_743_200, 0);
        IsSegment(path.Segments[2], SegmentKind.LineTo, 2_743_200, 914_400);
        IsSegment(path.Segments[3], SegmentKind.LineTo, 0, 914_400);
        Assert.AreEqual(SegmentKind.Close, path.Segments[4].Kind);
        Assert.AreEqual(new EvaluatedRect(0, 0, 2_743_200, 914_400), g.PathBounds);
    }

    [TestMethod]
    public void Preset_RightArrow_MatchesTheDefinition()
    {
        // ss = 914,400; a1 = a2 = 50,000; dx1 = 457,200; x1 = W − dx1; dy1 = h·a1/200,000 = 228,600; y1 = vc − dy1; y2 = vc + dy1.
        const double W = 2_743_200;
        const double H = 914_400;
        EvaluatedGeometry g = Evaluate(PresetShape.RightArrow, (long)W, (long)H);

        IReadOnlyList<EvaluatedSegment> s = g.Paths.Single().Segments;
        Assert.HasCount(8, s);
        IsSegment(s[0], SegmentKind.MoveTo, 0, 228_600);
        IsSegment(s[1], SegmentKind.LineTo, 2_286_000, 228_600);
        IsSegment(s[2], SegmentKind.LineTo, 2_286_000, 0);
        IsSegment(s[3], SegmentKind.LineTo, W, 457_200);
        IsSegment(s[4], SegmentKind.LineTo, 2_286_000, H);
        IsSegment(s[5], SegmentKind.LineTo, 2_286_000, 685_800);
        IsSegment(s[6], SegmentKind.LineTo, 0, 685_800);
        Assert.AreEqual(SegmentKind.Close, s[7].Kind);
        Assert.AreEqual(2_286_000, g.GetGuide("x1"), 1e-9);
    }

    [TestMethod]
    public void Preset_Triangle_MatchesTheDefinition()
    {
        EvaluatedGeometry g = Evaluate(PresetShape.Triangle, 914_400, 914_400);

        IReadOnlyList<EvaluatedSegment> s = g.Paths.Single().Segments;
        IsSegment(s[0], SegmentKind.MoveTo, 0, 914_400);
        IsSegment(s[1], SegmentKind.LineTo, 457_200, 0);
        IsSegment(s[2], SegmentKind.LineTo, 914_400, 914_400);
        Assert.AreEqual(SegmentKind.Close, s[3].Kind);
    }

    [TestMethod]
    public void Preset_RoundRect_HasQuarterCircleCornersWithExactEnds()
    {
        // x1 = ss·16,667/100,000 = 152,403.048; corners are quarter circles of radius x1.
        const double W = 2_743_200;
        const double H = 914_400;
        const double R = 152_403.048;
        double k = R * s_kappa;
        EvaluatedGeometry g = Evaluate(PresetShape.RoundRectangle, (long)W, (long)H);

        IReadOnlyList<EvaluatedSegment> s = g.Paths.Single().Segments;
        Assert.HasCount(9, s);
        IsSegment(s[0], SegmentKind.MoveTo, 0, R);
        IsSegment(s[1], SegmentKind.CubicTo, 0, R - k, R - k, 0, R, 0);
        IsSegment(s[2], SegmentKind.LineTo, W - R, 0);
        IsSegment(s[3], SegmentKind.CubicTo, W - R + k, 0, W, R - k, W, R);
        IsSegment(s[4], SegmentKind.LineTo, W, H - R);
        IsSegment(s[5], SegmentKind.CubicTo, W, H - R + k, W - R + k, H, W - R, H);
        IsSegment(s[6], SegmentKind.LineTo, R, H);
        IsSegment(s[7], SegmentKind.CubicTo, R - k, H, 0, H - R + k, 0, H - R);
        Assert.AreEqual(SegmentKind.Close, s[8].Kind);
        Assert.AreEqual(new EvaluatedRect(0, 0, W, H), g.PathBounds);
    }

    [TestMethod]
    public void Preset_Ellipse_IsFourQuarterArcsThroughTheMidpointsOfItsFrame()
    {
        const double W = 914_400;
        const double H = 2_743_200;
        EvaluatedGeometry g = Evaluate(PresetShape.Ellipse, (long)W, (long)H);

        IReadOnlyList<EvaluatedSegment> s = g.Paths.Single().Segments;
        Assert.HasCount(6, s);
        IsSegment(s[0], SegmentKind.MoveTo, 0, H / 2);
        Assert.AreEqual((W / 2, 0.0), (s[1].X3, s[1].Y3));
        Assert.AreEqual((W, H / 2), (s[2].X3, s[2].Y3));
        Assert.AreEqual((W / 2, H), (s[3].X3, s[3].Y3));
        Assert.AreEqual((0.0, H / 2), (s[4].X3, s[4].Y3));
        IsSegment(s[1], SegmentKind.CubicTo, 0, (H / 2) - (H / 2 * s_kappa), (W / 2) - (W / 2 * s_kappa), 0, W / 2, 0);
        Assert.AreEqual(SegmentKind.Close, s[5].Kind);
        Assert.AreEqual(new EvaluatedRect(0, 0, W, H), g.PathBounds);
    }

    [TestMethod]
    public void Preset_Arc_HasAFillPathWithoutStrokeAndAStrokePathWithoutFill()
    {
        // Default adj1 = 270 degrees, adj2 = 0: a quarter of the ellipse from the top to the right.
        const double W = 2_000_000;
        const double H = 1_000_000;
        EvaluatedGeometry g = Evaluate(PresetShape.Arc, (long)W, (long)H);

        Assert.HasCount(2, g.Paths);
        EvaluatedPath fill = g.Paths[0];
        EvaluatedPath stroke = g.Paths[1];
        Assert.AreEqual((PathFillMode.Normal, false, false), (fill.Fill, fill.Stroke, fill.ExtrusionOk));
        Assert.AreEqual((PathFillMode.None, true, true), (stroke.Fill, stroke.Stroke, stroke.ExtrusionOk));
        IsSegment(stroke.Segments[0], SegmentKind.MoveTo, W / 2, 0);
        IsSegment(stroke.Segments[1], SegmentKind.CubicTo, (W / 2) + (W / 2 * s_kappa), 0, W, (H / 2) - (H / 2 * s_kappa), W, H / 2);
        Assert.HasCount(2, stroke.Segments);
        IsSegment(fill.Segments[2], SegmentKind.LineTo, W / 2, H / 2);
        Assert.AreEqual(SegmentKind.Close, fill.Segments[3].Kind);
        Assert.AreEqual(new EvaluatedRect(W / 2, 0, W, H / 2), g.PathBounds);
    }

    [TestMethod]
    public void Preset_FlowChartPunchedTape_ScalesItsPathAndArcsBothWays()
    {
        // Path space 20 × 20 in a 2,000 × 1,000 shape: x × 100, y × 50; arcs of radii 500 × 100 that swing both ways.
        EvaluatedGeometry g = Evaluate(PresetShape.FlowChartPunchedTape, 2_000, 1_000);

        IReadOnlyList<EvaluatedSegment> s = g.Paths.Single().Segments;
        Assert.HasCount(11, s);
        IsSegment(s[0], SegmentKind.MoveTo, 0, 100);
        Assert.AreEqual((1_000.0, 100.0), (s[2].X3, s[2].Y3));
        Assert.AreEqual(200.0, s[1].Y3, Tolerance, "the first arc swings from 180 degrees down to 0, through the bottom (90 degrees)");
        Assert.AreEqual((2_000.0, 100.0), (s[4].X3, s[4].Y3));
        Assert.AreEqual(0.0, s[3].Y3, Tolerance, "the second arc swings from 180 degrees up to 360, through the top (270 degrees)");
        Assert.AreEqual(800.0, s[6].Y3, Tolerance);
        Assert.AreEqual(1_000.0, s[8].Y3, Tolerance);
        IsSegment(s[5], SegmentKind.LineTo, 2_000, 900);
        Assert.AreEqual((1_000.0, 900.0), (s[7].X3, s[7].Y3));
        Assert.AreEqual((0.0, 900.0), (s[9].X3, s[9].Y3));
        Assert.AreEqual(SegmentKind.Close, s[10].Kind);
        Assert.AreEqual(new EvaluatedRect(0, 0, 2_000, 1_000), g.PathBounds);
    }

    [TestMethod]
    public void Preset_FlowChartProcess_ScalesItsUnitPathToTheFrame()
    {
        EvaluatedGeometry g = Evaluate(PresetShape.FlowChartProcess, 3_000, 2_000);

        IReadOnlyList<EvaluatedSegment> s = g.Paths.Single().Segments;
        IsSegment(s[0], SegmentKind.MoveTo, 0, 0);
        IsSegment(s[1], SegmentKind.LineTo, 3_000, 0);
        IsSegment(s[2], SegmentKind.LineTo, 3_000, 2_000);
        IsSegment(s[3], SegmentKind.LineTo, 0, 2_000);
    }

    [TestMethod]
    public void Preset_Unknown_EvaluatesAsRect()
    {
        EvaluatedGeometry unknown = GeometryEvaluator.Evaluate(new PresetGeometry(PresetShape.Unknown, [], "fancyShape"), new Length(100), new Length(50));
        EvaluatedGeometry rect = Evaluate(PresetShape.Rectangle, 100, 50);

        CollectionAssert.AreEqual(rect.Paths[0].Segments.ToArray(), unknown.Paths[0].Segments.ToArray());
    }

    [TestMethod]
    public void EveryPreset_EvaluatesToFiniteBoundedPathsAtTheSizesOfTRSHP001()
    {
        (long W, long H)[] sizes = [(914_400, 914_400), (2_743_200, 914_400), (914_400, 2_743_200), (0, 914_400)];
        foreach (PresetShape preset in Enum.GetValues<PresetShape>())
        {
            foreach ((long w, long h) in sizes)
            {
                EvaluatedGeometry g = Evaluate(preset, w, h);

                Assert.IsNotEmpty(g.Paths, preset.ToString());
                foreach (EvaluatedPath path in g.Paths)
                {
                    Assert.AreEqual(SegmentKind.MoveTo, path.Segments[0].Kind, preset.ToString());
                }

                EvaluatedRect b = g.PathBounds;
                Assert.IsTrue(b.Left <= b.Right && b.Top <= b.Bottom, preset.ToString());
            }
        }
    }

    [TestMethod]
    public void Evaluate_IsPureAndDeterministic()
    {
        var geometry = PresetGeometry.Create(PresetShape.CircularArrow);

        EvaluatedGeometry first = GeometryEvaluator.Evaluate(geometry, new Length(2_743_200), new Length(914_400));
        EvaluatedGeometry second = GeometryEvaluator.Evaluate(geometry, new Length(2_743_200), new Length(914_400));

        Assert.HasCount(first.Paths.Count, second.Paths);
        for (int i = 0; i < first.Paths.Count; i++)
        {
            CollectionAssert.AreEqual(first.Paths[i].Segments.ToArray(), second.Paths[i].Segments.ToArray());
        }

        Assert.AreEqual(first.PathBounds, second.PathBounds);
    }

    [TestMethod]
    public void GetGuide_ReturnsBuiltInsAdjustValuesAndGuides()
    {
        EvaluatedGeometry g = Evaluate(PresetShape.RoundRectangle, 2_000, 1_000);

        Assert.AreEqual(1_000.0, g.GetGuide("hc"));
        Assert.AreEqual(16_667.0, g.GetGuide("adj"));
        Assert.AreEqual(166.67, g.GetGuide("x1"), 1e-9);
        Assert.Throws<ArgumentException>(() => g.GetGuide("nope"));
        Assert.Throws<ArgumentNullException>(() => g.GetGuide(null!));
    }

    [TestMethod]
    public void Evaluate_RejectsNullGeometry()
    {
        Assert.Throws<ArgumentNullException>(() => GeometryEvaluator.Evaluate(null!, Length.Zero, Length.Zero));
    }

    // ------------------------------------------------------------------ bounds

    [TestMethod]
    public void Bounds_IncludeBezierExtremaButNotControlPoints()
    {
        CompiledPath path = Path(
            0,
            0,
            (PathCommandKind.MoveTo, [L(0), L(0)]),
            (PathCommandKind.CubicBezierTo, [L(0), L(100), L(100), L(100), L(100), L(0)]),
            (PathCommandKind.QuadraticBezierTo, [L(150), L(-100), L(200), L(0)]),
            (PathCommandKind.CubicBezierTo, [L(300), L(0), L(300), L(0), L(200), L(0)]));
        var body = GeometryBody.Create([], [], null, [path]);
        Span<double> slots = stackalloc double[BuiltInGuides.Count];

        PathEvaluator.Evaluate(body, slots, 0, 0, default, out EvaluatedRect bounds);

        // The cubic peaks at y = 75 (t = 0.5), the quadratic dips to y = −50, and the last cubic turns back before its control point at x = 300.
        // The last cubic, (200, 300, 300, 200) in x, turns back at t = 0.5, x = 275.
        AreClose(0, bounds.Left, "left");
        AreClose(-50, bounds.Top, "top");
        AreClose(275, bounds.Right, "right");
        AreClose(75, bounds.Bottom, "bottom");
        Assert.IsLessThan(300.0, bounds.Right);
    }

    [TestMethod]
    public void Bounds_OfNoSegment_AreEmpty()
    {
        var body = GeometryBody.Create([], [], null, []);

        EvaluatedPath[] paths = PathEvaluator.Evaluate(body, [], 10, 10, default, out EvaluatedRect bounds);

        Assert.IsEmpty(paths);
        Assert.AreEqual(EvaluatedRect.Empty, bounds);
        Assert.AreEqual(0.0, bounds.Width);
        Assert.AreEqual(0.0, bounds.Height);
    }

    // ------------------------------------------------------------------ paths that are not finite

    [TestMethod]
    public void NonFinitePaths_AreDroppedAndReportedOncePerShape()
    {
        // g5 overflows to +infinity: (2^40)^32 is beyond the range of a double.
        GeometryGuide[] guides =
        [
            new("g1", GuideFormula.Parse("*/ 1099511627776 1099511627776 1")),
            new("g2", GuideFormula.Parse("*/ g1 g1 1")),
            new("g3", GuideFormula.Parse("*/ g2 g2 1")),
            new("g4", GuideFormula.Parse("*/ g3 g3 1")),
            new("g5", GuideFormula.Parse("*/ g4 g4 1")),
        ];
        var program = GuideProgram.Compile([], guides);
        Assert.IsTrue(program.TryGetSlot("g5", out int infinite));
        CompiledPath bad = Path(0, 0, (PathCommandKind.MoveTo, [GuideOperand.At(infinite), L(0)]), (PathCommandKind.LineTo, [L(1), L(1)]));
        CompiledPath alsoBad = Path(0, 0, (PathCommandKind.MoveTo, [L(0), L(0)]), (PathCommandKind.ArcTo, [L(10), GuideOperand.At(infinite), L(0), L(5_400_000)]));
        CompiledPath good = Path(0, 0, (PathCommandKind.MoveTo, [L(1), L(2)]), (PathCommandKind.LineTo, [L(3), L(4)]));
        var body = GeometryBody.Create([], [], null, [bad, good, alsoBad]);
        var sink = new CollectingDiagnosticsSink();
        var context = new GeometryEvaluationContext(new DiagnosticsReporter(sink), elementRef: "/slides/1/shapes/7");

        EvaluatedGeometry g = GeometryEvaluator.EvaluateDefinition(program, body, 100, 100, null, context);

        Assert.IsTrue(double.IsPositiveInfinity(g.GetGuide("g5")));
        EvaluatedPath kept = g.Paths.Single();
        IsSegment(kept.Segments[0], SegmentKind.MoveTo, 1, 2);
        Assert.AreEqual(new EvaluatedRect(1, 2, 3, 4), g.PathBounds);
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual(NonFinite, diagnostic.Code.Value);
        Assert.AreEqual("/slides/1/shapes/7", diagnostic.ElementRef);
    }

    [TestMethod]
    public void GuideLimitExceeded_GivesEmptyGeometry()
    {
        GeometryGuide[] guides = [new("a", GuideFormula.Parse("val 1")), new("b", GuideFormula.Parse("val 2"))];
        var program = GuideProgram.Compile([], guides);
        var body = GeometryBody.Create([], [], null, [Path(0, 0, (PathCommandKind.MoveTo, [L(1), L(2)]))]);
        var sink = new CollectingDiagnosticsSink();
        var context = new GeometryEvaluationContext(new DiagnosticsReporter(sink), limits: new ResourceLimits { MaxGeometryGuides = 1 });

        EvaluatedGeometry g = GeometryEvaluator.EvaluateDefinition(program, body, 100, 100, null, context);

        Assert.IsEmpty(g.Paths);
        Assert.AreEqual(EvaluatedRect.Empty, g.PathBounds);
        Assert.AreEqual("PS0907", sink.Diagnostics.Single().Code.Value);
    }
}
