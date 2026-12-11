// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>
/// Tests of SVG patterns (T14.06.06, FR-IMG-512, spec 14 section 6.9.7): units, <c>viewBox</c>, <c>patternTransform</c>, <c>href</c>
/// inheritance, overflow clipping, the tile sub-list, opacity, reuse of tiles, and reference cycles (PS1411). The expected tiles and
/// transforms are derived by hand from SVG 1.1 section 13.3 and SVG 2 section 13.3.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-512")]
public sealed class SvgPatternTests
{
    private const string Rect = "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#p)\"/>";

    private const string Dot = "<rect width=\"5\" height=\"5\" fill=\"red\"/>";

    private static string Render(string body, ImageLimits? limits = null, CollectingDiagnosticsSink? sink = null)
    {
        return SvgServerHarness.Render(body, limits, sink);
    }

    // The tile paint of the first rectangle.
    private static string PatternPaint(string text)
    {
        foreach (string line in text.Split('\n'))
        {
            if (line.Contains("= Pattern ", StringComparison.Ordinal))
            {
                return line[(line.IndexOf("= ", StringComparison.Ordinal) + 2)..];
            }
        }

        Assert.Fail("The list has no pattern paint: " + text);
        return string.Empty;
    }

    private static int Count(string text, string part)
    {
        int count = 0;
        for (int index = text.IndexOf(part, StringComparison.Ordinal); index >= 0; index = text.IndexOf(part, index + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    // ---- the tile sub-list ----

    [TestMethod]
    public void Pattern_WithBoundingBoxUnits_RendersItsContentIntoAClippedTile()
    {
        string actual = Render("<pattern id=\"p\" width=\"0.5\" height=\"0.5\">" + Dot + "</pattern>" + Rect);

        // The tile is the top-left quarter of the box 10 10 20 20: x = 10 + 0 x 20, width = 0.5 x 20. The content starts at the tile corner.
        Assert.AreEqual(
            SvgServerHarness.Lines(
                "path1 = " + SvgServerHarness.Square,
                "sub1 = {",
                "  path2 = M 10 10 L 20 10 L 20 20 L 10 20 Z",
                "  PushClip path2 NonZero antialias",
                "    PushTransform [1 0 0 1 10 10]",
                "      path3 = M 0 0 L 5 0 L 5 5 L 0 5 Z",
                "      paint1 = Solid rgba(1 0 0 1)",
                "      FillPath path3 paint1 NonZero",
                "    PopTransform",
                "  PopClip",
                "}",
                "paint2 = Pattern sub1 tile (10 10 10 10)",
                "FillPath path1 paint2 NonZero"),
            actual);
    }

    [TestMethod]
    public void Pattern_BoundingBoxTile_PlacesXAndYInFractionsOfTheBox()
    {
        string paint = PatternPaint(Render("<pattern id=\"p\" x=\"0.25\" y=\"50%\" width=\"0.5\" height=\"0.25\">" + Dot + "</pattern>" + Rect));

        // x = 10 + 0.25 x 20, y = 10 + 0.5 x 20, width = 0.5 x 20, height = 0.25 x 20.
        Assert.AreEqual("Pattern sub1 tile (15 20 10 5)", paint);
    }

    [TestMethod]
    public void Pattern_UserSpaceOnUse_PlacesTheTileInUserUnitsWithPatternTransform()
    {
        string actual = Render(
            "<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" x=\"2\" y=\"3\" width=\"10\" height=\"8\" patternTransform=\"translate(5 6)\"><rect width=\"1\" height=\"1\"/></pattern>" + Rect);

        Assert.AreEqual("Pattern sub1 tile (2 3 10 8) transform [1 0 0 1 5 6]", PatternPaint(actual));
        Assert.Contains("path2 = M 2 3 L 12 3 L 12 11 L 2 11 Z", actual);
        Assert.Contains("PushTransform [1 0 0 1 2 3]", actual);
    }

    [TestMethod]
    public void Pattern_UserSpaceOnUse_ResolvesPercentagesAgainstTheViewport()
    {
        string paint = PatternPaint(Render("<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"10%\" height=\"20%\">" + Dot + "</pattern>" + Rect));

        Assert.AreEqual("Pattern sub1 tile (0 0 10 20)", paint);
    }

    [TestMethod]
    public void Pattern_Content_InheritsFromThePatternsAncestorsNotFromTheShape()
    {
        // The shape gets fill and stroke from its group; the pattern's rectangle takes its fill from the defs and has no stroke.
        string actual = Render(
            "<defs fill=\"blue\"><pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"10\" height=\"10\"><rect width=\"5\" height=\"5\"/></pattern></defs>"
            + "<g fill=\"url(#p)\" stroke=\"red\" stroke-width=\"3\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/></g>");

        Assert.Contains("paint1 = Solid rgba(0 0 1 1)", actual);
        Assert.AreEqual(1, Count(actual, "StrokePath"), "Only the shape itself is stroked.");
        string tile = actual[actual.IndexOf("sub1 = {", StringComparison.Ordinal)..actual.IndexOf("\n}", StringComparison.Ordinal)];
        Assert.DoesNotContain("StrokePath", tile);
    }

    // ---- viewBox, content units ----

    [TestMethod]
    public void Pattern_ViewBox_ScalesTheContentToTheTile()
    {
        string actual = Render("<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"20\" height=\"20\" viewBox=\"0 0 10 10\"><rect width=\"50%\" height=\"50%\"/></pattern>" + Rect);

        // The scale is 20 / 10 = 2; percentages refer to the viewBox, so 50% is 5.
        Assert.Contains("PushTransform [2 0 0 2 0 0]", actual);
        Assert.Contains("path3 = M 0 0 L 5 0 L 5 5 L 0 5 Z", actual);
    }

    [TestMethod]
    public void Pattern_ViewBox_MeetCentersTheContent()
    {
        // A 10 by 10 viewBox in a 20 by 10 tile: scale min(2, 1) = 1, x offset (20 - 10) / 2 = 5, then the tile corner (1, 2).
        string actual = Render(
            "<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" x=\"1\" y=\"2\" width=\"20\" height=\"10\" viewBox=\"0 0 10 10\">" + Dot + "</pattern>" + Rect);

        Assert.Contains("PushTransform [1 0 0 1 6 2]", actual);
        Assert.AreEqual("Pattern sub1 tile (1 2 20 10)", PatternPaint(actual));
    }

    [TestMethod]
    public void Pattern_ViewBox_SliceCoversTheTile()
    {
        // Scale max(2, 1) = 2, x offset (20 - 20) / 2 = 0, y offset (10 - 20) / 2 = -5, then the corner (1, 2).
        string actual = Render(
            "<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" x=\"1\" y=\"2\" width=\"20\" height=\"10\" viewBox=\"0 0 10 10\" preserveAspectRatio=\"xMidYMid slice\">" + Dot + "</pattern>" + Rect);

        Assert.Contains("PushTransform [2 0 0 2 1 -3]", actual);
    }

    [TestMethod]
    public void Pattern_ViewBox_WithoutAWidth_PaintsNothing()
    {
        string actual = Render("<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"20\" height=\"20\" viewBox=\"0 0 0 10\">" + Dot + "</pattern>" + Rect);

        Assert.DoesNotContain("FillPath", actual);
    }

    [TestMethod]
    public void Pattern_ContentInBoundingBoxUnits_ScalesTheContentByTheBox()
    {
        string actual = Render(
            "<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"10\" height=\"10\" patternContentUnits=\"objectBoundingBox\"><rect width=\"0.5\" height=\"0.25\"/></pattern>"
            + "<rect x=\"10\" y=\"10\" width=\"20\" height=\"40\" fill=\"url(#p)\"/>");

        Assert.Contains("PushTransform [20 0 0 40 0 0]", actual);
        Assert.Contains("path3 = M 0 0 L 0.5 0 L 0.5 0.25 L 0 0.25 Z", actual);
    }

    [TestMethod]
    public void Pattern_ViewBox_TakesPrecedenceOverContentUnits()
    {
        string actual = Render(
            "<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"20\" height=\"20\" viewBox=\"0 0 10 10\" patternContentUnits=\"objectBoundingBox\">" + Dot + "</pattern>" + Rect);

        Assert.Contains("PushTransform [2 0 0 2 0 0]", actual);
    }

    // ---- overflow ----

    [TestMethod]
    [DataRow("", true)]
    [DataRow("hidden", true)]
    [DataRow("visible", false)]
    [DataRow("auto", false)]
    public void Pattern_Overflow_ClipsTheTileUnlessItIsVisibleOrAuto(string overflow, bool clips)
    {
        string attribute = overflow.Length == 0 ? string.Empty : $" overflow=\"{overflow}\"";

        string actual = Render("<pattern id=\"p\" width=\"0.5\" height=\"0.5\"" + attribute + ">" + Dot + "</pattern>" + Rect);

        Assert.AreEqual(clips, actual.Contains("PushClip", StringComparison.Ordinal));
    }

    // ---- opacity ----

    [TestMethod]
    public void Pattern_WithFillOpacity_IsDrawnInALayerOfThatOpacity()
    {
        string actual = Render(
            "<pattern id=\"p\" width=\"0.5\" height=\"0.5\">" + Dot + "</pattern><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#p)\" fill-opacity=\"0.5\"/>");

        Assert.Contains("sub1 = {\n  PushLayer opacity 0.5 isolated", actual);
        Assert.Contains("  PopLayer\n}", actual);
    }

    // ---- href inheritance ----

    [TestMethod]
    public void Href_InheritsAttributesAndContent_AndTheReferencingPatternOverridesAttributes()
    {
        string actual = Render(
            "<pattern id=\"a\" patternUnits=\"userSpaceOnUse\" x=\"1\" width=\"10\" height=\"10\"><rect width=\"3\" height=\"3\" fill=\"red\"/></pattern>"
            + "<pattern id=\"p\" href=\"#a\" width=\"4\" patternTransform=\"scale(2)\"/>" + Rect);

        // x and height from a, width and patternTransform from p, the content from a.
        Assert.AreEqual("Pattern sub1 tile (1 0 4 10) transform [2 0 0 2 0 0]", PatternPaint(actual));
        Assert.Contains("paint1 = Solid rgba(1 0 0 1)", actual);
        Assert.Contains("path3 = M 0 0 L 3 0 L 3 3 L 0 3 Z", actual);
    }

    [TestMethod]
    public void Href_OwnContentWinsOverTheReferencedContent()
    {
        string actual = Render(
            "<pattern id=\"a\" patternUnits=\"userSpaceOnUse\" width=\"10\" height=\"10\"><rect width=\"3\" height=\"3\" fill=\"red\"/></pattern>"
            + "<pattern id=\"p\" href=\"#a\"><rect width=\"2\" height=\"2\" fill=\"lime\"/></pattern>" + Rect);

        Assert.Contains("paint1 = Solid rgba(0 1 0 1)", actual);
        Assert.DoesNotContain("rgba(1 0 0 1)", actual);
    }

    [TestMethod]
    public void Href_ToAGradient_IsNotFollowed()
    {
        string actual = Render(
            "<linearGradient id=\"a\"><stop stop-color=\"red\"/></linearGradient>"
            + "<pattern id=\"p\" href=\"#a\" patternUnits=\"userSpaceOnUse\" width=\"10\" height=\"10\">" + Dot + "</pattern>" + Rect);

        Assert.AreEqual("Pattern sub1 tile (0 0 10 10)", PatternPaint(actual));
    }

    [TestMethod]
    public void Href_Cycle_IsReportedAndTheCollectedValuesAreUsed()
    {
        var sink = new CollectingDiagnosticsSink();

        string actual = Render(
            "<pattern id=\"a\" href=\"#p\" patternUnits=\"userSpaceOnUse\" width=\"10\" height=\"10\">" + Dot + "</pattern><pattern id=\"p\" href=\"#a\" x=\"3\"/>" + Rect,
            sink: sink);

        Assert.AreEqual("Pattern sub1 tile (3 0 10 10)", PatternPaint(actual));
        SvgServerHarness.AssertCodes(sink, "PS1411");
    }

    // ---- nothing to paint ----

    [TestMethod]
    [DataRow("<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"0\" height=\"10\">", "width zero")]
    [DataRow("<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"10\" height=\"-5\">", "height negative")]
    [DataRow("<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"10\" height=\"10\" patternTransform=\"scale(0)\">", "singular transform")]
    [DataRow("<pattern id=\"p\">", "no size")]
    public void Pattern_ThatCannotBePainted_PaintsNothingAndSkipsTheFallback(string open, string reason)
    {
        string actual = Render(open + Dot + "</pattern><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#p) green\"/>");

        Assert.DoesNotContain("FillPath", actual, reason);
    }

    [TestMethod]
    public void Pattern_WithoutContent_PaintsNothing()
    {
        string actual = Render("<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"10\" height=\"10\"/>" + Rect);

        Assert.DoesNotContain("FillPath", actual);
    }

    [TestMethod]
    public void Pattern_InBoundingBoxUnits_OnAShapeWithoutHeight_PaintsNothing()
    {
        string actual = Render(
            "<pattern id=\"p\" width=\"0.5\" height=\"0.5\">" + Dot + "</pattern>"
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" stroke=\"url(#p)\" stroke-width=\"4\"/>");

        Assert.DoesNotContain("StrokePath", actual);
    }

    [TestMethod]
    public void Pattern_InUserSpace_OnAShapeWithoutHeight_StillPaints()
    {
        string actual = Render(
            "<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"4\" height=\"4\">" + Dot + "</pattern>"
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" stroke=\"url(#p)\" stroke-width=\"4\"/>");

        Assert.Contains("StrokePath", actual);
    }

    // ---- strokes ----

    [TestMethod]
    public void NonScalingStroke_ComposesTheSpaceTransformAfterThePatternTransform()
    {
        // (p + (1, 1)) x 3: translate(1 1) first, then the scale(3) of the group.
        string actual = Render(
            "<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"1\" height=\"1\" patternTransform=\"translate(1 1)\">" + Dot + "</pattern>"
            + "<g transform=\"scale(3)\"><rect width=\"2\" height=\"2\" fill=\"none\" stroke=\"url(#p)\" vector-effect=\"non-scaling-stroke\"/></g>");

        Assert.AreEqual("Pattern sub1 tile (0 0 1 1) transform [3 0 0 3 3 3]", PatternPaint(actual));
    }

    // ---- reuse, nesting, cycles ----

    [TestMethod]
    public void Pattern_UsedByTwoShapes_RendersItsTileOnce()
    {
        string actual = Render(
            "<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"10\" height=\"10\">" + Dot + "</pattern>"
            + "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#p)\"/><circle cx=\"60\" cy=\"60\" r=\"10\" fill=\"url(#p)\"/>");

        // One tile, one pattern paint, and three fills: the dot in the tile and the two shapes.
        Assert.AreEqual(1, Count(actual, "= {"));
        Assert.AreEqual(1, Count(actual, "= Pattern "));
        Assert.AreEqual(3, Count(actual, "FillPath"));
    }

    [TestMethod]
    public void Pattern_ContentThatUsesAnotherPattern_NestsTheTiles()
    {
        string actual = Render(
            "<pattern id=\"inner\" patternUnits=\"userSpaceOnUse\" width=\"2\" height=\"2\"><rect width=\"1\" height=\"1\" fill=\"red\"/></pattern>"
            + "<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"10\" height=\"10\"><rect width=\"10\" height=\"10\" fill=\"url(#inner)\"/></pattern>" + Rect);

        Assert.AreEqual(2, Count(actual, "= {"));
        Assert.AreEqual(2, Count(actual, "= Pattern sub"));
        Assert.Contains("tile (0 0 2 2)", actual);
    }

    [TestMethod]
    public void Pattern_ThatPaintsItsContentWithItself_IsACycleThatPaintsNothingInside()
    {
        var sink = new CollectingDiagnosticsSink();

        string actual = Render(
            "<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"10\" height=\"10\"><rect width=\"5\" height=\"5\" fill=\"url(#p)\"/></pattern>" + Rect,
            sink: sink);

        string tile = actual[actual.IndexOf("sub1 = {", StringComparison.Ordinal)..actual.IndexOf("\n}", StringComparison.Ordinal)];
        Assert.DoesNotContain("FillPath", tile);
        Assert.AreEqual("Pattern sub1 tile (0 0 10 10)", PatternPaint(actual));
        SvgServerHarness.AssertCodes(sink, "PS1411");
    }

    [TestMethod]
    public void Pattern_CycleThroughTwoPatterns_IsReportedOnce()
    {
        var sink = new CollectingDiagnosticsSink();

        string actual = Render(
            "<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"10\" height=\"10\"><rect width=\"5\" height=\"5\" fill=\"url(#q)\"/></pattern>"
            + "<pattern id=\"q\" patternUnits=\"userSpaceOnUse\" width=\"4\" height=\"4\"><rect width=\"2\" height=\"2\" fill=\"url(#p)\"/><rect width=\"2\" height=\"2\" fill=\"red\"/></pattern>" + Rect,
            sink: sink);

        Assert.Contains("FillPath path1", actual);
        SvgServerHarness.AssertCodes(sink, "PS1411");
    }

    [TestMethod]
    public void Pattern_NestingBeyondTheDepthLimit_IsCutAndReported()
    {
        var sink = new CollectingDiagnosticsSink();
        var body = new StringBuilder();
        for (int i = 1; i <= 7; i++)
        {
            string fill = i == 7 ? "red" : $"url(#p{i + 1})";
            body.Append($"<pattern id=\"p{i}\" patternUnits=\"userSpaceOnUse\" width=\"10\" height=\"10\"><rect width=\"5\" height=\"5\" fill=\"{fill}\"/></pattern>");
        }

        string actual = Render(body + "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#p1)\"/>", new ImageLimits { MaxSvgDepth = 5 }, sink);

        Assert.Contains("FillPath path1", actual);
        SvgServerHarness.AssertCodes(sink, "PS1416");
    }

    [TestMethod]
    public void PatternTransform_InError_IsIgnoredAndReported()
    {
        var sink = new CollectingDiagnosticsSink();

        string actual = Render("<pattern id=\"p\" patternUnits=\"userSpaceOnUse\" width=\"10\" height=\"10\" patternTransform=\"skewX(90)\">" + Dot + "</pattern>" + Rect, sink: sink);

        Assert.AreEqual("Pattern sub1 tile (0 0 10 10)", PatternPaint(actual));
        SvgServerHarness.AssertCodes(sink, "PS1410");
    }

    [TestMethod]
    public void Rendering_IsDeterministic()
    {
        const string Body = "<pattern id=\"p\" width=\"0.5\" height=\"0.5\" patternTransform=\"rotate(30)\"><circle r=\"3\" fill=\"red\"/></pattern>"
            + "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#p)\" stroke=\"url(#p)\"/>";

        Assert.AreEqual(Render(Body), Render(Body));
    }
}
