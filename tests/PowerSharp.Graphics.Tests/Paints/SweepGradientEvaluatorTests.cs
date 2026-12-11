// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paints.Evaluation;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Paints;

// T03.14.01 (FR-DLS-038, TR-DLS-005): the reference evaluator of the sweep gradient against closed forms. The expected values come from
// the formulas of this file in double precision (the angle measured in turns instead of radians, a modulo formulation of repeat and reflect,
// the sRGB transfer function written out), not from the evaluator's helpers. The analytic fixtures of tests/fixtures/paints/sweep-gradient.json
// are checked by PaintFixtureTests; this class names each case of the task and adds the edges (the seam, the center, a negative zero, bad input).
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-038")]
[Requirement("TR-DLS-005")]
[Requirement("FR-DLS-032")]
public sealed class SweepGradientEvaluatorTests
{
    private const float Tolerance = 1e-6f;

    private const float FullTurn = 6.2831855f;

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_green = new(0f, 1f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);
    private static readonly ColorF s_black = new(0f, 0f, 0f, 1f);
    private static readonly ColorF s_white = new(1f, 1f, 1f, 1f);
    private static readonly ColorF s_transparent = new(0f, 0f, 0f, 0f);

    private static readonly GradientStops s_blackToWhite = Stops((0f, s_black), (1f, s_white));

    private static GradientStops Stops(params (float Offset, ColorF Color)[] stops)
    {
        var list = new GradientStop[stops.Length];
        for (int i = 0; i < stops.Length; i++)
        {
            list[i] = new GradientStop(stops[i].Offset, stops[i].Color);
        }

        return GradientStops.Create(list);
    }

    private static SweepGradientPaint Sweep(float start, float end, GradientStops? stops = null, ExtendMode extend = ExtendMode.Pad, PointF? center = null, GradientSpace space = GradientSpace.Srgb, AlphaInterpolation alpha = AlphaInterpolation.Premultiplied, Matrix3x2? transform = null)
    {
        return new SweepGradientPaint(center ?? new PointF(0f, 0f), start, end, stops ?? s_blackToWhite, extend, space, alpha, transform);
    }

    private static ColorF At(Paint paint, float x, float y)
    {
        return PaintEvaluator.Evaluate(paint, new PointF(x, y));
    }

    // The point at an angle in degrees (clockwise on the y-down page) and a distance from a center, rounded to float like every input.
    private static PointF Polar(double degrees, double radius = 10.0, double centerX = 0.0, double centerY = 0.0)
    {
        double radians = degrees * Math.PI / 180.0;
        return new PointF((float)(centerX + (radius * Math.Cos(radians))), (float)(centerY + (radius * Math.Sin(radians))));
    }

    private static ColorF Gray(double value)
    {
        return new ColorF((float)value, (float)value, (float)value, 1f);
    }

    private static void AssertColor(ColorF expected, ColorF actual, float tolerance = Tolerance, string message = "")
    {
        Assert.AreEqual(expected.R, actual.R, tolerance, "R " + message + actual);
        Assert.AreEqual(expected.G, actual.G, tolerance, "G " + message + actual);
        Assert.AreEqual(expected.B, actual.B, tolerance, "B " + message + actual);
        Assert.AreEqual(expected.A, actual.A, tolerance, "A " + message + actual);
    }

    // ------------------------------------------------------------------ closed forms

    // The angle of an offset in turns, in [0, 1): atan2 of the offset divided by a full turn, a negative value brought up by one turn.
    private static double Turns(double dx, double dy)
    {
        if (dx == 0.0 && dy == 0.0)
        {
            return 0.0;
        }

        double turns = Math.Atan2(dy, dx) / (2.0 * Math.PI);
        return turns < 0.0 ? turns + 1.0 : turns;
    }

    // The gradient parameter of the angle (in turns) for the angles of the paint (radians).
    private static double Parameter(double turns, double startRadians, double endRadians)
    {
        double startTurns = startRadians / (2.0 * Math.PI);
        double endTurns = endRadians / (2.0 * Math.PI);
        return (turns - startTurns) / (endTurns - startTurns);
    }

