// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Paints;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Scene.Effects;

/// <summary>
/// The bounds and the isolation of effect layers (T24.04.03, FR-SCN-180). The hint of a layer is the box of the content, which effects are scaled
/// around; what they add is computed from it and the effects of the layer by <see cref="EffectBounds"/>.
/// </summary>
[TestClass]
public sealed class EffectBoundsTests
{
    private static readonly ColorSpec s_color = ColorSpec.FromSrgb(0, 0, 0);

    /// <summary>A shape of 100 by 50 points at (50, 50); expected are the edges of everything that is drawn.</summary>
    [TestMethod]
    [DynamicData(nameof(Cases))]
    public void Extent_OfEachEffect(string name, EffectList effects, float left, float top, float right, float bottom)
    {
        LayerParams layer = Build(effects);

        Assert.AreEqual(new RectangleF(50, 50, 100, 50), layer.Bounds, name);
        RectangleF bounds = EffectBounds.Compute(layer.Bounds!.Value, layer.Effects);
        GradientScene.AssertPoint(left, top, new PointF(bounds.Left, bounds.Top));
        GradientScene.AssertPoint(right, bottom, new PointF(bounds.Right, bounds.Bottom));
        Assert.IsTrue(layer.Isolated, name);
    }

    public static IEnumerable<object[]> Cases()
    {
        // The offset moves the copy by 10; its blur reaches its radius, three times the sigma that PowerPoint gives it.
        yield return ["shadow", new EffectList(OuterShadow: Shadow(distance: 10, blur: 4)), 50f, 46f, 164f, 104f];

        // Twice as wide around the left edge, half as high around the top.
        yield return ["scaled shadow", new EffectList(OuterShadow: Shadow(distance: 0, blur: 0) with { ScaleX = new Ratio(200_000), ScaleY = new Ratio(50_000) }), 50f, 50f, 250f, 100f];

        // The lower edge moves by its distance of 50 from the upper one.
        yield return ["skewed shadow", new EffectList(OuterShadow: Shadow(distance: 0, blur: 0) with { SkewX = Angle.FromDegrees(45) }), 50f, 50f, 200f, 100f];
        yield return ["blur", new EffectList(Blur: new Blur(Length.FromPoints(6), Grow: true)), 44f, 44f, 156f, 106f];
        yield return ["blur inside", new EffectList(Blur: new Blur(Length.FromPoints(6), Grow: false)), 50f, 50f, 150f, 100f];
        yield return ["soft edge", new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(6))), 50f, 50f, 150f, 100f];
        yield return ["reflection", new EffectList(Reflection: Mirror(distance: 5)), 50f, 50f, 150f, 155f];

        yield return ["glow", new EffectList(Glow: new Glow(s_color, Length.FromPoints(8))), 42f, 42f, 158f, 108f];
        yield return ["soft edge and shadow", new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(8)), OuterShadow: Shadow(distance: 30, blur: 0)), 50f, 50f, 180f, 100f];
    }

    /// <summary>Half of the line lies outside of the shape and belongs to the content.</summary>
    [TestMethod]
    public void Line_IsAPartOfTheContent()
    {
        LayerParams layer = Build(new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(6))), lineWidth: 6);

        Assert.AreEqual(new RectangleF(47, 47, 106, 56), layer.Bounds);
    }

    /// <summary>Arrowheads leave the box by more than the line does, so the layer has no hint.</summary>
    [TestMethod]
    public void LineWithArrowheads_HasNoBounds()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Line, TestSceneEnvironment.Box(50, 50, 100, 50));
        shape.Format.Line = new LineProperties(Length.FromPoints(6), fill: Fill.Solid(s_color), tail: new LineEnd(LineEndType.Triangle));
        shape.Format.Effects = new EffectList(Glow: new Glow(s_color, Length.FromPoints(8)));

        ScenePage page = scene.BuildSlide(0);

        Assert.IsNull(page.Commands(Opcode.PushLayer).Single().AsPushLayer(page.DisplayList.Payloads).Parameters.Bounds);
    }

    [TestMethod]
    public void TurnedShape_HasTheUprightBoxAroundIt()
    {
        LayerParams layer = Build(new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(6))), degrees: 90);

        GradientScene.AssertBox(75, 25, 50, 100, layer.Bounds!.Value);
    }

    private static LayerParams Build(EffectList effects, double lineWidth = 0, double degrees = 0)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 50, 50);
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(degrees) };
        shape.Format.Fill = Fill.Solid(s_color);
        shape.Format.Line = new LineProperties(Length.FromPoints(lineWidth), fill: lineWidth > 0 ? Fill.Solid(s_color) : Fill.None);
        shape.Format.Effects = effects;
        ScenePage page = scene.BuildSlide(0);
        return page.Commands(Opcode.PushLayer).Single().AsPushLayer(page.DisplayList.Payloads).Parameters;
    }

    private static OuterShadow Shadow(double distance, double blur)
    {
        return new OuterShadow(s_color, Length.FromPoints(blur), Length.FromPoints(distance), default, Ratio.One, Ratio.One, default, default, RectAlignment.TopLeft, RotateWithShape: true);
    }

    private static Reflection Mirror(double distance)
    {
        return new Reflection(default, Ratio.One, default, default, Ratio.One, Length.FromPoints(distance), Angle.FromDegrees(90), Angle.FromDegrees(90), Ratio.One, new Ratio(-100_000), default, default, RectAlignment.Bottom, RotateWithShape: true);
    }
}
