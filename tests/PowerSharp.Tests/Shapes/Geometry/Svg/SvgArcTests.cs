// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry.Svg;

/// <summary>
/// The conversion of SVG elliptical arcs to cubic Béziers (<see cref="SvgArcToCubics"/>, T09.22.02, FR-SHP-165) by SVG 1.1 Appendix F.6. The
/// expected points are not taken from the code: arcs are described by their centre, radii, rotation and angles, written to the endpoint form with
/// the parametric equation of the ellipse (F.6.3), converted, and every point of the cubics is checked against the equation of that ellipse and its
/// parametric angle against the sweep; the four flag combinations have the centres and apexes worked out by hand from the geometry of a chord
/// of 10 and a radius of 6 (centres at 5 ± √11).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-165")]
public sealed class SvgArcTests
{
    private const int SamplesPerPiece = 64;

    // A converted arc: what it became, the start point and the pieces.
    private sealed record Converted(SvgArcOutcome Outcome, double StartX, double StartY, SvgCubic[] Pieces);

    private static Converted Convert(double x0, double y0, double rx, double ry, double rotation, bool large, bool sweep, double x, double y)
    {
        Span<SvgCubic> buffer = stackalloc SvgCubic[SvgArcToCubics.MaxPieces];
        SvgArcOutcome outcome = SvgArcToCubics.Convert(x0, y0, rx, ry, rotation, large, sweep, x, y, buffer, out int count);
        return new Converted(outcome, x0, y0, buffer[..count].ToArray());
    }

    // Points of the chain of cubics, by de Casteljau's evaluation at SamplesPerPiece + 1 parameters of every piece.
    private static List<(double X, double Y)> Sample(Converted arc)
    {
        var points = new List<(double X, double Y)>();
        double px = arc.StartX;
        double py = arc.StartY;
        foreach (SvgCubic piece in arc.Pieces)
        {
            for (int i = 0; i <= SamplesPerPiece; i++)
            {
                double t = (double)i / SamplesPerPiece;
                double u = 1.0 - t;
                points.Add((
                    (u * u * u * px) + (3 * u * u * t * piece.X1) + (3 * u * t * t * piece.X2) + (t * t * t * piece.X),
                    (u * u * u * py) + (3 * u * u * t * piece.Y1) + (3 * u * t * t * piece.Y2) + (t * t * t * piece.Y)));
            }

            px = piece.X;
            py = piece.Y;
        }

        return points;
    }

    // F.6.3: the endpoint form of an arc given by its centre, radii, rotation (degrees), start angle (degrees) and sweep (degrees, signed).
    private static (double X0, double Y0, double X, double Y, bool Large, bool Sweep) EndpointForm(double cx, double cy, double rx, double ry, double phiDegrees, double theta1Degrees, double deltaDegrees)
    {
        double phi = phiDegrees * Math.PI / 180.0;
        (double x0, double y0) = OnEllipse(cx, cy, rx, ry, phi, theta1Degrees * Math.PI / 180.0);
        (double x, double y) = OnEllipse(cx, cy, rx, ry, phi, (theta1Degrees + deltaDegrees) * Math.PI / 180.0);
        return (x0, y0, x, y, Math.Abs(deltaDegrees) > 180.0, deltaDegrees > 0.0);
    }

    private static (double X, double Y) OnEllipse(double cx, double cy, double rx, double ry, double phi, double t)
    {
        return (
            cx + (Math.Cos(phi) * rx * Math.Cos(t)) - (Math.Sin(phi) * ry * Math.Sin(t)),
            cy + (Math.Sin(phi) * rx * Math.Cos(t)) + (Math.Cos(phi) * ry * Math.Sin(t)));
    }

