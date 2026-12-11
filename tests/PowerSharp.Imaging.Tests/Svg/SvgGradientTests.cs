// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>Renders SVG bodies with the paint servers of T14.06.06 and returns the canonical text of the display list.</summary>
internal static class SvgServerHarness
{
    internal const string Ns = "http://www.w3.org/2000/svg";

    // A 100 by 100 root that does not clip, so that the lists show only what the content emits.
    internal const string Root = "xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"100\" height=\"100\" overflow=\"visible\"";

    // The path of the rectangle x=10 y=10 width=20 height=20 that most tests paint.
    internal const string Square = "M 10 10 L 30 10 L 30 30 L 10 30 Z";

    // The commands and resources of the rendered list, without the four header lines.
    internal static string Render(string body, ImageLimits? limits = null, CollectingDiagnosticsSink? sink = null)
    {
        string xml = $"<svg xmlns=\"{Ns}\" {Root}>{body}</svg>";
        var document = SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        var options = new SvgRenderOptions { PaintServers = new SvgPaintServers(), Limits = limits ?? ImageLimits.Default };
        var tree = new SvgRenderTree(document, options, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()));
        tree.Render(builder);
        string text = DisplayListTextWriter.ToText(builder.Build());
        string[] lines = text.Split('\n');
        Assert.StartsWith("psdl-text 1", lines[0]);
        return string.Join('\n', lines[4..]);
    }

    internal static string Lines(params string[] lines)
    {
        return string.Concat(lines.Select(static line => line + "\n"));
    }

    internal static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    internal static void AssertCodes(CollectingDiagnosticsSink sink, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, Codes(sink));
    }

    // The line of the first paint in the text, without its name.
    internal static string FirstPaint(string text)
    {
        foreach (string line in text.Split('\n'))
        {
            string trimmed = line.TrimStart();
            if (trimmed.StartsWith("paint1 = ", StringComparison.Ordinal))
            {
                return trimmed["paint1 = ".Length..];
            }
        }

        Assert.Fail("The list has no paint: " + text);
        return string.Empty;
    }
}

/// <summary>
/// Tests of SVG gradients (T14.06.06, FR-IMG-511, RR-IMG-011, spec 14 section 6.9.7): units, transforms, spread methods, stop clamping
/// and monotonic correction, focal-point correction, <c>fr</c>, <c>href</c> inheritance with cycle detection (PS1411) and the paints that
/// are none. The expected paints are derived by hand from SVG 1.1 chapter 13 and SVG 2 section 13.2 (no rasterizer exists yet to compare
/// browser-rendered pixels with, so the goldens are the exact paint parameters that the specifications define).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-511")]
[Requirement("RR-IMG-011")]
public sealed class SvgGradientTests
{
    private const string RedBlue = "<stop offset=\"0\" stop-color=\"red\"/><stop offset=\"1\" stop-color=\"blue\"/>";

    private const string Rect = "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#g)\"/>";

    private static string Paint(string server, string shape = Rect)
    {
        return SvgServerHarness.FirstPaint(SvgServerHarness.Render(server + shape));
    }

    // ---- units and transforms ----

    [TestMethod]
    public void Linear_WithDefaults_RunsAcrossTheBoundingBox()
    {
        string actual = SvgServerHarness.Render("<linearGradient id=\"g\">" + RedBlue + "</linearGradient>" + Rect);

        // x1 0%, y1 0%, x2 100%, y2 0% of the unit square, which [w 0 0 h x y] maps to the box 10 10 20 20.
        Assert.AreEqual(
            SvgServerHarness.Lines(
                "path1 = " + SvgServerHarness.Square,
                "paint1 = LinearGradient start (0 0) end (1 0) stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1) alpha Straight transform [20 0 0 20 10 10]",
                "FillPath path1 paint1 NonZero"),
            actual);
    }