    // Repeat and reflect written with a floored modulo instead of the floor of the evaluator.
    private static double Extend(double t, ExtendMode mode)
    {
        return mode switch
        {
            ExtendMode.Pad => Math.Clamp(t, 0.0, 1.0),
            ExtendMode.Repeat => t is >= 0.0 and <= 1.0 ? t : (((t % 1.0) + 1.0) % 1.0),
            _ => Fold(t),
        };

        static double Fold(double t)
        {
            double u = ((t % 2.0) + 2.0) % 2.0;
            return u <= 1.0 ? u : 2.0 - u;
        }
    }

    // The black-to-white ramp has the parameter as its gray value.
    private static ColorF Expected(PointF point, double startRadians, double endRadians, ExtendMode mode, double centerX = 0.0, double centerY = 0.0)
    {
        double t = Parameter(Turns(point.X - centerX, point.Y - centerY), startRadians, endRadians);
        return Gray(Extend(t, mode));
    }

    // ------------------------------------------------------------------ the four axes of a full turn

    [TestMethod]
    public void FullTurn_HasTheParameterOfZeroQuarterHalfAndThreeQuartersAtTheAxes()
    {
        SweepGradientPaint paint = Sweep(0f, FullTurn);

        AssertColor(Gray(0.0), At(paint, 10f, 0f), message: "0 degrees ");
        AssertColor(Gray(0.25), At(paint, 0f, 10f), message: "90 degrees ");
        AssertColor(Gray(0.5), At(paint, -10f, 0f), message: "180 degrees ");
        AssertColor(Gray(0.75), At(paint, 0f, -10f), message: "270 degrees ");
    }

    [TestMethod]
    public void TheAngleGrowsFromThePositiveXAxisTowardThePositiveYAxis()
    {
        // The y axis points down on the page, so the gradient sweeps clockwise on the page: positive y is a quarter turn, not three quarters.
        SweepGradientPaint paint = Sweep(0f, FullTurn);

        Assert.IsLessThan(At(paint, 0f, -5f).R, At(paint, 0f, 5f).R);
        AssertColor(Gray(0.125), At(paint, 5f, 5f), message: "45 degrees ");
        AssertColor(Gray(0.875), At(paint, 5f, -5f), message: "315 degrees ");
    }

    [TestMethod]
    public void TheDistanceFromTheCenterDoesNotChangeTheColor()
    {
        SweepGradientPaint paint = Sweep(0f, FullTurn);
        ColorF reference = At(paint, 3f, 4f);

        AssertColor(reference, At(paint, 0.3f, 0.4f));
        AssertColor(reference, At(paint, 300f, 400f));
        AssertColor(reference, At(paint, 3e20f, 4e20f), message: "A huge distance ");
    }

    [TestMethod]
    public void AnOffsetCenterMovesTheAngleOrigin()
    {
        var center = new PointF(50f, 40f);
        SweepGradientPaint paint = Sweep(0f, FullTurn, center: center);

        AssertColor(Gray(0.0), At(paint, 60f, 40f));
        AssertColor(Gray(0.25), At(paint, 50f, 50f));
        AssertColor(Gray(0.5), At(paint, 20f, 40f));
        AssertColor(Gray(0.75), At(paint, 50f, 0f));
        AssertColor(Expected(new PointF(58f, 46f), 0.0, FullTurn, ExtendMode.Pad, 50.0, 40.0), At(paint, 58f, 46f));
    }

    [TestMethod]
    public void TheCenterItselfTakesTheAngleZero()
    {
        // atan2(0, 0) has no meaning; FR-RAS-141 gives the center pixel theta = 0, so t is that of the start angle's offset from 0.
        AssertColor(Gray(0.0), At(Sweep(0f, FullTurn), 0f, 0f));
        AssertColor(Gray(0.5), At(Sweep(-1f, 1f), 0f, 0f), message: "theta = 0 is the middle of the range -1 to 1 ");
        AssertColor(Gray(0.0), At(Sweep(0f, FullTurn, center: new PointF(7f, 9f)), 7f, 9f));
        AssertColor(s_transparent, At(Sweep(2f, 2f, extend: ExtendMode.Repeat), 0f, 0f));
    }

