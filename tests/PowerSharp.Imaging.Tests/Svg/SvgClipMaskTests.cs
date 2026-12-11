// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Imaging.Svg;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>
/// Tests of clip paths and masks in the SVG render tree (T14.06.07): <c>clipPath</c> with its units, <c>clip-rule</c>, child transforms,
/// <c>use</c> children, nested <c>clip-path</c> and text, combined into one clip only for rectangles and disjoint children and into a soft
/// mask otherwise; <c>mask</c> with its units and region, luminance and <c>mask-type: alpha</c> (spec 14 section 6.9.8, FR-IMG-513,
/// FR-IMG-514). The expected display lists are written by hand, in the canonical text of docs/formats/psdl-text.md, from the rules of
/// the section: the geometry of each expectation is worked out from the SVG numbers in the test, not read back from the code.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-513")]
[Requirement("FR-IMG-514")]
public sealed class SvgClipMaskTests
{
    private const string Ns = "http://www.w3.org/2000/svg";

    // A 100 by 100 root that does not clip, so that the lists show only what the content emits.
    private const string Root = "width=\"100\" height=\"100\" overflow=\"visible\"";

    // The fill of a 50 by 50 black square at the origin, the content that most tests clip or mask.
    private const string SquarePath = "M 0 0 L 50 0 L 50 50 L 0 50 Z";