    [TestMethod]
    public void Linear_UserSpaceOnUse_ResolvesLengthsAndPercentagesAgainstTheViewport()
    {
        // The viewport is 100 by 100: x2 defaults to 100%, y1 25% is 25 and 0.5in is 48; no bounding box matrix applies.
        string paint = Paint(
            "<linearGradient id=\"g\" gradientUnits=\"userSpaceOnUse\" x1=\"10\" y1=\"25%\" y2=\"0.5in\">" + RedBlue + "</linearGradient>");

        Assert.AreEqual("LinearGradient start (10 25) end (100 48) stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1) alpha Straight", paint);
    }

    [TestMethod]
    public void Linear_BoundingBoxUnits_TakeAPercentageAsAFraction()
    {
        string paint = Paint("<linearGradient id=\"g\" x1=\"10%\" x2=\"50%\" y2=\"1\">" + RedBlue + "</linearGradient>");

        Assert.StartsWith("LinearGradient start (0.1 0) end (0.5 1)", paint);
    }

    [TestMethod]
    public void Linear_UnknownGradientUnits_AreBoundingBoxUnits()
    {
        string paint = Paint("<linearGradient id=\"g\" gradientUnits=\"nonsense\">" + RedBlue + "</linearGradient>");

        Assert.EndsWith("transform [20 0 0 20 10 10]", paint);
    }

    [TestMethod]
    public void GradientTransform_IsAppliedBeforeTheBoundingBoxMatrix()
    {
        // translate(5 0) moves the unit-square point (0, 0) to (5, 0), which the box maps to x = 10 + 5 * 20 = 110.
        string paint = Paint("<linearGradient id=\"g\" gradientTransform=\"translate(5 0)\">" + RedBlue + "</linearGradient>");

        Assert.EndsWith("transform [20 0 0 20 110 10]", paint);
    }

    [TestMethod]
    public void GradientTransform_UserSpaceOnUse_IsTheWholeTransform()
    {
        string paint = Paint("<linearGradient id=\"g\" gradientUnits=\"userSpaceOnUse\" gradientTransform=\"scale(2)\">" + RedBlue + "</linearGradient>");

        Assert.EndsWith("transform [2 0 0 2 0 0]", paint);
    }

    [TestMethod]
    public void GradientTransform_InError_IsIgnoredAndReported()
    {
        var sink = new CollectingDiagnosticsSink();

        string actual = SvgServerHarness.Render("<linearGradient id=\"g\" gradientTransform=\"rotate(\">" + RedBlue + "</linearGradient>" + Rect, sink: sink);

        Assert.EndsWith("alpha Straight transform [20 0 0 20 10 10]", SvgServerHarness.FirstPaint(actual));
        SvgServerHarness.AssertCodes(sink, "PS1410");
    }

    [TestMethod]
    public void GradientTransform_ThatCannotBeInverted_PaintsNothing()
    {
        string actual = SvgServerHarness.Render("<linearGradient id=\"g\" gradientTransform=\"scale(0)\">" + RedBlue + "</linearGradient>" + Rect);

        Assert.DoesNotContain("FillPath", actual);
    }

    [TestMethod]
    public void Stroke_UsesTheBoundingBoxOfTheGeometryWithoutTheStroke()
    {
        string actual = SvgServerHarness.Render(
            "<linearGradient id=\"g\">" + RedBlue + "</linearGradient><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"none\" stroke=\"url(#g)\" stroke-width=\"10\"/>");

        Assert.EndsWith("transform [20 0 0 20 10 10]", SvgServerHarness.FirstPaint(actual));
        Assert.Contains("StrokePath", actual);
    }