    [TestMethod]
    public void ANegativeZeroOrdinateIsNotAFullTurn()
    {
        // atan2(-0, x) is -0 for a positive x and would be 2 pi after a naive wrap-around; the point is on the positive x axis, theta = 0.
        SweepGradientPaint paint = Sweep(0f, FullTurn);

        AssertColor(Gray(0.0), At(paint, 10f, -0f));
        AssertColor(Gray(0.0), At(paint, 10f, 0f));
    }

    // ------------------------------------------------------------------ the seam at the positive x axis

    [TestMethod]
    public void TheSeamHasTheStartColorAboveTheAxisAndTheEndColorBelowIt()
    {
        SweepGradientPaint paint = Sweep(0f, FullTurn);

        AssertColor(Gray(0.0), At(paint, 10f, 0f), message: "on the axis ");
        Assert.IsLessThan(0.001f, At(paint, 10f, 0.001f).R, "just clockwise of the axis, t is near 0");
        Assert.IsGreaterThan(0.999f, At(paint, 10f, -0.001f).R, "just counter-clockwise of the axis, t is near 1");
    }

    [TestMethod]
    public void ATinyNegativeAngleStaysBelowOneTurn()
    {
        // atan2(-1e-30, 10) is -1e-31; adding a full turn rounds to exactly 2 pi, which would be a different ray than 0. The angle stays in [0, 2 pi).
        SweepGradientPaint paint = Sweep(0f, FullTurn, extend: ExtendMode.Repeat);

        ColorF color = At(paint, 10f, -1e-30f);

        Assert.IsGreaterThan(0.99f, color.R, "just below one turn, not t = 0 of the next repeat " + color);
    }

    // ------------------------------------------------------------------ stop boundaries

    [TestMethod]
    public void StopBoundaries_AreTheStopColorsAndTheColorsBetweenThemAreInterpolated()
    {
        // Stops at the angles 0, 1 and 3 radians of a range from 0 to 4: offsets 0, 0.25 and 0.75.
        GradientStops stops = Stops((0f, s_red), (0.25f, s_green), (0.75f, s_blue));
        SweepGradientPaint paint = Sweep(0f, 4f, stops);

        AssertColor(s_red, At(paint, 10f, 0f), 1e-6f, "theta = 0 ");
        AssertColor(s_green, PaintEvaluator.Evaluate(paint, Polar(Degrees(1.0))), 5e-6f, "theta = 1 ");
        AssertColor(s_blue, PaintEvaluator.Evaluate(paint, Polar(Degrees(3.0))), 5e-6f, "theta = 3 ");

        // Halfway between the first two stops (theta = 0.5) and the last two (theta = 2).
        AssertColor(new ColorF(0.5f, 0.5f, 0f, 1f), PaintEvaluator.Evaluate(paint, Polar(Degrees(0.5))), 5e-6f, "theta = 0.5 ");
        AssertColor(new ColorF(0f, 0.5f, 0.5f, 1f), PaintEvaluator.Evaluate(paint, Polar(Degrees(2.0))), 5e-6f, "theta = 2 ");
    }

    [TestMethod]
    public void TheEndAngleIsTheLastStopAndPadHoldsItBeyond()
    {
        SweepGradientPaint paint = Sweep(0f, 4f, Stops((0f, s_red), (1f, s_blue)));

        AssertColor(s_blue, PaintEvaluator.Evaluate(paint, Polar(Degrees(4.0))), 5e-6f, "theta = 4 ");
        AssertColor(s_blue, PaintEvaluator.Evaluate(paint, Polar(Degrees(5.0))), message: "theta = 5 ");
        AssertColor(s_blue, PaintEvaluator.Evaluate(paint, Polar(Degrees(6.0))), message: "theta = 6 ");
    }

