// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging.Svg;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>
/// Tests of SVG painting and of the render tree (T14.06.05): fill and stroke properties with their SVG 1.1 defaults, dash normalization,
/// opacity folded into the paint of single-paint shapes and layers otherwise, <c>mix-blend-mode</c> and <c>isolation</c> layers,
/// <c>paint-order</c>, <c>vector-effect: non-scaling-stroke</c> and groups that become layers only when they need one (FR-IMG-509,
/// FR-IMG-510, FR-IMG-524, FR-IMG-526, RR-IMG-010). The expected display lists are written by hand, in the canonical text of
/// docs/formats/psdl-text.md, from the rules of spec 14 section 6.9.6.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-509")]
[Requirement("FR-IMG-510")]
[Requirement("FR-IMG-524")]
[Requirement("FR-IMG-526")]
[Requirement("RR-IMG-010")]
public sealed class SvgPaintTests
{
    private const string Ns = "http://www.w3.org/2000/svg";

    // A 100 by 100 root that does not clip, so that the lists show only what the content emits.
    private const string Root = "width=\"100\" height=\"100\" overflow=\"visible\"";

    private const string Square = "M 10 10 L 30 10 L 30 30 L 10 30 Z";

    private static SvgDocument Load(string body, string rootAttributes)
    {
        string xml = $"<svg xmlns=\"{Ns}\" {rootAttributes}>{body}</svg>";
        return SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
    }

    // The commands of the rendered list, without the four header lines.
    private static string Render(string body, string rootAttributes = Root, SvgRenderOptions? options = null, CollectingDiagnosticsSink? sink = null)
    {
        return Render(body, out _, rootAttributes, options, sink);
    }

    private static string Render(string body, out SvgRenderTree tree, string rootAttributes = Root, SvgRenderOptions? options = null, CollectingDiagnosticsSink? sink = null)
    {
        SvgDocument document = Load(body, rootAttributes);
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        tree = new SvgRenderTree(document, options ?? new SvgRenderOptions(), new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()));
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

