// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paints.Evaluation;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Paints;

// The expected values come from closed forms written in this file in double precision (a ray-intersection form for the focal
// cases, a scan with bisection for the general two-circle case, a different interpolation formula and a different extend
// formulation than the evaluator), not from the evaluator's own helpers. The tolerance is one millionth because the evaluator
// rounds to float once at the end.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-033")]
[Requirement("FR-DLS-034")]
[Requirement("FR-DLS-032")]
[Requirement("TR-DLS-005")]
public sealed class LinearRadialEvaluatorTests
{
    private const float Tolerance = 1e-6f;

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_green = new(0f, 1f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);
    private static readonly ColorF s_black = new(0f, 0f, 0f, 1f);
    private static readonly ColorF s_white = new(1f, 1f, 1f, 1f);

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

    private static LinearGradientPaint Horizontal(GradientStops stops, ExtendMode extend = ExtendMode.Pad, GradientSpace space = GradientSpace.Srgb, AlphaInterpolation alpha = AlphaInterpolation.Premultiplied, Matrix3x2? transform = null)
    {
        return new LinearGradientPaint(new PointF(0f, 0f), new PointF(10f, 0f), stops, extend, space, alpha, transform);
    }

    private static ColorF At(Paint paint, float x, float y)
    {
        return PaintEvaluator.Evaluate(paint, new PointF(x, y));
    }

    private static void AssertColor(ColorF expected, ColorF actual, float tolerance = Tolerance, string message = "")
    {
        Assert.AreEqual(expected.R, actual.R, tolerance, "R " + message + actual);
        Assert.AreEqual(expected.G, actual.G, tolerance, "G " + message + actual);
        Assert.AreEqual(expected.B, actual.B, tolerance, "B " + message + actual);
        Assert.AreEqual(expected.A, actual.A, tolerance, "A " + message + actual);
    }

    private static ColorF Gray(double value)
    {
        return new ColorF((float)value, (float)value, (float)value, 1f);
    }

    // ---- Solid ----

    [TestMethod]
    public void Solid_ReturnsItsColorEverywhereWithStraightAlpha()
    {
        var paint = new SolidPaint(new ColorF(0.2f, 0.4f, 0.6f, 0.5f));

        Assert.AreEqual(new ColorF(0.2f, 0.4f, 0.6f, 0.5f), At(paint, 0f, 0f));
        Assert.AreEqual(new ColorF(0.2f, 0.4f, 0.6f, 0.5f), At(paint, -1e6f, 3e5f));
    }

    [TestMethod]
    public void EvaluatePremultiplied_MultipliesByAlpha()
    {
        var paint = new SolidPaint(new ColorF(0.2f, 0.4f, 0.6f, 0.5f));

        PremultipliedColorF premultiplied = PaintEvaluator.EvaluatePremultiplied(paint, new PointF(1f, 1f));

        Assert.AreEqual(new PremultipliedColorF(0.1f, 0.2f, 0.3f, 0.5f), premultiplied);
    }