    [TestMethod]
    public void NonScalingStroke_ComposesTheSpaceTransformIntoThePaint()
    {
        // The stroke is drawn in the viewport space, so the unit square maps through the box (2 by 2) and then the scale(3) of the group.
        string actual = SvgServerHarness.Render(
            "<linearGradient id=\"g\">" + RedBlue + "</linearGradient>"
            + "<g transform=\"scale(3)\"><rect width=\"2\" height=\"2\" fill=\"none\" stroke=\"url(#g)\" vector-effect=\"non-scaling-stroke\"/></g>");

        Assert.EndsWith("transform [6 0 0 6 0 0]", SvgServerHarness.FirstPaint(actual));
    }

    // ---- zero-size bounding boxes ----

    [TestMethod]
    public void BoundingBoxUnits_OnAShapeWithoutHeight_PaintNothingAndSkipTheFallback()
    {
        string actual = SvgServerHarness.Render(
            "<linearGradient id=\"g\">" + RedBlue + "</linearGradient>"
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" stroke=\"url(#g) green\" stroke-width=\"4\"/>");

        Assert.DoesNotContain("StrokePath", actual);
    }

    [TestMethod]
    public void UserSpaceOnUse_OnAShapeWithoutHeight_StillPaints()
    {
        string actual = SvgServerHarness.Render(
            "<linearGradient id=\"g\" gradientUnits=\"userSpaceOnUse\" x1=\"10\" x2=\"30\">" + RedBlue + "</linearGradient>"
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" stroke=\"url(#g)\" stroke-width=\"4\"/>");

        Assert.Contains("StrokePath", actual);
        Assert.AreEqual("LinearGradient start (10 0) end (30 0) stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1) alpha Straight", SvgServerHarness.FirstPaint(actual));
    }

    // ---- spread methods ----

    [TestMethod]
    [DataRow("pad", "")]
    [DataRow("reflect", " extend Reflect")]
    [DataRow("repeat", " extend Repeat")]
    [DataRow("bogus", "")]
    public void SpreadMethod_MapsToTheExtendMode(string spread, string extend)
    {
        string paint = Paint("<linearGradient id=\"g\" spreadMethod=\"" + spread + "\">" + RedBlue + "</linearGradient>");

        Assert.AreEqual("LinearGradient start (0 0) end (1 0) stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1)" + extend + " alpha Straight transform [20 0 0 20 10 10]", paint);
    }

    [TestMethod]
    [DataRow("pad", "")]
    [DataRow("reflect", " extend Reflect")]
    [DataRow("repeat", " extend Repeat")]
    public void SpreadMethod_AppliesToRadialGradientsToo(string spread, string extend)
    {
        string paint = Paint("<radialGradient id=\"g\" spreadMethod=\"" + spread + "\">" + RedBlue + "</radialGradient>");

        Assert.AreEqual(
            "RadialGradient focal (0.5 0.5) focalRadius 0 center (0.5 0.5) radius 0.5 stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1)" + extend + " alpha Straight transform [20 0 0 20 10 10]",
            paint);
    }

    // ---- stops ----

    [TestMethod]
    public void Stops_ClampOffsetsAndCorrectThemToBeMonotonic()
    {
        // Offsets: -0.5 -> 0; 0.3; 0.2 -> raised to 0.3; 150% -> 1; "abc" is 0 -> raised to 1.
        string paint = Paint(
            "<linearGradient id=\"g\">"
            + "<stop offset=\"-0.5\" stop-color=\"red\"/><stop offset=\"0.3\" stop-color=\"lime\"/><stop offset=\"0.2\" stop-color=\"blue\"/>"
            + "<stop offset=\"150%\" stop-color=\"white\"/><stop offset=\"abc\" stop-color=\"black\"/></linearGradient>");

        Assert.AreEqual(
            "LinearGradient start (0 0) end (1 0) stop 0 rgba(1 0 0 1) stop 0.3 rgba(0 1 0 1) stop 0.3 rgba(0 0 1 1) stop 1 rgba(1 1 1 1) stop 1 rgba(0 0 0 1) alpha Straight transform [20 0 0 20 10 10]",
            paint);
    }

