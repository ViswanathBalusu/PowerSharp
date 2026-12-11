// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of <see cref="MotionPointTypes"/>, <see cref="MotionPathBuilder"/> and of <see cref="MotionPath.Reverse"/>,
/// <see cref="MotionPath.Transform(Matrix3x2)"/> and <see cref="MotionPath.Bounds"/> (T20.07.02, chapter 20 section 6.8, FR-ANI-232,
/// FR-ANI-234).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-232")]
[Requirement("FR-ANI-234")]
public sealed class MotionPathBuilderTests
{
    private const double Tight = 1e-12;

    private static SlidePoint P(double x, double y)
    {
        return new SlidePoint(x, y);
    }

    private static void AssertPoint(SlidePoint expected, SlidePoint actual, double delta = Tight, string? message = null)
    {
        Assert.AreEqual(expected.X, actual.X, delta, message);
        Assert.AreEqual(expected.Y, actual.Y, delta, message);
    }

    private static SlidePoint Last(MotionPathSegment segment)
    {
        return segment.Points[^1];
    }

    // ---- Point types (FR-ANI-232) ----

    [TestMethod]
    public void PointTypes_EveryLetterMapsBothWays()
    {
        (char Letter, MotionPointType Type)[] table =
        [
            ('A', MotionPointType.Auto),
            ('F', MotionPointType.Corner),
            ('T', MotionPointType.Straight),
            ('S', MotionPointType.Smooth),
            ('a', MotionPointType.CurveAuto),
            ('f', MotionPointType.CurveCorner),
            ('t', MotionPointType.CurveStraight),
            ('s', MotionPointType.CurveSmooth),
        ];
        foreach ((char letter, MotionPointType type) in table)
        {
            Assert.AreEqual(letter, MotionPointTypes.ToLetter(type));
            Assert.IsTrue(MotionPointTypes.TryFromLetter(letter, out MotionPointType found), letter.ToString());
            Assert.AreEqual(type, found);
        }

        Assert.AreEqual(8, Enum.GetValues<MotionPointType>().Length);
    }

    [TestMethod]
    public void PointTypes_UnknownLettersAndValuesAreRejected()
    {
        foreach (char letter in "BCDEGHIJKLMNOPQRUVWXYZbcdeghijklmnopqruvwxyz0 -?")
        {
            Assert.IsFalse(MotionPointTypes.TryFromLetter(letter, out MotionPointType type), letter.ToString());
            Assert.AreEqual(MotionPointType.Auto, type);
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPointTypes.ToLetter((MotionPointType)99));
    }

    [TestMethod]
    public void PointTypes_AreValidatedAgainstThePointCount()
    {
        Assert.IsTrue(MotionPointTypes.TryParse("AAFs", 4, out IReadOnlyList<MotionPointType>? types));
        CollectionAssert.AreEqual(
            new[] { MotionPointType.Auto, MotionPointType.Auto, MotionPointType.Corner, MotionPointType.CurveSmooth },
            types.ToArray());

        Assert.IsTrue(MotionPointTypes.TryParse(string.Empty, 0, out IReadOnlyList<MotionPointType>? none));
        Assert.IsEmpty(none);

        Assert.IsFalse(MotionPointTypes.TryParse("AAA", 4, out IReadOnlyList<MotionPointType>? shortText), "too few letters (PS2005)");
        Assert.IsNull(shortText);
        Assert.IsFalse(MotionPointTypes.TryParse("AAAAA", 4, out _), "too many letters");
        Assert.IsFalse(MotionPointTypes.TryParse("AAXA", 4, out _), "an unknown letter");
        Assert.IsFalse(MotionPointTypes.TryParse("AA A", 4, out _), "a space is not a letter");
        Assert.IsFalse(MotionPointTypes.TryParse(null, 0, out _));
        Assert.IsFalse(MotionPointTypes.TryParse(string.Empty, 2, out _));
        Assert.IsFalse(MotionPointTypes.TryParse("A", -1, out _));
    }

