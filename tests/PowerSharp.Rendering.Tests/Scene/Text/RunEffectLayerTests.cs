// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tests.Scene.Text;

/// <summary>Runs with effects share a layer with their neighbors (FR-SCN-143, T24.03.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RunEffectLayerTests
{
    private const string Blue = "<a:effectLst><a:glow rad=\"127000\"><a:srgbClr val=\"0000FF\"/></a:glow></a:effectLst>";
    private const string Red = "<a:effectLst><a:glow rad=\"127000\"><a:srgbClr val=\"FF0000\"/></a:glow></a:effectLst>";

    [Requirement("RR-TXT-011")]
    [TestMethod]
    [Requirement("FR-SCN-143")]
    [DataRow(Blue, Blue, "", "PushLayer DrawGlyphRun DrawGlyphRun PopLayer DrawGlyphRun", DisplayName = "One layer around the first two")]
    [DataRow(Blue, Red, "", "PushLayer DrawGlyphRun PopLayer PushLayer DrawGlyphRun PopLayer DrawGlyphRun", DisplayName = "Two colors, two layers")]
    [DataRow("", "", "", "DrawGlyphRun DrawGlyphRun DrawGlyphRun", DisplayName = "No layer")]
    public void EqualNeighbors_ShareALayer(string first, string second, string third, string expected)
    {
        using TestSceneEnvironment scene = NewScene([first, second, third], out _);

        string order = string.Join(' ', PictureScene.Order(scene.BuildSlide(0)).Split(' ').Where(static name => !name.EndsWith("Transform", System.StringComparison.Ordinal)));

        Assert.AreEqual(expected, order);
    }

    [TestMethod]
    [Requirement("FR-SCN-143")]
    public void LinesHaveLayersOfTheirOwn()
    {
        using TestSceneEnvironment scene = NewScene([Blue], out AutoShape shape);
        Paragraph second = shape.TextBody!.AddParagraph();
        Append(second, "Next", Blue, bold: false);

        Assert.HasCount(2, scene.BuildSlide(0).Commands(Opcode.PushLayer));
    }

    /// <summary>The effect is as wide as the glow is drawn for the size of the text: 0.05 × A^0.7 of its radius.</summary>
    [TestMethod]
    [Requirement("FR-SCN-143")]
    public void TheLayerReachesAsFarAsTheGlow()
    {
        using TestSceneEnvironment scene = NewScene([Blue], out _);
        ScenePage page = scene.BuildSlide(0);

        LayerParams layer = page.Commands(Opcode.PushLayer).Single().AsPushLayer(page.DisplayList.Payloads).Parameters;
        var glow = (GlowEffect)layer.Effects![0];
        var content = new Primitives.Geometry.RectangleF(0, 0, 100, 20);
        Primitives.Geometry.RectangleF bounds = EffectBounds.Compute(content, layer.Effects);

        Assert.IsGreaterThan(0f, glow.Radius);
        Assert.IsNull(layer.Bounds, "Without a hint the layer is as large as what is drawn into it, with the reach of its effects.");
        Assert.IsLessThanOrEqualTo(-glow.Radius + 1e-3f, bounds.X);
        Assert.IsGreaterThanOrEqualTo(100 + glow.Radius - 1e-3f, bounds.Right);
    }

    private static TestSceneEnvironment NewScene(string[] runs, out AutoShape shape)
    {
        SceneComponents components = SceneComponents.Default with { Fill = TestPart.Nothing, Line = TestPart.Nothing };
        var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider, Builder = new SceneBuilder(components) };
        shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(Shapes.Geometry.PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, 400, 200), "x");
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        for (int i = 0; i < runs.Length; i++)
        {
            // Every other run is bold, so that they stay apart.
            Append(shape.TextBody.Paragraphs[0], "One ", runs[i], bold: i % 2 == 1);
        }

        return scene;
    }

    private static void Append(Paragraph paragraph, string text, string elements, bool bold)
    {
        RunProperties properties = paragraph.AppendRun(text, new RunProperties { Language = "en-US", Bold = bold, Latin = new TextFont(TestFonts.DefaultRegularFamily) }).Properties;
        RunXml.Declare(properties, elements);
    }
}