    [TestMethod]
    public void Stops_ReadPercentageOffsetsAndTheStyleAttribute()
    {
        string paint = Paint(
            "<linearGradient id=\"g\"><stop offset=\"25%\" style=\"stop-color: blue\"/><stop offset=\"75%\" stop-color=\"red\" style=\"stop-color: lime\"/></linearGradient>");

        Assert.StartsWith("LinearGradient start (0 0) end (1 0) stop 0.25 rgba(0 0 1 1) stop 0.75 rgba(0 1 0 1)", paint);
    }

    [TestMethod]
    public void Stops_ResolveCurrentColorAndMultiplyStopOpacityByTheFoldedOpacity()
    {
        // currentColor takes the color of the gradient (lime); the paint alpha is fill-opacity 0.5 x stop-opacity.
        string paint = SvgServerHarness.FirstPaint(SvgServerHarness.Render(
            "<linearGradient id=\"g\" color=\"lime\"><stop offset=\"0\" stop-color=\"currentColor\" stop-opacity=\"0.5\"/><stop offset=\"1\" stop-color=\"blue\"/></linearGradient>"
            + "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#g)\" fill-opacity=\"0.5\"/>"));

        Assert.StartsWith("LinearGradient start (0 0) end (1 0) stop 0 rgba(0 1 0 0.25) stop 1 rgba(0 0 1 0.5)", paint);
    }

    [TestMethod]
    public void Stops_OfAnElementOpacityBelowOneFoldIntoTheSinglePaintedPart()
    {
        string paint = SvgServerHarness.FirstPaint(SvgServerHarness.Render(
            "<linearGradient id=\"g\">" + RedBlue + "</linearGradient><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#g)\" opacity=\"0.5\"/>"));

        // The single painted part takes the element opacity: the stop alphas are 0.5.
        Assert.AreEqual("LinearGradient start (0 0) end (1 0) stop 0 rgba(1 0 0 0.5) stop 1 rgba(0 0 1 0.5) alpha Straight transform [20 0 0 20 10 10]", paint);
    }

    [TestMethod]
    public void Gradient_WithoutStops_PaintsNothing()
    {
        string actual = SvgServerHarness.Render("<linearGradient id=\"g\"/>" + Rect);

        Assert.DoesNotContain("FillPath", actual);
    }

    [TestMethod]
    public void Gradient_WithOneStop_IsThatSolidColor()
    {
        string actual = SvgServerHarness.Render("<linearGradient id=\"g\"><stop offset=\"0.5\" stop-color=\"blue\"/></linearGradient>" + Rect);

        Assert.AreEqual(
            SvgServerHarness.Lines("path1 = " + SvgServerHarness.Square, "paint1 = Solid rgba(0 0 1 1)", "FillPath path1 paint1 NonZero"),
            actual);
    }

    [TestMethod]
    public void Linear_WhoseEndsCoincide_IsTheLastStopSolid()
    {
        string paint = Paint("<linearGradient id=\"g\" x1=\"0.5\" x2=\"0.5\" y1=\"0.2\" y2=\"0.2\">" + RedBlue + "</linearGradient>");

        Assert.AreEqual("Solid rgba(0 0 1 1)", paint);
    }

    // ---- radial gradients ----

    [TestMethod]
    public void Radial_WithDefaults_IsCenteredWithHalfTheBoundingBox()
    {
        string paint = Paint("<radialGradient id=\"g\">" + RedBlue + "</radialGradient>");

        Assert.AreEqual(
            "RadialGradient focal (0.5 0.5) focalRadius 0 center (0.5 0.5) radius 0.5 stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1) alpha Straight transform [20 0 0 20 10 10]",
            paint);
    }

    [TestMethod]
    public void Radial_FocalPointInsideTheCircle_IsKept()
    {
        string paint = Paint("<radialGradient id=\"g\" fx=\"0.75\" fy=\"0.4\">" + RedBlue + "</radialGradient>");

        Assert.StartsWith("RadialGradient focal (0.75 0.4) focalRadius 0 center (0.5 0.5) radius 0.5", paint);
    }