    private static string Render(string body, CollectingDiagnosticsSink? sink = null, SvgRenderOptions? options = null)
    {
        string xml = $"<svg xmlns=\"{Ns}\" {Root}>{body}</svg>";
        var document = SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        var tree = new SvgRenderTree(document, options ?? new SvgRenderOptions(), new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()));
        tree.Render(builder);
        string text = DisplayListTextWriter.ToText(builder.Build());
        string[] lines = text.Split('\n');
        Assert.StartsWith("psdl-text 1", lines[0]);
        return string.Join('\n', lines[4..]);
    }

    private static string Lines(params string[] lines)
    {
        return string.Concat(lines.Select(static line => line + "\n"));
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    private static void AssertCodes(CollectingDiagnosticsSink sink, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, Codes(sink));
    }

    // ---- clip paths, one child (FR-IMG-513) ----

    [TestMethod]
    public void ClipPath_WithOneChild_PushesThatChildAsClip()
    {
        string actual = Render(
            "<clipPath id=\"c\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");
        string expected = Lines(
            "path1 = M 10 10 L 30 10 L 30 30 L 10 30 Z",
            "PushClip path1 NonZero antialias",
            $"  path2 = {SquarePath}",
            "  paint1 = Solid rgba(0 0 0 1)",
            "  FillPath path2 paint1 NonZero",
            "PopClip");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void ClipPath_WithDisplayNone_CanStillBeReferenced()
    {
        string actual = Render(
            "<clipPath id=\"c\" style=\"display:none\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");
        Assert.StartsWith(Lines("path1 = M 10 10 L 30 10 L 30 30 L 10 30 Z", "PushClip path1 NonZero antialias"), actual);
    }

    [TestMethod]
    public void ClipPath_WithEvenOddClipRule_PushesTheChildWithThatRule()
    {
        string actual = Render(
            "<clipPath id=\"c\"><path clip-rule=\"evenodd\" d=\"M0 0 L40 0 L40 40 L0 40 Z M10 10 L30 10 L30 30 L10 30 Z\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");
        string expected = Lines(
            "path1 = M 0 0 L 40 0 L 40 40 L 0 40 Z M 10 10 L 30 10 L 30 30 L 10 30 Z",
            "PushClip path1 EvenOdd antialias",
            $"  path2 = {SquarePath}",
            "  paint1 = Solid rgba(0 0 0 1)",
            "  FillPath path2 paint1 NonZero",
            "PopClip");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void ClipPath_ChildTransform_AppliesToTheChildOnly()
    {
        // The rectangle 5..15 moved by (1, 1) lies at 6..16; the clipPath transform scale(2) doubles it to 12..32.
        string actual = Render(
            "<clipPath id=\"c\" transform=\"scale(2)\"><rect x=\"5\" y=\"5\" width=\"10\" height=\"10\" transform=\"translate(1 1)\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");
        string expected = Lines(
            "path1 = M 12 12 L 32 12 L 32 32 L 12 32 Z",
            "PushClip path1 NonZero antialias",
            $"  path2 = {SquarePath}",
            "  paint1 = Solid rgba(0 0 0 1)",
            "  FillPath path2 paint1 NonZero",
            "PopClip");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void ClipPath_UnitsObjectBoundingBox_MapsTheChildToTheBoxOfTheElement()
    {
        // The box of the rectangle is x 20..60, y 20..30; the child 0..0.5 by 0..1 maps to x 20..40, y 20..30.
        string actual = Render(
            "<clipPath id=\"c\" clipPathUnits=\"objectBoundingBox\"><rect width=\"0.5\" height=\"1\"/></clipPath>"
            + "<rect x=\"20\" y=\"20\" width=\"40\" height=\"10\" clip-path=\"url(#c)\"/>");
        string expected = Lines(
            "path1 = M 20 20 L 40 20 L 40 30 L 20 30 Z",
            "PushClip path1 NonZero antialias",
            "  path2 = M 20 20 L 60 20 L 60 30 L 20 30 Z",
            "  paint1 = Solid rgba(0 0 0 1)",
            "  FillPath path2 paint1 NonZero",
            "PopClip");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void ClipPath_UnitsObjectBoundingBox_OnAnElementWithoutAreaClipsEverything()
    {
        // A horizontal line has a box of height 0: the clip covers nothing and the element is not rendered.
        string actual = Render(
            "<clipPath id=\"c\" clipPathUnits=\"objectBoundingBox\"><rect width=\"1\" height=\"1\"/></clipPath>"
            + "<path d=\"M 10 10 L 40 10\" stroke=\"black\" clip-path=\"url(#c)\"/>");
        Assert.AreEqual(string.Empty, actual);
    }

    [TestMethod]
    public void ClipPath_UseChild_PlacesTheTargetByTheUseElement()
    {
        string actual = Render(
            "<defs><rect id=\"r\" width=\"10\" height=\"10\"/></defs>"
            + "<clipPath id=\"c\"><use href=\"#r\" x=\"5\" y=\"7\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");
        string expected = Lines(
            "path1 = M 5 7 L 15 7 L 15 17 L 5 17 Z",
            "PushClip path1 NonZero antialias",
            $"  path2 = {SquarePath}",
            "  paint1 = Solid rgba(0 0 0 1)",
            "  FillPath path2 paint1 NonZero",
            "PopClip");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void ClipPath_UseChildWithTransformAndTargetTransform_ChainsThem()
    {
        // Target rect 0..10 moved by its own translate(100 0) is 100..110; the use transform scale(0.1) gives 10..11 wide 1; x/y 20 move it after.
        string actual = Render(
            "<defs><rect id=\"r\" width=\"10\" height=\"10\" transform=\"translate(100 0)\"/></defs>"
            + "<clipPath id=\"c\"><use href=\"#r\" x=\"20\" y=\"30\" transform=\"scale(0.5)\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");

        // Point (100..110, 0..10) is translated by (20, 30) to (120..130, 30..40), then halved: (60..65, 15..20).
        Assert.StartsWith(Lines("path1 = M 60 15 L 65 15 L 65 20 L 60 20 Z", "PushClip path1 NonZero antialias"), actual);
    }

    [TestMethod]
    public void ClipPath_UseOfAGroup_ContributesNothing()
    {
        // A use in a clipPath may reference shapes and text only; the clip is empty, so nothing is visible.
        string actual = Render(
            "<defs><g id=\"g\"><rect width=\"10\" height=\"10\"/></g></defs>"
            + "<clipPath id=\"c\"><use href=\"#g\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");
        Assert.AreEqual(string.Empty, actual);
    }

    [TestMethod]
    public void ClipPath_ChildrenThatDoNotRender_LeaveAnEmptyClip()
    {
        string actual = Render(
            "<clipPath id=\"c\"><rect width=\"10\" height=\"10\" display=\"none\"/><rect width=\"10\" height=\"10\" visibility=\"hidden\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");
        Assert.AreEqual(string.Empty, actual);
    }

    // ---- nested clip-path ----

    [TestMethod]
    public void ClipPath_WithClipPathOfItsOwn_IntersectsBoth()
    {
        string actual = Render(
            "<clipPath id=\"a\"><rect width=\"40\" height=\"40\"/></clipPath>"
            + "<clipPath id=\"b\" clip-path=\"url(#a)\"><rect x=\"20\" y=\"20\" width=\"40\" height=\"40\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#b)\"/>");
        string expected = Lines(
            "path1 = M 20 20 L 60 20 L 60 60 L 20 60 Z",
            "PushClip path1 NonZero antialias",
            "  path2 = M 0 0 L 40 0 L 40 40 L 0 40 Z",
            "  PushClip path2 NonZero antialias",
            $"    path3 = {SquarePath}",
            "    paint1 = Solid rgba(0 0 0 1)",
            "    FillPath path3 paint1 NonZero",
            "  PopClip",
            "PopClip");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void ClipPath_ChildWithClipPath_IntersectsThatChildOnly()
    {
        string actual = Render(
            "<clipPath id=\"a\"><rect width=\"30\" height=\"30\"/></clipPath>"
            + "<clipPath id=\"b\"><rect width=\"50\" height=\"50\" clip-path=\"url(#a)\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#b)\"/>");
        string expected = Lines(
            $"path1 = {SquarePath}",
            "PushClip path1 NonZero antialias",
            "  path2 = M 0 0 L 30 0 L 30 30 L 0 30 Z",
            "  PushClip path2 NonZero antialias",
            "    paint1 = Solid rgba(0 0 0 1)",
            "    FillPath path1 paint1 NonZero",
            "  PopClip",
            "PopClip");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void ClipPath_ThatReferencesItself_ReportsACycleAndIsIgnored()
    {
        var sink = new CollectingDiagnosticsSink();
        string actual = Render(
            "<clipPath id=\"a\" clip-path=\"url(#a)\"><rect width=\"30\" height=\"30\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#a)\"/>",
            sink);
        string expected = Lines(
            $"path1 = {SquarePath}",
            "paint1 = Solid rgba(0 0 0 1)",
            "FillPath path1 paint1 NonZero");
        Assert.AreEqual(expected, actual);
        AssertCodes(sink, "PS1411");
    }

    // ---- invalid references ----

    [TestMethod]
    public void ClipPath_ReferenceToNothing_IsIgnored()
    {
        string actual = Render("<rect width=\"50\" height=\"50\" clip-path=\"url(#missing)\"/>");
        string expected = Lines(
            $"path1 = {SquarePath}",
            "paint1 = Solid rgba(0 0 0 1)",
            "FillPath path1 paint1 NonZero");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void ClipPath_ReferenceToAnotherElement_IsIgnored()
    {
        string actual = Render(
            "<rect id=\"r\" x=\"90\" width=\"5\" height=\"5\" fill=\"none\"/>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#r)\"/>");
        string expected = Lines(
            $"path1 = {SquarePath}",
            "paint1 = Solid rgba(0 0 0 1)",
            "FillPath path1 paint1 NonZero");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void ClipPath_BasicShapeValue_IsIgnoredWithPS1410()
    {
        var sink = new CollectingDiagnosticsSink();
        string actual = Render("<rect width=\"50\" height=\"50\" style=\"clip-path:circle(10px)\"/>", sink);
        string expected = Lines(
            $"path1 = {SquarePath}",
            "paint1 = Solid rgba(0 0 0 1)",
            "FillPath path1 paint1 NonZero");
        Assert.AreEqual(expected, actual);
        AssertCodes(sink, "PS1410");
    }

    // ---- several children (combination rule) ----

    [TestMethod]
    public void ClipPath_OverlappingRectangles_AreOneClipPath()
    {
        string actual = Render(
            "<clipPath id=\"c\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/><rect x=\"15\" y=\"15\" width=\"20\" height=\"20\"/></clipPath>"
            + "<g clip-path=\"url(#c)\"><rect width=\"50\" height=\"50\"/></g>");
        string expected = Lines(
            "path1 = M 10 10 L 30 10 L 30 30 L 10 30 Z M 15 15 L 35 15 L 35 35 L 15 35 Z",
            "PushClip path1 NonZero antialias",
            $"  path2 = {SquarePath}",
            "  paint1 = Solid rgba(0 0 0 1)",
            "  FillPath path2 paint1 NonZero",
            "PopClip");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void ClipPath_RectanglesOfOppositeOrientation_StayOneNonZeroClipPath()
    {
        // The second rectangle is turned a quarter turn by matrix(0 1 -1 0 0 0), which flips its winding: (x, y) becomes (-y, x).
        // Its corners (15, -20) and (35, -10) land at x 10..20, y 15..35, drawn in the direction of the first one.
        string actual = Render(
            "<clipPath id=\"c\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"10\"/>"
            + "<rect x=\"15\" y=\"-20\" width=\"20\" height=\"10\" transform=\"matrix(0 1 -1 0 0 0)\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");
        string expected = Lines(
            "path1 = M 10 10 L 30 10 L 30 20 L 10 20 Z M 10 15 L 20 15 L 20 35 L 10 35 Z",
            "PushClip path1 NonZero antialias",
            $"  path2 = {SquarePath}",
            "  paint1 = Solid rgba(0 0 0 1)",
            "  FillPath path2 paint1 NonZero",
            "PopClip");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void ClipPath_ChildrenWithDisjointBounds_AreOneClipPath()
    {
        // Circles of radius 5 at (20, 20) and (40, 20); a quarter arc is a cubic with the handle 5 * 0.5522847 = 2.7614.
        string actual = Render(
            "<clipPath id=\"c\"><circle cx=\"20\" cy=\"20\" r=\"5\"/><circle cx=\"40\" cy=\"20\" r=\"5\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");
        string[] lines = actual.Split('\n');
        Assert.StartsWith("path1 = M 25 20 C", lines[0]);
        Assert.AreEqual(2, lines[0].Split('Z').Length - 1, "two closed subpaths in one path");
        Assert.AreEqual("PushClip path1 NonZero antialias", lines[1]);
        Assert.DoesNotContain("PushLayer", actual);
    }

    [TestMethod]
    public void ClipPath_OverlappingCircles_BecomeAnAlphaSoftMask()
    {
        string actual = Render(
            "<clipPath id=\"c\"><circle cx=\"20\" cy=\"20\" r=\"10\"/><circle cx=\"30\" cy=\"20\" r=\"10\"/></clipPath>"
            + "<g clip-path=\"url(#c)\"><rect width=\"50\" height=\"50\"/></g>");
        string[] lines = actual.Split('\n');
        Assert.AreEqual("sub1 = {", lines[0]);
        Assert.StartsWith("  path1 = M 30 20 C", lines[1]);
        Assert.AreEqual("  paint1 = Solid rgba(0 0 0 1)", lines[2]);
        Assert.AreEqual("  FillPath path1 paint1 NonZero", lines[3]);
        Assert.StartsWith("  path2 = M 40 20 C", lines[4]);
        Assert.AreEqual("  FillPath path2 paint1 NonZero", lines[5]);
        Assert.AreEqual("}", lines[6]);
        Assert.AreEqual("PushLayer opacity 1 isolated mask Alpha sub1", lines[7]);
        Assert.AreEqual($"  path3 = {SquarePath}", lines[8]);
        Assert.AreEqual("  FillPath path3 paint1 NonZero", lines[9]);
        Assert.AreEqual("PopLayer", lines[10]);
    }

    [TestMethod]
    public void ClipPath_SoftMaskLayer_TakesTheOpacityAndBlendModeOfTheElement()
    {
        string actual = Render(
            "<clipPath id=\"c\"><circle cx=\"20\" cy=\"20\" r=\"10\"/><circle cx=\"30\" cy=\"20\" r=\"10\"/></clipPath>"
            + "<g clip-path=\"url(#c)\" opacity=\"0.5\" style=\"mix-blend-mode:multiply\"><rect width=\"50\" height=\"50\"/></g>");

        // One layer carries the opacity, the blend mode and the mask; the group opens none of its own.
        Assert.Contains("PushLayer opacity 0.5 blend Multiply isolated mask Alpha sub1", actual);
        Assert.AreEqual(1, actual.Split("PushLayer", StringSplitOptions.None).Length - 1);
    }

    [TestMethod]
    public void ClipPath_DisjointChildrenWithDifferentClipRules_BecomeASoftMask()
    {
        string actual = Render(
            "<clipPath id=\"c\">"
            + "<path d=\"M0 0 L20 0 L20 20 L0 20 Z M5 5 L15 5 L15 15 L5 15 Z\" clip-rule=\"evenodd\"/>"
            + "<path d=\"M40 0 L60 0 L60 20 L40 20 Z M45 5 L55 5 L55 15 L45 15 Z\" clip-rule=\"nonzero\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");
        string[] lines = actual.Split('\n');
        Assert.AreEqual("sub1 = {", lines[0]);
        Assert.Contains("FillPath path1 paint1 EvenOdd", actual);
        Assert.Contains("FillPath path2 paint1 NonZero", actual);
        Assert.Contains("mask Alpha sub1", actual);
    }

    [TestMethod]
    public void ClipPath_DisjointChildrenWithTheSameClipRule_AreOneClipPathWithThatRule()
    {
        string actual = Render(
            "<clipPath id=\"c\">"
            + "<path d=\"M0 0 L20 0 L20 20 L0 20 Z M5 5 L15 5 L15 15 L5 15 Z\" clip-rule=\"evenodd\"/>"
            + "<path d=\"M40 0 L60 0 L60 20 L40 20 Z M45 5 L55 5 L55 15 L45 15 Z\" clip-rule=\"evenodd\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");
        string expected = Lines(
            "path1 = M 0 0 L 20 0 L 20 20 L 0 20 Z M 5 5 L 15 5 L 15 15 L 5 15 Z M 40 0 L 60 0 L 60 20 L 40 20 Z M 45 5 L 55 5 L 55 15 L 45 15 Z",
            "PushClip path1 EvenOdd antialias",
            $"  path2 = {SquarePath}",
            "  paint1 = Solid rgba(0 0 0 1)",
            "  FillPath path2 paint1 NonZero",
            "PopClip");
        Assert.AreEqual(expected, actual);
    }

    // ---- where the properties apply ----

    [TestMethod]
    public void ClipPath_OnAGroupWithTransform_ClipsInTheUserSpaceOfTheGroup()
    {
        string actual = Render(
            "<clipPath id=\"c\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/></clipPath>"
            + "<g transform=\"translate(5 6)\" clip-path=\"url(#c)\"><rect width=\"50\" height=\"50\"/></g>");
        string expected = Lines(
            "PushTransform [1 0 0 1 5 6]",
            "  path1 = M 10 10 L 30 10 L 30 30 L 10 30 Z",
            "  PushClip path1 NonZero antialias",
            $"    path2 = {SquarePath}",
            "    paint1 = Solid rgba(0 0 0 1)",
            "    FillPath path2 paint1 NonZero",
            "  PopClip",
            "PopTransform");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void ClipPath_OnAUseElement_ClipsTheInstance()
    {
        string actual = Render(
            "<defs><rect id=\"r\" width=\"50\" height=\"50\"/></defs>"
            + "<clipPath id=\"c\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/></clipPath>"
            + "<use href=\"#r\" x=\"3\" clip-path=\"url(#c)\"/>");
        string expected = Lines(
            "path1 = M 10 10 L 30 10 L 30 30 L 10 30 Z",
            "PushClip path1 NonZero antialias",
            "  PushTransform [1 0 0 1 3 0]",
            $"    path2 = {SquarePath}",
            "    paint1 = Solid rgba(0 0 0 1)",
            "    FillPath path2 paint1 NonZero",
            "  PopTransform",
            "PopClip");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void ClipPath_OnAShapeWithOpacity_KeepsTheOpacityOnThePaint()
    {
        string actual = Render(
            "<clipPath id=\"c\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" opacity=\"0.5\" clip-path=\"url(#c)\"/>");
        string expected = Lines(
            "path1 = M 10 10 L 30 10 L 30 30 L 10 30 Z",
            "PushClip path1 NonZero antialias",
            $"  path2 = {SquarePath}",
            "  paint1 = Solid rgba(0 0 0 0.5)",
            "  FillPath path2 paint1 NonZero",
            "PopClip");
        Assert.AreEqual(expected, actual);
    }

    // ---- text children ----

    [TestMethod]
    public void ClipPath_OneTextChild_PushesTheGlyphsAsClip()
    {
        var source = new StubTextSource();
        string actual = Render(
            "<clipPath id=\"c\"><text>A</text></clipPath><rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>",
            options: new SvgRenderOptions { TextClips = source });
        Assert.Contains("PushClipGlyphs run1", actual);
        Assert.Contains("PopClip", actual);
        Assert.DoesNotContain("PushLayer", actual);
        Assert.AreEqual(1, source.RunRequests);
    }

    [TestMethod]
    public void ClipPath_TextNextToAShape_BecomesASoftMaskOfBoth()
    {
        var source = new StubTextSource();
        string actual = Render(
            "<clipPath id=\"c\"><text>A</text><rect x=\"40\" y=\"40\" width=\"5\" height=\"5\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>",
            options: new SvgRenderOptions { TextClips = source });
        Assert.Contains("DrawGlyphRun run1 fill", actual);
        Assert.Contains("FillPath", actual);
        Assert.Contains("mask Alpha sub1", actual);
        Assert.DoesNotContain("PushClipGlyphs", actual);
    }

    [TestMethod]
    public void ClipPath_TextWithoutATextSource_ReportsPS1410AndClipsEverything()
    {
        var sink = new CollectingDiagnosticsSink();
        string actual = Render(
            "<clipPath id=\"c\"><text>A</text></clipPath><rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>",
            sink);
        Assert.AreEqual(string.Empty, actual);
        AssertCodes(sink, "PS1410");
    }

    // ---- masks (FR-IMG-514) ----

    [TestMethod]
    public void Mask_Default_IsALuminanceMaskOverTheBoxWithTenPercentMargins()
    {
        // The box is 0..50; the region -10%, -10%, 120%, 120% of it is -5..55.
        string actual = Render(
            "<mask id=\"m\"><rect width=\"100\" height=\"100\" fill=\"white\"/></mask>"
            + "<rect width=\"50\" height=\"50\" mask=\"url(#m)\"/>");
        string expected = Lines(
            "sub1 = {",
            "  path1 = M -5 -5 L 55 -5 L 55 55 L -5 55 Z",
            "  PushClip path1 NonZero antialias",
            "    path2 = M 0 0 L 100 0 L 100 100 L 0 100 Z",
            "    paint1 = Solid rgba(1 1 1 1)",
            "    FillPath path2 paint1 NonZero",
            "  PopClip",
            "}",
            "PushLayer opacity 1 isolated mask Luminosity sub1",
            $"  path3 = {SquarePath}",
            "  paint2 = Solid rgba(0 0 0 1)",
            "  FillPath path3 paint2 NonZero",
            "PopLayer");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Mask_TypeAlphaWithUserSpaceRegionAndBoxContent_UsesAnAlphaSoftMask()
    {
        // The region 5, 6, 30 by 40 is in user space; the content unit box is x 10, y 10, 20 by 20, so [20 0 0 20 10 10] maps it.
        string actual = Render(
            "<mask id=\"m\" maskUnits=\"userSpaceOnUse\" x=\"5\" y=\"6\" width=\"30\" height=\"40\" maskContentUnits=\"objectBoundingBox\" mask-type=\"alpha\">"
            + "<rect width=\"1\" height=\"0.5\" fill=\"white\"/></mask>"
            + "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" mask=\"url(#m)\"/>");
        string expected = Lines(
            "sub1 = {",
            "  path1 = M 5 6 L 35 6 L 35 46 L 5 46 Z",
            "  PushClip path1 NonZero antialias",
            "    PushTransform [20 0 0 20 10 10]",
            "      path2 = M 0 0 L 1 0 L 1 0.5 L 0 0.5 Z",
            "      paint1 = Solid rgba(1 1 1 1)",
            "      FillPath path2 paint1 NonZero",
            "    PopTransform",
            "  PopClip",
            "}",
            "PushLayer opacity 1 isolated mask Alpha sub1",
            "  path3 = M 10 10 L 30 10 L 30 30 L 10 30 Z",
            "  paint2 = Solid rgba(0 0 0 1)",
            "  FillPath path3 paint2 NonZero",
            "PopLayer");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Mask_RegionInBoxUnits_UsesFractionsAndPercentagesOfTheBox()
    {
        // Box 20..60 by 10..30: x = 0.25 -> 30, y = 25% -> 15, width 0.5 -> 20, height 50% -> 10.
        string actual = Render(
            "<mask id=\"m\" x=\"0.25\" y=\"25%\" width=\"0.5\" height=\"50%\"><rect width=\"100\" height=\"100\" fill=\"white\"/></mask>"
            + "<rect x=\"20\" y=\"10\" width=\"40\" height=\"20\" mask=\"url(#m)\"/>");
        Assert.Contains("path1 = M 30 15 L 50 15 L 50 25 L 30 25 Z", actual);
    }

    [TestMethod]
    public void Mask_UserSpaceRegionInPercent_IsRelativeToTheViewport()
    {
        string actual = Render(
            "<mask id=\"m\" maskUnits=\"userSpaceOnUse\" x=\"10%\" y=\"20%\" width=\"50%\" height=\"30%\"><rect width=\"100\" height=\"100\" fill=\"white\"/></mask>"
            + "<rect width=\"50\" height=\"50\" mask=\"url(#m)\"/>");
        Assert.Contains("path1 = M 10 20 L 60 20 L 60 50 L 10 50 Z", actual);
    }

    [TestMethod]
    public void Mask_OnAnElementWithoutBox_HidesTheElement()
    {
        string actual = Render(
            "<mask id=\"m\"><rect width=\"100\" height=\"100\" fill=\"white\"/></mask>"
            + "<path d=\"M 10 10 L 40 10\" stroke=\"black\" mask=\"url(#m)\"/>");
        Assert.AreEqual(string.Empty, actual);
    }

    [TestMethod]
    public void Mask_UserSpaceUnitsOnAnElementWithoutBox_StillMasks()
    {
        string actual = Render(
            "<mask id=\"m\" maskUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"100\" height=\"100\"><rect width=\"100\" height=\"100\" fill=\"white\"/></mask>"
            + "<path d=\"M 10 10 L 40 10\" stroke=\"black\" mask=\"url(#m)\"/>");
        Assert.Contains("mask Luminosity sub1", actual);
    }

    [TestMethod]
    public void Mask_WithEmptyRegion_HidesTheElement()
    {
        string actual = Render(
            "<mask id=\"m\" width=\"0\"><rect width=\"100\" height=\"100\" fill=\"white\"/></mask>"
            + "<rect width=\"50\" height=\"50\" mask=\"url(#m)\"/>");
        Assert.AreEqual(string.Empty, actual);
    }

    [TestMethod]
    public void Mask_ColorInterpolationLinearRgb_AddsTheLinearizingTable()
    {
        string actual = Render(
            "<mask id=\"m\" color-interpolation=\"linearRGB\"><rect width=\"100\" height=\"100\" fill=\"gray\"/></mask>"
            + "<g mask=\"url(#m)\"><rect width=\"10\" height=\"10\"/><rect x=\"40\" y=\"20\" width=\"10\" height=\"10\"/></g>");

        // The box of the group is x 0..50, y 0..30, so the region is -5..55 by -3..33.
        Assert.Contains("path1 = M -5 -3 L 55 -3 L 55 33 L -5 33 Z", actual);

        // The inverse of the sRGB transfer function, worked out here from its definition.
        var table = new StringBuilder();
        for (int i = 0; i < 256; i++)
        {
            double c = i / 255.0;
            double linear = c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            table.Append(((int)Math.Round(linear * 255.0, MidpointRounding.AwayFromZero)).ToString("x2", CultureInfo.InvariantCulture));
        }

        Assert.Contains($"mask Luminosity sub1 table hex:{table}", actual);
        Assert.Contains("FillPath path3 paint2 NonZero", actual);
        Assert.Contains("FillPath path4 paint2 NonZero", actual);
    }

    [TestMethod]
    public void Mask_Default_HasNoTransferTable()
    {
        string actual = Render(
            "<mask id=\"m\"><rect width=\"100\" height=\"100\" fill=\"gray\"/></mask><rect width=\"50\" height=\"50\" mask=\"url(#m)\"/>");
        Assert.DoesNotContain("table", actual);
    }

    [TestMethod]
    public void Mask_BoxOfAGroup_IsTheBoxOfTheTransformedGeometryOfItsChildren()
    {
        // matrix(0 1 -1 0 0 0) maps (x, y) to (-y, x): the rectangle 0..20 by 0..10 lands at x -10..0, y 0..20.
        // The region of -10%, 120% is x -11, y -2, 12 wide, 24 tall.
        string actual = Render(
            "<mask id=\"m\"><rect width=\"100\" height=\"100\" fill=\"white\"/></mask>"
            + "<g mask=\"url(#m)\"><rect width=\"20\" height=\"10\" transform=\"matrix(0 1 -1 0 0 0)\"/></g>");
        Assert.Contains("path1 = M -11 -2 L 1 -2 L 1 22 L -11 22 Z", actual);
    }

    [TestMethod]
    public void Mask_BoxOfAUse_IsTheBoxOfTheTargetMovedByXAndY()
    {
        // The target 0..20 by 0..10 moves to 10..30 by 5..15; the region is x 10 - 2, y 5 - 1, 24 by 12.
        string actual = Render(
            "<defs><rect id=\"r\" width=\"20\" height=\"10\"/></defs>"
            + "<mask id=\"m\"><rect width=\"100\" height=\"100\" fill=\"white\"/></mask>"
            + "<use href=\"#r\" x=\"10\" y=\"5\" mask=\"url(#m)\"/>");
        Assert.Contains("path1 = M 8 4 L 32 4 L 32 16 L 8 16 Z", actual);
    }

    [TestMethod]
    public void Mask_OnAShapeWithOpacityAndBlendMode_MovesBothIntoTheMaskLayer()
    {
        string actual = Render(
            "<mask id=\"m\"><rect width=\"100\" height=\"100\" fill=\"white\"/></mask>"
            + "<rect width=\"50\" height=\"50\" opacity=\"0.4\" style=\"mix-blend-mode:screen\" mask=\"url(#m)\"/>");
        string expected = Lines(
            "sub1 = {",
            "  path1 = M -5 -5 L 55 -5 L 55 55 L -5 55 Z",
            "  PushClip path1 NonZero antialias",
            "    path2 = M 0 0 L 100 0 L 100 100 L 0 100 Z",
            "    paint1 = Solid rgba(1 1 1 1)",
            "    FillPath path2 paint1 NonZero",
            "  PopClip",
            "}",
            "PushLayer opacity 0.4 blend Screen isolated mask Luminosity sub1",
            $"  path3 = {SquarePath}",
            "  paint2 = Solid rgba(0 0 0 1)",
            "  FillPath path3 paint2 NonZero",
            "PopLayer");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Mask_WithMaskOfItsOwn_MasksItsContent()
    {
        string actual = Render(
            "<mask id=\"m2\"><rect width=\"100\" height=\"100\" fill=\"white\"/></mask>"
            + "<mask id=\"m\" mask=\"url(#m2)\"><rect width=\"100\" height=\"100\" fill=\"white\"/></mask>"
            + "<rect width=\"50\" height=\"50\" mask=\"url(#m)\" opacity=\"0.4\"/>");
        string expected = Lines(
            "sub1 = {",
            "  sub2 = {",
            "    path1 = M -5 -5 L 55 -5 L 55 55 L -5 55 Z",
            "    PushClip path1 NonZero antialias",
            "      path2 = M 0 0 L 100 0 L 100 100 L 0 100 Z",
            "      paint1 = Solid rgba(1 1 1 1)",
            "      FillPath path2 paint1 NonZero",
            "    PopClip",
            "  }",
            "  PushLayer opacity 1 isolated mask Luminosity sub2",
            "    PushClip path1 NonZero antialias",
            "      FillPath path2 paint1 NonZero",
            "    PopClip",
            "  PopLayer",
            "}",
            "PushLayer opacity 0.4 isolated mask Luminosity sub1",
            $"  path3 = {SquarePath}",
            "  paint2 = Solid rgba(0 0 0 1)",
            "  FillPath path3 paint2 NonZero",
            "PopLayer");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Mask_ThatUsesItself_ReportsACycleAndIgnoresTheInnerReference()
    {
        var sink = new CollectingDiagnosticsSink();
        string actual = Render(
            "<mask id=\"m\"><rect width=\"100\" height=\"100\" fill=\"white\" mask=\"url(#m)\"/></mask>"
            + "<rect width=\"50\" height=\"50\" mask=\"url(#m)\"/>",
            sink);
        string expected = Lines(
            "sub1 = {",
            "  path1 = M -5 -5 L 55 -5 L 55 55 L -5 55 Z",
            "  PushClip path1 NonZero antialias",
            "    path2 = M 0 0 L 100 0 L 100 100 L 0 100 Z",
            "    paint1 = Solid rgba(1 1 1 1)",
            "    FillPath path2 paint1 NonZero",
            "  PopClip",
            "}",
            "PushLayer opacity 1 isolated mask Luminosity sub1",
            $"  path3 = {SquarePath}",
            "  paint2 = Solid rgba(0 0 0 1)",
            "  FillPath path3 paint2 NonZero",
            "PopLayer");
        Assert.AreEqual(expected, actual);
        AssertCodes(sink, "PS1411");
    }

    [TestMethod]
    public void Mask_ReferenceToAClipPath_IsIgnored()
    {
        string actual = Render(
            "<clipPath id=\"c\"><rect width=\"5\" height=\"5\"/></clipPath><rect width=\"50\" height=\"50\" mask=\"url(#c)\"/>");
        string expected = Lines(
            $"path1 = {SquarePath}",
            "paint1 = Solid rgba(0 0 0 1)",
            "FillPath path1 paint1 NonZero");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Mask_ExternalValue_IsIgnoredWithPS1410()
    {
        var sink = new CollectingDiagnosticsSink();
        string actual = Render("<rect width=\"50\" height=\"50\" style=\"mask:url(other.svg#m)\"/>", sink);
        Assert.DoesNotContain("PushLayer", actual);
        AssertCodes(sink, "PS1410");
    }

    [TestMethod]
    public void Mask_AndClipPath_ClipThenMask()
    {
        string actual = Render(
            "<clipPath id=\"c\"><rect width=\"20\" height=\"20\"/></clipPath>"
            + "<mask id=\"m\"><rect width=\"100\" height=\"100\" fill=\"white\"/></mask>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\" mask=\"url(#m)\"/>");
        string[] lines = actual.Split('\n');
        int clip = Array.FindIndex(lines, static line => line.TrimStart().StartsWith("PushClip", StringComparison.Ordinal));
        int layer = Array.FindIndex(lines, static line => line.TrimStart().StartsWith("PushLayer", StringComparison.Ordinal));
        Assert.IsGreaterThan(clip, layer, "the clip opens before the masked layer");
        Assert.IsGreaterThanOrEqualTo(0, clip);
    }

    // ---- limits (FR-IMG-703) ----

    [TestMethod]
    public void Mask_NestedDeeperThanTheLimit_IsDroppedWithPS1416()
    {
        // Each mask's content is masked by the next one: a chain of 40, deeper than the 16 sub-lists that nest.
        var body = new StringBuilder();
        for (int i = 0; i < 40; i++)
        {
            body.Append(CultureInfo.InvariantCulture, $"<mask id=\"m{i}\" mask=\"url(#m{i + 1})\"><rect width=\"100\" height=\"100\" fill=\"white\"/></mask>");
        }

        body.Append("<mask id=\"m40\"><rect width=\"100\" height=\"100\" fill=\"white\"/></mask>");
        body.Append("<rect width=\"50\" height=\"50\" mask=\"url(#m0)\"/>");
        var sink = new CollectingDiagnosticsSink();
        _ = Render(body.ToString(), sink);
        CollectionAssert.Contains(Codes(sink), "PS1416");
    }

    private sealed class StubTextSource : ISvgTextClipSource
    {
        public int RunRequests { get; private set; }

        public bool TryCreateGlyphRun(SvgElement text, SvgStyle style, in SvgLengthContext context, [NotNullWhen(true)] out GlyphRun? run)
        {
            RunRequests++;
            run = GlyphRun.Create(
                BoxFace.Instance,
                10f,
                [1u],
                GlyphPositions.FromAdvances([6f]),
                new PointF(10f, 20f),
                GlyphOrientation.Horizontal,
                0,
                null,
                "A",
                [new GlyphCluster(0, 1)]);
            return true;
        }

        public bool TryGetBounds(SvgElement text, SvgStyle style, in SvgLengthContext context, out RectangleF bounds)
        {
            bounds = new RectangleF(10f, 12f, 6f, 8f);
            return true;
        }
    }

    // A face whose glyphs are unit squares; the tests never read its outlines.
    private sealed class BoxFace : IFontFaceRef
    {
        private readonly FontProgram _program = FontProgram.Create(FontProgramFormat.TrueType, Encoding.UTF8.GetBytes("svg clip test face"));

        private BoxFace()
        {
            Identity = FontFaceIdentity.ForProgram("SvgClipMaskTests", FontFaceIdentity.RegularWeight, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, _program);
        }

        public static BoxFace Instance { get; } = new();

        public FontFaceIdentity Identity { get; }

        public int UnitsPerEm => 1000;

        public int GlyphCount => 16;

        public FontFaceMetrics Metrics { get; } = new FontFaceMetrics(0.8f, -0.2f, 0.1f, 0.5f, -0.5f, 0f);

        public FontProgram Program => _program;

        public Path GetOutline(uint glyphId)
        {
            return new PathBuilder()
                .MoveTo(new Vector2(0f, 0f))
                .LineTo(new Vector2(1f, 0f))
                .LineTo(new Vector2(1f, 1f))
                .LineTo(new Vector2(0f, 1f))
                .Close()
                .ToPath();
        }

        public float GetHorizontalAdvance(uint glyphId)
        {
            return 0.6f;
        }

        public float GetVerticalAdvance(uint glyphId)
        {
            return 1f;
        }
    }
}