    [TestMethod]
    public void AHardStopTakesTheLaterColorAtItsAngleAndTheEarlierOneBelow()
    {
        // Two stops at offset 0.5 of a range from 0 to 4: the angle 2.
        GradientStops stops = Stops((0f, s_red), (0.5f, s_green), (0.5f, s_blue), (1f, s_black));
        SweepGradientPaint paint = Sweep(0f, 4f, stops);

        AssertColor(s_green, PaintEvaluator.Evaluate(paint, Polar(Degrees(1.999))), 1e-3f, "just below the hard stop ");
        AssertColor(s_blue, PaintEvaluator.Evaluate(paint, Polar(Degrees(2.001))), 1e-3f, "just above the hard stop ");
    }

    [TestMethod]
    public void AHardStopOnTheSeamGivesTheLaterColorOnTheAxis()
    {
        GradientStops stops = Stops((0f, s_red), (0f, s_blue), (1f, s_green));
        SweepGradientPaint paint = Sweep(0f, FullTurn, stops);

        AssertColor(s_blue, At(paint, 10f, 0f), message: "on the axis the later stop at offset 0 wins ");
        AssertColor(s_blue, At(Sweep(0f, FullTurn, stops, ExtendMode.Repeat), 10f, 0f));
    }

    [TestMethod]
    public void AFirstStopAboveZeroHoldsItsColorBeforeIt()
    {
        SweepGradientPaint paint = Sweep(0f, FullTurn, Stops((0.5f, s_red), (1f, s_blue)));

        AssertColor(s_red, At(paint, 10f, 0f), message: "theta = 0 is before the first stop ");
        AssertColor(s_red, At(paint, 0f, 10f), message: "theta = 90 degrees (t = 0.25) is before the first stop ");
        AssertColor(s_red, At(paint, -10f, 0f), message: "t = 0.5 is the first stop ");
    }

    // ------------------------------------------------------------------ extend modes and partial ranges

    [TestMethod]
    public void PartialRange_45To135Degrees_HasTheRampOnlyInsideTheRange()
    {
        float start = (float)(Math.PI / 4.0);
        float end = (float)(3.0 * Math.PI / 4.0);
        SweepGradientPaint paint = Sweep(start, end);

        AssertColor(Gray(0.0), PaintEvaluator.Evaluate(paint, Polar(0.0)), message: "0 degrees, before the start ");
        AssertColor(Gray(0.0), PaintEvaluator.Evaluate(paint, Polar(30.0)), message: "30 degrees, before the start ");
        AssertColor(Gray(0.0), PaintEvaluator.Evaluate(paint, Polar(45.0)), 1e-6f, "45 degrees, the start ");
        AssertColor(Gray(0.25), PaintEvaluator.Evaluate(paint, Polar(67.5)), message: "67.5 degrees ");
        AssertColor(Gray(0.5), PaintEvaluator.Evaluate(paint, Polar(90.0)), message: "90 degrees ");
        AssertColor(Gray(0.75), PaintEvaluator.Evaluate(paint, Polar(112.5)), message: "112.5 degrees ");
        AssertColor(Gray(1.0), PaintEvaluator.Evaluate(paint, Polar(135.0)), 1e-6f, "135 degrees, the end ");
        AssertColor(Gray(1.0), PaintEvaluator.Evaluate(paint, Polar(200.0)), message: "200 degrees, after the end ");
        AssertColor(Gray(1.0), PaintEvaluator.Evaluate(paint, Polar(330.0)), message: "330 degrees, on the other side of the seam, still after the end ");
    }

    [TestMethod]
    [DataRow(ExtendMode.Pad)]
    [DataRow(ExtendMode.Repeat)]
    [DataRow(ExtendMode.Reflect)]
    public void PartialRange_ExtendModeMatchesTheClosedForm(ExtendMode mode)
    {
        float start = (float)(Math.PI / 4.0);
        float end = (float)(3.0 * Math.PI / 4.0);
        SweepGradientPaint paint = Sweep(start, end, extend: mode);

        // Angles away from the seams of the repeat mode (45 and 135 degrees are t = 0 and t = 1, the seams at multiples of 90 degrees).
        foreach (double degrees in new[] { 0.0, 10.0, 30.0, 50.0, 80.0, 100.0, 130.0, 150.0, 170.0, 200.0, 225.0, 260.0, 300.0, 330.0, 355.0 })
        {
            PointF point = Polar(degrees);
            AssertColor(Expected(point, start, end, mode), PaintEvaluator.Evaluate(paint, point), 2e-6f, $"{mode} at {degrees} degrees ");
        }
    }