    // The left side of the ellipse equation as a distance factor: 1 on the ellipse, sqrt((x'/rx)^2 + (y'/ry)^2) for the point in the frame of the ellipse.
    private static double EllipseFactor(double px, double py, double cx, double cy, double rx, double ry, double phiDegrees)
    {
        double phi = phiDegrees * Math.PI / 180.0;
        double dx = px - cx;
        double dy = py - cy;
        double xr = (Math.Cos(phi) * dx) + (Math.Sin(phi) * dy);
        double yr = (-Math.Sin(phi) * dx) + (Math.Cos(phi) * dy);
        return Math.Sqrt(((xr / rx) * (xr / rx)) + ((yr / ry) * (yr / ry)));
    }

    // The parametric angle of a point of the ellipse, in radians.
    private static double ParametricAngle(double px, double py, double cx, double cy, double rx, double ry, double phiDegrees)
    {
        double phi = phiDegrees * Math.PI / 180.0;
        double dx = px - cx;
        double dy = py - cy;
        double xr = (Math.Cos(phi) * dx) + (Math.Sin(phi) * dy);
        double yr = (-Math.Sin(phi) * dx) + (Math.Cos(phi) * dy);
        return Math.Atan2(yr / ry, xr / rx);
    }

    // ---- The four flag combinations, worked out by hand ----

    // A chord from (0, 0) to (10, 0) and radius 6: the circle's centres are (5, ±√11) and the arcs below have sweeps of 112.887° (small) and 247.113° (large).
    [TestMethod]
    [DataRow(false, true, 3.3166247903554, -2.6833752096446, true, 3, DisplayName = "small arc, positive sweep: centre below the chord, apex above it")]
    [DataRow(true, true, -3.3166247903554, -9.3166247903554, true, 6, DisplayName = "large arc, positive sweep: centre above the chord, apex far above it")]
    [DataRow(false, false, -3.3166247903554, 2.6833752096446, false, 3, DisplayName = "small arc, negative sweep: centre above the chord, apex below it")]
    [DataRow(true, false, 3.3166247903554, 9.3166247903554, false, 6, DisplayName = "large arc, negative sweep: centre below the chord, apex far below it")]
    public void Flags_ChooseTheCentreTheDirectionAndTheLengthOfTheArc(bool large, bool sweep, double centreY, double apexY, bool apexIsMinimum, int pieces)
    {
        Converted arc = Convert(0, 0, 6, 6, 0, large, sweep, 10, 0);

        Assert.AreEqual(SvgArcOutcome.Curves, arc.Outcome);
        Assert.HasCount(pieces, arc.Pieces, "112.887 degrees need 3 pieces of at most 45, 247.113 degrees need 6.");
        List<(double X, double Y)> points = Sample(arc);
        foreach ((double x, double y) in points)
        {
            Assert.AreEqual(6.0, Math.Sqrt(((x - 5) * (x - 5)) + ((y - centreY) * (y - centreY))), 6e-5);
        }

        double extreme = apexIsMinimum ? points.Min(static p => p.Y) : points.Max(static p => p.Y);
        Assert.AreEqual(apexY, extreme, 1e-3);
        SvgCubic last = arc.Pieces[^1];
        Assert.AreEqual(10.0, last.X, "The end point is the one written, exactly.");
        Assert.AreEqual(0.0, last.Y);
    }

