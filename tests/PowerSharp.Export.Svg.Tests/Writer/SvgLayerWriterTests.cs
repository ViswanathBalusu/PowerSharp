// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests.Writer;

/// <summary>
/// Tests of the layers (T29.05.01, FR-SVG-040, FR-SVG-041, SR-SVG-003, SR-SVG-013): <c>opacity</c> on the group of a layer, <c>mix-blend-mode</c> and <c>isolation</c> under Svg2, the layers that
/// write no group, and the constructs that name the story that writes them under Svg11. The expected markup is written out from the spec and from the XML serialization of an empty element
/// (<c>&lt;name /&gt;</c>); the CSS keywords of the 16 blend modes are listed by hand from W3C Compositing and Blending Level 1, not read back from the enum.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgLayerWriterTests
{
    private const string Red = "<rect x=\"10\" y=\"10\" width=\"30\" height=\"20\" fill=\"#ff0000\" />";

    private static readonly SizeF s_page = new(200f, 100f);

    private static readonly ColorF s_redColor = new(1f, 0f, 0f, 1f);

    // The mode and the keyword that W3C Compositing and Blending Level 1 gives it, section 10.
    private static readonly (BlendMode Mode, string Keyword)[] s_blendKeywords =
    [
        (BlendMode.Normal, "normal"),
        (BlendMode.Multiply, "multiply"),
        (BlendMode.Screen, "screen"),
        (BlendMode.Overlay, "overlay"),
        (BlendMode.Darken, "darken"),
        (BlendMode.Lighten, "lighten"),
        (BlendMode.ColorDodge, "color-dodge"),
        (BlendMode.ColorBurn, "color-burn"),
        (BlendMode.HardLight, "hard-light"),
        (BlendMode.SoftLight, "soft-light"),
        (BlendMode.Difference, "difference"),
        (BlendMode.Exclusion, "exclusion"),
        (BlendMode.Hue, "hue"),
        (BlendMode.Saturation, "saturation"),
        (BlendMode.Color, "color"),
        (BlendMode.Luminosity, "luminosity"),
    ];

    private static Path Rect(float x, float y, float width, float height)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(x, y))
            .LineTo(new Vector2(x + width, y))
            .LineTo(new Vector2(x + width, y + height))
            .LineTo(new Vector2(x, y + height))
            .Close()
            .ToPath();
    }

    // Fills the rectangle (10, 10, 30, 20) with red.
    private static void FillRed(DisplayListBuilder builder)
    {
        builder.FillPath(builder.AddPath(Rect(10f, 10f, 30f, 20f)), builder.AddPaint(new SolidPaint(s_redColor)));
    }

    // A layer around the red rectangle.
    private static DisplayListBuilder Layer(LayerParams layer, Action<DisplayListBuilder>? inner = null)
    {
        var builder = new DisplayListBuilder(s_page);
        builder.PushLayer(layer);
        (inner ?? FillRed).Invoke(builder);
        builder.PopLayer();
        return builder;
    }

    private static string Emit(DisplayListBuilder builder, SvgProfile profile = SvgProfile.Svg2, SvgSharedContent? shared = null, SvgDefinitions? definitions = null)
    {
        DisplayList page = builder.Build();
        definitions ??= new SvgDefinitions();
        var body = new SvgPageBuffer();
        new SvgPageEmitter(body, definitions, accessibility: false, profile: profile, sharedContent: shared).EmitPage(page);
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("svg", "http://www.w3.org/2000/svg").Attribute("xmlns:xlink", "http://www.w3.org/1999/xlink");
            definitions.WriteTo(writer);
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        string svg = text.ToString();
        const string Open = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\">";
        if (svg == Open[..^1] + " />")
        {
            return string.Empty;
        }

        Assert.StartsWith(Open, svg);
        Assert.EndsWith("</svg>", svg);
        return svg[Open.Length..^"</svg>".Length];
    }

    // ------------------------------------------------------------------ opacity (FR-SVG-040)

    [TestMethod]
    [Requirement("FR-SVG-040")]
    [Requirement("SR-SVG-003")]
    public void LayerOpacity_IsWrittenOnTheGroupOfTheLayer()
    {
        Assert.AreEqual("<g opacity=\"0.5\">" + Red + "</g>", Emit(Layer(new LayerParams(0.5f))));
    }

    [TestMethod]
    [Requirement("FR-SVG-040")]
    [DataRow(0.25f, "0.25")]
    [DataRow(0.12345f, "0.123")]
    [DataRow(0.0996f, "0.1")]
    [DataRow(0.9994f, "0.999")]
    [DataRow(0.001f, "0.001")]
    public void LayerOpacity_HasAtMostThreeFractionalDigits(float opacity, string expected)
    {
        Assert.AreEqual("<g opacity=\"" + expected + "\">" + Red + "</g>", Emit(Layer(new LayerParams(opacity))));
    }

    [TestMethod]
    [Requirement("FR-SVG-040")]
    public void LayerOpacity_ThatIsWrittenAsOne_NeedsNoGroup()
    {
        // 0.9996 rounds to 1 at three digits, as the alpha of a color does.
        Assert.AreEqual(Red, Emit(Layer(new LayerParams(0.9996f))));
    }

    [TestMethod]
    [Requirement("FR-SVG-040")]
    public void LayerOpacity_ThatIsWrittenAsZero_DrawsNothing_AndItsContentIsNotWritten()
    {
        // 0.0004 rounds to 0 at three digits. The content after the layer is written as usual.
        var builder = new DisplayListBuilder(s_page);
        builder.PushLayer(new LayerParams(0.0004f));
        FillRed(builder);
        builder.PopLayer();
        builder.FillPath(builder.AddPath(Rect(0f, 0f, 5f, 5f)), builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 1f, 1f))));

        Assert.AreEqual("<rect x=\"0\" y=\"0\" width=\"5\" height=\"5\" fill=\"#0000ff\" />", Emit(builder));
    }

    [TestMethod]
    [Requirement("SR-SVG-003")]
    public void APlainLayer_WritesNoGroup()
    {
        Assert.AreEqual(Red, Emit(Layer(LayerParams.Default)));
        Assert.AreEqual(Red, Emit(Layer(LayerParams.Default), SvgProfile.Svg11));
    }

    [TestMethod]
    [Requirement("SR-SVG-003")]
    public void ALayerThatPaintsNothing_WritesNoGroup()
    {
        string svg = Emit(Layer(new LayerParams(0.5f, BlendMode.Multiply, isolated: true), static _ => { }));

        Assert.AreEqual(string.Empty, svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-040")]
    public void NestedLayers_AreNestedGroups()
    {
        var builder = new DisplayListBuilder(s_page);
        builder.PushLayer(new LayerParams(0.5f));
        builder.PushLayer(new LayerParams(0.4f));
        FillRed(builder);
        builder.PopLayer();
        builder.PopLayer();

        Assert.AreEqual("<g opacity=\"0.5\"><g opacity=\"0.4\">" + Red + "</g></g>", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-040")]
    public void ALayer_ClosesBeforeTheContentThatFollows()
    {
        var builder = new DisplayListBuilder(s_page);
        builder.PushLayer(new LayerParams(0.5f));
        FillRed(builder);
        builder.PopLayer();
        FillRed(builder);

        Assert.AreEqual("<g opacity=\"0.5\">" + Red + "</g>" + Red, Emit(builder));
    }

    // ------------------------------------------------------------------ blend modes and isolation (FR-SVG-041, SR-SVG-013)

    [TestMethod]
    [Requirement("FR-SVG-041")]
    [Requirement("SR-SVG-013")]
    public void UnderSvg2_ABlendMode_IsAMixBlendModeStyle()
    {
        foreach ((BlendMode mode, string keyword) in s_blendKeywords.Where(static pair => pair.Mode != BlendMode.Normal))
        {
            string svg = Emit(Layer(new LayerParams(1f, mode)));

            Assert.AreEqual("<g style=\"mix-blend-mode:" + keyword + "\">" + Red + "</g>", svg, keyword);
        }
    }

    [TestMethod]
    [Requirement("SR-SVG-013")]
    public void BlendKeyword_IsTheCssKeywordOfEveryMode()
    {
        Assert.AreEqual(16, s_blendKeywords.Length);
        foreach ((BlendMode mode, string keyword) in s_blendKeywords)
        {
            Assert.AreEqual(keyword, SvgLayerWriter.BlendKeyword(mode));
        }

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => SvgLayerWriter.BlendKeyword((BlendMode)16));
    }

    [TestMethod]
    [Requirement("FR-SVG-041")]
    [Requirement("SR-SVG-003")]
    public void UnderSvg2_OpacityComesFirst_ThenTheBlendMode_ThenIsolation()
    {
        string svg = Emit(Layer(new LayerParams(0.5f, BlendMode.Screen, isolated: true)));

        Assert.AreEqual("<g opacity=\"0.5\" style=\"mix-blend-mode:screen; isolation:isolate\">" + Red + "</g>", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-041")]
    public void UnderSvg2_AnIsolatedLayerWithOpacity_GetsIsolationAlone()
    {
        string svg = Emit(Layer(new LayerParams(0.5f, isolated: true)));

        Assert.AreEqual("<g opacity=\"0.5\" style=\"isolation:isolate\">" + Red + "</g>", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-041")]
    public void UnderSvg2_ABlendedLayer_IsNotIsolated_UnlessTheLayerIs()
    {
        // The layer is not isolated: only the blend mode is written, and no isolation.
        string svg = Emit(Layer(new LayerParams(1f, BlendMode.Darken, isolated: false)));

        Assert.AreEqual("<g style=\"mix-blend-mode:darken\">" + Red + "</g>", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-041")]
    public void UnderSvg2_AnIsolatedLayerWithABlendInside_KeepsItsGroup()
    {
        // Opacity 1 and Normal, so the group exists only for the isolation, which the blend inside depends on.
        string svg = Emit(Layer(new LayerParams(1f, isolated: true), static builder =>
        {
            builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
            FillRed(builder);
            builder.PopLayer();
        }));

        Assert.AreEqual("<g style=\"isolation:isolate\"><g style=\"mix-blend-mode:multiply\">" + Red + "</g></g>", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-041")]
    public void UnderSvg2_AnIsolatedLayerWithABlendInASubList_KeepsItsGroup()
    {
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder logo = builder.BeginSubList();
        logo.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRed(builder: logo);
        logo.PopLayer();
        SubListId id = logo.EndSubList();
        builder.PushLayer(new LayerParams(1f, isolated: true));
        builder.DrawList(id);
        builder.PopLayer();

        Assert.AreEqual("<g style=\"isolation:isolate\"><g style=\"mix-blend-mode:multiply\">" + Red + "</g></g>", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-041")]
    public void UnderSvg2_AnIsolatedLayerWithoutABlendInside_NeedsNoGroup()
    {
        // Isolation changes nothing when nothing inside reads the backdrop.
        Assert.AreEqual(Red, Emit(Layer(new LayerParams(1f, isolated: true))));
    }

    [TestMethod]
    [Requirement("FR-SVG-041")]
    public void UnderSvg2_AnIsolatedLayer_WhoseSubListIsPlain_NeedsNoGroup()
    {
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder logo = builder.BeginSubList();
        FillRed(logo);
        SubListId id = logo.EndSubList();
        builder.PushLayer(new LayerParams(1f, isolated: true));
        builder.DrawList(id);
        builder.PopLayer();

        Assert.AreEqual(Red, Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-041")]
    [Requirement("SR-SVG-013")]
    public void ASixteenModeGrid_WritesEachModeInItsCell_UnderSvg2()
    {
        // One cell per mode, in a row of translations of 20 points: the layers follow the cells in order.
        var builder = new DisplayListBuilder(s_page);
        for (int cell = 0; cell < s_blendKeywords.Length; cell++)
        {
            builder.PushTransform(Matrix3x2.CreateTranslation(cell * 20f, 0f));
            builder.PushLayer(new LayerParams(0.8f, s_blendKeywords[cell].Mode, isolated: false));
            FillRed(builder);
            builder.PopLayer();
            builder.PopTransform();
        }

        string svg = Emit(builder);

        var expected = new System.Text.StringBuilder();
        for (int cell = 0; cell < s_blendKeywords.Length; cell++)
        {
            string style = s_blendKeywords[cell].Mode == BlendMode.Normal ? string.Empty : " style=\"mix-blend-mode:" + s_blendKeywords[cell].Keyword + "\"";
            string matrix = cell == 0 ? string.Empty : "<g transform=\"matrix(1 0 0 1 " + (cell * 20).ToString(System.Globalization.CultureInfo.InvariantCulture) + " 0)\">";
            _ = expected.Append(matrix).Append("<g opacity=\"0.8\"").Append(style).Append('>').Append(Red).Append("</g>").Append(cell == 0 ? string.Empty : "</g>");
        }

        Assert.AreEqual(expected.ToString(), svg);
    }

    // ------------------------------------------------------------------ Svg11 (FR-SVG-041)

    [TestMethod]
    [Requirement("FR-SVG-041")]
    public void UnderSvg11_ABlendModeThatNothingIsolates_IsAnIslandForEveryMode()
    {
        foreach ((BlendMode mode, string _) in s_blendKeywords.Where(static pair => pair.Mode != BlendMode.Normal))
        {
            NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(Layer(new LayerParams(1f, mode)), SvgProfile.Svg11));

            // This emitter has no writer of islands, which is what the layer asks for.
            Assert.Contains("a raster island writer", exception.Message, mode.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-041")]
    public void UnderSvg11_ABlendedLayerThatPaintsNothing_IsNotAnIsland()
    {
        Assert.AreEqual(string.Empty, Emit(Layer(new LayerParams(1f, BlendMode.Multiply), static _ => { }), SvgProfile.Svg11));
    }

    [TestMethod]
    [Requirement("FR-SVG-040")]
    [Requirement("FR-SVG-041")]
    public void UnderSvg11_OpacityIsTheOnlyAttribute_EvenOnAnIsolatedLayer()
    {
        // SVG 1.1 has neither mix-blend-mode nor isolation; a group with opacity below 1 is isolated by the opacity itself.
        Assert.AreEqual("<g opacity=\"0.5\">" + Red + "</g>", Emit(Layer(new LayerParams(0.5f, isolated: true)), SvgProfile.Svg11));
    }

    [TestMethod]
    [Requirement("FR-SVG-041")]
    public void UnderSvg11_AnIsolatedLayerWithOpacity1_NeedsNoGroup()
    {
        Assert.AreEqual(Red, Emit(Layer(new LayerParams(1f, isolated: true)), SvgProfile.Svg11));
    }

    // ------------------------------------------------------------------ what belongs to other stories

    [TestMethod]
    [Requirement("SR-SVG-003")]
    public void ACompositeOperatorThatNothingIsolates_NamesTheIslandsThatItNeeds()
    {
        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(
            () => Emit(Layer(new LayerParams(1f, composite: CompositeOperator.DestinationOut))));

        Assert.Contains("T25.06.03", exception.Message);
        Assert.Contains("DestinationOut", exception.Message);
    }

    [TestMethod]
    [Requirement("SR-SVG-003")]
    public void ASoftMask_IsTheMaskAttributeOfTheGroup_AfterOpacityAndStyle()
    {
        // The masks themselves are tested in SvgMaskWriterTests (T29.05.02); here only the group: opacity, style, mask, in the order of SR-SVG-003.
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder mask = builder.BeginSubList();
        FillRed(mask);
        SubListId id = mask.EndSubList();
        builder.PushLayer(new LayerParams(0.5f, BlendMode.Multiply, isolated: true, mask: SoftMask.CreateAlpha(id)));
        FillRed(builder);
        builder.PopLayer();

        string svg = Emit(builder);

        Assert.Contains("<g opacity=\"0.5\" style=\"mix-blend-mode:multiply; isolation:isolate\" mask=\"url(#mk1)\">" + Red + "</g>", svg);
    }

    [TestMethod]
    [Requirement("SR-SVG-003")]
    public void Effects_WithoutARouter_AreRefused()
    {
        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(
            () => Emit(Layer(new LayerParams(1f, effects: EffectStack.Create(new BlurEffect(4f, growBounds: true))))));

        Assert.Contains("an effect router", exception.Message);
        Assert.Contains("an effect router", exception.Message);
    }

    [TestMethod]
    [Requirement("SR-SVG-003")]
    public void ALayerThatDrawsNothing_ThrowsNothing_WhateverItAsksFor()
    {
        // Nothing is painted, so there is nothing for a mask, effects or islands to do.
        var builder = new DisplayListBuilder(s_page);
        builder.PushLayer(new LayerParams(1f, effects: EffectStack.Create(new BlurEffect(4f, growBounds: true))));
        builder.PopLayer();

        Assert.AreEqual(string.Empty, Emit(builder));
    }

    // ------------------------------------------------------------------ clips, transforms and markers (SR-SVG-003)

    [TestMethod]
    [Requirement("SR-SVG-003")]
    [Requirement("SR-SVG-002")]
    public void TheClipOfALayer_WrapsTheGroup()
    {
        var builder = new DisplayListBuilder(s_page);
        PathId clip = builder.AddPath(Rect(0f, 0f, 100f, 50f));
        builder.PushLayer(new LayerParams(0.5f, clipPathId: clip));
        FillRed(builder);
        builder.PopLayer();

        string svg = Emit(builder);

        Assert.AreEqual(
            "<defs><clipPath id=\"cp1\" clipPathUnits=\"userSpaceOnUse\"><rect x=\"0\" y=\"0\" width=\"100\" height=\"50\" clip-rule=\"nonzero\" /></clipPath></defs>" +
            "<g clip-path=\"url(#cp1)\"><g opacity=\"0.5\">" + Red + "</g></g>",
            svg);
    }

    [TestMethod]
    [Requirement("SR-SVG-003")]
    public void TheClipOfAPlainLayer_IsTheOnlyGroup()
    {
        var builder = new DisplayListBuilder(s_page);
        PathId clip = builder.AddPath(Rect(0f, 0f, 100f, 50f));
        builder.PushLayer(new LayerParams(1f, clipPathId: clip));
        FillRed(builder);
        builder.PopLayer();

        string svg = Emit(builder);

        Assert.AreEqual(
            "<defs><clipPath id=\"cp1\" clipPathUnits=\"userSpaceOnUse\"><rect x=\"0\" y=\"0\" width=\"100\" height=\"50\" clip-rule=\"nonzero\" /></clipPath></defs>" +
            "<g clip-path=\"url(#cp1)\">" + Red + "</g>",
            svg);
    }

    [TestMethod]
    [Requirement("SR-SVG-003")]
    public void ATransformAroundALayer_IsWrittenOutsideTheGroup()
    {
        var builder = new DisplayListBuilder(s_page);
        builder.PushTransform(Matrix3x2.CreateTranslation(5f, 0f));
        builder.PushLayer(new LayerParams(0.5f));
        FillRed(builder);
        builder.PopLayer();
        builder.PopTransform();

        Assert.AreEqual("<g transform=\"matrix(1 0 0 1 5 0)\"><g opacity=\"0.5\">" + Red + "</g></g>", Emit(builder));
    }

    [TestMethod]
    [Requirement("SR-SVG-003")]
    public void ATransformInsideALayer_IsWrittenInsideTheGroup()
    {
        var builder = new DisplayListBuilder(s_page);
        builder.PushLayer(new LayerParams(0.5f));
        builder.PushTransform(Matrix3x2.CreateTranslation(5f, 0f));
        FillRed(builder);
        builder.PopTransform();
        builder.PopLayer();

        Assert.AreEqual("<g opacity=\"0.5\"><g transform=\"matrix(1 0 0 1 5 0)\">" + Red + "</g></g>", Emit(builder));
    }

    [TestMethod]
    [Requirement("SR-SVG-003")]
    public void ALayer_IsPartOfTheShapeGroupThatHoldsIt()
    {
        var builder = new DisplayListBuilder(s_page);
        builder.BeginElement("slide:1/shape:2");
        builder.PushLayer(new LayerParams(0.5f));
        FillRed(builder);
        builder.PopLayer();
        builder.EndElement();

        Assert.AreEqual("<g id=\"s1-2\" data-ref=\"slide:1/shape:2\"><g opacity=\"0.5\">" + Red + "</g></g>", Emit(builder));
    }

    [TestMethod]
    [Requirement("SR-SVG-003")]
    [Requirement("FR-SVG-033")]
    public void ALayerInASharedSubList_IsWrittenOnceInTheDefinition()
    {
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder logo = builder.BeginSubList();
        logo.PushLayer(new LayerParams(0.5f));
        FillRed(logo);
        logo.PopLayer();
        SubListId id = logo.EndSubList();
        builder.DrawList(id);
        builder.DrawList(id);
        DisplayList page = builder.Build();
        var definitions = new SvgDefinitions();
        var shared = new SvgSharedContent(definitions);
        shared.CountPage(page);

        var body = new SvgPageBuffer();
        new SvgPageEmitter(body, definitions, accessibility: false, profile: SvgProfile.Svg2, sharedContent: shared).EmitPage(page);
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("svg");
            definitions.WriteTo(writer);
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        Assert.AreEqual(
            "<svg><defs><g id=\"sy1\"><g opacity=\"0.5\">" + Red + "</g></g></defs><use href=\"#sy1\" /><use href=\"#sy1\" /></svg>",
            text.ToString());
    }

    // ------------------------------------------------------------------ the writer itself

    [TestMethod]
    [Requirement("FR-SVG-040")]
    public void FormatOpacity_RoundsToThreeDigits_AndTrimsZeros()
    {
        Assert.AreEqual("1", SvgLayerWriter.FormatOpacity(1f));
        Assert.AreEqual("0.5", SvgLayerWriter.FormatOpacity(0.5f));
        Assert.AreEqual("0.667", SvgLayerWriter.FormatOpacity(2f / 3f));
        Assert.AreEqual("0", SvgLayerWriter.FormatOpacity(0f));
        Assert.AreEqual("0", SvgLayerWriter.FormatOpacity(0.0004f));
        Assert.AreEqual("0", SvgLayerWriter.FormatOpacity(float.NaN));
    }

    [TestMethod]
    public void TheWriter_RefusesAProfileThatIsNotDefined()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new SvgLayerWriter((SvgProfile)7));
    }

    [TestMethod]
    public void Scan_FindsTheEndOfEveryLayer_AndWhatItHolds()
    {
        // Commands: 0 PushLayer (outer), 1 PushLayer (inner, Multiply), 2 FillPath, 3 PopLayer, 4 PopLayer, 5 PushLayer (empty), 6 PopLayer.
        var builder = new DisplayListBuilder(s_page);
        builder.PushLayer(new LayerParams(0.5f));
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRed(builder);
        builder.PopLayer();
        builder.PopLayer();
        builder.PushLayer(new LayerParams(0.5f));
        builder.PopLayer();
        DisplayList page = builder.Build();

        Dictionary<int, SvgLayerExtent> extents = new SvgLayerWriter(SvgProfile.Svg2).Scan(page, page.Commands, page.Payloads);

        Assert.AreEqual(3, extents.Count);
        Assert.AreEqual(new SvgLayerExtent(4, true, true), extents[0]);
        Assert.AreEqual(new SvgLayerExtent(3, true, false), extents[1]);
        Assert.AreEqual(new SvgLayerExtent(6, false, false), extents[5]);
    }

    [TestMethod]
    public void Scan_LooksAtEachSubListOnce_HoweverOftenTheListsDrawEachOther()
    {
        // Each sub-list draws the one below it twice, so the plain expansion has 2^28 steps; the answer is found from the 29 sub-lists.
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder bottom = builder.BeginSubList();
        bottom.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRed(bottom);
        bottom.PopLayer();
        SubListId below = bottom.EndSubList();
        for (int level = 0; level < 28; level++)
        {
            DisplayListBuilder upper = builder.BeginSubList();
            upper.DrawList(below);
            upper.DrawList(below);
            below = upper.EndSubList();
        }

        builder.PushLayer(new LayerParams(1f, isolated: true));
        builder.DrawList(below);
        builder.PopLayer();
        DisplayList page = builder.Build();

        Dictionary<int, SvgLayerExtent> extents = new SvgLayerWriter(SvgProfile.Svg2).Scan(page, page.Commands, page.Payloads);

        Assert.AreEqual(new SvgLayerExtent(2, true, true), extents[0]);
    }

    [TestMethod]
    public void Scan_ChecksTheCancellationToken()
    {
        DisplayList page = Layer(new LayerParams(0.5f)).Build();
        using var source = new CancellationTokenSource();
        source.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => new SvgLayerWriter(SvgProfile.Svg2).Scan(page, page.Commands, page.Payloads, source.Token));
    }

    [TestMethod]
    public void Scan_RefusesNullPages()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new SvgLayerWriter(SvgProfile.Svg2).Scan(null!, default, default!));
    }
}
