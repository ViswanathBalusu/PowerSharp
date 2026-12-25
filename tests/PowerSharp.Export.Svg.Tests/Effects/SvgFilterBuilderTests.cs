// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Export.Svg.Effects;
using PowerSharp.Export.Svg.Tests.Images;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Effects;

[TestClass]
public sealed class SvgFilterBuilderTests
{
    private const float Right = 0f;

    // The alpha with every drawn pixel at 1.
    private const string Solid = "<feComponentTransfer result=\"r1\" in=\"SourceAlpha\"><feFuncA type=\"linear\" slope=\"255\" /></feComponentTransfer>";

    private static readonly ColorF s_half = new(0f, 0f, 0f, 0.5f);
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);

    [TestMethod]
    [Requirement("FR-SVG-044")]
    [Requirement("FR-SVG-046")]
    public void AnOuterShadow_IsTheBlurredAndMovedAlpha_BeneathTheContent()
    {
        // Radius 4 is a deviation of 2; the region grows by the distance and three deviations: 3 + 6.
        Assert.AreEqual(
            Filter(1, 1, 28, 38)
            + "<feGaussianBlur result=\"r1\" in=\"SourceAlpha\" stdDeviation=\"2\" /><feOffset result=\"r2\" in=\"r1\" dx=\"3\" dy=\"0\" />"
            + "<feFlood result=\"r3\" flood-color=\"#000000\" flood-opacity=\"0.5\" /><feComposite result=\"r4\" in=\"r3\" in2=\"r2\" operator=\"in\" />"
            + "<feMerge result=\"r5\"><feMergeNode in=\"r4\" /><feMergeNode in=\"SourceGraphic\" /></feMerge></filter>",
            Emit(new OuterShadowEffect(s_half, 4f, 3f, Right)));
    }

    [TestMethod]
    [Requirement("FR-SVG-044")]
    public void AnInnerShadow_IsTheInvertedAlpha_InsideTheContent()
    {
        Assert.AreEqual(
            Filter(1, 1, 28, 38)
            + "<feComponentTransfer result=\"r1\" in=\"SourceAlpha\"><feFuncA type=\"linear\" slope=\"-1\" intercept=\"1\" /></feComponentTransfer>"
            + "<feOffset result=\"r2\" in=\"r1\" dx=\"3\" dy=\"0\" /><feGaussianBlur result=\"r3\" in=\"r2\" stdDeviation=\"2\" />"
            + "<feFlood result=\"r4\" flood-color=\"#000000\" flood-opacity=\"0.5\" /><feComposite result=\"r5\" in=\"r4\" in2=\"r3\" operator=\"in\" />"
            + "<feComposite result=\"r6\" in=\"r5\" in2=\"SourceGraphic\" operator=\"atop\" /></filter>",
            Emit(new InnerShadowEffect(s_half, 4f, 3f, Right)));
    }

    [TestMethod]
    [Requirement("FR-SVG-044")]
    public void ABlur_IsAGaussian_OfHalfItsRadius()
    {
        Assert.AreEqual(Filter(4, 4, 22, 32) + "<feGaussianBlur result=\"r1\" in=\"SourceGraphic\" stdDeviation=\"2\" /></filter>", Emit(new BlurEffect(4f, growBounds: true)));
    }

    [TestMethod]
    [Requirement("FR-SVG-044")]
    public void AGlow_IsTheDilatedAlpha_BlurredBeneathTheContent()
    {
        string svg = Emit(new GlowEffect(s_red, 8f));

        // The reach is 0.96 times the radius; the dilation is 0.46 of the radius and the deviation a sixth.
        Assert.StartsWith(Filter(2.32, 2.32, 25.36, 35.36) + Solid + "<feMorphology result=\"r2\" in=\"r1\" operator=\"dilate\" radius=\"3.68 0.7323\" />", svg);
        Assert.Contains("<feGaussianBlur result=\"r7\" in=\"r6\" stdDeviation=\"1.3333\" /><feFlood result=\"r8\" flood-color=\"#ff0000\" />", svg);
        Assert.EndsWith("<feMerge result=\"r10\"><feMergeNode in=\"r9\" /><feMergeNode in=\"SourceGraphic\" /></feMerge></filter>", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-044")]
    public void ASoftEdge_IsTheContent_InItsErodedAndBlurredAlpha()
    {
        string svg = Emit(new SoftEdgeEffect(6f));

        Assert.StartsWith(Filter(-1.31, -1.31, 32.62, 42.62) + Solid + "<feMorphology result=\"r2\" in=\"r1\" operator=\"erode\" radius=\"5.31 1.0567\" />", svg);
        Assert.EndsWith("<feGaussianBlur result=\"r9\" in=\"r8\" stdDeviation=\"2\" /><feComposite result=\"r10\" in=\"SourceGraphic\" in2=\"r9\" operator=\"in\" /></filter>", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-044")]
    public void AFillOverlay_BlendsTheColorWithTheContent()
    {
        var scene = new SvgPictureScene();
        PaintId paint = scene.Builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 0.25f)));

        string svg = Emit(scene, Matrix3x2.Identity, new FillOverlayEffect(paint, BlendMode.Multiply));

        Assert.AreEqual(
            Filter(10, 10, 10, 20)
            + "<feFlood result=\"r1\" flood-color=\"#ff0000\" /><feBlend result=\"r2\" in=\"r1\" in2=\"SourceGraphic\" mode=\"multiply\" />"
            + "<feComposite result=\"r3\" in=\"r2\" in2=\"SourceGraphic\" operator=\"in\" />"
            + "<feComposite result=\"r4\" in=\"r3\" in2=\"SourceGraphic\" operator=\"arithmetic\" k2=\"0.25\" k3=\"0.75\" /></filter>",
            svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-044")]
    public void Lengths_AreMeasuredOnThePage()
    {
        // The space of the layer is turned by 90 degrees and doubled: a shadow of 8 points to the right of the page goes 4 units up in it.
        Matrix3x2 transform = new(0f, 2f, -2f, 0f, 100f, 0f);
        string svg = Emit(new SvgPictureScene(), transform, new OuterShadowEffect(s_half, 8f, 8f, Right));

        Assert.Contains("stdDeviation=\"2\"", svg);
        Assert.Contains("dx=\"0\" dy=\"-4\"", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-044")]
    public void TheFilter_IsOnTheGroupOfTheLayer_WithItsOpacity()
    {
        var scene = new SvgPictureScene();
        Layer(scene, 0.5f, new BlurEffect(4f, growBounds: true));

        Assert.EndsWith("<g opacity=\"0.5\" filter=\"url(#fl1)\"><rect x=\"10\" y=\"10\" width=\"10\" height=\"20\" fill=\"#ff0000\" /></g>", scene.Emit());
    }

    [TestMethod]
    [Requirement("FR-SVG-044")]
    public void WhatAFilterCannotDraw_IsAnIsland()
    {
        Effect[] effects =
        [
            new OuterShadowEffect(s_half, 4f, 3f, Right, scaleX: 1.1f),
            new ReflectionEffect(0f, 1f, 0f, 0f, 1f, 0f, 1.5f, 1.5f),
            new BlurEffect(4f, growBounds: false),
        ];
        foreach (Effect effect in effects)
        {
            var scene = new SvgPictureScene();
            Layer(scene, 1f, effect);
            Assert.DoesNotContain("<filter", scene.Emit());
            Assert.AreEqual(1, scene.Islands!.Count, effect.Kind.ToString());
        }

        // A skewed space.
        var skewed = new SvgPictureScene();
        skewed.Builder.PushTransform(new Matrix3x2(1f, 0f, 0.5f, 1f, 0f, 0f));
        Layer(skewed, 1f, new GlowEffect(s_red, 4f));
        skewed.Builder.PopTransform();
        _ = skewed.Emit();
        Assert.AreEqual(1, skewed.Islands!.Count);
    }

    [TestMethod]
    [Requirement("FR-SVG-045")]
    public void ABlendModeThatSvg11Lacks_IsAnIsland_AndAFilterUnderSvg2()
    {
        foreach ((SvgProfile profile, int islands) in new[] { (SvgProfile.Svg11, 1), (SvgProfile.Svg2, 0) })
        {
            var scene = new SvgPictureScene { Profile = profile };
            Layer(scene, 1f, new FillOverlayEffect(scene.Builder.AddPaint(new SolidPaint(s_red)), BlendMode.HardLight));
            _ = scene.Emit();
            Assert.AreEqual(islands, scene.Islands!.Count);
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-045")]
    public void InDropMode_TheEffectsAreReported_OncePerKind()
    {
        var sink = new CollectingDiagnosticsSink();
        var scene = new SvgPictureScene { Effects = SvgEffectsMode.Drop, Reporter = new DiagnosticsReporter(sink) };
        Layer(scene, 1f, new GlowEffect(s_red, 4f), new SoftEdgeEffect(2f));
        Layer(scene, 1f, new GlowEffect(s_red, 5f));

        string svg = scene.Emit();
        _ = scene.Reporter.Complete();

        Assert.DoesNotContain("filter", svg);
        Assert.AreEqual(0, scene.Islands!.Count);
        Assert.AreEqual("PS2904,PS2904", string.Join(',', sink.Diagnostics.Select(static d => d.Code.Value)));
    }

    private static string Filter(double x, double y, double width, double height)
    {
        return FormattableString.Invariant(
            $"<filter id=\"fl1\" filterUnits=\"userSpaceOnUse\" primitiveUnits=\"userSpaceOnUse\" x=\"{x}\" y=\"{y}\" width=\"{width}\" height=\"{height}\" color-interpolation-filters=\"sRGB\">");
    }

    private static void Layer(SvgPictureScene scene, float opacity, params Effect[] effects)
    {
        scene.Builder.PushLayer(new LayerParams(opacity, effects: EffectStack.Create(effects)));
        SvgPictureScene.Fill(scene.Builder, 10f, 10f, 10f, 20f, s_red);
        scene.Builder.PopLayer();
    }

    private static string Emit(Effect effect)
    {
        return Emit(new SvgPictureScene(), Matrix3x2.Identity, effect);
    }

    // The filter of a stack over content from (10, 10) to (20, 30).
    private static string Emit(SvgPictureScene scene, Matrix3x2 toPage, Effect effect)
    {
        PowerSharp.Graphics.DisplayList page = scene.Builder.Build();
        var definitions = new Svg.Writer.SvgDefinitions();
        string? id = SvgFilterBuilder.Define(definitions, 3, EffectStack.Create(effect), new RectangleF(10f, 10f, 10f, 20f), toPage, paint => page.Resources[paint]);
        Assert.AreEqual("fl1", id);
        using var text = new StringWriter();
        using (var output = new Svg.Writer.SvgXmlWriter(text, writeDeclaration: false))
        {
            definitions.WriteTo(output.StartElement("svg"));
            _ = output.EndElement();
            output.Finish();
        }

        return text.ToString()["<svg><defs>".Length..^"</defs></svg>".Length];
    }
}