    [TestMethod]
    public void Radial_FocalPointOutsideTheCircle_MovesToNinetyNineNinePercentOfTheRadiusAlongTheLine()
    {
        // fx = 1.5 is 1.0 from the centre 0.5 with r = 0.5: scaled to 0.5 x 0.999 = 0.4995, so fx = 0.5 + 0.4995 = 0.9995.
        string paint = Paint("<radialGradient id=\"g\" fx=\"1.5\">" + RedBlue + "</radialGradient>");

        Assert.StartsWith("RadialGradient focal (0.9995 0.5) focalRadius 0 center (0.5 0.5) radius 0.5", paint);
    }

    [TestMethod]
    public void Radial_FocalPointOutsideOnADiagonal_KeepsItsDirection()
    {
        // The offset (30, 40) is 50 long and the radius 10: the factor is 10 x 0.999 / 50 = 0.1998, so (50 + 5.994, 50 + 7.992).
        string paint = Paint(
            "<radialGradient id=\"g\" gradientUnits=\"userSpaceOnUse\" cx=\"50\" cy=\"50\" r=\"10\" fx=\"80\" fy=\"90\">" + RedBlue + "</radialGradient>");

        Assert.StartsWith("RadialGradient focal (55.994 57.992) focalRadius 0 center (50 50) radius 10", paint);
    }

    [TestMethod]
    public void Radial_FocalRadius_IsReadAndLimitedToTheRadius()
    {
        string small = Paint("<radialGradient id=\"g\" fr=\"0.1\">" + RedBlue + "</radialGradient>");
        string large = Paint("<radialGradient id=\"g\" fr=\"0.9\">" + RedBlue + "</radialGradient>");
        string percent = Paint("<radialGradient id=\"g\" fr=\"20%\">" + RedBlue + "</radialGradient>");

        Assert.StartsWith("RadialGradient focal (0.5 0.5) focalRadius 0.1 center (0.5 0.5) radius 0.5", small);
        Assert.StartsWith("RadialGradient focal (0.5 0.5) focalRadius 0.5 center (0.5 0.5) radius 0.5", large);
        Assert.StartsWith("RadialGradient focal (0.5 0.5) focalRadius 0.2 center (0.5 0.5) radius 0.5", percent);
    }

    [TestMethod]
    public void Radial_OfRadiusZero_IsTheLastStopSolid()
    {
        string paint = Paint("<radialGradient id=\"g\" r=\"0\">" + RedBlue + "</radialGradient>");

        Assert.AreEqual("Solid rgba(0 0 1 1)", paint);
    }

    [TestMethod]
    public void Radial_OfNegativeRadius_PaintsNothing()
    {
        string actual = SvgServerHarness.Render("<radialGradient id=\"g\" r=\"-1\">" + RedBlue + "</radialGradient>" + Rect);

        Assert.DoesNotContain("FillPath", actual);
    }

    [TestMethod]
    public void Radial_UserSpaceOnUse_DefaultsToTheCentreOfTheViewport()
    {
        // cx, cy and r default to 50%: 50, 50 and 50% of the normalised diagonal of the 100 by 100 viewport.
        string paint = Paint("<radialGradient id=\"g\" gradientUnits=\"userSpaceOnUse\">" + RedBlue + "</radialGradient>");

        Assert.AreEqual(
            "RadialGradient focal (50 50) focalRadius 0 center (50 50) radius 50 stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1) alpha Straight",
            paint);
    }

    // ---- interpolation space (RR-IMG-011) ----