    [TestMethod]
    public void Repeat_RestartsTheRampEveryRangeAndSpiralsAroundTheCenter()
    {
        // The range 45 to 135 degrees is a quarter turn: the angles 0 to 45 degrees are t = -0.5 to 0 and repeat to 0.5 to 1.
        float start = (float)(Math.PI / 4.0);
        float end = (float)(3.0 * Math.PI / 4.0);
        SweepGradientPaint paint = Sweep(start, end, extend: ExtendMode.Repeat);

        AssertColor(Gray(0.5), PaintEvaluator.Evaluate(paint, Polar(0.0)), message: "0 degrees: t = -0.5 ");
        AssertColor(Gray(0.75), PaintEvaluator.Evaluate(paint, Polar(22.5)), message: "22.5 degrees: t = -0.25 ");
        AssertColor(Gray(0.5), PaintEvaluator.Evaluate(paint, Polar(180.0)), message: "180 degrees: t = 1.5 ");
        AssertColor(Gray(0.5), PaintEvaluator.Evaluate(paint, Polar(270.0)), message: "270 degrees: t = 2.5 ");
        AssertColor(Gray(0.25), PaintEvaluator.Evaluate(paint, Polar(157.5)), message: "157.5 degrees: t = 1.25 ");
    }

    [TestMethod]
    public void Reflect_RunsTheRampBackAndForth()
    {
        float start = (float)(Math.PI / 4.0);
        float end = (float)(3.0 * Math.PI / 4.0);
        SweepGradientPaint paint = Sweep(start, end, extend: ExtendMode.Reflect);

        AssertColor(Gray(0.5), PaintEvaluator.Evaluate(paint, Polar(0.0)), message: "0 degrees: t = -0.5 ");
        AssertColor(Gray(0.25), PaintEvaluator.Evaluate(paint, Polar(22.5)), message: "22.5 degrees: t = -0.25, reflected to 0.25 ");
        AssertColor(Gray(0.5), PaintEvaluator.Evaluate(paint, Polar(180.0)), message: "180 degrees: t = 1.5, reflected to 0.5 ");
        AssertColor(Gray(0.0), PaintEvaluator.Evaluate(paint, Polar(225.0)), 5e-6f, "225 degrees: t = 2, back at 0 ");
        AssertColor(Gray(0.5), PaintEvaluator.Evaluate(paint, Polar(270.0)), message: "270 degrees: t = 2.5 ");
    }

    // ------------------------------------------------------------------ the range may be reversed, negative or longer than a turn

    [TestMethod]
    public void AStartAngleAboveTheEndAngleRunsTheColorLineTheOtherWay()
    {
        float high = (float)(3.0 * Math.PI / 4.0);
        float low = (float)(Math.PI / 4.0);
        SweepGradientPaint paint = Sweep(high, low);

        AssertColor(Gray(0.0), PaintEvaluator.Evaluate(paint, Polar(135.0)), 1e-6f, "135 degrees is offset 0 ");
        AssertColor(Gray(0.5), PaintEvaluator.Evaluate(paint, Polar(90.0)), message: "90 degrees ");
        AssertColor(Gray(1.0), PaintEvaluator.Evaluate(paint, Polar(45.0)), 1e-6f, "45 degrees is offset 1 ");
        AssertColor(Gray(0.0), PaintEvaluator.Evaluate(paint, Polar(200.0)), message: "pad: 200 degrees is before offset 0 ");
        AssertColor(Gray(1.0), PaintEvaluator.Evaluate(paint, Polar(10.0)), message: "pad: 10 degrees is past offset 1 ");
    }