    private static void AssertSequence(string[] actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual);
    }

    private static SvgStyle StyleOf(string body, string id, out SvgLengthContext context)
    {
        SvgDocument document = Load(body, Root);
        var cascade = Cascade.Create(document, null, new CancellationCheckpoint(CancellationToken.None));
        SvgStyle style = cascade.GetStyle(document.GetElementById(id)!);
        context = SvgLengthContext.ForElement(style, 100.0, 100.0);
        return style;
    }

    // ---- fill and stroke defaults (FR-IMG-509, FR-IMG-510) ----

    [TestMethod]
    public void Shape_WithoutPaintProperties_IsFilledBlackAndNotStroked()
    {
        string actual = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/>");

        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "paint1 = Solid rgba(0 0 0 1)",
                "FillPath path1 paint1 NonZero"),
            actual);
    }

    [TestMethod]
    public void Stroke_WithDefaults_IsOneUnitWideWithButtCapsMiterJoinsAndMiterLimitFour()
    {
        string actual = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"none\" stroke=\"red\"/>");

        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "stroke1 = width 1 miterLimit 4",
                "paint1 = Solid rgba(1 0 0 1)",
                "StrokePath path1 stroke1 paint1"),
            actual);
    }

    [TestMethod]
    public void Stroke_EveryProperty_MapsToTheStrokeStyle()
    {
        // The odd dash list 5 2 1 repeats to 5 2 1 5 2 1 (spec 14 section 6.9.6).
        string actual = Render(
            "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"none\" stroke=\"blue\" stroke-width=\"3\" stroke-linecap=\"round\""
            + " stroke-linejoin=\"bevel\" stroke-miterlimit=\"2\" stroke-dasharray=\"5,2 1\" stroke-dashoffset=\"2\"/>");

        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "stroke1 = width 3 cap Round join Bevel miterLimit 2 dash 5 2 1 5 2 1 dashOffset 2",
                "paint1 = Solid rgba(0 0 1 1)",
                "StrokePath path1 stroke1 paint1"),
            actual);
    }

    [TestMethod]
    public void FillAndStroke_AreBothPaintedFillFirst()
    {
        string actual = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"lime\" stroke=\"red\" stroke-linecap=\"square\" stroke-linejoin=\"round\"/>");

        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "paint1 = Solid rgba(0 1 0 1)",
                "FillPath path1 paint1 NonZero",
                "stroke1 = width 1 cap Square join Round miterLimit 4",
                "paint2 = Solid rgba(1 0 0 1)",
                "StrokePath path1 stroke1 paint2"),
            actual);
    }

    [TestMethod]
    public void FillRule_EvenOdd_IsTheFillRuleOfTheCommand()
    {
        string actual = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill-rule=\"evenodd\"/>");

        StringAssert.Contains(actual, "FillPath path1 paint1 EvenOdd");
    }

    [TestMethod]
    public void FillAndStrokeOpacity_MultiplyTheAlphaOfTheColour()
    {
        string actual = Render(
            "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"rgba(0,0,255,0.5)\" fill-opacity=\"50%\" stroke=\"red\" stroke-opacity=\"0.75\"/>");

        StringAssert.Contains(actual, "paint1 = Solid rgba(0 0 1 0.25)");
        StringAssert.Contains(actual, "paint2 = Solid rgba(1 0 0 0.75)");
    }

    [TestMethod]
    public void Opacities_OutOfRange_AreClamped()
    {
        string actual = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"red\" fill-opacity=\"7\" stroke=\"blue\" stroke-opacity=\"-1\"/>");

        // A stroke opacity of 0 paints nothing; a fill opacity of 7 is 1.
        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "paint1 = Solid rgba(1 0 0 1)",
                "FillPath path1 paint1 NonZero"),
            actual);
    }

    [TestMethod]
    public void CurrentColor_TakesTheColorProperty()
    {
        string actual = Render("<g color=\"lime\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"currentColor\"/></g>");

        StringAssert.Contains(actual, "paint1 = Solid rgba(0 1 0 1)");
    }

    [TestMethod]
    public void Paint_TransparentOrNone_PaintsNothing()
    {
        string actual = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"transparent\"/><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"none\"/>");

        Assert.AreEqual(string.Empty, actual);
    }

    [TestMethod]
    public void StrokeWidth_Zero_PaintsNoStrokeAndPercentagesReferToTheDiagonal()
    {
        string zero = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"none\" stroke=\"red\" stroke-width=\"0\"/>");

        // 10% of sqrt((100^2 + 100^2) / 2) = 10.
        string percent = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"none\" stroke=\"red\" stroke-width=\"10%\"/>");

        Assert.AreEqual(string.Empty, zero);
        StringAssert.Contains(percent, "stroke1 = width 10 miterLimit 4");
    }

    [TestMethod]
    public void InvalidValues_AreIgnoredSoThatTheInheritedValueApplies()
    {
        // A negative stroke-width, a miter limit below 1 and a negative dash are invalid declarations: the group's values apply.
        string actual = Render(
            "<g stroke=\"red\" stroke-width=\"4\" stroke-miterlimit=\"3\" stroke-dasharray=\"4 2\">"
            + "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"none\" stroke-width=\"-2\" stroke-miterlimit=\"0.5\" stroke-dasharray=\"-1 2\"/></g>");

        StringAssert.Contains(actual, "stroke1 = width 4 miterLimit 3 dash 4 2");
    }

    // ---- dash normalization (spec 14 section 6.9.6) ----

    [TestMethod]
    [DataRow("none", new float[0])]
    [DataRow("0", new float[0])]
    [DataRow("0 0 0", new float[0])]
    [DataRow("-3 2", new float[0])]
    [DataRow("3 2,", new float[0])]
    [DataRow("1e31", new float[0])]
    [DataRow("4", new float[] { 4f, 4f })]
    [DataRow("4 2", new float[] { 4f, 2f })]
    [DataRow("1, 2 , 3", new float[] { 1f, 2f, 3f, 1f, 2f, 3f })]
    [DataRow("10%", new float[] { 10f, 10f })]
    [DataRow("1pt 0.5in", new float[] { 4f / 3f, 48f })]
    public void DashArray_IsNormalized(string value, float[] expected)
    {
        SvgStyle style = StyleOf($"<rect id=\"r\" stroke-dasharray=\"{value}\"/>", "r", out SvgLengthContext context);

        float[] actual = SvgPainter.GetDashArray(style, context);

        Assert.HasCount(expected.Length, actual);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], actual[i], 1e-5f, $"entry {i}");
        }
    }

    [TestMethod]
    public void DashArray_ZeroEntries_BecomeTinyPositiveLengths()
    {
        SvgStyle style = StyleOf("<rect id=\"r\" stroke-dasharray=\"0 10\"/>", "r", out SvgLengthContext context);

        float[] dashes = SvgPainter.GetDashArray(style, context);

        // A zero dash stays a dash (round caps draw dots); it is a millionth of the 10-unit pattern.
        Assert.HasCount(2, dashes);
        Assert.IsGreaterThan(0f, dashes[0]);
        Assert.AreEqual(1e-5f, dashes[0], 1e-9f);
        Assert.AreEqual(10f, dashes[1]);
        Assert.IsNotNull(SvgPainter.GetStrokeStyle(style, context));
    }

    [TestMethod]
    public void DashOffset_WithoutDashes_IsZero()
    {
        SvgStyle style = StyleOf("<rect id=\"r\" stroke-dashoffset=\"5\"/>", "r", out SvgLengthContext context);

        StrokeStyle stroke = SvgPainter.GetStrokeStyle(style, context)!;

        Assert.IsFalse(stroke.IsDashed);
        Assert.AreEqual(0f, stroke.DashOffset);
    }

    // ---- opacity: folding and layers (spec 14 section 6.9.6, FR-IMG-524) ----

    [TestMethod]
    public void Opacity_OnAShapeWithOnlyAFill_MultipliesTheFillAlpha()
    {
        string actual = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"blue\" fill-opacity=\"0.5\" opacity=\"0.5\"/>");

        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "paint1 = Solid rgba(0 0 1 0.25)",
                "FillPath path1 paint1 NonZero"),
            actual);
    }

    [TestMethod]
    public void Opacity_OnAShapeWithOnlyAStroke_MultipliesTheStrokeAlpha()
    {
        string actual = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"none\" stroke=\"red\" opacity=\"0.5\"/>");

        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "stroke1 = width 1 miterLimit 4",
                "paint1 = Solid rgba(1 0 0 0.5)",
                "StrokePath path1 stroke1 paint1"),
            actual);
    }

    [TestMethod]
    public void Opacity_OnAShapeWithFillAndStroke_CreatesALayer()
    {
        string actual = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"blue\" stroke=\"red\" opacity=\"0.5\"/>");

        Assert.AreEqual(
            Lines(
                "PushLayer opacity 0.5 isolated",
                "  path1 = " + Square,
                "  paint1 = Solid rgba(0 0 1 1)",
                "  FillPath path1 paint1 NonZero",
                "  stroke1 = width 1 miterLimit 4",
                "  paint2 = Solid rgba(1 0 0 1)",
                "  StrokePath path1 stroke1 paint2",
                "PopLayer"),
            actual);
    }

    [TestMethod]
    public void Opacity_Zero_DrawsNothing()
    {
        string actual = Render("<rect width=\"20\" height=\"20\" opacity=\"0\"/><g opacity=\"0\"><rect width=\"20\" height=\"20\"/></g>");

        Assert.AreEqual(string.Empty, actual);
    }

    [TestMethod]
    public void Opacity_OnAGroup_CreatesALayerEvenForOneChild()
    {
        string actual = Render("<g opacity=\"0.25\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/></g>");

        Assert.AreEqual(
            Lines(
                "PushLayer opacity 0.25 isolated",
                "  path1 = " + Square,
                "  paint1 = Solid rgba(0 0 0 1)",
                "  FillPath path1 paint1 NonZero",
                "PopLayer"),
            actual);
    }

    [TestMethod]
    public void Opacity_OnTheRoot_CreatesALayerAroundTheImage()
    {
        string actual = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/>", Root + " opacity=\"0.5\"");

        Assert.StartsWith("PushLayer opacity 0.5 isolated\n", actual);
        Assert.EndsWith("PopLayer\n", actual);
    }

    // ---- mix-blend-mode and isolation (FR-IMG-524) ----

    [TestMethod]
    [DataRow("multiply", "Multiply")]
    [DataRow("screen", "Screen")]
    [DataRow("overlay", "Overlay")]
    [DataRow("darken", "Darken")]
    [DataRow("lighten", "Lighten")]
    [DataRow("color-dodge", "ColorDodge")]
    [DataRow("color-burn", "ColorBurn")]
    [DataRow("hard-light", "HardLight")]
    [DataRow("soft-light", "SoftLight")]
    [DataRow("difference", "Difference")]
    [DataRow("exclusion", "Exclusion")]
    [DataRow("hue", "Hue")]
    [DataRow("saturation", "Saturation")]
    [DataRow("color", "Color")]
    [DataRow("luminosity", "Luminosity")]
    public void MixBlendMode_OnAShape_CreatesALayerWithTheBlendMode(string keyword, string blend)
    {
        string actual = Render($"<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" style=\"mix-blend-mode: {keyword}\"/>");

        Assert.AreEqual(
            Lines(
                $"PushLayer opacity 1 blend {blend} isolated",
                "  path1 = " + Square,
                "  paint1 = Solid rgba(0 0 0 1)",
                "  FillPath path1 paint1 NonZero",
                "PopLayer"),
            actual);
    }

    [TestMethod]
    public void MixBlendMode_WithOpacity_PutsBothOnTheLayerOfASinglePaintShape()
    {
        string actual = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"red\" opacity=\"0.5\" style=\"mix-blend-mode: screen\"/>");

        Assert.AreEqual(
            Lines(
                "PushLayer opacity 0.5 blend Screen isolated",
                "  path1 = " + Square,
                "  paint1 = Solid rgba(1 0 0 1)",
                "  FillPath path1 paint1 NonZero",
                "PopLayer"),
            actual);
    }

    [TestMethod]
    public void MixBlendModeAndIsolation_OnAGroup_CreateLayers()
    {
        string blended = Render("<g style=\"mix-blend-mode: multiply\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/></g>");
        string isolated = Render("<g style=\"isolation: isolate\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/></g>");

        Assert.StartsWith("PushLayer opacity 1 blend Multiply isolated\n", blended);
        Assert.AreEqual(
            Lines(
                "PushLayer opacity 1 isolated",
                "  path1 = " + Square,
                "  paint1 = Solid rgba(0 0 0 1)",
                "  FillPath path1 paint1 NonZero",
                "PopLayer"),
            isolated);
    }

    [TestMethod]
    public void MixBlendModeAndIsolation_AsAttributes_AreNotPresentationAttributes()
    {
        string actual = Render("<g mix-blend-mode=\"multiply\" isolation=\"isolate\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/></g>");

        Assert.DoesNotContain("PushLayer", actual);
    }

    [TestMethod]
    public void Isolation_OnAShape_CreatesNoLayer()
    {
        string actual = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" style=\"isolation: isolate\"/>");

        Assert.DoesNotContain("PushLayer", actual);
    }

    // ---- groups become layers only when needed (RR-IMG-010) ----

    [TestMethod]
    public void Group_WithoutCompositing_EmitsOnlyItsTransform()
    {
        string plain = Render("<g fill=\"red\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/></g>");
        string moved = Render("<g transform=\"translate(5 6)\" opacity=\"1\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/></g>");

        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "paint1 = Solid rgba(1 0 0 1)",
                "FillPath path1 paint1 NonZero"),
            plain);
        Assert.AreEqual(
            Lines(
                "PushTransform [1 0 0 1 5 6]",
                "  path1 = " + Square,
                "  paint1 = Solid rgba(0 0 0 1)",
                "  FillPath path1 paint1 NonZero",
                "PopTransform"),
            moved);
    }

    [TestMethod]
    public void Group_WithTransformAndOpacity_PushesTheTransformAndThenTheLayer()
    {
        string actual = Render("<g transform=\"scale(2)\" opacity=\"0.5\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/></g>");

        Assert.AreEqual(
            Lines(
                "PushTransform [2 0 0 2 0 0]",
                "  PushLayer opacity 0.5 isolated",
                "    path1 = " + Square,
                "    paint1 = Solid rgba(0 0 0 1)",
                "    FillPath path1 paint1 NonZero",
                "  PopLayer",
                "PopTransform"),
            actual);
    }

    [TestMethod]
    public void Group_Empty_EmitsNothing()
    {
        string actual = Render("<g opacity=\"0.5\" transform=\"translate(1 1)\"><title>t</title></g><g opacity=\"0.5\"/>");

        Assert.AreEqual(string.Empty, actual);
    }

    [TestMethod]
    public void Elements_AreEmittedInDocumentOrder()
    {
        string actual = Render(
            "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"red\"/>"
            + "<g><circle cx=\"50\" cy=\"50\" r=\"5\" fill=\"lime\"/><g><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"blue\"/></g></g>"
            + "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"yellow\"/>");

        string[] paints = [.. actual.Split('\n').Where(static line => line.Contains("= Solid", StringComparison.Ordinal))];
        AssertSequence(paints, "paint1 = Solid rgba(1 0 0 1)", "paint2 = Solid rgba(0 1 0 1)", "paint3 = Solid rgba(0 0 1 1)", "paint4 = Solid rgba(1 1 0 1)");
    }

    [TestMethod]
    public void Display_None_RemovesTheSubtree()
    {
        string actual = Render("<g display=\"none\"><rect width=\"20\" height=\"20\"/></g><rect width=\"20\" height=\"20\" style=\"display:none\"/>");

        Assert.AreEqual(string.Empty, actual);
    }

    [TestMethod]
    public void Visibility_Hidden_HidesTheShapeButAVisibleChildStillRenders()
    {
        string actual = Render(
            "<g visibility=\"hidden\"><rect width=\"20\" height=\"20\" fill=\"red\"/><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"blue\" visibility=\"visible\"/></g>"
            + "<rect width=\"20\" height=\"20\" visibility=\"collapse\"/>");

        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "paint1 = Solid rgba(0 0 1 1)",
                "FillPath path1 paint1 NonZero"),
            actual);
    }

    [TestMethod]
    public void Transform_InError_IsIgnoredWithPS1410AndSingularTransformsHideTheElement()
    {
        var sink = new CollectingDiagnosticsSink();

        string actual = Render(
            "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" transform=\"rotate(\"/><rect width=\"20\" height=\"20\" transform=\"scale(0)\"/>",
            sink: sink);

        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "paint1 = Solid rgba(0 0 0 1)",
                "FillPath path1 paint1 NonZero"),
            actual);
        AssertSequence(Codes(sink), "PS1410");
    }

    // ---- viewports, switch and use ----

    [TestMethod]
    public void Root_ClipsToItsViewportUnlessOverflowIsVisible()
    {
        string actual = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/>", "width=\"100\" height=\"50\" viewBox=\"0 0 50 25\"");

        Assert.AreEqual(
            Lines(
                "path1 = M 0 0 L 100 0 L 100 50 L 0 50 Z",
                "PushClip path1 NonZero antialias",
                "  PushTransform [2 0 0 2 0 0]",
                "    path2 = " + Square,
                "    paint1 = Solid rgba(0 0 0 1)",
                "    FillPath path2 paint1 NonZero",
                "  PopTransform",
                "PopClip"),
            actual);
    }

    [TestMethod]
    public void NestedSvg_ClipsAndMapsItsViewBox()
    {
        string actual = Render("<svg x=\"10\" y=\"10\" width=\"20\" height=\"20\" viewBox=\"0 0 10 10\" opacity=\"0.5\"><rect width=\"10\" height=\"10\"/></svg>");

        Assert.AreEqual(
            Lines(
                "PushLayer opacity 0.5 isolated",
                "  path1 = " + Square,
                "  PushClip path1 NonZero antialias",
                "    PushTransform [2 0 0 2 10 10]",
                "      path2 = M 0 0 L 10 0 L 10 10 L 0 10 Z",
                "      paint1 = Solid rgba(0 0 0 1)",
                "      FillPath path2 paint1 NonZero",
                "    PopTransform",
                "  PopClip",
                "PopLayer"),
            actual);
    }

    [TestMethod]
    public void Switch_RendersOnlyTheFirstChildThatPasses()
    {
        string actual = Render(
            "<switch><rect width=\"5\" height=\"5\" fill=\"red\" systemLanguage=\"xx\"/>"
            + "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"blue\"/><rect width=\"5\" height=\"5\" fill=\"lime\"/></switch>");

        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "paint1 = Solid rgba(0 0 1 1)",
                "FillPath path1 paint1 NonZero"),
            actual);
    }

    [TestMethod]
    public void Use_IsAGroupThatInheritsFromTheUseElement()
    {
        string actual = Render(
            "<defs><rect id=\"r\" width=\"20\" height=\"20\"/></defs>"
            + "<use href=\"#r\" x=\"10\" y=\"10\" fill=\"blue\" opacity=\"0.5\" transform=\"scale(2)\"/>");

        Assert.AreEqual(
            Lines(
                "PushTransform [2 0 0 2 0 0]",
                "  PushLayer opacity 0.5 isolated",
                "    PushTransform [1 0 0 1 10 10]",
                "      path1 = M 0 0 L 20 0 L 20 20 L 0 20 Z",
                "      paint1 = Solid rgba(0 0 1 1)",
                "      FillPath path1 paint1 NonZero",
                "    PopTransform",
                "  PopLayer",
                "PopTransform"),
            actual);
    }

    [TestMethod]
    public void Use_OfASymbol_ClipsToTheSymbolViewport()
    {
        string actual = Render(
            "<symbol id=\"s\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\"/></symbol>"
            + "<use href=\"#s\" x=\"10\" y=\"10\" width=\"20\" height=\"20\"/>");

        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "PushClip path1 NonZero antialias",
                "  PushTransform [2 0 0 2 10 10]",
                "    path2 = M 0 0 L 10 0 L 10 10 L 0 10 Z",
                "    paint1 = Solid rgba(0 0 0 1)",
                "    FillPath path2 paint1 NonZero",
                "  PopTransform",
                "PopClip"),
            actual);
    }

    [TestMethod]
    public void Use_ReachingMaxSvgUseExpansions_StopsTheInterpretationWithWhatItProduced()
    {
        var sink = new CollectingDiagnosticsSink();
        var options = new SvgRenderOptions { Limits = ImageLimits.Default with { MaxSvgUseExpansions = 1 } };

        string actual = Render(
            "<defs><rect id=\"r\" x=\"10\" y=\"10\" width=\"20\" height=\"20\"/></defs><use href=\"#r\"/><use href=\"#r\" fill=\"red\"/>"
            + "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"blue\"/>",
            out SvgRenderTree tree,
            options: options,
            sink: sink);

        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "paint1 = Solid rgba(0 0 0 1)",
                "FillPath path1 paint1 NonZero"),
            actual);
        Assert.IsTrue(tree.IsStopped);
        AssertSequence(Codes(sink), "PS1416");
    }

    [TestMethod]
    public void Depth_AboveMaxSvgDepth_DropsTheSubtreeWithPS1416()
    {
        var sink = new CollectingDiagnosticsSink();
        var options = new SvgRenderOptions { Limits = ImageLimits.Default with { MaxSvgDepth = 3 } };

        // The root is at depth 1, the outer g at 2, the rect beside the inner g at 3; the inner g's rect would be at 4.
        string actual = Render(
            "<g><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/><g><rect width=\"5\" height=\"5\" fill=\"red\"/></g></g>",
            options: options,
            sink: sink);

        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "paint1 = Solid rgba(0 0 0 1)",
                "FillPath path1 paint1 NonZero"),
            actual);
        AssertSequence(Codes(sink), "PS1416");
    }

    // ---- paint-order (FR-IMG-526) ----

    [TestMethod]
    [DataRow("normal", "fill stroke markers")]
    [DataRow("fill", "fill stroke markers")]
    [DataRow("stroke", "stroke fill markers")]
    [DataRow("markers", "markers fill stroke")]
    [DataRow("fill stroke markers", "fill stroke markers")]
    [DataRow("fill markers stroke", "fill markers stroke")]
    [DataRow("stroke fill markers", "stroke fill markers")]
    [DataRow("stroke markers fill", "stroke markers fill")]
    [DataRow("markers fill stroke", "markers fill stroke")]
    [DataRow("markers stroke fill", "markers stroke fill")]
    [DataRow("stroke markers", "stroke markers fill")]
    [DataRow("markers fill", "markers fill stroke")]
    [DataRow("fill fill", "fill stroke markers")]
    [DataRow("stroke bogus", "fill stroke markers")]
    public void PaintOrder_ReordersFillStrokeAndMarkers(string value, string expected)
    {
        var options = new SvgRenderOptions { Markers = new FakeMarkers() };

        string actual = Render($"<path d=\"{Square}\" fill=\"blue\" stroke=\"red\" paint-order=\"{value}\"/>", options: options);

        Assert.AreEqual(expected, string.Join(' ', Parts(actual)));
    }

    [TestMethod]
    public void PaintOrder_Parse_FillsTheOmittedPartsInTheDefaultOrder()
    {
        Assert.AreEqual(new SvgPaintOrder(SvgPaintPart.Stroke, SvgPaintPart.Fill, SvgPaintPart.Markers), SvgPaintOrder.Parse("stroke"));
        Assert.AreEqual(new SvgPaintOrder(SvgPaintPart.Markers, SvgPaintPart.Stroke, SvgPaintPart.Fill), SvgPaintOrder.Parse(" MARKERS  stroke "));
        Assert.AreEqual(SvgPaintOrder.Normal, SvgPaintOrder.Parse("normal"));
        Assert.AreEqual(SvgPaintOrder.Normal, SvgPaintOrder.Parse(string.Empty));
        Assert.AreEqual(SvgPaintOrder.Normal, SvgPaintOrder.Parse("fill stroke markers fill"));
    }

    [TestMethod]
    public void Markers_CountAsAPaintedPart_SoOpacityMakesALayer()
    {
        var options = new SvgRenderOptions { Markers = new FakeMarkers() };

        string actual = Render($"<path d=\"{Square}\" fill=\"blue\" opacity=\"0.5\"/>", options: options);

        Assert.StartsWith("PushLayer opacity 0.5 isolated\n", actual);
        Assert.AreEqual("fill markers", string.Join(' ', Parts(actual)));
    }

    private static IEnumerable<string> Parts(string text)
    {
        foreach (string line in text.Split('\n'))
        {
            string command = line.Trim();
            if (command.StartsWith("StrokePath", StringComparison.Ordinal))
            {
                yield return "stroke";
            }
            else if (command.StartsWith("FillPath", StringComparison.Ordinal))
            {
                // The fake markers fill with the even-odd rule, the shape with nonzero.
                yield return command.EndsWith("EvenOdd", StringComparison.Ordinal) ? "markers" : "fill";
            }
        }
    }

    // ---- vector-effect: non-scaling-stroke (FR-IMG-526) ----

    [TestMethod]
    public void NonScalingStroke_StrokesInTheViewportSpaceUnderTheInverseTransform()
    {
        string actual = Render(
            "<g transform=\"scale(4)\"><rect x=\"1\" y=\"1\" width=\"2\" height=\"2\" fill=\"blue\" stroke=\"red\" stroke-width=\"2\" vector-effect=\"non-scaling-stroke\"/></g>");

        Assert.AreEqual(
            Lines(
                "PushTransform [4 0 0 4 0 0]",
                "  path1 = M 1 1 L 3 1 L 3 3 L 1 3 Z",
                "  paint1 = Solid rgba(0 0 1 1)",
                "  FillPath path1 paint1 NonZero",
                "  PushTransform [0.25 0 0 0.25 0 0]",
                "    path2 = M 4 4 L 12 4 L 12 12 L 4 12 Z",
                "    stroke1 = width 2 miterLimit 4",
                "    paint2 = Solid rgba(1 0 0 1)",
                "    StrokePath path2 stroke1 paint2",
                "  PopTransform",
                "PopTransform"),
            actual);
    }

    [TestMethod]
    public void NonScalingStroke_IncludesTheViewBoxTransformOfTheNearestViewport()
    {
        // The root maps its viewBox by 2; the shape's own transform translates by 5: the viewport space is the image's pixel space.
        string actual = Render(
            "<rect x=\"1\" y=\"1\" width=\"2\" height=\"2\" fill=\"none\" stroke=\"red\" transform=\"translate(5 0)\" vector-effect=\"non-scaling-stroke\"/>",
            "width=\"100\" height=\"100\" viewBox=\"0 0 50 50\" overflow=\"visible\"");

        Assert.AreEqual(
            Lines(
                "PushTransform [2 0 0 2 0 0]",
                "  PushTransform [1 0 0 1 5 0]",
                "    PushTransform [0.5 0 0 0.5 -5 0]",
                "      path1 = M 12 2 L 16 2 L 16 6 L 12 6 Z",
                "      stroke1 = width 1 miterLimit 4",
                "      paint1 = Solid rgba(1 0 0 1)",
                "      StrokePath path1 stroke1 paint1",
                "    PopTransform",
                "  PopTransform",
                "PopTransform"),
            actual);
    }

    [TestMethod]
    public void NonScalingStroke_WithoutTransforms_IsAnOrdinaryStroke()
    {
        string scaling = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"none\" stroke=\"red\"/>");
        string nonScaling = Render("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"none\" stroke=\"red\" vector-effect=\"non-scaling-stroke\"/>");

        Assert.AreEqual(scaling, nonScaling);
    }

    // ---- paint references (FR-IMG-510) ----

    [TestMethod]
    public void Reference_ToAPaintServerWithoutASource_UsesTheFallbackAndReportsPS1410()
    {
        var sink = new CollectingDiagnosticsSink();

        string actual = Render(
            "<linearGradient id=\"g\"/><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#g) red\"/><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#g)\"/>",
            sink: sink);

        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "paint1 = Solid rgba(1 0 0 1)",
                "FillPath path1 paint1 NonZero"),
            actual);
        AssertSequence(Codes(sink), "PS1410");
    }

    [TestMethod]
    public void Reference_ToNothingOrToANonPaintServer_UsesTheFallbackOrNone()
    {
        string actual = Render(
            "<rect id=\"notAServer\" width=\"1\" height=\"1\" fill=\"none\"/>"
            + "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#missing)\"/>"
            + "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#missing) none\"/>"
            + "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#notAServer) blue\"/>");

        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "paint1 = Solid rgba(0 0 1 1)",
                "FillPath path1 paint1 NonZero"),
            actual);
    }

    [TestMethod]
    public void Reference_ToAPaintServer_AsksTheSourceWithTheFoldedOpacity()
    {
        var servers = new FakeServers();
        var options = new SvgRenderOptions { PaintServers = servers };

        string actual = Render(
            "<radialGradient id=\"g\"/><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"url(#g) red\" fill-opacity=\"0.5\" opacity=\"0.5\"/>",
            options: options);

        // The folding asks again with the element opacity: 0.5 x 0.5.
        Assert.AreEqual(
            Lines(
                "path1 = " + Square,
                "paint1 = Solid rgba(1 1 0 0.25)",
                "FillPath path1 paint1 NonZero"),
            actual);
        SvgPaintServerRequest last = servers.Requests[^1];
        Assert.AreEqual("radialGradient", last.Server.Name);
        Assert.AreEqual(SvgPaintPart.Fill, last.Part);
        Assert.AreEqual(0.25f, last.Opacity);
        Assert.IsTrue(last.SpaceTransform.IsIdentity);
        Assert.AreEqual(new RectangleF(10f, 10f, 20f, 20f), last.Geometry.Bounds);
    }

    [TestMethod]
    public void Reference_ForANonScalingStroke_CarriesTheTransformToTheViewportSpace()
    {
        var servers = new FakeServers();
        var options = new SvgRenderOptions { PaintServers = servers };

        _ = Render(
            "<pattern id=\"p\"/><g transform=\"scale(3)\"><rect width=\"2\" height=\"2\" fill=\"none\" stroke=\"url(#p)\" vector-effect=\"non-scaling-stroke\"/></g>",
            options: options);

        SvgPaintServerRequest request = servers.Requests.Single();
        Assert.AreEqual(SvgPaintPart.Stroke, request.Part);
        Assert.AreEqual(Matrix3x2.CreateScale(3f), request.SpaceTransform);
    }

    [TestMethod]
    public void Rendering_IsDeterministic()
    {
        const string Body = "<g opacity=\"0.5\" transform=\"rotate(30)\"><circle cx=\"20\" cy=\"20\" r=\"10\" fill=\"red\" stroke=\"blue\" stroke-dasharray=\"3 1\"/></g>";

        Assert.AreEqual(Render(Body), Render(Body));
    }

    [TestMethod]
    public void Render_Twice_Throws()
    {
        SvgDocument document = Load("<rect width=\"1\" height=\"1\"/>", Root);
        var tree = new SvgRenderTree(document, new SvgRenderOptions(), new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        tree.Render(new DisplayListBuilder(new SizeF(10f, 10f)));

        Assert.ThrowsExactly<InvalidOperationException>(() => tree.Render(new DisplayListBuilder(new SizeF(10f, 10f))));
    }

    // Markers drawn as an even-odd fill of the geometry, so that the tests can tell them from the fill.
    private sealed class FakeMarkers : ISvgMarkerSource
    {
        public bool HasMarkers(SvgElement element, SvgStyle style, ISvgPaintServerHost? host)
        {
            return element.Name == "path";
        }

        public void DrawMarkers(DisplayListBuilder builder, SvgElement element, SvgStyle style, Path geometry, in SvgLengthContext context, ISvgPaintServerHost? host)
        {
            builder.FillPath(builder.AddPath(geometry), builder.AddPaint(new SolidPaint(new ColorF(0f, 1f, 0f, 1f))), FillRule.EvenOdd);
        }
    }

    // Paint servers that paint yellow with the requested opacity.
    private sealed class FakeServers : ISvgPaintServerSource
    {
        public List<SvgPaintServerRequest> Requests { get; } = [];

        public bool TryCreatePaint(in SvgPaintServerRequest request, out Paint? paint)
        {
            Requests.Add(request);
            paint = new SolidPaint(new ColorF(1f, 1f, 0f, request.Opacity));
            return true;
        }
    }
}