    [TestMethod]
    [DataRow("linearRGB", " space LinearSrgb")]
    [DataRow("sRGB", "")]
    [DataRow("auto", "")]
    public void ColorInterpolation_SelectsTheInterpolationSpace(string value, string space)
    {
        string paint = Paint("<linearGradient id=\"g\" color-interpolation=\"" + value + "\">" + RedBlue + "</linearGradient>");

        Assert.AreEqual("LinearGradient start (0 0) end (1 0) stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1)" + space + " alpha Straight transform [20 0 0 20 10 10]", paint);
    }

    [TestMethod]
    public void ColorInterpolation_IsInheritedFromTheParentOfTheGradient()
    {
        string paint = Paint("<defs color-interpolation=\"linearRGB\"><linearGradient id=\"g\">" + RedBlue + "</linearGradient></defs>");

        Assert.Contains(" space LinearSrgb", paint);
    }

    // ---- href inheritance (FR-IMG-511) ----

    [TestMethod]
    public void Href_AttributesTakeTheFirstValueAlongTheChain_AndStopsComeFromTheFirstElementWithAny()
    {
        // c: y1 = 7; b: x2 = 50; a: gradientUnits, x1 and the stops. y2 is nowhere, so it is the default 0%.
        string paint = SvgServerHarness.FirstPaint(SvgServerHarness.Render(
            "<linearGradient id=\"a\" gradientUnits=\"userSpaceOnUse\" x1=\"4\" x2=\"1\" y1=\"1\">" + RedBlue + "</linearGradient>"
            + "<linearGradient id=\"b\" href=\"#a\" x2=\"50\" y1=\"2\"/>"
            + "<linearGradient id=\"g\" href=\"#b\" y1=\"7\"/>"
            + Rect));

        Assert.AreEqual("LinearGradient start (4 7) end (50 0) stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1) alpha Straight", paint);
    }

    [TestMethod]
    public void Href_StopsOfTheFirstElementThatHasAnyWin()
    {
        string paint = SvgServerHarness.FirstPaint(SvgServerHarness.Render(
            "<linearGradient id=\"a\">" + RedBlue + "</linearGradient>"
            + "<linearGradient id=\"g\" href=\"#a\"><stop offset=\"0.5\" stop-color=\"lime\"/><stop offset=\"1\" stop-color=\"white\"/></linearGradient>"
            + Rect));

        Assert.StartsWith("LinearGradient start (0 0) end (1 0) stop 0.5 rgba(0 1 0 1) stop 1 rgba(1 1 1 1)", paint);
    }

    [TestMethod]
    public void Href_AcceptsXlinkHref()
    {
        string paint = SvgServerHarness.FirstPaint(SvgServerHarness.Render(
            "<linearGradient id=\"a\">" + RedBlue + "</linearGradient><linearGradient id=\"g\" xlink:href=\"#a\" spreadMethod=\"repeat\"/>" + Rect));

        Assert.Contains("stop 1 rgba(0 0 1 1) extend Repeat", paint);
    }

    [TestMethod]
    public void Href_RadialToLinear_SharesStopsAndCommonAttributesButNotGeometry()
    {
        // The linear gradient's x1 and r-like attributes mean nothing to the radial one; its stops, units and transform do.
        string paint = SvgServerHarness.FirstPaint(SvgServerHarness.Render(
            "<linearGradient id=\"a\" x1=\"0.9\" cx=\"0.1\" r=\"0.3\" spreadMethod=\"reflect\" gradientTransform=\"translate(1 0)\">" + RedBlue + "</linearGradient>"
            + "<radialGradient id=\"g\" href=\"#a\"/>"
            + Rect));

        // translate(1 0) first, then the box matrix: e = 10 + 1 x 20.
        Assert.AreEqual(
            "RadialGradient focal (0.5 0.5) focalRadius 0 center (0.5 0.5) radius 0.5 stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1) extend Reflect alpha Straight transform [20 0 0 20 30 10]",
            paint);
    }