    [TestMethod]
    public void AStartAngleBelowZeroIsNotWrappedAround()
    {
        // Rays are drawn for the angles 0 to 2 pi only: with the range -pi/2 to pi/2 the angle 3 pi/2 is t = 2, not t = 0 of -pi/2.
        float quarter = (float)(Math.PI / 2.0);
        SweepGradientPaint paint = Sweep(-quarter, quarter);

        AssertColor(Gray(0.5), At(paint, 10f, 0f), message: "0 degrees ");
        AssertColor(Gray(1.0), At(paint, 0f, 10f), 1e-6f, "90 degrees is the end ");
        AssertColor(Gray(1.0), At(paint, 0f, -10f), message: "270 degrees, t = 2, pad ");
        AssertColor(Gray(1.0), PaintEvaluator.Evaluate(paint, Polar(350.0)), message: "350 degrees, t = 2.1, pad ");
        AssertColor(Gray(0.5 + (45.0 / 180.0)), PaintEvaluator.Evaluate(paint, Polar(45.0)), message: "45 degrees ");
    }

    [TestMethod]
    public void ARangeLongerThanATurnShowsOnlyThePartOfTheRampBelowOneTurn()
    {
        // The range pi to 3 pi: theta in [0, 2 pi) is t = -0.5 to 0.5, so pad shows the first color up to 180 degrees and then t up to 0.5.
        float start = (float)Math.PI;
        float end = (float)(3.0 * Math.PI);
        SweepGradientPaint paint = Sweep(start, end);

        AssertColor(Gray(0.0), PaintEvaluator.Evaluate(paint, Polar(90.0)), message: "90 degrees ");
        AssertColor(Gray(0.25), PaintEvaluator.Evaluate(paint, Polar(270.0)), message: "270 degrees ");
        AssertColor(Gray(179.0 / 360.0), PaintEvaluator.Evaluate(paint, Polar(359.0)), 5e-6f, "359 degrees ");
    }

    // ------------------------------------------------------------------ equal angles

    [TestMethod]
    public void EqualAngles_PadPaintsTheFirstColorBelowTheAngleAndTheLastColorAtAndAboveIt()
    {
        SweepGradientPaint paint = Sweep(3f, 3f, Stops((0f, s_red), (1f, s_blue)));

        AssertColor(s_red, At(paint, 10f, 0f), message: "0 radians ");
        AssertColor(s_red, At(paint, 0f, 10f), message: "1.57 radians ");
        AssertColor(s_red, PaintEvaluator.Evaluate(paint, Polar(170.0)), message: "2.97 radians ");
        AssertColor(s_blue, At(paint, -10f, 0f), message: "pi radians ");
        AssertColor(s_blue, At(paint, 0f, -10f), message: "4.71 radians ");
        AssertColor(s_blue, PaintEvaluator.Evaluate(paint, Polar(359.0)), message: "6.27 radians ");
    }

    [TestMethod]
    public void EqualAngles_PadOnTheAngleItselfGivesTheLastColor()
    {
        // theta equal to the angle is at, not below, it: the later color wins at a hard stop.
        SweepGradientPaint paint = Sweep(0f, 0f, Stops((0f, s_red), (1f, s_blue)));

        AssertColor(s_blue, At(paint, 10f, 0f));
        AssertColor(s_blue, At(paint, 0f, 0f), message: "the center takes theta = 0 ");
    }

    [TestMethod]
    [DataRow(ExtendMode.Repeat)]
    [DataRow(ExtendMode.Reflect)]
    public void EqualAngles_RepeatAndReflectPaintNothing(ExtendMode mode)
    {
        SweepGradientPaint paint = Sweep(3f, 3f, Stops((0f, s_red), (1f, s_blue)), mode);

        foreach ((float x, float y) in new[] { (10f, 0f), (0f, 10f), (-10f, 0f), (0f, -10f), (0f, 0f) })
        {
            AssertColor(s_transparent, At(paint, x, y), message: $"{mode} at ({x}, {y}) ");
        }
    }

