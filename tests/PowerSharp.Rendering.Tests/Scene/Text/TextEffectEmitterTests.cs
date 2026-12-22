// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tests.Scene.Text;

/// <summary>Effects and special outlines of text, as measured in PowerPoint (chapter 24 section 6.6).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextEffectEmitterTests
{
    private const string Shadow = "<a:effectLst><a:outerShdw dist=\"127000\"><a:srgbClr val=\"888888\"/></a:outerShdw></a:effectLst>";
    private const string Glow = "<a:effectLst><a:glow rad=\"63500\"><a:srgbClr val=\"0000FF\"/></a:glow></a:effectLst>";
    private const string Scaled = "<a:effectLst><a:outerShdw sy=\"200000\"><a:srgbClr val=\"888888\"/></a:outerShdw></a:effectLst>";
    private static readonly ColorSpec s_black = ColorSpec.FromSrgb(0, 0, 0);

    /// <summary>With an ascent of 72 and a descent of 16: 0.05 × 72^0.7 = 0.99794, 72 ÷ 108 = 2/3, 16 ÷ 4 = 4 and 72 ÷ 72 = 1; blurs times 2/3.</summary>
    [TestMethod]
    [Requirement("FR-SCN-180")]
    public void Scale_FollowsTheHeightOfTheLine()
    {
        var ten = Length.FromPoints(10);
        var six = Length.FromPoints(6);
        var list = new EffectList(
            Glow: new Glow(s_black, ten),
            InnerShadow: new InnerShadow(s_black, six, ten),
            OuterShadow: new OuterShadow(s_black, six, ten, default, Ratio.One, Ratio.One, default, default, RectAlignment.TopLeft, true),
            Reflection: Reflection.Default with { BlurRadius = six, Distance = ten });

        EffectList scaled = TextEffectEmitter.Scale(list, 72, 16);

        Assert.AreEqual(9.9794, scaled.Glow!.Radius.ToPoints(), 0.001);
        Assert.AreEqual(9.9794, scaled.OuterShadow!.Distance.ToPoints(), 0.001);
        Assert.AreEqual(3.9918, scaled.OuterShadow.BlurRadius.ToPoints(), 0.001);
        Assert.AreEqual(6.6667, scaled.InnerShadow!.Distance.ToPoints(), 0.001);
        Assert.AreEqual(2.6667, scaled.InnerShadow.BlurRadius.ToPoints(), 0.001);
        Assert.AreEqual(40, scaled.Reflection!.Distance.ToPoints(), 0.001);
        Assert.AreEqual(4, scaled.Reflection.BlurRadius.ToPoints(), 0.001);
    }

    [TestMethod]
    [Requirement("FR-SCN-180")]
    public void RunsWithTheSameEffects_ShareALayer()
    {
        using TestSceneEnvironment scene = NewScene();
        Paragraph paragraph = AddParagraph(scene);
        Append(paragraph, "One ", Shadow);
        Append(paragraph, "two ", Shadow).Bold = true;
        Append(paragraph, "three ", Glow);
        Append(paragraph, "four", string.Empty);

        Assert.AreEqual(
            "PushLayer DrawGlyphRun DrawGlyphRun PopLayer PushLayer DrawGlyphRun PopLayer DrawGlyphRun",
            Order(scene.BuildSlide(0)));
    }

    /// <summary>The shadow of an underline falls on the glyphs, so it has a layer of its own above them.</summary>
    [TestMethod]
    [Requirement("FR-SCN-180")]
    public void Decorations_HaveLayersOfTheirOwn()
    {
        using TestSceneEnvironment scene = NewScene();
        RunProperties run = Append(AddParagraph(scene), "One", Shadow);
        (run.Underline, run.Strike) = (TextUnderline.Single, TextStrike.Single);

        Assert.AreEqual(
            "PushLayer DrawGlyphRun PopLayer PushLayer FillPath PopLayer PushLayer FillPath PopLayer",
            Order(scene.BuildSlide(0)));
    }

    /// <summary>Only effects that depend on the box of the line need the bounds of the layer.</summary>
    [TestMethod]
    public void Bounds_AreGivenForScaledCopiesOnly()
    {
        using TestSceneEnvironment scene = NewScene();
        Paragraph paragraph = AddParagraph(scene);
        Append(paragraph, "One ", Shadow);
        Append(paragraph, "two", Scaled);

        ScenePage page = scene.BuildSlide(0);
        LayerParams[] layers = [.. page.Commands(Opcode.PushLayer).Select(command => command.AsPushLayer(page.DisplayList.Payloads).Parameters)];

        Assert.HasCount(2, layers);
        Assert.IsNull(layers[0].Bounds);
        Assert.IsNotNull(layers[1].Bounds);
        Assert.AreEqual(2f, ((OuterShadowEffect)layers[1].Effects![0]).ScaleY, 1e-5f);
    }

    /// <summary>
    /// The bounds are larger than the box of the line, and the display list scales about their middle; still a shadow that is anchored to the bottom
    /// leaves the bottom of the line where it is, and a reflection the baseline.
    /// </summary>
    [TestMethod]
    [DataRow(Scaled, false)]
    [DataRow("<a:effectLst><a:reflection sy=\"-100000\" algn=\"bl\"/></a:effectLst>", true)]
    public void ScaledCopies_AreAnchoredToTheLine(string effects, bool toBaseline)
    {
        SceneText? text = null;
        using TestSceneEnvironment scene = NewScene(element => text = element.Page.Texts.Single());
        Append(AddParagraph(scene), "One", effects);

        ScenePage page = scene.BuildSlide(0);

        LayerParams layer = page.Commands(Opcode.PushLayer).Single().AsPushLayer(page.DisplayList.Payloads).Parameters;
        LayoutLine line = text!.Layout.Lines.Single();
        float anchor = Vector2.Transform(new Vector2(0, toBaseline ? line.BaselinePt : line.BaselinePt + line.DescentPt), text.Transform).Y;
        RectangleF bounds = layer.Bounds!.Value;
        (float scale, float distance, float direction, EffectAlignment alignment) = layer.Effects![0] switch
        {
            OuterShadowEffect shadow => (shadow.ScaleY, shadow.Distance, shadow.Direction, shadow.Alignment),
            ReflectionEffect mirror => (mirror.ScaleY, mirror.Distance, mirror.Direction, mirror.Alignment),
            _ => default,
        };
        float middle = bounds.Y + (bounds.Height / 2);

        Assert.AreEqual(EffectAlignment.Center, alignment);
        Assert.AreEqual(anchor, middle + (scale * (anchor - middle)) + (distance * System.MathF.Sin(direction)), 0.01f);
        Assert.IsLessThan(anchor - line.AscentPt, bounds.Y);
        Assert.IsGreaterThan(anchor + line.DescentPt, bounds.Y + bounds.Height);
    }

    /// <summary>A glyph run has a centered single stroke only; the others are drawn along the outlines of the glyphs.</summary>
    [TestMethod]
    [Requirement("FR-SCN-136")]
    [DataRow("w=\"25400\"", "DrawGlyphRun")]
    [DataRow("w=\"0\"", "DrawGlyphRun StrokePath")]
    [DataRow("w=\"25400\" algn=\"in\"", "DrawGlyphRun PushClip StrokePath PopClip")]
    [DataRow("w=\"25400\" cmpd=\"dbl\"", "DrawGlyphRun FillPath FillPath")]
    public void Outlines_FollowTheLine(string attributes, string expected)
    {
        using TestSceneEnvironment scene = NewScene();
        Append(AddParagraph(scene), "O", "<a:ln " + attributes + "><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></a:ln>");

        Assert.AreEqual(expected, Order(scene.BuildSlide(0)));
    }

    private static string Order(ScenePage page)
    {
        return string.Join(' ', PictureScene.Order(page).Split(' ').Where(static name => !name.EndsWith("Transform", System.StringComparison.Ordinal)));
    }

    private static TestSceneEnvironment NewScene(System.Action<ElementContext>? afterText = null)
    {
        SceneComponents components = SceneComponents.Default with { Fill = TestPart.Nothing, Line = TestPart.Nothing, Links = afterText is null ? null : new TestPart(afterText) };
        return new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider, Builder = new SceneBuilder(components) };
    }

    private static Paragraph AddParagraph(TestSceneEnvironment scene)
    {
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, 400, 200), "x");
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        return shape.TextBody.Paragraphs[0];
    }

    private static RunProperties Append(Paragraph paragraph, string text, string elements)
    {
        RunProperties properties = paragraph.AppendRun(text, new RunProperties { Language = "en-US", Latin = new TextFont(TestFonts.DefaultRegularFamily) }).Properties;
        RunXml.Declare(properties, elements);
        return properties;
    }
}