    [TestMethod]
    public void Href_ToAMissingOrNonGradientElement_EndsTheChain()
    {
        string paint = SvgServerHarness.FirstPaint(SvgServerHarness.Render(
            "<defs><rect id=\"notAGradient\" width=\"1\" height=\"1\"/></defs><linearGradient id=\"a\" href=\"#notAGradient\" x2=\"0.5\">" + RedBlue + "</linearGradient>"
            + "<linearGradient id=\"g\" href=\"#missing\">" + RedBlue + "</linearGradient><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#a)\"/>"));

        Assert.StartsWith("LinearGradient start (0 0) end (0.5 0)", paint);
    }

    [TestMethod]
    public void Href_Cycle_StopsFollowingKeepsTheCollectedValuesAndReportsOnce()
    {
        var sink = new CollectingDiagnosticsSink();

        string actual = SvgServerHarness.Render(
            "<linearGradient id=\"a\" href=\"#b\" x2=\"0.25\">" + RedBlue + "</linearGradient><linearGradient id=\"b\" href=\"#a\" y2=\"0.75\"/>"
            + "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#b)\"/><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#a)\"/>",
            sink: sink);

        // b: [b, a], then a names b again; a: [a, b], then b names a again. Both are drawn, with a's x2 and b's y2.
        Assert.AreEqual(2, actual.Split('\n').Count(static line => line.StartsWith("FillPath", StringComparison.Ordinal)));
        Assert.StartsWith("LinearGradient start (0 0) end (0.25 0.75)", SvgServerHarness.FirstPaint(actual));
        SvgServerHarness.AssertCodes(sink, "PS1411", "PS1411");
    }

    [TestMethod]
    public void Href_ToItself_IsACycle()
    {
        var sink = new CollectingDiagnosticsSink();

        string actual = SvgServerHarness.Render("<linearGradient id=\"g\" href=\"#g\">" + RedBlue + "</linearGradient>" + Rect, sink: sink);

        Assert.Contains("FillPath", actual);
        SvgServerHarness.AssertCodes(sink, "PS1411");
    }

    [TestMethod]
    public void Href_ChainLongerThanTheDepthLimit_IsCutAndReported()
    {
        var sink = new CollectingDiagnosticsSink();
        var body = new StringBuilder();
        for (int i = 1; i <= 7; i++)
        {
            body.Append(i == 1 ? "<linearGradient id=\"g\"" : $"<linearGradient id=\"g{i}\"");
            body.Append(i == 7 ? ">" + RedBlue + "</linearGradient>" : $" href=\"#g{i + 1}\"/>");
        }

        string actual = SvgServerHarness.Render(body + Rect, new ImageLimits { MaxSvgDepth = 5 }, sink);

        // Five elements are followed and none of them has stops, so the gradient is none; the limit is reported.
        Assert.DoesNotContain("FillPath", actual);
        SvgServerHarness.AssertCodes(sink, "PS1416");
    }

    [TestMethod]
    public void Href_ChainWithinTheDepthLimit_FindsTheStopsAtTheEnd()
    {
        var body = new StringBuilder();
        for (int i = 1; i <= 5; i++)
        {
            body.Append(i == 1 ? "<linearGradient id=\"g\"" : $"<linearGradient id=\"g{i}\"");
            body.Append(i == 5 ? ">" + RedBlue + "</linearGradient>" : $" href=\"#g{i + 1}\"/>");
        }

        string actual = SvgServerHarness.Render(body + Rect, new ImageLimits { MaxSvgDepth = 5 });

        Assert.Contains("FillPath", actual);
    }

    // ---- fallback ----

    [TestMethod]
    public void Reference_ToAMissingServer_UsesTheFallback()
    {
        string actual = SvgServerHarness.Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#nothing) blue\"/>");

        Assert.AreEqual(
            SvgServerHarness.Lines("path1 = " + SvgServerHarness.Square, "paint1 = Solid rgba(0 0 1 1)", "FillPath path1 paint1 NonZero"),
            actual);
    }
}