    [TestMethod]
    public void PointTypes_AreValidatedAgainstAPath()
    {
        var path = MotionPath.Parse("M 0 0 C 0.1 0.1 0.2 0.1 0.3 0 L 0.4 0 E");

        Assert.AreEqual(5, path.PointCount);
        Assert.IsTrue(MotionPointTypes.TryParse("AaasA", path, out IReadOnlyList<MotionPointType>? types));
        Assert.HasCount(5, types);
        Assert.IsFalse(MotionPointTypes.TryParse("AAAA", path, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => MotionPointTypes.TryParse("A", (MotionPath)null!, out _));
    }

    [TestMethod]
    public void PointTypes_FormatAndForPath()
    {
        Assert.AreEqual("AFTSa", MotionPointTypes.Format([MotionPointType.Auto, MotionPointType.Corner, MotionPointType.Straight, MotionPointType.Smooth, MotionPointType.CurveAuto]));
        Assert.AreEqual(string.Empty, MotionPointTypes.Format([]));
        Assert.ThrowsExactly<ArgumentNullException>(() => MotionPointTypes.Format(null!));

        MotionPath path = MotionPathBuilder.Bezier(P(0, 0), P(0.1, 0.1), P(0.2, 0.1), P(0.3, 0));
        Assert.AreEqual("AAAA", MotionPointTypes.ForPath(path));
        Assert.AreEqual("ssss", MotionPointTypes.ForPath(path, MotionPointType.CurveSmooth));
        Assert.IsTrue(MotionPointTypes.TryParse(MotionPointTypes.ForPath(path), path, out _));
        Assert.AreEqual("A", MotionPointTypes.ForPath(MotionPath.Parse("M 0 0 E")));
        Assert.AreEqual(string.Empty, MotionPointTypes.ForPath(MotionPath.Parse("E")));
    }

    // ---- Builders (FR-ANI-234) ----

    [TestMethod]
    public void Line_FormatsCanonically()
    {
        Assert.AreEqual("M 0 0 L 0.25 0 E", MotionPathBuilder.Line(P(0, 0), P(0.25, 0)).ToString());
        Assert.AreEqual("M 0.1 -0.2 L -0.3 0.4 E", MotionPathBuilder.Line(P(0.1, -0.2), P(-0.3, 0.4)).ToString());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathBuilder.Line(P(double.NaN, 0), P(0, 0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathBuilder.Line(P(0, 0), P(double.PositiveInfinity, 0)));
    }

    [TestMethod]
    public void Bezier_FormatsCanonically()
    {
        MotionPath path = MotionPathBuilder.Bezier(P(0, 0), P(0.1, 0.2), P(0.3, 0.2), P(0.4, 0));

        Assert.AreEqual("M 0 0 C 0.1 0.2 0.3 0.2 0.4 0 E", path.ToString());
        Assert.AreEqual(4, path.PointCount);
        Assert.AreEqual(MotionPath.Parse(path.ToString()), path, "the text parses back to the same path");
    }

    [TestMethod]
    public void Polygon_ClosedAndOpen()
    {
        SlidePoint[] corners = new[] { P(0, 0), P(0.1, 0), P(0.1, 0.1) };

        Assert.AreEqual("M 0 0 L 0.1 0 L 0.1 0.1 Z E", MotionPathBuilder.Polygon(corners).ToString());
        Assert.AreEqual("M 0 0 L 0.1 0 L 0.1 0.1 E", MotionPathBuilder.Polygon(corners, closed: false).ToString());
        Assert.AreEqual("M 0 0 L 0.5 0.5 Z E", MotionPathBuilder.Polygon([P(0, 0), P(0.5, 0.5)]).ToString());
        Assert.ThrowsExactly<ArgumentException>(() => MotionPathBuilder.Polygon([P(0, 0)]));
        Assert.ThrowsExactly<ArgumentException>(() => MotionPathBuilder.Polygon([]));
        Assert.ThrowsExactly<ArgumentNullException>(() => MotionPathBuilder.Polygon(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathBuilder.Polygon([P(0, 0), P(double.NaN, 1)]));
    }

    [TestMethod]
    public void Circle_HasFourCurvesAndClosesExactly()
    {
        MotionPath circle = MotionPathBuilder.Circle(P(0.5, 0.5), 0.25, 0.25);

        Assert.AreEqual(7, circle.Segments.Count);
        Assert.AreEqual(MotionPathCommand.MoveTo, circle.Segments[0].Command);
        for (int i = 1; i <= 4; i++)
        {
            Assert.AreEqual(MotionPathCommand.CurveTo, circle.Segments[i].Command);
        }

        Assert.AreEqual(MotionPathCommand.Close, circle.Segments[5].Command);
        Assert.AreEqual(MotionPathCommand.End, circle.Segments[6].Command);

        // Clockwise on the slide from the rightmost point: right, bottom, left, top, right.
        Assert.AreEqual(P(0.75, 0.5), circle.Segments[0].Points[0]);
        Assert.AreEqual(P(0.5, 0.75), Last(circle.Segments[1]));
        Assert.AreEqual(P(0.25, 0.5), Last(circle.Segments[2]));
        Assert.AreEqual(P(0.5, 0.25), Last(circle.Segments[3]));
        Assert.AreEqual(circle.Segments[0].Points[0], Last(circle.Segments[4]), "the last curve ends exactly at the start");

        // The control points of the first quarter: the kappa of 4/3 tan(pi/8).
        double kappa = 4.0 / 3.0 * (Math.Sqrt(2.0) - 1.0);
        AssertPoint(P(0.75, 0.5 + (0.25 * kappa)), circle.Segments[1].Points[0], Tight);
        AssertPoint(P(0.5 + (0.25 * kappa), 0.75), circle.Segments[1].Points[1], Tight);
    }

    [TestMethod]
    public void Circle_CounterClockwiseStartAngleAndEllipse()
    {
        MotionPath counter = MotionPathBuilder.Circle(P(0.5, 0.5), 0.25, 0.25, clockwise: false);
        Assert.AreEqual(P(0.5, 0.25), Last(counter.Segments[1]), "counterclockwise goes up first");
        Assert.AreEqual(P(0.25, 0.5), Last(counter.Segments[2]));

        MotionPath fromTop = MotionPathBuilder.Circle(P(0.5, 0.5), 0.25, 0.25, Angle.FromDegrees(270));
        Assert.AreEqual(P(0.5, 0.25), fromTop.Segments[0].Points[0], "270 degrees is the top");
        Assert.AreEqual(P(0.75, 0.5), Last(fromTop.Segments[1]));

        MotionPath ellipse = MotionPathBuilder.Circle(P(0.5, 0.5), 0.4, 0.1);
        Assert.AreEqual(P(0.9, 0.5), ellipse.Segments[0].Points[0]);
        Assert.AreEqual(P(0.5, 0.6), Last(ellipse.Segments[1]));
        MotionPathBounds bounds = ellipse.Bounds;
        Assert.AreEqual(0.1, bounds.Left, Tight);
        Assert.AreEqual(0.9, bounds.Right, Tight);
        Assert.AreEqual(0.4, bounds.Top, Tight);
        Assert.AreEqual(0.6, bounds.Bottom, Tight);
    }

    [TestMethod]
    public void Circle_CurvesStayCloseToTheTrueCircle()
    {
        MotionPath circle = MotionPathBuilder.Circle(P(0.3, 0.6), 0.2, 0.2, Angle.FromDegrees(33));
        SlidePoint previous = circle.Segments[0].Points[0];

        for (int s = 1; s <= 4; s++)
        {
            MotionPathSegment curve = circle.Segments[s];
            for (int step = 1; step <= 20; step++)
            {
                double t = step / 20.0;
                SlidePoint p = Bezier(previous, curve.Points[0], curve.Points[1], curve.Points[2], t);
                double radius = Math.Sqrt(Math.Pow(p.X - 0.3, 2) + Math.Pow(p.Y - 0.6, 2));

                Assert.AreEqual(0.2, radius, 0.2 * 3e-4, "segment " + s + " step " + step);
            }

            previous = curve.Points[2];
        }
    }

    private static SlidePoint Bezier(SlidePoint p0, SlidePoint p1, SlidePoint p2, SlidePoint p3, double t)
    {
        double u = 1 - t;
        return new SlidePoint(
            (u * u * u * p0.X) + (3 * u * u * t * p1.X) + (3 * u * t * t * p2.X) + (t * t * t * p3.X),
            (u * u * u * p0.Y) + (3 * u * u * t * p1.Y) + (3 * u * t * t * p2.Y) + (t * t * t * p3.Y));
    }

    [TestMethod]
    [DataRow(90, 1)]
    [DataRow(45, 1)]
    [DataRow(91, 2)]
    [DataRow(180, 2)]
    [DataRow(270, 3)]
    [DataRow(271, 4)]
    [DataRow(360, 4)]
    [DataRow(-90, 1)]
    [DataRow(-180, 2)]
    [DataRow(-360, 4)]
    public void Arc_UsesOneCurvePerQuarterTurnOrPartOfIt(int sweepDegrees, int curves)
    {
        MotionPath arc = MotionPathBuilder.Arc(P(0.5, 0.5), 0.25, 0.25, Angle.Zero, Angle.FromDegrees(sweepDegrees));

        Assert.AreEqual(curves + 2, arc.Segments.Count);
        Assert.AreEqual(MotionPathCommand.MoveTo, arc.Segments[0].Command);
        Assert.AreEqual(MotionPathCommand.End, arc.Segments[^1].Command);
        Assert.AreEqual(P(0.75, 0.5), arc.Segments[0].Points[0]);

        double radians = sweepDegrees * Math.PI / 180.0;
        AssertPoint(P(0.5 + (0.25 * Math.Cos(radians)), 0.5 + (0.25 * Math.Sin(radians))), Last(arc.Segments[^2]), Tight);
    }

    [TestMethod]
    public void Arc_QuarterTurnIsExactAtTheAxes()
    {
        MotionPath arc = MotionPathBuilder.Arc(P(0, 0), 1, 2, Angle.Zero, Angle.FromDegrees(90));
        double kappa = 4.0 / 3.0 * (Math.Sqrt(2.0) - 1.0);

        Assert.AreEqual(P(1, 0), arc.Segments[0].Points[0]);
        AssertPoint(P(1, 2 * kappa), arc.Segments[1].Points[0], 1e-15);
        AssertPoint(P(kappa, 2), arc.Segments[1].Points[1], 1e-15);
        Assert.AreEqual(P(0, 2), arc.Segments[1].Points[2]);
        MotionPath back = MotionPathBuilder.Arc(P(0, 0), 1, 2, Angle.FromDegrees(90), Angle.FromDegrees(-90));
        Assert.AreEqual(P(0, 2), back.Segments[0].Points[0]);
        Assert.AreEqual(P(1, 0), Last(back.Segments[1]));
    }

    [TestMethod]
    public void Arc_RejectsWhatCannotBeDrawn()
    {
        SlidePoint c = P(0.5, 0.5);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathBuilder.Arc(c, 0, 0.1, Angle.Zero, Angle.Quarter));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathBuilder.Arc(c, 0.1, -0.1, Angle.Zero, Angle.Quarter));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathBuilder.Arc(c, double.NaN, 0.1, Angle.Zero, Angle.Quarter));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathBuilder.Arc(c, 0.1, double.PositiveInfinity, Angle.Zero, Angle.Quarter));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathBuilder.Arc(c, 0.1, 0.1, Angle.Zero, Angle.Zero));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathBuilder.Arc(c, 0.1, 0.1, Angle.Zero, Angle.FromDegrees(361)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathBuilder.Arc(c, 0.1, 0.1, Angle.Zero, Angle.FromDegrees(-361)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathBuilder.Arc(P(double.NaN, 0), 0.1, 0.1, Angle.Zero, Angle.Quarter));
    }

    [TestMethod]
    public void Builder_AddsSegmentsAsGiven()
    {
        MotionPath path = new MotionPathBuilder()
            .MoveTo(P(0, 0))
            .LineTo(P(0.1, 0), relative: true)
            .CurveTo(P(0.05, 0.05), P(0.1, 0.05), P(0.15, 0), relative: true)
            .Close()
            .End()
            .Build();

        Assert.AreEqual("M 0 0 l 0.1 0 c 0.05 0.05 0.1 0.05 0.15 0 Z E", path.ToString());
    }

    [TestMethod]
    public void Builder_ArcContinuesFromTheCurrentPointOrJoinsWithALine()
    {
        MotionPathBuilder joined = new MotionPathBuilder().MoveTo(P(0, 0)).ArcTo(P(0.5, 0.5), 0.25, 0.25, Angle.Zero, Angle.Quarter);
        Assert.AreEqual(MotionPathCommand.LineTo, joined.Build().Segments[1].Command, "the arc starts away from the current point");

        MotionPathBuilder continued = new MotionPathBuilder().MoveTo(P(0.75, 0.5)).ArcTo(P(0.5, 0.5), 0.25, 0.25, Angle.Zero, Angle.Quarter);
        Assert.AreEqual(MotionPathCommand.CurveTo, continued.Build().Segments[1].Command, "the arc starts at the current point");
        Assert.AreEqual(2, continued.SegmentCount);

        // A second arc that follows the first without a join.
        continued.ArcTo(P(0.5, 0.5), 0.25, 0.25, Angle.Quarter, Angle.Quarter);
        Assert.AreEqual(3, continued.SegmentCount);

        // A relative move changes the current point, and so does a close.
        MotionPathBuilder relative = new MotionPathBuilder().MoveTo(P(0.5, 0.25)).MoveTo(P(0.25, 0.25), relative: true).ArcTo(P(0.5, 0.5), 0.25, 0.25, Angle.Zero, Angle.Quarter);
        Assert.AreEqual(MotionPathCommand.CurveTo, relative.Build().Segments[2].Command);
    }

    [TestMethod]
    public void Builder_EmptyBuildThrowsAndBuiltPathsAreIndependent()
    {
        var builder = new MotionPathBuilder();
        Assert.AreEqual(0, builder.SegmentCount);
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());

        builder.MoveTo(P(0, 0));
        MotionPath first = builder.Build();
        builder.LineTo(P(1, 1));
        MotionPath second = builder.Build();

        Assert.AreEqual("M 0 0", first.ToString());
        Assert.AreEqual("M 0 0 L 1 1", second.ToString());
        Assert.AreNotEqual(first, second);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.LineTo(P(double.NaN, 0)));
        Assert.AreEqual(2, builder.SegmentCount, "a rejected segment is not added");
    }

    private static CultureInfo CommaCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        return culture;
    }

    [TestMethod]
    public void BuiltPaths_FormatInvariantlyAndRoundTrip()
    {
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CommaCulture();
            MotionPath circle = MotionPathBuilder.Circle(P(0.5, 0.5), 0.123456789, 0.2);

            string text = circle.ToString();

            Assert.DoesNotContain(",", text);
            Assert.AreEqual(circle, MotionPath.Parse(text));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    // ---- Reverse (FR-ANI-234) ----

    [TestMethod]
    public void Reverse_Line()
    {
        Assert.AreEqual("M 0.25 0 L 0 0 E", MotionPath.Parse("M 0 0 L 0.25 0 E").Reverse().ToString());
    }

    [TestMethod]
    public void Reverse_PolylineAndEndCommand()
    {
        Assert.AreEqual("M 0.3 0 L 0.2 0.2 L 0.1 0.1 L 0 0 E", MotionPath.Parse("M 0 0 L 0.1 0.1 L 0.2 0.2 L 0.3 0 E").Reverse().ToString());
        Assert.AreEqual("M 0.3 0 L 0.2 0.2 L 0.1 0.1 L 0 0", MotionPath.Parse("M 0 0 L 0.1 0.1 L 0.2 0.2 L 0.3 0").Reverse().ToString(), "no end command in, none out");
    }

    [TestMethod]
    public void Reverse_CurveSwapsTheControlPoints()
    {
        Assert.AreEqual("M 0.4 0 C 0.3 0.2 0.1 0.2 0 0 E", MotionPath.Parse("M 0 0 C 0.1 0.2 0.3 0.2 0.4 0 E").Reverse().ToString());
    }

    [TestMethod]
    public void Reverse_TwiceGivesTheOriginalForAnOpenAbsolutePath()
    {
        var path = MotionPath.Parse("M 0 0 L 0.1 0.1 C 0.2 0.2 0.3 0.2 0.4 0 L 0.5 0.5 E");

        Assert.AreEqual(path, path.Reverse().Reverse());
        Assert.AreNotEqual(path, path.Reverse());
    }

    [TestMethod]
    public void Reverse_ClosedPolygonGoesAroundTheOtherWay()
    {
        var path = MotionPath.Parse("M 0 0 L 0.1 0 L 0.1 0.1 Z E");

        MotionPath reversed = path.Reverse();

        Assert.AreEqual("M 0 0 L 0.1 0.1 L 0.1 0 L 0 0 Z E", reversed.ToString());
        Assert.AreEqual(path.Bounds, reversed.Bounds);
        Assert.AreEqual(MotionPathGeometry.Length(path), MotionPathGeometry.Length(reversed), 1e-12);
    }

    [TestMethod]
    public void Reverse_ClosedPathThatAlreadyReturnedToItsStart()
    {
        var path = MotionPath.Parse("M 0 0 L 0.1 0 L 0 0 Z E");

        Assert.AreEqual("M 0 0 L 0.1 0 L 0 0 Z E", path.Reverse().ToString());
    }

    [TestMethod]
    public void Reverse_ResolvesRelativeSegmentsAndKeepsSubPathsInReverseOrder()
    {
        var relative = MotionPath.Parse("M 0.1 0.1 l 0.1 0 l 0 0.1 E");
        Assert.AreEqual("M 0.2 0.2 L 0.2 0.1 L 0.1 0.1 E", relative.Reverse().ToString());

        var twoParts = MotionPath.Parse("M 0 0 L 0.1 0 M 0.5 0.5 L 0.6 0.5 E");
        Assert.AreEqual("M 0.6 0.5 L 0.5 0.5 M 0.1 0 L 0 0 E", twoParts.Reverse().ToString());
    }

    [TestMethod]
    public void Reverse_PathWithoutAMoveStartsAtTheOrigin()
    {
        Assert.AreEqual("M 0.3 0.4 L 0 0 E", MotionPath.Parse("L 0.3 0.4 E").Reverse().ToString());
    }

    [TestMethod]
    public void Reverse_IgnoresWhatFollowsTheEnd()
    {
        Assert.AreEqual("M 0.1 0 L 0 0 E", MotionPath.Parse("M 0 0 L 0.1 0 E L 5 5").Reverse().ToString());
    }

    [TestMethod]
    public void Reverse_PathsWithoutDrawing()
    {
        Assert.AreEqual("E", MotionPath.Parse("E").Reverse().ToString());
        Assert.AreEqual("M 0.2 0.3 E", MotionPath.Parse("M 0.2 0.3 E").Reverse().ToString());
        Assert.AreEqual("M 0 0 Z E", MotionPath.Parse("Z E").Reverse().ToString());
    }

    [TestMethod]
    public void Reverse_CircleHasTheSameBoundsAndTheOtherDirection()
    {
        MotionPath circle = MotionPathBuilder.Circle(P(0.5, 0.5), 0.25, 0.25);

        MotionPath reversed = circle.Reverse();

        Assert.AreEqual(circle.Segments[0].Points[0], reversed.Segments[0].Points[0]);
        Assert.AreEqual(P(0.5, 0.25), Last(reversed.Segments[1]), "the reversed circle goes up first");
        AssertBounds(circle.Bounds, reversed.Bounds, Tight);
    }

    private static void AssertBounds(MotionPathBounds expected, MotionPathBounds actual, double delta)
    {
        Assert.AreEqual(expected.Left, actual.Left, delta);
        Assert.AreEqual(expected.Top, actual.Top, delta);
        Assert.AreEqual(expected.Right, actual.Right, delta);
        Assert.AreEqual(expected.Bottom, actual.Bottom, delta);
    }

    // ---- Transform (FR-ANI-234) ----

    [TestMethod]
    public void Transform_TranslatesAndScalesAbsolutePoints()
    {
        var path = MotionPath.Parse("M 0 0 L 0.25 0 C 0.25 0.25 0.5 0.25 0.5 0 E");

        Assert.AreEqual("M 0.5 0.25 L 0.75 0.25 C 0.75 0.5 1 0.5 1 0.25 E", path.Transform(Matrix3x2.CreateTranslation(0.5f, 0.25f)).ToString());
        Assert.AreEqual("M 0 0 L 0.5 0 C 0.5 1 1 1 1 0 E", path.Transform(Matrix3x2.CreateScale(2f, 4f)).ToString());
        Assert.AreEqual("M 0 0 L 0 0.25 C 0.25 0.25 0.25 0.5 0 0.5 E", path.Transform(new Matrix3x2(0f, 1f, 1f, 0f, 0f, 0f)).ToString(), "a mirror along the diagonal");
        Assert.AreEqual(path, path.Transform(Matrix3x2.Identity));
    }

    [TestMethod]
    public void Transform_RelativeSegmentsGetOnlyTheLinearPart()
    {
        var path = MotionPath.Parse("M 0.5 0.5 l 0.25 0 c 0 0.25 0.25 0.25 0.25 0 Z E");

        MotionPath moved = path.Transform(Matrix3x2.CreateScale(2f, 2f) * Matrix3x2.CreateTranslation(0.25f, 0f));

        Assert.AreEqual("M 1.25 1 l 0.5 0 c 0 0.5 0.5 0.5 0.5 0 Z E", moved.ToString());
    }

    [TestMethod]
    public void Transform_RelativeFirstSegmentIsFromTheOriginAndBecomesAbsoluteWhenTheOriginMoves()
    {
        var path = MotionPath.Parse("m 0.1 0.2 l 0.25 0 e");

        MotionPath translated = path.Transform(Matrix3x2.CreateTranslation(0.5f, 0.25f));
        Assert.AreEqual(MotionPathCommand.MoveTo, translated.Segments[0].Command);
        Assert.IsFalse(translated.Segments[0].IsRelative);
        AssertPoint(P(0.6, 0.45), translated.Segments[0].Points[0]);
        Assert.IsTrue(translated.Segments[1].IsRelative);
        Assert.AreEqual(P(0.25, 0), translated.Segments[1].Points[0]);

        MotionPath scaled = path.Transform(Matrix3x2.CreateScale(2f, 2f));
        Assert.AreEqual("m 0.2 0.4 l 0.5 0 e", scaled.ToString(), "a map that keeps the origin keeps the relative segment");
    }

    [TestMethod]
    public void Transform_ChangesTheSameShapeAsTheTransformedPoints()
    {
        MotionPath circle = MotionPathBuilder.Circle(P(0.5, 0.5), 0.25, 0.25);
        MotionPath moved = circle.Transform(Matrix3x2.CreateScale(0.5f) * Matrix3x2.CreateTranslation(0.25f, 0.125f));

        AssertBounds(new MotionPathBounds(0.375, 0.25, 0.625, 0.5), moved.Bounds, Tight);
    }

    [TestMethod]
    public void Transform_RejectsMatricesThatAreNotFinite()
    {
        var path = MotionPath.Parse("M 0 0 L 1 1 E");

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => path.Transform(new Matrix3x2(float.NaN, 0, 0, 1, 0, 0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => path.Transform(new Matrix3x2(1, 0, 0, 1, float.PositiveInfinity, 0)));
    }

    // ---- Bounds (FR-ANI-234) ----

    [TestMethod]
    public void Bounds_OfLinesAndMoves()
    {
        AssertBounds(new MotionPathBounds(0, 0, 0.25, 0), MotionPath.Parse("M 0 0 L 0.25 0 E").Bounds, 0);
        AssertBounds(new MotionPathBounds(-0.1, -0.2, 0.3, 0.4), MotionPath.Parse("M 0 0 L 0.3 0.4 L -0.1 -0.2 E").Bounds, 0);
        AssertBounds(new MotionPathBounds(0, -0.2, 0.2, 0.1), MotionPath.Parse("M 0 0 l 0.1 0.1 l 0.1 -0.3 e").Bounds, Tight);
        AssertBounds(new MotionPathBounds(0, 0, 0.6, 0.5), MotionPath.Parse("M 0 0 L 0.1 0 M 0.5 0.5 L 0.6 0.5 E").Bounds, 0);
    }

    [TestMethod]
    public void Bounds_StartAtTheMoveNotTheOrigin()
    {
        AssertBounds(new MotionPathBounds(0.2, 0.3, 0.2, 0.3), MotionPath.Parse("M 0.2 0.3 E").Bounds, 0);
        AssertBounds(new MotionPathBounds(0.2, 0.3, 0.4, 0.3), MotionPath.Parse("M 0.2 0.3 L 0.4 0.3").Bounds, 0);
        AssertBounds(new MotionPathBounds(0, 0, 0.4, 0.3), MotionPath.Parse("L 0.4 0.3 E").Bounds, 0);
    }

    [TestMethod]
    public void Bounds_OfAPathWithoutPoints_IsTheOrigin()
    {
        Assert.AreEqual(default(MotionPathBounds), MotionPath.Parse("E").Bounds);
        Assert.AreEqual(default(MotionPathBounds), MotionPath.Parse("Z").Bounds);
    }

    [TestMethod]
    public void Bounds_OfACurve_ReachesItsExtremaButNotItsControlPoints()
    {
        // y(t) = 3 (1 - t) t = 0.75 at the top of this arch; the control points are at y = 1.
        MotionPathBounds arch = MotionPath.Parse("M 0 0 C 0 1 1 1 1 0 E").Bounds;
        Assert.AreEqual(0.0, arch.Left, Tight);
        Assert.AreEqual(1.0, arch.Right, Tight);
        Assert.AreEqual(0.0, arch.Top, Tight);
        Assert.AreEqual(0.75, arch.Bottom, Tight);

        // x(t) leaves [0, 1] with these control points: the loop reaches beyond both end points.
        MotionPathBounds loop = MotionPath.Parse("M 0 0 C 1 0 -1 1 0 1 E").Bounds;
        Assert.IsLessThan(-0.1, loop.Left);
        Assert.IsGreaterThan(0.1, loop.Right);
        Assert.AreEqual(0.0, loop.Top, Tight);
        Assert.AreEqual(1.0, loop.Bottom, Tight);
    }

    [TestMethod]
    public void Bounds_OfACurve_MatchASampledCurve()
    {
        var rng = new Random(7);
        for (int trial = 0; trial < 200; trial++)
        {
            SlidePoint[] p = Enumerable.Range(0, 4).Select(_ => P((rng.NextDouble() * 2) - 1, (rng.NextDouble() * 2) - 1)).ToArray();
            MotionPath path = new MotionPathBuilder().MoveTo(p[0]).CurveTo(p[1], p[2], p[3]).Build();
            double left = double.MaxValue;
            double right = double.MinValue;
            double top = double.MaxValue;
            double bottom = double.MinValue;
            for (int i = 0; i <= 20_000; i++)
            {
                SlidePoint q = Bezier(p[0], p[1], p[2], p[3], i / 20_000.0);
                left = Math.Min(left, q.X);
                right = Math.Max(right, q.X);
                top = Math.Min(top, q.Y);
                bottom = Math.Max(bottom, q.Y);
            }

            MotionPathBounds bounds = path.Bounds;

            Assert.AreEqual(left, bounds.Left, 1e-6, "trial " + trial);
            Assert.AreEqual(right, bounds.Right, 1e-6, "trial " + trial);
            Assert.AreEqual(top, bounds.Top, 1e-6, "trial " + trial);
            Assert.AreEqual(bottom, bounds.Bottom, 1e-6, "trial " + trial);
        }
    }

    [TestMethod]
    public void Bounds_WidthAndHeight()
    {
        MotionPathBounds bounds = MotionPath.Parse("M 0.1 0.2 L 0.4 0.9 E").Bounds;

        Assert.AreEqual(0.3, bounds.Width, Tight);
        Assert.AreEqual(0.7, bounds.Height, Tight);
        Assert.AreEqual(0.0, default(MotionPathBounds).Width);
    }

    [TestMethod]
    public void Bounds_HugeRelativeSumsDoNotOverflow()
    {
        var path = MotionPath.Parse("M 1e308 1e308 l 1e308 1e308 l 1e308 1e308 E");

        MotionPathBounds bounds = path.Bounds;

        Assert.IsTrue(double.IsFinite(bounds.Right));
        Assert.IsTrue(double.IsFinite(bounds.Width));
    }
}