    [TestMethod]
    public void EqualAngles_ASingleStopStaysThatColorInPadAndNothingInRepeat()
    {
        var color = new ColorF(0.2f, 0.4f, 0.6f, 0.8f);
        GradientStops single = Stops((0.3f, color));

        AssertColor(color, At(Sweep(1f, 1f, single), 10f, 0f));
        AssertColor(color, At(Sweep(1f, 1f, single), -10f, 0f));
        AssertColor(s_transparent, At(Sweep(1f, 1f, single, ExtendMode.Repeat), -10f, 0f));
    }

    // ------------------------------------------------------------------ interpolation space and alpha

    [TestMethod]
    public void LinearLight_InterpolatesBlackAndWhiteInLinearLightAndEncodesTheResult()
    {
        SweepGradientPaint paint = Sweep(0f, FullTurn, space: GradientSpace.LinearSrgb);

        // sRGB encoding of the linear value t: 1.055 t^(1/2.4) - 0.055 for t above 0.0031308.
        AssertColor(Gray(0.7353569830524495), At(paint, -10f, 0f), 1e-5f, "t = 0.5 ");
        AssertColor(Gray((1.055 * Math.Pow(0.25, 1.0 / 2.4)) - 0.055), At(paint, 0f, 10f), 1e-5f, "t = 0.25 ");
    }

    [TestMethod]
    public void Alpha_PremultipliedAndStraightInterpolationDifferWhereTheAlphaDiffers()
    {
        // Opaque red at 0 to half-transparent blue at 1; theta = 180 degrees is t = 0.5.
        GradientStops stops = Stops((0f, s_red), (1f, new ColorF(0f, 0f, 1f, 0.5f)));

        ColorF straight = At(Sweep(0f, FullTurn, stops, alpha: AlphaInterpolation.Straight), -10f, 0f);
        ColorF premultiplied = At(Sweep(0f, FullTurn, stops, alpha: AlphaInterpolation.Premultiplied), -10f, 0f);

        AssertColor(new ColorF(0.5f, 0f, 0.5f, 0.75f), straight, message: "straight ");

        // Premultiplied: (0.5 red + 0.25 blue) / 0.75 alpha.
        AssertColor(new ColorF(0.5f / 0.75f, 0f, 0.25f / 0.75f, 0.75f), premultiplied, message: "premultiplied ");
    }

    [TestMethod]
    public void AFullyTransparentRampIsTransparentBlack()
    {
        var clear = new ColorF(1f, 0f, 0f, 0f);

        AssertColor(s_transparent, At(Sweep(0f, FullTurn, Stops((0f, clear), (1f, clear))), 0f, 10f));
    }

    [TestMethod]
    public void ASingleStopGradientIsItsColorEverywhere()
    {
        var color = new ColorF(0.2f, 0.4f, 0.6f, 0.8f);
        SweepGradientPaint paint = Sweep(0f, FullTurn, Stops((0.3f, color)));

        AssertColor(color, At(paint, 10f, 0f));
        AssertColor(color, At(paint, 0f, 10f));
        AssertColor(color, At(paint, 0f, 0f));
    }

    [TestMethod]
    public void EvaluatePremultiplied_MultipliesTheColorByItsAlpha()
    {
        GradientStops stops = Stops((0f, new ColorF(1f, 0.5f, 0f, 0.5f)), (1f, new ColorF(1f, 0.5f, 0f, 0.5f)));
        SweepGradientPaint paint = Sweep(0f, FullTurn, stops);

        PremultipliedColorF color = PaintEvaluator.EvaluatePremultiplied(paint, new PointF(0f, 10f));

        Assert.AreEqual(0.5f, color.R, Tolerance);
        Assert.AreEqual(0.25f, color.G, Tolerance);
        Assert.AreEqual(0f, color.B, Tolerance);
        Assert.AreEqual(0.5f, color.A, Tolerance);
    }

    // ------------------------------------------------------------------ transforms

    [TestMethod]
    public void ATranslationMovesTheCenterOfTheSweep()
    {
        SweepGradientPaint paint = Sweep(0f, FullTurn, transform: Matrix3x2.CreateTranslation(30f, 20f));

        AssertColor(Gray(0.0), At(paint, 40f, 20f));
        AssertColor(Gray(0.25), At(paint, 30f, 30f));
        AssertColor(Gray(0.5), At(paint, 20f, 20f));
        AssertColor(Gray(0.75), At(paint, 30f, 10f));
        AssertColor(Gray(0.0), At(paint, 30f, 20f), message: "the transformed center ");
    }

