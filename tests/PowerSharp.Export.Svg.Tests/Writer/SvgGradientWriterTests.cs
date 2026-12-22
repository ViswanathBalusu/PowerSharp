// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Xml.Linq;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests.Writer;

/// <summary>
/// Tests of the gradient writer (T29.04.01, FR-SVG-027, FR-SVG-028, SR-SVG-011): the markup of linear and radial gradients, the cases that are solid colors, nothing or raster islands, the stops that
/// make linear-light interpolation come out right, and the page emitter that refers to them. The expected markup is written out from the spec; the linear-light reference is the sRGB transfer function of
/// IEC 61966-2-1 written here from its constants, not the library's. Where a test reads the output back it does so with <see cref="XDocument"/>. The visual scenes of both profiles wait for the browser
/// corpus (TR-SVG-004).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgGradientWriterTests
{
    private const string Open = "<svg xmlns=\"http://www.w3.org/2000/svg\">";

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);
    private static readonly ColorF s_black = new(0f, 0f, 0f, 1f);
    private static readonly ColorF s_white = new(1f, 1f, 1f, 1f);

    private static GradientStops Stops(params (float Offset, ColorF Color)[] stops)
    {
        return GradientStops.Create([.. stops.Select(static s => new GradientStop(s.Offset, s.Color))]);
    }

    private static GradientStops RedBlue()
    {
        return Stops((0f, s_red), (1f, s_blue));
    }

    private static LinearGradientPaint Linear(
        GradientStops stops,
        float x1 = 0f,
        float y1 = 0f,
        float x2 = 10f,
        float y2 = 0f,
        ExtendMode extend = ExtendMode.Pad,
        GradientSpace space = GradientSpace.Srgb,
        Matrix3x2? transform = null)
    {
        return new LinearGradientPaint(new PointF(x1, y1), new PointF(x2, y2), stops, extend, space, transform: transform);
    }

    private static RadialGradientPaint Radial(
        GradientStops stops,
        PointF focal,
        float focalRadius,
        PointF center,
        float radius,
        ExtendMode extend = ExtendMode.Pad,
        Matrix3x2? transform = null)
    {
        return new RadialGradientPaint(focal, focalRadius, center, radius, stops, extend, transform: transform);
    }

    private static string Markup(SvgPageBuffer element)
    {
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("svg", "http://www.w3.org/2000/svg");
            element.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        string svg = text.ToString();
        Assert.StartsWith(Open, svg);
        return svg[Open.Length..^"</svg>".Length];
    }

    private static string Markup(Paint paint, SvgProfile profile = SvgProfile.Svg11, int decimals = 3)
    {
        return Markup(SvgGradientWriter.Build(paint, profile, decimals));
    }

    // ------------------------------------------------------------------ linear gradients (FR-SVG-027, SR-SVG-011)

    [TestMethod]
    [Requirement("FR-SVG-027")]
    public void ALinearGradient_IsInUserSpace_WithItsAxisAndStops()
    {
        string markup = Markup(Linear(RedBlue(), 1f, 2f, 11f, 3.5f));

        Assert.AreEqual(
            "<linearGradient gradientUnits=\"userSpaceOnUse\" x1=\"1\" y1=\"2\" x2=\"11\" y2=\"3.5\">"
            + "<stop offset=\"0\" stop-color=\"#ff0000\" /><stop offset=\"1\" stop-color=\"#0000ff\" /></linearGradient>",
            markup);
    }

    [TestMethod]
    [Requirement("FR-SVG-027")]
    [Requirement("SR-SVG-011")]
    public void ThePaintTransform_IsTheGradientTransform_WithSixDigits_AndTheIdentityIsLeftOut()
    {
        string moved = Markup(Linear(RedBlue(), transform: new Matrix3x2(2f, 0.5f, -0.25f, 3f, 4.123456789f, 5f)));
        string identity = Markup(Linear(RedBlue(), transform: Matrix3x2.Identity));

        Assert.Contains("x2=\"10\" y2=\"0\" gradientTransform=\"matrix(2 0.5 -0.25 3 4.123457 5)\">", moved);
        Assert.DoesNotContain("gradientTransform", identity);
    }

    [TestMethod]
    [Requirement("SR-SVG-011")]
    public void TheExtendMode_IsTheSpreadMethod_AndPadIsTheDefault()
    {
        Assert.DoesNotContain("spreadMethod", Markup(Linear(RedBlue(), extend: ExtendMode.Pad)));
        Assert.Contains("y2=\"0\" spreadMethod=\"repeat\">", Markup(Linear(RedBlue(), extend: ExtendMode.Repeat)));
        Assert.Contains("y2=\"0\" spreadMethod=\"reflect\">", Markup(Linear(RedBlue(), extend: ExtendMode.Reflect)));

        // The transform comes first, then the spread method.
        Assert.Contains(
            "gradientTransform=\"matrix(1 0 0 1 1 0)\" spreadMethod=\"reflect\"",
            Markup(Linear(RedBlue(), extend: ExtendMode.Reflect, transform: Matrix3x2.CreateTranslation(1f, 0f))));
    }

    [TestMethod]
    [Requirement("SR-SVG-011")]
    public void Stops_HaveOffsetColorAndOpacity_AndAHardStopKeepsItsEqualOffsets()
    {
        // 0.2, 0.4 and 0.6 of 255 are 51, 102 and 153: 0x33, 0x66 and 0x99. 1/3 is written with five digits.
        GradientStops stops = Stops(
            (0f, new ColorF(0.2f, 0.4f, 0.6f, 0.5f)),
            (1f / 3f, new ColorF(0.2f, 0.4f, 0.6f, 0.5f)),
            (1f / 3f, s_blue),
            (1f, new ColorF(0f, 1f, 0f, 0.25f)));

        string markup = Markup(Linear(stops));

        Assert.Contains(
            "<stop offset=\"0\" stop-color=\"#336699\" stop-opacity=\"0.5\" />"
            + "<stop offset=\"0.33333\" stop-color=\"#336699\" stop-opacity=\"0.5\" />"
            + "<stop offset=\"0.33333\" stop-color=\"#0000ff\" />"
            + "<stop offset=\"1\" stop-color=\"#00ff00\" stop-opacity=\"0.25\" />",
            markup);
    }

    [TestMethod]
    [Requirement("FR-SVG-018")]
    public void TheAxis_UsesTheCoordinateDecimals()
    {
        Assert.Contains("x2=\"3.14\"", Markup(Linear(RedBlue(), x2: 3.14159f), decimals: 2));
        Assert.Contains("x2=\"3\"", Markup(Linear(RedBlue(), x2: 3.14159f), decimals: 0));
    }

    [TestMethod]
    [Requirement("FR-SVG-027")]
    public void ALinearGradientWithoutADirection_IsTheLastStopEverywhere()
    {
        SvgGradientPlan plan = SvgGradientWriter.Plan(Linear(RedBlue(), 5f, 5f, 5f, 5f), SvgProfile.Svg11);

        Assert.AreEqual(SvgGradientOutcome.Solid, plan.Outcome);
        Assert.AreEqual(s_blue, plan.Color);
    }

    [TestMethod]
    [Requirement("FR-SVG-027")]
    public void AGradientWithOneStop_IsThatColor_AndWithOnlyTransparentStopsIsNothing()
    {
        var half = new ColorF(0f, 1f, 0f, 0.5f);
        SvgGradientPlan single = SvgGradientWriter.Plan(Linear(Stops((0.5f, half))), SvgProfile.Svg2);
        SvgGradientPlan invisibleSingle = SvgGradientWriter.Plan(Linear(Stops((0f, new ColorF(1f, 0f, 0f, 0f)))), SvgProfile.Svg2);
        SvgGradientPlan invisible = SvgGradientWriter.Plan(Linear(Stops((0f, new ColorF(1f, 0f, 0f, 0f)), (1f, new ColorF(0f, 0f, 1f, 0.0001f)))), SvgProfile.Svg2);
        SvgGradientPlan visible = SvgGradientWriter.Plan(Linear(Stops((0f, new ColorF(1f, 0f, 0f, 0f)), (1f, new ColorF(0f, 0f, 1f, 0.5f)))), SvgProfile.Svg2);

        Assert.AreEqual(new SvgGradientPlan(SvgGradientOutcome.Solid, half), single);
        Assert.AreEqual(SvgGradientOutcome.Nothing, invisibleSingle.Outcome);
        Assert.AreEqual(SvgGradientOutcome.Nothing, invisible.Outcome);
        Assert.AreEqual(SvgGradientOutcome.Gradient, visible.Outcome);
    }

    // ------------------------------------------------------------------ radial gradients (FR-SVG-028)

    [TestMethod]
    [Requirement("FR-SVG-028")]
    public void ARadialGradient_IsTheEndCircle_AndTheFocalPoint()
    {
        string markup = Markup(Radial(RedBlue(), new PointF(40f, 55f), 0f, new PointF(50f, 60f), 30f));

        Assert.AreEqual(
            "<radialGradient gradientUnits=\"userSpaceOnUse\" cx=\"50\" cy=\"60\" r=\"30\" fx=\"40\" fy=\"55\">"
            + "<stop offset=\"0\" stop-color=\"#ff0000\" /><stop offset=\"1\" stop-color=\"#0000ff\" /></radialGradient>",
            markup);
    }

    [TestMethod]
    [Requirement("FR-SVG-028")]
    [Requirement("SR-SVG-011")]
    public void ARadialGradient_HasTheTransformAndTheSpreadMethodAfterTheCircles()
    {
        string markup = Markup(Radial(RedBlue(), new PointF(1f, 1f), 0f, new PointF(1f, 1f), 4f, ExtendMode.Repeat, Matrix3x2.CreateScale(2f)));

        Assert.Contains("fx=\"1\" fy=\"1\" gradientTransform=\"matrix(2 0 0 2 0 0)\" spreadMethod=\"repeat\">", markup);
    }

    [TestMethod]
    [Requirement("FR-SVG-028")]
    public void UnderSvg2_TheFocalRadiusIsFr_AndNotWrittenWhenItIsZero()
    {
        RadialGradientPaint withFocalRadius = Radial(RedBlue(), new PointF(1f, 1f), 2.5f, new PointF(1f, 1f), 10f);

        Assert.Contains("fx=\"1\" fy=\"1\" fr=\"2.5\">", Markup(withFocalRadius, SvgProfile.Svg2));
        Assert.DoesNotContain("fr=", Markup(Radial(RedBlue(), new PointF(1f, 1f), 0f, new PointF(1f, 1f), 10f), SvgProfile.Svg2));
    }

    [TestMethod]
    [Requirement("FR-SVG-028")]
    public void ANonZeroFocalRadius_UnderSvg11_IsAnIsland()
    {
        RadialGradientPaint paint = Radial(RedBlue(), new PointF(1f, 1f), 2.5f, new PointF(1f, 1f), 10f);

        Assert.AreEqual(SvgGradientOutcome.Island, SvgGradientWriter.Plan(paint, SvgProfile.Svg11).Outcome);
        Assert.AreEqual(SvgGradientOutcome.Gradient, SvgGradientWriter.Plan(paint, SvgProfile.Svg2).Outcome);
        _ = Assert.ThrowsExactly<ArgumentException>(() => SvgGradientWriter.Build(paint, SvgProfile.Svg11, 3));
    }

    [TestMethod]
    [Requirement("FR-SVG-028")]
    public void AFocalPointOutsideTheEndCircle_IsAnIsland_InBothProfiles()
    {
        // Center (0, 0), radius 5: the point (3, 4) is on the circle (3-4-5), (3, 4.1) is outside.
        RadialGradientPaint onCircle = Radial(RedBlue(), new PointF(3f, 4f), 0f, new PointF(0f, 0f), 5f);
        RadialGradientPaint outside = Radial(RedBlue(), new PointF(3f, 4.1f), 0f, new PointF(0f, 0f), 5f);

        foreach (SvgProfile profile in new[] { SvgProfile.Svg11, SvgProfile.Svg2 })
        {
            Assert.AreEqual(SvgGradientOutcome.Gradient, SvgGradientWriter.Plan(onCircle, profile).Outcome, "On the circle is not outside.");
            Assert.AreEqual(SvgGradientOutcome.Island, SvgGradientWriter.Plan(outside, profile).Outcome);
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-028")]
    public void AnEndRadiusOfZero_WithAFocalCircleElsewhere_IsAnIsland()
    {
        RadialGradientPaint paint = Radial(RedBlue(), new PointF(1f, 0f), 0f, new PointF(0f, 0f), 0f);

        Assert.AreEqual(SvgGradientOutcome.Island, SvgGradientWriter.Plan(paint, SvgProfile.Svg2).Outcome);
    }

    [TestMethod]
    [Requirement("FR-SVG-028")]
    public void EqualCircles_AreTheLastStopWhenTheRadiusIsZero_AndNothingOtherwise()
    {
        SvgGradientPlan point = SvgGradientWriter.Plan(Radial(RedBlue(), new PointF(2f, 2f), 0f, new PointF(2f, 2f), 0f), SvgProfile.Svg2);
        SvgGradientPlan ring = SvgGradientWriter.Plan(Radial(RedBlue(), new PointF(2f, 2f), 3f, new PointF(2f, 2f), 3f), SvgProfile.Svg2);

        Assert.AreEqual(new SvgGradientPlan(SvgGradientOutcome.Solid, s_blue), point);
        Assert.AreEqual(SvgGradientOutcome.Nothing, ring.Outcome);
    }

    [TestMethod]
    [Requirement("FR-SVG-028")]
    public void ACone_WithTheFocalCenterInsideTheEndCircle_IsWrittenUnderSvg2()
    {
        // The focal circle (center (4, 0), radius 3) sticks out of the end circle (center (0, 0), radius 5): the cone of SVG 2 is the two-circle shading of the display list.
        RadialGradientPaint paint = Radial(RedBlue(), new PointF(4f, 0f), 3f, new PointF(0f, 0f), 5f);

        Assert.AreEqual(SvgGradientOutcome.Gradient, SvgGradientWriter.Plan(paint, SvgProfile.Svg2).Outcome);
        Assert.Contains("fr=\"3\"", Markup(paint, SvgProfile.Svg2));
    }

    // ------------------------------------------------------------------ interpolation in linear light (FR-SVG-027)

    // The sRGB transfer function of IEC 61966-2-1, from its constants.
    private static double Decode(double c)
    {
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static double Encode(double l)
    {
        return l <= 0.0031308 ? 12.92 * l : (1.055 * Math.Pow(l, 1.0 / 2.4)) - 0.055;
    }

    // What the written stops draw at p: the 8-bit stop colors, blended linearly in encoded space, as SVG does; channel 0, 1 or 2 in units of 1/255.
    private static double Drawn(IReadOnlyList<GradientStop> stops, double p, int channel)
    {
        static double Quantized(GradientStop stop, int channel)
        {
            float value = channel == 0 ? stop.Color.R : channel == 1 ? stop.Color.G : stop.Color.B;
            return Math.Round(value * 255.0);
        }

        if (p <= stops[0].Offset)
        {
            return Quantized(stops[0], channel);
        }

        for (int i = 1; i < stops.Count; i++)
        {
            if (p <= stops[i].Offset)
            {
                if (stops[i].Offset == stops[i - 1].Offset)
                {
                    return Quantized(stops[i], channel);
                }

                double f = (p - stops[i - 1].Offset) / (stops[i].Offset - stops[i - 1].Offset);
                return ((1.0 - f) * Quantized(stops[i - 1], channel)) + (f * Quantized(stops[i], channel));
            }
        }

        return Quantized(stops[^1], channel);
    }

    private static double Exact(ColorF from, ColorF to, double f, int channel)
    {
        double a = channel == 0 ? from.R : channel == 1 ? from.G : from.B;
        double b = channel == 0 ? to.R : channel == 1 ? to.G : to.B;
        return 255.0 * Encode(((1.0 - f) * Decode(a)) + (f * Decode(b)));
    }

    [TestMethod]
    [Requirement("FR-SVG-027")]
    public void LinearLight_InsertsStops_SoThatEveryChannelIsWithinOneStepOf255()
    {
        (ColorF From, ColorF To)[] pairs =
        [
            (s_black, s_white),
            (s_red, s_blue),
            (new ColorF(0.1f, 0.5f, 0.9f, 1f), new ColorF(0.95f, 0.2f, 0.02f, 1f)),
            (new ColorF(0.02f, 0.02f, 0.02f, 1f), new ColorF(0.04f, 0.9f, 0.5f, 1f)),
        ];
        foreach ((ColorF from, ColorF to) in pairs)
        {
            IReadOnlyList<GradientStop> written = SvgGradientWriter.ExpandStops(Stops((0f, from), (1f, to)), GradientSpace.LinearSrgb);

            Assert.IsGreaterThan(2, written.Count, "A linear-light blend of different colors needs stops between the ends.");
            double worst = 0.0;
            for (int i = 0; i <= 2000; i++)
            {
                double f = i / 2000.0;
                for (int channel = 0; channel < 3; channel++)
                {
                    worst = Math.Max(worst, Math.Abs(Drawn(written, f, channel) - Exact(from, to, f, channel)));
                }
            }

            Assert.IsLessThanOrEqualTo(1.0, worst, $"The error against linear light is {worst:F3} of 1/255 for {from} to {to}.");
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-027")]
    public void LinearLight_KeepsTheEndStops_AndOrdersTheOffsets()
    {
        GradientStops stops = Stops((0.2f, s_black), (0.7f, s_white));

        IReadOnlyList<GradientStop> written = SvgGradientWriter.ExpandStops(stops, GradientSpace.LinearSrgb);

        Assert.AreEqual(new GradientStop(0.2f, s_black), written[0]);
        Assert.AreEqual(new GradientStop(0.7f, s_white), written[^1]);
        for (int i = 1; i < written.Count; i++)
        {
            Assert.IsGreaterThanOrEqualTo(written[i - 1].Offset, written[i].Offset);
            Assert.IsLessThanOrEqualTo(0.7f, written[i].Offset);
            Assert.IsGreaterThanOrEqualTo(0.2f, written[i].Offset);
        }

        // Inside the pair the error is the same as for a gradient over [0, 1].
        for (int i = 0; i <= 500; i++)
        {
            double p = 0.2 + (0.5 * i / 500.0);
            Assert.IsLessThanOrEqualTo(1.0, Math.Abs(Drawn(written, p, 1) - Exact(s_black, s_white, i / 500.0, 1)));
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-027")]
    public void LinearLight_InsertsNothingForSrgb_ForEqualColors_ForHardStops_AndForAlphaAlone()
    {
        var clear = new ColorF(1f, 1f, 1f, 0f);
        Assert.HasCount(2, SvgGradientWriter.ExpandStops(Stops((0f, s_black), (1f, s_white)), GradientSpace.Srgb));
        Assert.HasCount(2, SvgGradientWriter.ExpandStops(Stops((0f, s_red), (1f, s_red)), GradientSpace.LinearSrgb));
        Assert.HasCount(2, SvgGradientWriter.ExpandStops(Stops((0f, s_white), (1f, clear)), GradientSpace.LinearSrgb));

        // A hard stop between two flat colors: the pairs on each side are equal colors, and the pair at the step has equal offsets.
        GradientStops hard = Stops((0f, s_black), (0.5f, s_black), (0.5f, s_white), (1f, s_white));
        Assert.HasCount(4, SvgGradientWriter.ExpandStops(hard, GradientSpace.LinearSrgb));
    }

    [TestMethod]
    [Requirement("FR-SVG-027")]
    public void LinearLight_IsWrittenIntoTheDefinition_AndTheAlphaIsBlendedAsItIs()
    {
        LinearGradientPaint srgb = Linear(Stops((0f, s_black), (1f, s_white)));
        LinearGradientPaint linearLight = Linear(Stops((0f, s_black), (1f, s_white)), space: GradientSpace.LinearSrgb);
        XElement[] stops = [.. XDocument.Parse(Open + Markup(linearLight) + "</svg>").Root!.Elements().Single().Elements()];

        Assert.AreEqual(2, XDocument.Parse(Open + Markup(srgb) + "</svg>").Root!.Elements().Single().Elements().Count());
        Assert.IsGreaterThan(2, stops.Length);
        Assert.AreEqual("0", (string?)stops[0].Attribute("offset"));
        Assert.AreEqual("1", (string?)stops[^1].Attribute("offset"));

        // Black to white at a quarter of opacity: the opacity of each stop is the straight blend of 1 and 0.25.
        LinearGradientPaint faded = Linear(Stops((0f, s_black), (1f, new ColorF(1f, 1f, 1f, 0.25f))), space: GradientSpace.LinearSrgb);
        XElement[] fadedStops = [.. XDocument.Parse(Open + Markup(faded) + "</svg>").Root!.Elements().Single().Elements()];
        foreach (XElement stop in fadedStops)
        {
            double offset = double.Parse((string)stop.Attribute("offset")!, System.Globalization.CultureInfo.InvariantCulture);
            double opacity = stop.Attribute("stop-opacity") is { } attribute ? double.Parse(attribute.Value, System.Globalization.CultureInfo.InvariantCulture) : 1.0;
            Assert.AreEqual(1.0 - (0.75 * offset), opacity, 0.002, "At offset " + offset);
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-027")]
    public void LinearLight_NeverWritesMoreStopsThanTheLimit()
    {
        (float, ColorF)[] many = [.. Enumerable.Range(0, 600).Select(static i => (i / 599f, i % 2 == 0 ? new ColorF(0f, 0f, 0f, 1f) : new ColorF(1f, 1f, 1f, 1f)))];

        IReadOnlyList<GradientStop> written = SvgGradientWriter.ExpandStops(Stops(many), GradientSpace.LinearSrgb);

        Assert.IsGreaterThan(600, written.Count);
        Assert.IsLessThanOrEqualTo(SvgGradientWriter.MaxStops, written.Count);
    }

    // ------------------------------------------------------------------ definitions, references and validation

    [TestMethod]
    [Requirement("FR-SVG-032")]
    public void EqualGradients_ShareOneDefinition_AndTheIdsAreNumberedPerKind()
    {
        var definitions = new SvgDefinitions("d-");

        string a = SvgGradientWriter.Define(definitions, 3, Linear(RedBlue()), SvgProfile.Svg11);
        string b = SvgGradientWriter.Define(definitions, 3, Linear(RedBlue()), SvgProfile.Svg11);
        string c = SvgGradientWriter.Define(definitions, 3, Linear(RedBlue(), x2: 11f), SvgProfile.Svg11);
        string d = SvgGradientWriter.Define(definitions, 3, Radial(RedBlue(), new PointF(0f, 0f), 0f, new PointF(0f, 0f), 5f), SvgProfile.Svg11);

        Assert.AreEqual("d-lg1", a);
        Assert.AreEqual(a, b);
        Assert.AreEqual("d-lg2", c);
        Assert.AreEqual("d-rg1", d);
        Assert.AreEqual(3, definitions.Count);
    }

    [TestMethod]
    [Requirement("SR-SVG-011")]
    public void PaintAttributes_ReferToTheGradient()
    {
        var buffer = new SvgPageBuffer();
        _ = buffer.StartElement("path");
        SvgGradientWriter.WriteFill(buffer, "lg3");
        SvgGradientWriter.WriteStroke(buffer, "rg1");
        _ = buffer.EndElement();

        Assert.AreEqual("url(#lg3)", SvgGradientWriter.Reference("lg3"));
        Assert.AreEqual("<path fill=\"url(#lg3)\" stroke=\"url(#rg1)\" />", Markup(buffer));
    }

    [TestMethod]
    public void TheWriter_ValidatesItsArguments()
    {
        var sweep = new SweepGradientPaint(new PointF(0f, 0f), 0f, 1f, RedBlue());

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgGradientWriter.Plan(null!, SvgProfile.Svg11));
        _ = Assert.ThrowsExactly<ArgumentException>(() => SvgGradientWriter.Plan(new SolidPaint(s_red), SvgProfile.Svg11));
        _ = Assert.ThrowsExactly<ArgumentException>(() => SvgGradientWriter.Plan(sweep, SvgProfile.Svg11));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgGradientWriter.Plan(Linear(RedBlue()), (SvgProfile)9));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgGradientWriter.Define(null!, 3, Linear(RedBlue()), SvgProfile.Svg11));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgGradientWriter.Reference(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgGradientWriter.ExpandStops(null!, GradientSpace.Srgb));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgGradientWriter.ExpandStops(RedBlue(), (GradientSpace)5));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgGradientWriter.Build(Linear(RedBlue()), SvgProfile.Svg11, 9));
    }

    // ------------------------------------------------------------------ the page emitter

    private static readonly SizeF s_page = new(100f, 100f);

    private static Path Square(float size = 10f)
    {
        return new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(size, 0f)).LineTo(new Vector2(size, size)).LineTo(new Vector2(0f, size)).Close().ToPath();
    }

    private static Path Line()
    {
        return new PathBuilder().MoveTo(new Vector2(0f, 5f)).LineTo(new Vector2(10f, 5f)).ToPath();
    }

    // The definitions and the body, between <svg> and </svg>.
    private static string Emit(DisplayListBuilder builder, SvgProfile profile = SvgProfile.Svg11)
    {
        var definitions = new SvgDefinitions();
        var body = new SvgPageBuffer();
        new SvgPageEmitter(body, definitions, accessibility: false, profile: profile).EmitPage(builder.Build());
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("svg", "http://www.w3.org/2000/svg");
            definitions.WriteTo(writer);
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        string svg = text.ToString();
        if (svg == Open[..^1] + " />")
        {
            return string.Empty;
        }

        Assert.StartsWith(Open, svg);
        return svg[Open.Length..^"</svg>".Length];
    }

    private static DisplayListBuilder Page()
    {
        return new DisplayListBuilder(s_page);
    }

    [TestMethod]
    [Requirement("FR-SVG-027")]
    [Requirement("SR-SVG-011")]
    public void AGradientFill_IsAPaintReference_WithTheGradientInTheDefinitions()
    {
        DisplayListBuilder builder = Page();
        builder.FillPath(builder.AddPath(Square()), builder.AddPaint(Linear(RedBlue())));

        Assert.AreEqual(
            "<defs><linearGradient id=\"lg1\" gradientUnits=\"userSpaceOnUse\" x1=\"0\" y1=\"0\" x2=\"10\" y2=\"0\">"
            + "<stop offset=\"0\" stop-color=\"#ff0000\" /><stop offset=\"1\" stop-color=\"#0000ff\" /></linearGradient></defs>"
            + "<rect x=\"0\" y=\"0\" width=\"10\" height=\"10\" fill=\"url(#lg1)\" />",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-027")]
    [Requirement("FR-SVG-032")]
    public void EqualGradientFills_ShareOneDefinition_AndKeepTheFillRule()
    {
        DisplayListBuilder builder = Page();
        builder.FillPath(builder.AddPath(Square()), builder.AddPaint(Linear(RedBlue())));
        builder.FillPath(builder.AddPath(Square(20f)), builder.AddPaint(Linear(RedBlue())), FillRule.EvenOdd);

        var document = XDocument.Parse(Open + Emit(builder) + "</svg>");

        Assert.AreEqual(1, document.Descendants().Count(static e => e.Name.LocalName == "linearGradient"));
        XElement[] shapes = [.. document.Root!.Elements().Where(static e => e.Name.LocalName == "rect")];
        Assert.AreEqual(2, shapes.Length);
        Assert.IsTrue(shapes.All(static s => (string?)s.Attribute("fill") == "url(#lg1)"));
    }

    [TestMethod]
    [Requirement("FR-SVG-027")]
    public void AGradientStroke_IsAPaintReferenceOnTheStroke()
    {
        DisplayListBuilder builder = Page();
        builder.StrokePath(builder.AddPath(Line()), builder.AddStroke(new StrokeStyle(2f)), builder.AddPaint(Radial(RedBlue(), new PointF(5f, 5f), 0f, new PointF(5f, 5f), 5f)));

        string svg = Emit(builder);

        Assert.Contains("<radialGradient id=\"rg1\" gradientUnits=\"userSpaceOnUse\" cx=\"5\" cy=\"5\" r=\"5\" fx=\"5\" fy=\"5\">", svg);
        Assert.Contains("fill=\"none\" stroke=\"url(#rg1)\"", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-027")]
    [Requirement("FR-SVG-025")]
    public void AGradientStrokeConvertedToItsOutline_IsAGradientFill()
    {
        DisplayListBuilder builder = Page();
        var style = new StrokeStyle(4f, StrokeCap.Round, dashArray: [3f, 3f], capsOnDashes: false);
        builder.StrokePath(builder.AddPath(Line()), builder.AddStroke(style), builder.AddPaint(Linear(RedBlue())));

        XElement outline = XDocument.Parse(Open + Emit(builder) + "</svg>").Root!.Elements().Single(static e => e.Name.LocalName == "path");

        Assert.AreEqual("url(#lg1)", (string?)outline.Attribute("fill"));
        Assert.IsNull(outline.Attribute("stroke"));
    }

    [TestMethod]
    [Requirement("FR-SVG-027")]
    [Requirement("SR-SVG-001")]
    public void TheGradientIsInTheSpaceOfTheCommand_SoItsTransformIsThePaintTransform_UnderTheGroupOfTheTransform()
    {
        DisplayListBuilder builder = Page();
        builder.PushTransform(Matrix3x2.CreateTranslation(30f, 40f));
        builder.FillPath(builder.AddPath(Square()), builder.AddPaint(Linear(RedBlue(), transform: Matrix3x2.CreateScale(2f))));
        builder.PopTransform();

        string svg = Emit(builder);

        Assert.Contains("x2=\"10\" y2=\"0\" gradientTransform=\"matrix(2 0 0 2 0 0)\">", svg);
        Assert.Contains("<g transform=\"matrix(1 0 0 1 30 40)\"><rect x=\"0\" y=\"0\" width=\"10\" height=\"10\" fill=\"url(#lg1)\" /></g>", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-028")]
    public void TheProfile_DecidesTheFocalRadiusOfTheEmitter()
    {
        static DisplayListBuilder Scene()
        {
            DisplayListBuilder builder = Page();
            builder.FillPath(builder.AddPath(Square()), builder.AddPaint(Radial(RedBlue(), new PointF(5f, 5f), 1f, new PointF(5f, 5f), 5f)));
            return builder;
        }

        Assert.Contains("fr=\"1\"", Emit(Scene(), SvgProfile.Svg2));
        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(Scene(), SvgProfile.Svg11));
        Assert.Contains("a raster island writer", exception.Message);
        Assert.Contains("RadialGradient", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-SVG-028")]
    public void AFocalPointOutsideTheEndCircle_NeedsAnIslandWriter()
    {
        DisplayListBuilder builder = Page();
        builder.FillPath(builder.AddPath(Square()), builder.AddPaint(Radial(RedBlue(), new PointF(20f, 5f), 0f, new PointF(5f, 5f), 5f)));

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(builder, SvgProfile.Svg2));

        Assert.Contains("a raster island writer", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-SVG-027")]
    public void ASolidGradient_IsASolidFill_AndATransparentOneWritesNothing()
    {
        DisplayListBuilder solid = Page();
        solid.FillPath(solid.AddPath(Square()), solid.AddPaint(Linear(Stops((0f, new ColorF(0f, 1f, 0f, 0.5f))))));
        DisplayListBuilder none = Page();
        none.FillPath(none.AddPath(Square()), none.AddPaint(Linear(Stops((0f, new ColorF(0f, 1f, 0f, 0f)), (1f, new ColorF(1f, 0f, 0f, 0f))))));
        DisplayListBuilder noDirection = Page();
        noDirection.FillPath(noDirection.AddPath(Square()), noDirection.AddPaint(Linear(RedBlue(), 3f, 3f, 3f, 3f)));

        Assert.AreEqual("<rect x=\"0\" y=\"0\" width=\"10\" height=\"10\" fill=\"#00ff00\" fill-opacity=\"0.5\" />", Emit(solid));
        Assert.AreEqual(string.Empty, Emit(none));
        Assert.AreEqual("<rect x=\"0\" y=\"0\" width=\"10\" height=\"10\" fill=\"#0000ff\" />", Emit(noDirection));
    }

    [TestMethod]
    [Requirement("FR-SVG-027")]
    public void APaintThatCannotBeInverted_DrawsNothing()
    {
        DisplayListBuilder builder = Page();
        builder.PushTransform(new Matrix3x2(1f, 2f, 2f, 4f, 0f, 0f));
        builder.FillPath(builder.AddPath(Square()), builder.AddPaint(Linear(RedBlue())));
        builder.PopTransform();

        // The matrix is singular, so the builder may already have dropped the command; either way nothing is drawn.
        Assert.AreEqual(string.Empty, Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-030")]
    public void OtherGradientKinds_WithoutAnIslandWriter_AreRefused()
    {
        // Rectangle gradients (SvgRectGradientWriterTests) and patterns (SvgPatternWriterTests) are written; shape and sweep gradients are raster islands.
        DisplayListBuilder shape = Page();
        PathId boundary = shape.AddPath(Square());
        shape.FillPath(shape.AddPath(Square()), shape.AddPaint(new ShapeGradientPaint(boundary, new RectangleF(2f, 2f, 2f, 2f), RedBlue())));
        DisplayListBuilder sweep = Page();
        sweep.StrokePath(sweep.AddPath(Line()), sweep.AddStroke(new StrokeStyle(1f)), sweep.AddPaint(new SweepGradientPaint(new PointF(5f, 5f), 0f, 3f, RedBlue())));

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(shape));
        Assert.Contains("a raster island writer", exception.Message);
        Assert.Contains("ShapeGradient", exception.Message);
        exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(sweep));
        Assert.Contains("a raster island writer", exception.Message);
        Assert.Contains("SweepGradient", exception.Message);
    }
    [TestMethod]
    [Requirement("FR-SVG-004")]
    public void TwoEmissions_AreByteIdentical()
    {
        static DisplayListBuilder Scene()
        {
            DisplayListBuilder builder = Page();
            builder.FillPath(builder.AddPath(Square()), builder.AddPaint(Linear(Stops((0f, s_black), (0.3f, s_red), (1f, s_white)), space: GradientSpace.LinearSrgb)));
            builder.FillPath(builder.AddPath(Square()), builder.AddPaint(Radial(RedBlue(), new PointF(4f, 4f), 0f, new PointF(5f, 5f), 5f, ExtendMode.Reflect, Matrix3x2.CreateScale(0.3f))));
            return builder;
        }

        Assert.AreEqual(Emit(Scene(), SvgProfile.Svg2), Emit(Scene(), SvgProfile.Svg2));
    }
}