    [TestMethod]
    [DataRow(true, -5.0, true)]
    [DataRow(false, 5.0, false)]
    public void Radii_ThatJustSpanTheChord_GiveASemicircleOnThatSideOfTheSweep(bool sweep, double apexY, bool apexIsMinimum)
    {
        Converted arc = Convert(0, 0, 5, 5, 0, false, sweep, 10, 0);

        Assert.HasCount(4, arc.Pieces, "180 degrees are 4 pieces of 45.");
        List<(double X, double Y)> points = Sample(arc);
        foreach ((double x, double y) in points)
        {
            Assert.AreEqual(5.0, Math.Sqrt(((x - 5) * (x - 5)) + (y * y)), 5e-5);
        }

        Assert.AreEqual(apexY, apexIsMinimum ? points.Min(static p => p.Y) : points.Max(static p => p.Y), 1e-3);
        Assert.AreEqual(5.0, arc.Pieces[1].X, 1e-9, "The second piece ends at the apex.");
        Assert.AreEqual(apexY, arc.Pieces[1].Y, 1e-9);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Radii_TooSmall_AreScaledUpSoTheCentreIsTheMiddleOfTheChord(bool large)
    {
        // F.6.6: radii 1 and 1 for a chord of 10 are scaled by sqrt(Λ) = 5 to a circle of radius 5 centred on (5, 0), whatever the large-arc flag.
        Converted arc = Convert(0, 0, 1, 1, 0, large, true, 10, 0);

        Assert.HasCount(4, arc.Pieces);
        List<(double X, double Y)> points = Sample(arc);
        foreach ((double x, double y) in points)
        {
            Assert.AreEqual(5.0, Math.Sqrt(((x - 5) * (x - 5)) + (y * y)), 5e-5);
        }

        Assert.AreEqual(-5.0, points.Min(static p => p.Y), 1e-3);
    }

    [TestMethod]
    public void Radii_TooSmallInOneDirection_KeepTheirRatio()
    {
        // rx 3, ry 1 for the chord (0, 0) to (10, 0): Λ = (5/3)^2, so the radii become 5 and 5/3 and the centre (5, 0).
        Converted arc = Convert(0, 0, 3, 1, 0, false, true, 10, 0);

        List<(double X, double Y)> points = Sample(arc);
        foreach ((double x, double y) in points)
        {
            Assert.AreEqual(1.0, Math.Sqrt((((x - 5) / 5) * ((x - 5) / 5)) + ((y / (5.0 / 3.0)) * (y / (5.0 / 3.0)))), 1e-5);
        }

        Assert.AreEqual(-5.0 / 3.0, points.Min(static p => p.Y), 1e-3);
    }

    [TestMethod]
    public void Radii_TooSmallForARotatedChord_AreScaledByTheRotatedChord()
    {
        // The chord (0, 0) to (0, 10) is along the y axis; with the ellipse rotated by 90 degrees its x' axis lies along it and the radii are
        // rx 2 (along y) and ry 7 (along x). Λ = (5/2)^2, so the radii become 5 and 17.5 and the centre is (0, 5): a half ellipse reaching x = ±17.5.
        Converted arc = Convert(0, 0, 2, 7, 90, false, true, 0, 10);

        List<(double X, double Y)> points = Sample(arc);
        foreach ((double x, double y) in points)
        {
            Assert.AreEqual(1.0, Math.Sqrt(((x / 17.5) * (x / 17.5)) + (((y - 5) / 5) * ((y - 5) / 5))), 1e-5);
        }

        // The start is at parametric angle 180 degrees of the rotated ellipse (x' along +y, y' along -x); the positive sweep passes 270 degrees, which is the point (17.5, 5).
        Assert.AreEqual(17.5, points.Max(static p => p.X), 1e-3);
        Assert.IsGreaterThanOrEqualTo(-1e-6, points.Min(static p => p.X), "The arc stays on the +x side.");
    }

    // ---- Left out, lines, signs ----

    [TestMethod]
    public void EqualEndPoints_LeaveTheArcOut()
    {
        Converted arc = Convert(3, 4, 5, 6, 30, true, true, 3, 4);

        Assert.AreEqual(SvgArcOutcome.Omitted, arc.Outcome);
        Assert.IsEmpty(arc.Pieces);
    }

    [TestMethod]
    [DataRow(0.0, 5.0)]
    [DataRow(5.0, 0.0)]
    [DataRow(0.0, 0.0)]
    [DataRow(-0.0, -3.0)]
    public void ARadiusOfZero_MakesALine(double rx, double ry)
    {
        Converted arc = Convert(0, 0, rx, ry, 17, true, false, 10, 3);

        Assert.AreEqual(SvgArcOutcome.Line, arc.Outcome);
        Assert.IsEmpty(arc.Pieces);
    }

    [TestMethod]
    public void EqualEndPointsWithAZeroRadius_LeaveTheArcOutBeforeItBecomesALine()
    {
        Assert.AreEqual(SvgArcOutcome.Omitted, Convert(1, 1, 0, 0, 0, false, false, 1, 1).Outcome, "F.6.2 tests the end points first.");
    }

    [TestMethod]
    [DataRow(-6.0, 6.0)]
    [DataRow(6.0, -6.0)]
    [DataRow(-6.0, -6.0)]
    public void NegativeRadii_AreTheirAbsoluteValues(double rx, double ry)
    {
        Converted positive = Convert(0, 0, 6, 6, 0, true, true, 10, 0);
        Converted negative = Convert(0, 0, rx, ry, 0, true, true, 10, 0);

        CollectionAssert.AreEqual(positive.Pieces, negative.Pieces);
    }

    [TestMethod]
    public void NotFiniteValues_AreALineSoTheCallerSeesTheEndPoint()
    {
        Assert.AreEqual(SvgArcOutcome.Line, Convert(0, 0, double.NaN, 5, 0, false, false, 1, 1).Outcome);
        Assert.AreEqual(SvgArcOutcome.Line, Convert(0, 0, 5, 5, double.PositiveInfinity, false, false, 1, 1).Outcome);
        Assert.AreEqual(SvgArcOutcome.Line, Convert(0, 0, 5, 5, 0, false, false, double.NaN, 1).Outcome);
    }

    [TestMethod]
    public void ASpanThatIsTooShort_IsRejected()
    {
        Assert.Throws<ArgumentException>(() => SvgArcToCubics.Convert(0, 0, 5, 5, 0, false, false, 10, 0, new SvgCubic[SvgArcToCubics.MaxPieces - 1], out _));
    }

    // ---- Arcs described by their centre, checked against the equation of the ellipse and the sweep ----

    // centre x, y, radii, rotation, start angle and signed sweep, all in degrees
    [TestMethod]
    [DataRow(0.0, 0.0, 10.0, 10.0, 0.0, 0.0, 90.0, DisplayName = "quarter circle")]
    [DataRow(0.0, 0.0, 10.0, 10.0, 0.0, 0.0, -90.0, DisplayName = "quarter circle, negative sweep")]
    [DataRow(20.0, 30.0, 10.0, 4.0, 30.0, 20.0, 100.0, DisplayName = "rotated 30 degrees, small arc")]
    [DataRow(50.0, -40.0, 25.0, 8.0, -45.0, 200.0, -250.0, DisplayName = "rotated -45 degrees, large negative arc")]
    [DataRow(-10.0, 7.0, 3.0, 12.0, 90.0, 300.0, 120.0, DisplayName = "rotated 90 degrees, past the zero of the angle")]
    [DataRow(0.0, 0.0, 50.0, 20.0, 135.0, -30.0, 330.0, DisplayName = "rotated 135 degrees, nearly a full turn")]
    [DataRow(0.0, 0.0, 50.0, 20.0, 135.0, 10.0, -359.0, DisplayName = "rotated 135 degrees, nearly a full negative turn")]
    [DataRow(4.0, 4.0, 7.0, 3.0, 737.0, 10.0, -170.0, DisplayName = "rotation beyond a full turn (737 = 17 degrees)")]
    [DataRow(4.0, 4.0, 7.0, 3.0, -343.0, 10.0, -170.0, DisplayName = "negative rotation (-343 = 17 degrees)")]
    [DataRow(5.0, 5.0, 1000.0, 0.001, 15.0, 10.0, 200.0, DisplayName = "very flat ellipse, 1000 by 0.001")]
    [DataRow(5.0, 5.0, 0.001, 1000.0, 15.0, 10.0, 200.0, DisplayName = "very narrow ellipse, 0.001 by 1000")]
    [DataRow(1e6, -1e6, 2.5e5, 1e5, 60.0, 100.0, 220.0, DisplayName = "far from the origin")]
    [DataRow(0.0, 0.0, 30.0, 30.0, 0.0, 0.0, 180.0, DisplayName = "semicircle (both flags describe it)")]
    [DataRow(0.0, 0.0, 30.0, 12.0, 0.0, 0.0, 179.0, DisplayName = "just under a half ellipse")]
    [DataRow(0.0, 0.0, 30.0, 12.0, 0.0, 0.0, 181.0, DisplayName = "just over a half ellipse")]
    public void Arc_FromACentreForm_LiesOnTheEllipseAndSweepsTheAngle(double cx, double cy, double rx, double ry, double phi, double theta1, double delta)
    {
        (double x0, double y0, double x, double y, bool large, bool sweep) = EndpointForm(cx, cy, rx, ry, phi, theta1, delta);

        Converted arc = Convert(x0, y0, rx, ry, phi, large, sweep, x, y);

        Assert.AreEqual(SvgArcOutcome.Curves, arc.Outcome);
        Assert.IsLessThanOrEqualTo(SvgArcToCubics.MaxPieces, arc.Pieces.Length);
        Assert.IsGreaterThanOrEqualTo((int)Math.Ceiling(Math.Abs(delta) / 45.0 - 1e-6), arc.Pieces.Length, "At most 45 degrees of parametric angle per piece.");
        SvgCubic last = arc.Pieces[^1];
        Assert.AreEqual(x, last.X, "The end point is the one written.");
        Assert.AreEqual(y, last.Y);

        List<(double X, double Y)> points = Sample(arc);
        double previous = ParametricAngle(points[0].X, points[0].Y, cx, cy, rx, ry, phi);
        double travelled = 0.0;
        foreach ((double px, double py) in points)
        {
            Assert.AreEqual(1.0, EllipseFactor(px, py, cx, cy, rx, ry, phi), 2e-5, $"The point ({px}, {py}) is off the ellipse.");
            double angle = ParametricAngle(px, py, cx, cy, rx, ry, phi);
            double step = angle - previous;
            step -= 2.0 * Math.PI * Math.Round(step / (2.0 * Math.PI));
            Assert.IsTrue(step * delta >= -1e-7, "The arc turns in the direction of the sweep and never back.");
            travelled += step;
            previous = angle;
        }

        Assert.AreEqual(delta * Math.PI / 180.0, travelled, 2e-4, "The parametric angle travelled is the sweep.");
    }

    [TestMethod]
    public void Arc_ThatStartsAndEndsApartButAlmostCloses_UsesTheMostPieces()
    {
        // The start angle 0 and a sweep of 359.999 degrees: the end point is 0.001 degrees short of the start, the large arc is almost the whole ellipse.
        (double x0, double y0, double x, double y, bool large, bool sweep) = EndpointForm(0, 0, 10, 4, 20, 0, 359.999);

        Converted arc = Convert(x0, y0, 10, 4, 20, large, sweep, x, y);

        Assert.HasCount(SvgArcToCubics.MaxPieces, arc.Pieces);
    }

    [TestMethod]
    public void Arc_PiecesJoinWithTheTangentOfTheEllipse()
    {
        // Each piece ends where the next begins, and the control points on both sides of a joint are collinear with it (tangent continuity).
        (double x0, double y0, double x, double y, bool large, bool sweep) = EndpointForm(3, 2, 20, 9, 40, 15, 260);
        Converted arc = Convert(x0, y0, 20, 9, 40, large, sweep, x, y);

        double px = arc.StartX;
        double py = arc.StartY;
        for (int i = 0; i < arc.Pieces.Length - 1; i++)
        {
            SvgCubic piece = arc.Pieces[i];
            SvgCubic next = arc.Pieces[i + 1];
            double cross = ((piece.X - piece.X2) * (next.Y1 - piece.Y)) - ((piece.Y - piece.Y2) * (next.X1 - piece.X));
            Assert.AreEqual(0.0, cross, 1e-9 * 20 * 20, $"The joint after piece {i} has a kink.");
            px = piece.X;
            py = piece.Y;
        }

        Assert.IsTrue(double.IsFinite(px) && double.IsFinite(py));
    }

    // ---- Huge and tiny numbers ----

    [TestMethod]
    public void Arc_ScaledByAPowerOfTwo_IsTheSameArcScaled()
    {
        Converted baseArc = Convert(3, 4, 7, 4, 25, true, true, -5, 2);

        foreach (int power in new[] { 900, -900, 1000, -1000, 100 })
        {
            double s = Math.ScaleB(1.0, power);
            Converted scaled = Convert(3 * s, 4 * s, 7 * s, 4 * s, 25, true, true, -5 * s, 2 * s);

            Assert.AreEqual(baseArc.Pieces.Length, scaled.Pieces.Length, $"2^{power}");
            for (int i = 0; i < baseArc.Pieces.Length; i++)
            {
                SvgCubic expected = baseArc.Pieces[i];
                SvgCubic actual = scaled.Pieces[i];
                Assert.AreEqual(expected.X1 * s, actual.X1, Math.Abs(expected.X1 * s) * 1e-12, $"2^{power}, piece {i}");
                Assert.AreEqual(expected.Y1 * s, actual.Y1, Math.Abs(expected.Y1 * s) * 1e-12);
                Assert.AreEqual(expected.X2 * s, actual.X2, Math.Abs(expected.X2 * s) * 1e-12);
                Assert.AreEqual(expected.Y2 * s, actual.Y2, Math.Abs(expected.Y2 * s) * 1e-12);
                Assert.AreEqual(expected.X * s, actual.X, Math.Abs(expected.X * s) * 1e-12);
                Assert.AreEqual(expected.Y * s, actual.Y, Math.Abs(expected.Y * s) * 1e-12);
            }
        }
    }

    [TestMethod]
    [DataRow(1e150)]
    [DataRow(1e300)]
    [DataRow(1e-150)]
    [DataRow(1e-300)]
    public void Arc_AtHugeAndTinyScales_LiesOnTheScaledEllipse(double scale)
    {
        // The centre form is made at the scale itself: centre (2, -1) * s, radii (9, 5) * s, rotation 70 degrees, from 40 to 40 + 215 degrees.
        double cx = 2 * scale;
        double cy = -1 * scale;
        (double x0, double y0, double x, double y, bool large, bool sweep) = EndpointForm(cx, cy, 9 * scale, 5 * scale, 70, 40, 215);

        Converted arc = Convert(x0, y0, 9 * scale, 5 * scale, 70, large, sweep, x, y);

        Assert.AreEqual(SvgArcOutcome.Curves, arc.Outcome);
        foreach ((double px, double py) in Sample(arc))
        {
            Assert.AreEqual(1.0, EllipseFactor(px / scale, py / scale, cx / scale, cy / scale, 9, 5, 70), 3e-5);
        }
    }

    [TestMethod]
    public void Arc_WithAHugeCentreOffset_StaysOnTheEllipse()
    {
        // Centre (1e9, -2e9), radii 4e8 and 1e8: the points are within 1e-6 of relative precision of the ellipse.
        (double x0, double y0, double x, double y, bool large, bool sweep) = EndpointForm(1e9, -2e9, 4e8, 1e8, 10, 30, 140);

        Converted arc = Convert(x0, y0, 4e8, 1e8, 10, large, sweep, x, y);

        foreach ((double px, double py) in Sample(arc))
        {
            Assert.AreEqual(1.0, EllipseFactor(px, py, 1e9, -2e9, 4e8, 1e8, 10), 2e-5);
        }
    }

    [TestMethod]
    public void Arc_WithAHugeRadiusAndAShortChord_IsAlmostALine()
    {
        // Radius 1e50 for a chord of 10: the sagitta is 10^2 / (8e50), below anything a double can add to the line.
        Converted arc = Convert(0, 0, 1e50, 1e50, 0, false, true, 10, 0);

        Assert.AreEqual(SvgArcOutcome.Curves, arc.Outcome);
        Assert.HasCount(1, arc.Pieces, "The sweep is tiny, so one piece.");
        foreach ((double x, double y) in Sample(arc))
        {
            Assert.IsTrue(x >= -1e-9 && x <= 10 + 1e-9, $"x {x}");
            Assert.AreEqual(0.0, y, 1e-9);
        }
    }

    [TestMethod]
    public void Arc_WithARadiusBeyondAnyChordAsASmallArc_IsALine()
    {
        // The chord of 10 is below 1e-100 of the radius 1e300.
        Assert.AreEqual(SvgArcOutcome.Line, Convert(0, 0, 1e300, 1e300, 0, false, true, 10, 0).Outcome);
    }

    [TestMethod]
    public void Arc_WithAHugeRadiusAndAShortChordAsTheLargeArc_IsFiniteAndEndsAtTheEndPoint()
    {
        Converted arc = Convert(0, 0, 1e300, 1e300, 0, true, true, 10, 0);

        Assert.AreEqual(SvgArcOutcome.Curves, arc.Outcome);
        foreach (SvgCubic piece in arc.Pieces)
        {
            Assert.IsTrue(double.IsFinite(piece.X1) && double.IsFinite(piece.Y1) && double.IsFinite(piece.X2) && double.IsFinite(piece.Y2));
        }

        Assert.AreEqual(10.0, arc.Pieces[^1].X);
        Assert.AreEqual(0.0, arc.Pieces[^1].Y);
    }

    [TestMethod]
    public void Arc_WithAShortChordAndASmallRadius_IsAccurateAtTheSameScale()
    {
        // Chord 1e-6 on a circle of radius 1: the arc is within 1e-12 of the circle through both points (the sagitta is 1.25e-13).
        (double x0, double y0, double x, double y, bool large, bool sweep) = EndpointForm(0, 0, 1, 1, 0, 90, 1e-6 * 180 / Math.PI);

        Converted arc = Convert(x0, y0, 1, 1, 0, large, sweep, x, y);

        Assert.HasCount(1, arc.Pieces);
        foreach ((double px, double py) in Sample(arc))
        {
            Assert.AreEqual(1.0, Math.Sqrt((px * px) + (py * py)), 1e-12);
        }
    }

    [TestMethod]
    public void Arc_WhoseChordIsNegligibleAgainstTheRadius_IsALine()
    {
        // 5e-324 is the least positive double; against a radius of 1 the chord is below 1e-100.
        Assert.AreEqual(SvgArcOutcome.Line, Convert(0, 0, 1, 1, 0, false, true, 5e-324, 0).Outcome);
    }

    [TestMethod]
    public void Arc_WithAnExtremelyFlatRadius_StaysFiniteAndEndsAtTheEndPoint()
    {
        // ry 1e-200 against rx 1: raised to 1e-100 of the scale; the arc is a flat half ellipse.
        Converted arc = Convert(0, 0, 1, 1e-200, 0, false, true, 2, 0);

        Assert.AreEqual(SvgArcOutcome.Curves, arc.Outcome);
        foreach ((double x, double y) in Sample(arc))
        {
            Assert.IsTrue(x >= -1e-9 && x <= 2 + 1e-9, $"x {x}");
            Assert.AreEqual(0.0, y, 1e-90);
        }

        Assert.AreEqual(2.0, arc.Pieces[^1].X);
    }

    [TestMethod]
    public void Arc_AtTheLimitsOfTheDouble_DoesNotThrowAndGivesFiniteOrInfiniteValues()
    {
        // A chord from -1.7e308 to 1.7e308 does not overflow in the half chord; the points beyond the range become infinite and are the caller's to refuse.
        Converted arc = Convert(-1.7e308, 0, 1.7e308, 1.7e308, 0, false, true, 1.7e308, 0);

        Assert.AreEqual(SvgArcOutcome.Curves, arc.Outcome);
        Assert.AreEqual(1.7e308, arc.Pieces[^1].X);
    }

    [TestMethod]
    public void Arc_IsTheSameOnEveryRun()
    {
        Converted first = Convert(1, 2, 30, 12, 33, true, false, 40, -9);
        Converted second = Convert(1, 2, 30, 12, 33, true, false, 40, -9);

        CollectionAssert.AreEqual(first.Pieces, second.Pieces);
    }
}