    [TestMethod]
    public void ANonUniformScaleBendsTheAngles()
    {
        // x is stretched by 2: the point (10, 10) of the command is (5, 10) in paint space, an angle of 63.43 degrees and not 45.
        SweepGradientPaint paint = Sweep(0f, FullTurn, transform: Matrix3x2.CreateScale(2f, 1f));

        double expected = Math.Atan2(10.0, 5.0) / (2.0 * Math.PI);
        AssertColor(Gray(expected), At(paint, 10f, 10f), message: "(10, 10) ");
        AssertColor(Gray(0.0), At(paint, 10f, 0f));
        AssertColor(Gray(0.25), At(paint, 0f, 10f));
        AssertColor(Gray(0.5), At(paint, -10f, 0f));
        AssertColor(Gray(1.0 - expected), At(paint, 10f, -10f), message: "(10, -10) ");
        AssertColor(Gray(0.5 - expected), At(paint, -10f, 10f), message: "(-10, 10) ");
        AssertColor(Gray(0.5 + expected), At(paint, -10f, -10f), message: "(-10, -10) ");
    }

    [TestMethod]
    public void ARotationOfAQuarterTurnShiftsTheAngle()
    {
        // The row-vector matrix [0, 1, -1, 0] maps (1, 0) to (0, 1), so the paint-space angle of a command point is 90 degrees less.
        SweepGradientPaint paint = Sweep(0f, FullTurn, transform: new Matrix3x2(0f, 1f, -1f, 0f, 0f, 0f));

        AssertColor(Gray(0.0), At(paint, 0f, 10f), message: "(0, 10) is (10, 0) in paint space ");
        AssertColor(Gray(0.25), At(paint, -10f, 0f), message: "(-10, 0) is (0, 10) in paint space ");
        AssertColor(Gray(0.5), At(paint, 0f, -10f));
        AssertColor(Gray(0.75), At(paint, 10f, 0f));
    }

    [TestMethod]
    public void ASingularTransformDrawsNothing()
    {
        SweepGradientPaint paint = Sweep(0f, FullTurn, transform: new Matrix3x2(1f, 0f, 2f, 0f, 0f, 0f));

        AssertColor(s_transparent, At(paint, 10f, 0f));
        AssertColor(s_transparent, At(paint, 0f, 0f));

        var single = new SweepGradientPaint(new PointF(0f, 0f), 0f, 1f, Stops((0f, s_red)), transform: new Matrix3x2(0f, 0f, 0f, 0f, 0f, 0f));
        AssertColor(s_transparent, At(single, 10f, 0f));
    }

    // ------------------------------------------------------------------ bad input

    [TestMethod]
    public void APointThatIsNotFiniteIsTransparentBlack()
    {
        SweepGradientPaint paint = Sweep(0f, FullTurn);

        AssertColor(s_transparent, At(paint, float.NaN, 0f));
        AssertColor(s_transparent, At(paint, 0f, float.PositiveInfinity));
        AssertColor(s_transparent, At(paint, float.NegativeInfinity, float.NegativeInfinity));
    }

    [TestMethod]
    public void TheResultIsTheSameOnEveryCall()
    {
        SweepGradientPaint paint = Sweep(0.3f, 5f, Stops((0f, s_red), (0.4f, s_green), (1f, s_blue)), ExtendMode.Reflect, new PointF(3f, 4f), GradientSpace.LinearSrgb);

        for (int i = 0; i < 50; i++)
        {
            var point = new PointF((i * 1.7f) - 20f, 33f - (i * 0.9f));
            ColorF first = At(paint, point.X, point.Y);

            Assert.AreEqual(first, At(paint, point.X, point.Y));
            Assert.AreEqual(first, PaintEvaluator.Evaluate(paint, point, null));
        }
    }

    private static double Degrees(double radians)
    {
        return radians * 180.0 / Math.PI;
    }
}