    [TestMethod]
    public void Evaluate_RejectsNullAndUnhandledKinds()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PaintEvaluator.Evaluate(null!, default));
        Assert.ThrowsExactly<NotSupportedException>(() => PaintEvaluator.Evaluate(new ImagePaint(new ImageId(1)), default));
    }

    // ---- Stops and ramp ----

    [TestMethod]
    public void Linear_ReturnsStopColorsExactlyAtStopOffsetsAndBlendsBetween()
    {
        LinearGradientPaint paint = Horizontal(Stops((0f, s_red), (0.5f, s_green), (1f, s_blue)));

        Assert.AreEqual(s_red, At(paint, 0f, 3f));
        Assert.AreEqual(s_green, At(paint, 5f, -3f));
        Assert.AreEqual(s_blue, At(paint, 10f, 0f));
        AssertColor(new ColorF(0.5f, 0.5f, 0f, 1f), At(paint, 2.5f, 0f));
        AssertColor(new ColorF(0f, 0.5f, 0.5f, 1f), At(paint, 7.5f, 0f));
        AssertColor(new ColorF(0.9f, 0.1f, 0f, 1f), At(paint, 0.5f, 0f));
    }

    [TestMethod]
    public void Linear_HardStopTakesTheLaterColorAtItsOffsetAndTheEarlierOneBelow()
    {
        LinearGradientPaint paint = Horizontal(Stops((0f, s_red), (0.5f, s_green), (0.5f, s_blue), (1f, s_white)));

        Assert.AreEqual(s_blue, At(paint, 5f, 0f));
        AssertColor(new ColorF(0.5f, 0.5f, 1f, 1f), At(paint, 7.5f, 0f));
        ColorF below = At(paint, 4.99f, 0f);
        Assert.AreEqual(0.002f, below.R, 1e-5f);
        Assert.AreEqual(0.998f, below.G, 1e-5f);
        Assert.AreEqual(0f, below.B, 1e-6f);
    }

    [TestMethod]
    public void Linear_HardStopsAtBothEndsTakeTheLaterColor()
    {
        LinearGradientPaint atStart = Horizontal(Stops((0f, s_red), (0f, s_green), (1f, s_blue)));
        LinearGradientPaint atEnd = Horizontal(Stops((0f, s_red), (1f, s_green), (1f, s_blue)));

        Assert.AreEqual(s_green, At(atStart, 0f, 0f));
        Assert.AreEqual(s_green, At(atStart, -4f, 0f), "Pad clamps t to 0 first, so the later stop shows before the start.");
        Assert.AreEqual(s_blue, At(atEnd, 10f, 0f));
        Assert.AreEqual(s_blue, At(atEnd, 12f, 0f));
        AssertColor(new ColorF(0.1f, 0.9f, 0f, 1f), At(atEnd, 9f, 0f));
    }

    [TestMethod]
    public void Linear_StopsThatDoNotCoverTheUnitIntervalHoldTheirEndColors()
    {
        GradientStops stops = Stops((0.25f, s_red), (0.75f, s_blue));
        foreach (ExtendMode mode in new[] { ExtendMode.Pad, ExtendMode.Repeat, ExtendMode.Reflect })
        {
            LinearGradientPaint paint = Horizontal(stops, mode);

            Assert.AreEqual(s_red, At(paint, 1f, 0f), mode.ToString());
            Assert.AreEqual(s_red, At(paint, 2.5f, 0f), mode.ToString());
            AssertColor(new ColorF(0.5f, 0f, 0.5f, 1f), At(paint, 5f, 0f), message: mode.ToString());
            Assert.AreEqual(s_blue, At(paint, 7.5f, 0f), mode.ToString());
            Assert.AreEqual(s_blue, At(paint, 9f, 0f), mode.ToString());
        }
    }

    [TestMethod]
    public void Linear_SingleStopIsSolidInEveryExtendModeAndTransform()
    {
        GradientStops stops = Stops((0.4f, new ColorF(0.1f, 0.2f, 0.3f, 0.4f)));
        foreach (ExtendMode mode in new[] { ExtendMode.Pad, ExtendMode.Repeat, ExtendMode.Reflect })
        {
            LinearGradientPaint paint = Horizontal(stops, mode, transform: Matrix3x2.CreateScale(3f));

            Assert.AreEqual(new ColorF(0.1f, 0.2f, 0.3f, 0.4f), At(paint, -50f, 20f), mode.ToString());
            Assert.AreEqual(new ColorF(0.1f, 0.2f, 0.3f, 0.4f), At(paint, 14f, 0f), mode.ToString());
        }
    }

    // t from -2.25 to 3.25 for a black-to-white ramp, so that the gray value is the mapped t.
    [TestMethod]
    [DataRow(-2.25, 0.0, 0.75, 0.25)]
    [DataRow(-1.5, 0.0, 0.5, 0.5)]
    [DataRow(-1.0, 0.0, 0.0, 1.0)]
    [DataRow(-0.25, 0.0, 0.75, 0.25)]
    [DataRow(0.0, 0.0, 0.0, 0.0)]
    [DataRow(0.25, 0.25, 0.25, 0.25)]
    [DataRow(1.0, 1.0, 1.0, 1.0)]
    [DataRow(1.25, 1.0, 0.25, 0.75)]
    [DataRow(1.75, 1.0, 0.75, 0.25)]
    [DataRow(2.0, 1.0, 0.0, 0.0)]
    [DataRow(2.5, 1.0, 0.5, 0.5)]
    [DataRow(3.0, 1.0, 0.0, 1.0)]
    [DataRow(3.25, 1.0, 0.25, 0.75)]
    public void Linear_ExtendModesMapTOutsideTheUnitInterval(double t, double pad, double repeat, double reflect)
    {
        float x = (float)(t * 10.0);

        AssertColor(Gray(pad), At(Horizontal(s_blackToWhite, ExtendMode.Pad), x, 1f), message: "pad ");
        AssertColor(Gray(repeat), At(Horizontal(s_blackToWhite, ExtendMode.Repeat), x, 1f), message: "repeat ");
        AssertColor(Gray(reflect), At(Horizontal(s_blackToWhite, ExtendMode.Reflect), x, 1f), message: "reflect ");
    }

    [TestMethod]
    public void Linear_FarBeyondTheEndsStaysFiniteAndDefined()
    {
        LinearGradientPaint pad = Horizontal(s_blackToWhite);
        LinearGradientPaint repeat = Horizontal(s_blackToWhite, ExtendMode.Repeat);

        Assert.AreEqual(s_white, At(pad, 3e38f, 0f));
        Assert.AreEqual(s_black, At(pad, -3e38f, 0f));
        Assert.AreEqual(s_black, At(repeat, 3e38f, 0f), "A multiple of the period far away is a whole number of repeats.");
    }

    [TestMethod]
    public void Ramp_LinearSrgbInterpolatesInLinearLight()
    {
        LinearGradientPaint srgb = Horizontal(s_blackToWhite, space: GradientSpace.Srgb);
        LinearGradientPaint linear = Horizontal(s_blackToWhite, space: GradientSpace.LinearSrgb);

        AssertColor(Gray(0.5), At(srgb, 5f, 0f));
        AssertColor(Gray(Encode(0.5)), At(linear, 5f, 0f));
        AssertColor(Gray(Encode(0.25)), At(linear, 2.5f, 0f));
        Assert.AreEqual(0.7353569830524495, Encode(0.5), 1e-15, "The reference formula itself.");
        Assert.AreEqual(s_black, At(linear, 0f, 0f));
        Assert.AreEqual(s_white, At(linear, 10f, 0f));
    }

    [TestMethod]
    public void Ramp_PremultipliedAndStraightAlphaDiffer()
    {
        GradientStops stops = Stops((0f, s_red), (1f, new ColorF(0f, 0f, 1f, 0f)));
        LinearGradientPaint premultiplied = Horizontal(stops, alpha: AlphaInterpolation.Premultiplied);
        LinearGradientPaint straight = Horizontal(stops, alpha: AlphaInterpolation.Straight);

        AssertColor(new ColorF(1f, 0f, 0f, 0.5f), At(premultiplied, 5f, 0f));
        AssertColor(new ColorF(0.5f, 0f, 0.5f, 0.5f), At(straight, 5f, 0f));
        AssertColor(new ColorF(1f, 0f, 0f, 0.75f), At(premultiplied, 2.5f, 0f));
        AssertColor(new ColorF(0.75f, 0f, 0.25f, 0.75f), At(straight, 2.5f, 0f));
        Assert.AreEqual(default, At(premultiplied, 10f, 0f), "Fully transparent premultiplied loses its color.");
        Assert.AreEqual(new ColorF(0f, 0f, 1f, 0f), At(straight, 10f, 0f));
    }

    [TestMethod]
    public void Ramp_PremultipliedInLinearLightDividesBeforeEncoding()
    {
        GradientStops stops = Stops((0f, new ColorF(1f, 1f, 1f, 1f)), (1f, new ColorF(0f, 0f, 0f, 0f)));
        LinearGradientPaint paint = Horizontal(stops, space: GradientSpace.LinearSrgb);

        // Premultiplied: (1,1,1,1) and (0,0,0,0) give (0.5,0.5,0.5,0.5), which is white at alpha 0.5.
        AssertColor(new ColorF(1f, 1f, 1f, 0.5f), At(paint, 5f, 0f));
        // A half-transparent mid-gray stop: linear 0.5 encodes to 0.735..., independent of the alpha.
        GradientStops gray = Stops((0f, new ColorF(0f, 0f, 0f, 0.5f)), (1f, new ColorF(1f, 1f, 1f, 0.5f)));
        AssertColor(new ColorF((float)Encode(0.5), (float)Encode(0.5), (float)Encode(0.5), 0.5f), At(Horizontal(gray, space: GradientSpace.LinearSrgb), 5f, 0f));
    }

    // ---- Linear geometry ----

    [TestMethod]
    public void Linear_TIsTheProjectionOntoTheAxis()
    {
        var paint = new LinearGradientPaint(new PointF(0f, 0f), new PointF(10f, 10f), s_blackToWhite);

        AssertColor(Gray(0.5), At(paint, 10f, 0f));
        AssertColor(Gray(0.5), At(paint, 4f, 6f));
        AssertColor(Gray(0.5), At(paint, 0f, 10f));
        AssertColor(Gray(0.2), At(paint, 2f, 2f));
        AssertColor(Gray(0.2), At(paint, 4f, 0f));
        AssertColor(Gray(0.0), At(paint, -5f, 5f));
    }

    [TestMethod]
    public void Linear_AxisThatDoesNotStartAtTheOrigin()
    {
        var paint = new LinearGradientPaint(new PointF(100f, 50f), new PointF(100f, 30f), s_blackToWhite);

        AssertColor(Gray(0.25), At(paint, 7f, 45f));
        AssertColor(Gray(1.0), At(paint, 0f, 20f));
        AssertColor(Gray(0.0), At(paint, 0f, 60f));
    }

    [TestMethod]
    public void Linear_TransformMapsPaintSpaceToTheCommandSpace()
    {
        // Paint space is scaled by 10 and moved by (100, 50): the unit axis becomes the segment (100,50)-(110,50).
        var moved = new LinearGradientPaint(new PointF(0f, 0f), new PointF(1f, 0f), s_blackToWhite, transform: Matrix3x2.CreateScale(10f) * Matrix3x2.CreateTranslation(100f, 50f));
        AssertColor(Gray(0.5), At(moved, 105f, 77f));
        AssertColor(Gray(0.0), At(moved, 100f, 0f));
        AssertColor(Gray(1.0), At(moved, 110f, 0f));

        // A quarter turn (x axis to y axis, row-vector convention): the axis of length 10 now runs along +y.
        LinearGradientPaint turned = Horizontal(s_blackToWhite, transform: new Matrix3x2(0f, 1f, -1f, 0f, 0f, 0f));
        AssertColor(Gray(0.5), At(turned, 3f, 5f));
        AssertColor(Gray(0.2), At(turned, -40f, 2f));
        AssertColor(Gray(1.0), At(turned, 0f, 25f));
    }

    [TestMethod]
    public void Linear_DegenerateAxisPaintsTheLastStopInEveryExtendMode()
    {
        foreach (ExtendMode mode in new[] { ExtendMode.Pad, ExtendMode.Repeat, ExtendMode.Reflect })
        {
            var paint = new LinearGradientPaint(new PointF(3f, 4f), new PointF(3f, 4f), Stops((0f, s_red), (0.5f, s_green), (1f, s_blue)), mode);

            Assert.AreEqual(s_blue, At(paint, 3f, 4f), mode.ToString());
            Assert.AreEqual(s_blue, At(paint, -100f, 80f), mode.ToString());
        }
    }

    [TestMethod]
    public void Linear_NonInvertibleTransformDrawsNothing()
    {
        var singular = new Matrix3x2(1f, 0f, 0f, 0f, 5f, 5f);
        LinearGradientPaint gradient = Horizontal(s_blackToWhite, transform: singular);
        LinearGradientPaint solidStop = Horizontal(Stops((0f, s_red)), transform: Matrix3x2.CreateScale(0f));

        Assert.AreEqual(default(ColorF), At(gradient, 5f, 5f));
        Assert.AreEqual(default(ColorF), At(gradient, 0f, 0f));
        Assert.AreEqual(default(ColorF), At(solidStop, 1f, 1f));
    }

    [TestMethod]
    public void Gradients_AtNonFinitePointsAreTransparent()
    {
        LinearGradientPaint linear = Horizontal(s_blackToWhite);
        var radial = new RadialGradientPaint(new PointF(0f, 0f), 0f, new PointF(0f, 0f), 5f, s_blackToWhite);

        Assert.AreEqual(default(ColorF), At(linear, float.NaN, 0f));
        Assert.AreEqual(default(ColorF), At(linear, 0f, float.PositiveInfinity));
        Assert.AreEqual(default(ColorF), At(radial, float.NegativeInfinity, 0f));
    }

    [TestMethod]
    public void Linear_MatchesTheClosedFormForRandomGeometry()
    {
        var random = new Random(3004);
        for (int i = 0; i < 400; i++)
        {
            GradientStops stops = RandomStops(random, out double[] offsets, out double[][] colors);
            var start = new PointF(Next(random, 100), Next(random, 100));
            var end = new PointF(Next(random, 100), Next(random, 100));
            Matrix3x2 matrix = RandomMatrix(random);
            GradientSpace space = random.Next(2) == 0 ? GradientSpace.Srgb : GradientSpace.LinearSrgb;
            AlphaInterpolation alpha = random.Next(2) == 0 ? AlphaInterpolation.Premultiplied : AlphaInterpolation.Straight;
            var extend = (ExtendMode)random.Next(3);
            var paint = new LinearGradientPaint(start, end, stops, extend, space, alpha, matrix);
            var page = new PointF(Next(random, 300), Next(random, 300));

            (double px, double py) = ToPaintSpace(matrix, page.X, page.Y);
            double dx = (double)end.X - start.X;
            double dy = (double)end.Y - start.Y;
            double t = (((px - start.X) * dx) + ((py - start.Y) * dy)) / ((dx * dx) + (dy * dy));
            ColorF expected = ReferenceRamp(offsets, colors, ReferenceExtend(t, extend), space == GradientSpace.LinearSrgb, alpha == AlphaInterpolation.Premultiplied);

            AssertColor(expected, At(paint, page.X, page.Y), 2e-6f, $"case {i}, t={t}: ");
        }
    }

    // ---- Radial: concentric and focal cases against closed forms ----

    [TestMethod]
    public void Radial_ConcentricCirclesGiveDistanceOverRadius()
    {
        var paint = new RadialGradientPaint(new PointF(10f, 20f), 0f, new PointF(10f, 20f), 5f, s_blackToWhite);

        AssertColor(Gray(0.0), At(paint, 10f, 20f));
        AssertColor(Gray(0.5), At(paint, 12.5f, 20f));
        AssertColor(Gray(0.5), At(paint, 10f, 17.5f));
        AssertColor(Gray(0.6), At(paint, 11.8f, 22.4f), message: "offset (1.8, 2.4) is 3 from the center: ");
        AssertColor(Gray(1.0), At(paint, 15f, 20f));
        AssertColor(Gray(1.0), At(paint, 100f, 100f));
    }

    [TestMethod]
    public void Radial_ExtendModesBeyondTheEndCircle()
    {
        var center = new PointF(0f, 0f);

        AssertColor(Gray(1.0), At(new RadialGradientPaint(center, 0f, center, 4f, s_blackToWhite, ExtendMode.Pad), 6f, 0f));
        AssertColor(Gray(0.5), At(new RadialGradientPaint(center, 0f, center, 4f, s_blackToWhite, ExtendMode.Repeat), 6f, 0f));
        AssertColor(Gray(0.5), At(new RadialGradientPaint(center, 0f, center, 4f, s_blackToWhite, ExtendMode.Reflect), 6f, 0f));
        AssertColor(Gray(0.25), At(new RadialGradientPaint(center, 0f, center, 4f, s_blackToWhite, ExtendMode.Repeat), 5f, 0f));
        AssertColor(Gray(0.75), At(new RadialGradientPaint(center, 0f, center, 4f, s_blackToWhite, ExtendMode.Reflect), 5f, 0f));
        AssertColor(Gray(0.0), At(new RadialGradientPaint(center, 0f, center, 4f, s_blackToWhite, ExtendMode.Repeat), 8f, 0f));
        AssertColor(Gray(0.0), At(new RadialGradientPaint(center, 0f, center, 4f, s_blackToWhite, ExtendMode.Reflect), 8f, 0f));
    }

    [TestMethod]
    public void Radial_ConcentricWithFocalRadiusStartsAtTheFocalCircle()
    {
        var center = new PointF(0f, 0f);
        var paint = new RadialGradientPaint(center, 2f, center, 6f, s_blackToWhite);

        AssertColor(Gray(0.0), At(paint, 0f, 0f), message: "inside the focal circle, s < 0 with r(s) >= 0: ");
        AssertColor(Gray(0.0), At(paint, 2f, 0f));
        AssertColor(Gray(0.5), At(paint, 0f, 4f));
        AssertColor(Gray(0.75), At(paint, -5f, 0f));
        AssertColor(Gray(1.0), At(paint, 6f, 0f));

        var reflect = new RadialGradientPaint(center, 2f, center, 6f, s_blackToWhite, ExtendMode.Reflect);
        AssertColor(Gray(0.5), At(reflect, 0f, 0f), message: "s = -0.5 reflects to 0.5: ");
    }

    [TestMethod]
    public void Radial_ShrinkingCirclesWithFocalRadiusAboveEndRadius()
    {
        var center = new PointF(0f, 0f);
        var paint = new RadialGradientPaint(center, 10f, center, 0f, s_blackToWhite);

        AssertColor(Gray(1.0), At(paint, 0f, 0f));
        AssertColor(Gray(0.5), At(paint, 5f, 0f));
        AssertColor(Gray(0.0), At(paint, 10f, 0f));
        AssertColor(Gray(0.0), At(paint, 15f, 0f), message: "s = -0.5: ");
    }

    [TestMethod]
    public void Radial_FocalPointAtTheFocalCenterIsTheFirstStop()
    {
        var paint = new RadialGradientPaint(new PointF(2f, 0f), 0f, new PointF(0f, 0f), 10f, Stops((0f, s_red), (1f, s_blue)));

        Assert.AreEqual(s_red, At(paint, 2f, 0f));
    }

    [TestMethod]
    public void Radial_FocalPointInsideTheEndCircleMatchesTheRayForm()
    {
        var focal = new PointF(2f, 0f);
        var center = new PointF(0f, 0f);
        var paint = new RadialGradientPaint(focal, 0f, center, 10f, s_blackToWhite);

        // From the focal point, along +x the end circle is 8 away; along -x 12 away; so s = distance / 8 and distance / 12.
        AssertColor(Gray(0.5), At(paint, 6f, 0f));
        AssertColor(Gray(8.0 / 12.0), At(paint, -6f, 0f));
        AssertColor(Gray(1.0), At(paint, 0f, 10f), message: "on the end circle: ");
        AssertColor(Gray(1.0), At(paint, 12f, 0f));

        var repeat = new RadialGradientPaint(focal, 0f, center, 10f, s_blackToWhite, ExtendMode.Repeat);
        var reflect = new RadialGradientPaint(focal, 0f, center, 10f, s_blackToWhite, ExtendMode.Reflect);
        AssertColor(Gray(0.25), At(repeat, 12f, 0f), message: "s = 1.25: ");
        AssertColor(Gray(0.75), At(reflect, 12f, 0f), message: "s = 1.25: ");
        AssertColor(Gray(0.75), At(repeat, 16f, 0f), message: "s = 1.75: ");
        AssertColor(Gray(0.25), At(reflect, 16f, 0f), message: "s = 1.75: ");
    }

    [TestMethod]
    public void Radial_FocalPointOnTheEndCircle()
    {
        var paint = new RadialGradientPaint(new PointF(10f, 0f), 0f, new PointF(0f, 0f), 10f, s_blackToWhite);

        AssertColor(Gray(0.5), At(paint, 0f, 0f));
        AssertColor(Gray(0.5), At(paint, 5f, 5f), message: "the circle for s = 0.5 has center (5, 0) and radius 5: ");
        AssertColor(Gray(1.0), At(paint, -10f, 0f));
        Assert.AreEqual(default(ColorF), At(paint, 10f, 0f), "The point of tangency lies on every circle, so s is unbounded and nothing is painted.");
        Assert.AreEqual(default(ColorF), At(paint, 11f, 0f), "Beyond the tangent line no circle of the family reaches the point.");
        Assert.AreEqual(default(ColorF), At(paint, 10f, 5f), "On the tangent line s is infinite.");
        Assert.AreEqual(default(ColorF), At(paint, 20f, 3f));
    }

    [TestMethod]
    public void Radial_FocalPointOutsideTheEndCirclePaintsOnlyTheCone()
    {
        var focal = new PointF(30f, 0f);
        var paint = new RadialGradientPaint(focal, 0f, new PointF(0f, 0f), 10f, s_blackToWhite);

        // On the axis the nearer intersection (20 away) gives the larger s.
        AssertColor(Gray(0.75), At(paint, 15f, 0f));
        AssertColor(Gray(1.0), At(paint, 5f, 0f), message: "s = 1.25 pads to 1: ");

        // Inside the cone but off the axis: ray form with the nearer intersection.
        double s = RayParameter(focal.X, focal.Y, 0.0, 0.0, 10.0, 15.0, 3.0);
        Assert.IsTrue(s > 0.7 && s < 0.72);
        AssertColor(Gray(s), At(paint, 15f, 3f));

        // Outside the cone, and behind the apex, nothing is painted.
        Assert.AreEqual(default(ColorF), At(paint, 15f, 10f));
        Assert.AreEqual(default(ColorF), At(paint, 40f, 0f));
        Assert.AreEqual(default(ColorF), At(paint, 35f, 1f));
        Assert.AreEqual(default(ColorF), At(paint, 30f, 4f));
    }

    [TestMethod]
    public void Radial_ConeIsPaintedWithEveryExtendModeWhereASolutionExists()
    {
        var focal = new PointF(30f, 0f);
        foreach (ExtendMode mode in new[] { ExtendMode.Pad, ExtendMode.Repeat, ExtendMode.Reflect })
        {
            var paint = new RadialGradientPaint(focal, 0f, new PointF(0f, 0f), 10f, s_blackToWhite, mode);

            Assert.AreEqual(default(ColorF), At(paint, 40f, 0f), mode.ToString());
            Assert.AreEqual(default(ColorF), At(paint, 15f, 10f), mode.ToString());
            AssertColor(Gray(0.75), At(paint, 15f, 0f), message: mode + " ");
        }

        // s = 1.25 on the axis at x = 5.
        AssertColor(Gray(0.25), At(new RadialGradientPaint(focal, 0f, new PointF(0f, 0f), 10f, s_blackToWhite, ExtendMode.Repeat), 5f, 0f));
        AssertColor(Gray(0.75), At(new RadialGradientPaint(focal, 0f, new PointF(0f, 0f), 10f, s_blackToWhite, ExtendMode.Reflect), 5f, 0f));
    }

    [TestMethod]
    public void Radial_TransformTurnsCirclesIntoEllipses()
    {
        var paint = new RadialGradientPaint(new PointF(0f, 0f), 0f, new PointF(0f, 0f), 1f, s_blackToWhite, transform: Matrix3x2.CreateScale(10f, 5f) * Matrix3x2.CreateTranslation(100f, 100f));

        AssertColor(Gray(0.0), At(paint, 100f, 100f));
        AssertColor(Gray(0.5), At(paint, 105f, 100f));
        AssertColor(Gray(0.5), At(paint, 100f, 102.5f));
        AssertColor(Gray(1.0), At(paint, 106f, 104f), message: "(0.6, 0.8) in paint space: ");
        AssertColor(Gray(1.0), At(paint, 110f, 100f));
    }

    [TestMethod]
    public void Radial_NonInvertibleTransformDrawsNothing()
    {
        var paint = new RadialGradientPaint(new PointF(0f, 0f), 0f, new PointF(0f, 0f), 5f, s_blackToWhite, transform: new Matrix3x2(2f, 4f, 1f, 2f, 0f, 0f));

        Assert.AreEqual(default(ColorF), At(paint, 0f, 0f));
        Assert.AreEqual(default(ColorF), At(paint, 3f, 3f));
    }

    [TestMethod]
    public void Radial_IdenticalCirclesHaveNoDirection()
    {
        GradientStops stops = Stops((0f, s_red), (1f, s_blue));
        var zero = new RadialGradientPaint(new PointF(5f, 5f), 0f, new PointF(5f, 5f), 0f, stops);
        var positive = new RadialGradientPaint(new PointF(5f, 5f), 3f, new PointF(5f, 5f), 3f, stops);

        Assert.AreEqual(s_blue, At(zero, 5f, 5f), "A zero radius paints the last stop, as SVG does.");
        Assert.AreEqual(s_blue, At(zero, -40f, 9f));
        Assert.AreEqual(default(ColorF), At(positive, 5f, 5f));
        Assert.AreEqual(default(ColorF), At(positive, 8f, 5f));
    }

    [TestMethod]
    public void Radial_ZeroRadiiWithDifferentCentersPaintOnlyTheCenterLine()
    {
        var paint = new RadialGradientPaint(new PointF(0f, 0f), 0f, new PointF(10f, 0f), 0f, s_blackToWhite);

        AssertColor(Gray(0.5), At(paint, 5f, 0f));
        AssertColor(Gray(0.0), At(paint, -3f, 0f));
        Assert.AreEqual(default(ColorF), At(paint, 5f, 1f));
    }

    [TestMethod]
    public void Radial_GeneralTwoCircleFamilyMatchesAScanWithBisection()
    {
        // Circle pairs that are not concentric, with focal radius above and below the end radius, apart, nested and overlapping.
        (float X0, float Y0, float R0, float X1, float Y1, float R1)[] pairs =
        [
            (0f, 0f, 1f, 3f, 1f, 2f),
            (0f, 0f, 3f, 1f, 1f, 1f),
            (-4f, 0f, 2f, 4f, 0f, 1f),
            (0f, 0f, 5f, 1f, 0f, 2f),
            (1f, 1f, 0.5f, 0f, 0f, 6f),
            (0f, 0f, 2f, 5f, 0f, 2f),
            (0f, 0f, 1f, 0f, 3f, 3f),
        ];
        var random = new Random(3005);
        int compared = 0;
        foreach ((float x0, float y0, float r0, float x1, float y1, float r1) in pairs)
        {
            var paint = new RadialGradientPaint(new PointF(x0, y0), r0, new PointF(x1, y1), r1, s_blackToWhite, ExtendMode.Pad);
            for (int i = 0; i < 300; i++)
            {
                float px = Next(random, 12);
                float py = Next(random, 12);
                double? s = ScanLargestS(x0, y0, r0, x1, y1, r1, px, py);
                if (s is null)
                {
                    continue;
                }

                ColorF actual = At(paint, px, py);
                AssertColor(Gray(Math.Clamp(s.Value, 0.0, 1.0)), actual, 1e-5f, $"pair ({x0},{y0},{r0})-({x1},{y1},{r1}) at ({px},{py}) s={s}: ");
                compared++;
            }
        }

        Assert.IsGreaterThan(500, compared, "The scan should find a solution for most sampled points.");
    }

    [TestMethod]
    public void Radial_AgreesWithTheRayFormForRandomFocalPointsInsideAndOutside()
    {
        var random = new Random(3006);
        int painted = 0;
        for (int i = 0; i < 500; i++)
        {
            float cx = Next(random, 3);
            float cy = Next(random, 3);
            float radius = 2f + Math.Abs(Next(random, 6));
            float fx = Next(random, 8);
            float fy = Next(random, 8);
            float px = Next(random, 30);
            float py = Next(random, 30);
            var paint = new RadialGradientPaint(new PointF(fx, fy), 0f, new PointF(cx, cy), radius, s_blackToWhite, ExtendMode.Reflect);

            double s = RayParameter(fx, fy, cx, cy, radius, px, py);
            ColorF expected = double.IsNaN(s) ? default(ColorF) : Gray(ReferenceExtend(s, ExtendMode.Reflect));

            AssertColor(expected, At(paint, px, py), 1e-5f, $"case {i} s={s}: ");
            painted += double.IsNaN(s) ? 0 : 1;
        }

        Assert.IsGreaterThan(150, painted);
    }

    [TestMethod]
    public void Evaluate_IsDeterministicAcrossCalls()
    {
        var paint = new RadialGradientPaint(new PointF(1.5f, 2.5f), 0.5f, new PointF(7f, 3f), 4f, Stops((0f, s_red), (0.3f, s_green), (1f, s_blue)), ExtendMode.Reflect, GradientSpace.LinearSrgb);

        ColorF first = At(paint, 3.3f, 1.1f);
        for (int i = 0; i < 5; i++)
        {
            Assert.AreEqual(first, At(paint, 3.3f, 1.1f));
        }
    }

    // ---- Independent references ----

    private static float Next(Random random, double range)
    {
        return (float)(((random.NextDouble() * 2.0) - 1.0) * range);
    }

    private static Matrix3x2 RandomMatrix(Random random)
    {
        float angle = Next(random, 3.0);
        float sx = 0.5f + (float)random.NextDouble();
        float sy = 0.5f + (float)random.NextDouble();
        return (Matrix3x2.CreateScale(sx, sy) * Matrix3x2.CreateRotation(angle)) * Matrix3x2.CreateTranslation(Next(random, 40), Next(random, 40));
    }

    private static GradientStops RandomStops(Random random, out double[] offsets, out double[][] colors)
    {
        int count = 2 + random.Next(4);
        offsets = new double[count];
        colors = new double[count][];
        var stops = new GradientStop[count];
        for (int i = 0; i < count; i++)
        {
            // Strictly increasing offsets, so that no hard stop makes the expected value jump.
            float offset = (i + (0.1f + (0.8f * (float)random.NextDouble()))) / count;
            var color = new ColorF((float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble(), 0.2f + (0.8f * (float)random.NextDouble()));
            stops[i] = new GradientStop(offset, color);
            offsets[i] = offset;
            colors[i] = [color.R, color.G, color.B, color.A];
        }

        return GradientStops.Create(stops);
    }

    // The inverse of x' = x M11 + y M21 + M31, y' = x M12 + y M22 + M32 by the adjugate.
    private static (double X, double Y) ToPaintSpace(Matrix3x2 m, double x, double y)
    {
        double det = ((double)m.M11 * m.M22) - ((double)m.M12 * m.M21);
        double u = x - m.M31;
        double v = y - m.M32;
        return (((u * m.M22) - (v * m.M21)) / det, ((v * m.M11) - (u * m.M12)) / det);
    }

    private static double Encode(double linear)
    {
        return linear <= 0.0031308 ? 12.92 * linear : (1.055 * Math.Pow(linear, 1.0 / 2.4)) - 0.055;
    }

    private static double Decode(double encoded)
    {
        return encoded <= 0.04045 ? encoded / 12.92 : Math.Pow((encoded + 0.055) / 1.055, 2.4);
    }

    // Triangle-wave and fractional-part forms of the extend modes; they agree with the evaluator away from the integers.
    private static double ReferenceExtend(double t, ExtendMode mode)
    {
        if (t >= 0.0 && t <= 1.0)
        {
            return t;
        }

        switch (mode)
        {
            case ExtendMode.Repeat:
                return (((t % 1.0) + 1.0) % 1.0);
            case ExtendMode.Reflect:
                return 1.0 - Math.Abs((((t % 2.0) + 2.0) % 2.0) - 1.0);
            default:
                return t < 0.0 ? 0.0 : 1.0;
        }
    }

    // The last stop whose offset is not above t starts the segment; interpolation is c0 + f (c1 - c0).
    private static ColorF ReferenceRamp(double[] offsets, double[][] colors, double t, bool linear, bool premultiplied)
    {
        int n = offsets.Length;
        int index = -1;
        for (int i = 0; i < n; i++)
        {
            if (offsets[i] <= t)
            {
                index = i;
            }
        }

        double[] a;
        double[] b;
        double f;
        if (index < 0)
        {
            a = b = colors[0];
            f = 0.0;
        }
        else if (index == n - 1)
        {
            a = b = colors[n - 1];
            f = 0.0;
        }
        else
        {
            a = colors[index];
            b = colors[index + 1];
            f = (t - offsets[index]) / (offsets[index + 1] - offsets[index]);
        }

        double[] ca = Working(a, linear, premultiplied);
        double[] cb = Working(b, linear, premultiplied);
        double[] mix = new double[4];
        for (int k = 0; k < 4; k++)
        {
            mix[k] = ca[k] + (f * (cb[k] - ca[k]));
        }

        if (premultiplied)
        {
            if (mix[3] <= 0.0)
            {
                return default;
            }

            for (int k = 0; k < 3; k++)
            {
                mix[k] /= mix[3];
            }
        }

        if (linear)
        {
            for (int k = 0; k < 3; k++)
            {
                mix[k] = Encode(mix[k]);
            }
        }

        return new ColorF((float)mix[0], (float)mix[1], (float)mix[2], (float)mix[3]);
    }

    private static double[] Working(double[] color, bool linear, bool premultiplied)
    {
        double[] result = new double[4];
        for (int k = 0; k < 3; k++)
        {
            double c = linear ? Decode(color[k]) : color[k];
            result[k] = premultiplied ? c * color[3] : c;
        }

        result[3] = color[3];
        return result;
    }

    // Parameter s of the circle through (px, py) when the focal circle is a point at (fx, fy) and the end circle is
    // (cx, cy, radius): the circles are the end circle scaled by s about the focal point, so s is the distance from the focal
    // point to the point divided by the distance from the focal point to the end circle along the same ray. The nearest
    // intersection ahead of the focal point gives the largest s. NaN when the ray never meets the circle ahead of the focal point.
    private static double RayParameter(double fx, double fy, double cx, double cy, double radius, double px, double py)
    {
        double ux = px - fx;
        double uy = py - fy;
        double rho = Math.Sqrt((ux * ux) + (uy * uy));
        if (rho == 0.0)
        {
            return 0.0;
        }

        ux /= rho;
        uy /= rho;
        double wx = fx - cx;
        double wy = fy - cy;
        double along = (ux * wx) + (uy * wy);
        double discriminant = (along * along) - ((wx * wx) + (wy * wy) - (radius * radius));
        if (discriminant < 0.0)
        {
            return double.NaN;
        }

        double root = Math.Sqrt(discriminant);
        double near = -along - root;
        double far = -along + root;
        if (far <= 0.0)
        {
            return double.NaN;
        }

        // Inside the circle the near intersection is behind the focal point and the far one is the only one ahead.
        double length = near > 0.0 ? near : far;
        return rho / length;
    }

    // The largest s in [-30, 30] with r(s) >= 0 and |p - c(s)| = r(s), found by a scan for sign changes of
    // g(s) = |p - c(s)| - r(s) and bisection; null when there is none or when the root is too near the scan limits to trust.
    private static double? ScanLargestS(double x0, double y0, double r0, double x1, double y1, double r1, double px, double py)
    {
        double G(double s)
        {
            double cx = x0 + (s * (x1 - x0));
            double cy = y0 + (s * (y1 - y0));
            return Math.Sqrt(((px - cx) * (px - cx)) + ((py - cy) * (py - cy))) - (r0 + (s * (r1 - r0)));
        }

        const double ScanStep = 2e-3;
        const double ScanLimit = 60.0;
        double ghi = G(ScanLimit);
        for (double s = ScanLimit; s > -ScanLimit; s -= ScanStep)
        {
            double hi = s;
            double lo = s - ScanStep;
            double glo = G(lo);
            double gHiForSign = ghi;
            ghi = glo;
            if ((gHiForSign > 0.0) == (glo > 0.0) && gHiForSign != 0.0 && glo != 0.0)
            {
                continue;
            }

            double signHi = gHiForSign;
            for (int i = 0; i < 60; i++)
            {
                double mid = (hi + lo) / 2.0;
                if ((G(mid) > 0.0) == (signHi > 0.0))
                {
                    hi = mid;
                }
                else
                {
                    lo = mid;
                }
            }

            double root = (hi + lo) / 2.0;
            if (r0 + (root * (r1 - r0)) >= 0.0)
            {
                return Math.Abs(root) > ScanLimit - 1.0 ? null : root;
            }
        }

        return null;
    }
}
