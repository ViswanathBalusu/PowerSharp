// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Paints;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using LayerBlend = PowerSharp.Graphics.Layers.BlendMode;

namespace PowerSharp.Rendering.Tests.Scene.Effects;

/// <summary>Effects and their layers (T24.04.01, FR-SCN-180, FR-SCN-181).</summary>
[TestClass]
public sealed class EffectStackMapperTests
{
    private const float Tolerance = 1e-4f;

    private static readonly ColorSpec s_red = ColorSpec.FromSrgb(255, 0, 0).WithAlpha(new Ratio(40_000));
    private static readonly ColorF s_redColor = new(1, 0, 0, 0.4f);

    /// <summary>Measured: the σ of PowerPoint is a third of the radius; that of the display list is half of it, so blurs of 6 arrive as 4.</summary>
    [TestMethod]
    public void OuterShadow_EveryField()
    {
        var shadow = new OuterShadow(s_red, Points(6), Points(3), Degrees(45), new Ratio(150_000), new Ratio(-50_000), Degrees(10), Degrees(-20), RectAlignment.TopRight, RotateWithShape: false);

        OuterShadowEffect effect = Map<OuterShadowEffect>(new EffectList(OuterShadow: shadow));

        AssertColor(effect.Color);
        Assert.AreEqual(4f, effect.BlurRadius);
        Assert.AreEqual(3f, effect.Distance);
        AssertDegrees(45, effect.Direction);
        Assert.AreEqual(1.5f, effect.ScaleX);
        Assert.AreEqual(-0.5f, effect.ScaleY);
        AssertDegrees(Math.Atan(Math.Tan(Math.PI / 18) / -0.5) * 180 / Math.PI, effect.SkewX);
        AssertDegrees(Math.Atan(-Math.Tan(Math.PI / 9) / 1.5) * 180 / Math.PI, effect.SkewY);
        Assert.AreEqual(EffectAlignment.TopRight, effect.Alignment);
        Assert.IsFalse(effect.RotateWithShape);
    }

    /// <summary>PowerPoint shades the right side for a direction of 0: the shade of the display list then moves to the left.</summary>
    [TestMethod]
    public void InnerShadow_EveryField()
    {
        InnerShadowEffect effect = Map<InnerShadowEffect>(new EffectList(InnerShadow: new InnerShadow(s_red, Points(6), Points(3), Degrees(30))));

        AssertColor(effect.Color);
        Assert.AreEqual((4f, 3f), (effect.BlurRadius, effect.Distance));
        AssertDegrees(210, effect.Direction);
    }

    [TestMethod]
    public void GlowSoftEdgeAndBlur_EveryField()
    {
        GlowEffect glow = Map<GlowEffect>(new EffectList(Glow: new Glow(s_red, Points(8))));
        BlurEffect blur = Map<BlurEffect>(new EffectList(Blur: new Blur(Points(6), Grow: false)));

        AssertColor(glow.Color);
        Assert.AreEqual(8f, glow.Radius);
        Assert.AreEqual(5f, Map<SoftEdgeEffect>(new EffectList(SoftEdge: new SoftEdge(Points(5)))).Radius);
        Assert.AreEqual((4f, false), (blur.Radius, blur.GrowBounds));
    }

    [TestMethod]
    public void Reflection_EveryField()
    {
        var reflection = new Reflection(
            Points(3), new Ratio(60_000), new Ratio(5_000), new Ratio(10_000), new Ratio(70_000), Points(2), Degrees(80), Degrees(70), new Ratio(90_000), new Ratio(-100_000), Degrees(5), Degrees(6), RectAlignment.BottomLeft, RotateWithShape: false);

        ReflectionEffect effect = Map<ReflectionEffect>(new EffectList(Reflection: reflection));

        Assert.AreEqual((2f, 0.6f, 0.1f, 0.05f, 0.7f, 2f), (effect.BlurRadius, effect.StartOpacity, effect.EndOpacity, effect.StartPosition, effect.EndPosition, effect.Distance));
        AssertDegrees(80, effect.Direction);
        AssertDegrees(70, effect.FadeDirection);
        Assert.AreEqual((0.9f, -1f, EffectAlignment.BottomLeft, false), (effect.ScaleX, effect.ScaleY, effect.Alignment, effect.RotateWithShape));
        AssertDegrees(-5, effect.SkewX);
        AssertDegrees(Math.Atan(Math.Tan(Math.PI / 30) / 0.9) * 180 / Math.PI, effect.SkewY);
    }

    [TestMethod]
    public void FillOverlay_HasThePaintAndTheBlend()
    {
        FillOverlayEffect effect = Map<FillOverlayEffect>(new EffectList(FillOverlay: new FillOverlay(Fill.Solid(s_red), Formatting.BlendMode.Multiply)));

        Assert.AreEqual((new PaintId(5), LayerBlend.Multiply), (effect.Paint, effect.Blend));
    }

    /// <summary>Measured on a shape turned by 30°: a shadow that turns lies in its direction 0 + 30°, another stays to the right.</summary>
    [TestMethod]
    [DataRow(true, 30)]
    [DataRow(false, 0)]
    public void OuterShadow_OfATurnedShape_FollowsRotateWithShape(bool rotates, double degrees)
    {
        var shadow = new OuterShadow(s_red, default, Points(20), default, Ratio.One, Ratio.One, default, default, RectAlignment.Bottom, rotates);

        OuterShadowEffect effect = Map<OuterShadowEffect>(new EffectList(OuterShadow: shadow), Turned(30));

        AssertDegrees(degrees, effect.Direction);
        Assert.AreEqual((20f, 1f, 1f, 0f), (effect.Distance, effect.ScaleX, effect.ScaleY, effect.SkewX));
    }

    /// <summary>
    /// Measured on a square of 100 points: with a height of 50 or −50 % and a skew of 30° the far edge moves by 57.7 points, as without a scale.
    /// </summary>
    [TestMethod]
    [DataRow(50_000)]
    [DataRow(-50_000)]
    public void OuterShadow_Skew_IsThatOfTheUnscaledContent(int height)
    {
        var shadow = new OuterShadow(s_red, default, default, default, Ratio.One, new Ratio(height), Degrees(30), default, RectAlignment.TopLeft, RotateWithShape: false);

        OuterShadowEffect effect = Map<OuterShadowEffect>(new EffectList(OuterShadow: shadow));

        Assert.AreEqual(57.735f, MathF.Tan(effect.SkewX) * 100 * effect.ScaleY, 0.01f);
    }

    /// <summary>
    /// A scaled shadow that turns with its shape: every corner of the box, placed through the effect in page axes, must land where the scale in the
    /// axes of the shape puts it before the shape is turned.
    /// </summary>
    [TestMethod]
    [DataRow(30, false)]
    [DataRow(45, false)]
    [DataRow(200, true)]
    public void OuterShadow_ScaledAndTurned_IsTheTurnedScaledShadow(double degrees, bool flip)
    {
        var shadow = new OuterShadow(s_red, default, Points(10), Degrees(20), new Ratio(150_000), new Ratio(50_000), Degrees(15), default, RectAlignment.TopLeft, RotateWithShape: true);
        EffectPlacement placement = Turned(degrees, flip);

        OuterShadowEffect effect = Map<OuterShadowEffect>(new EffectList(OuterShadow: shadow), placement);

        RectangleF bounds = placement.GetBounds();
        var center = new Vector2(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2));
        Assert.AreEqual(EffectAlignment.Center, effect.Alignment);
        foreach (Vector2 corner in (Vector2[])[new(0, 0), new(100, 0), new(100, 40), new(0, 40)])
        {
            // The corner (0, 0) of the box is the anchor.
            var local = new Vector2((corner.X * 1.5f) + (MathF.Tan(MathF.PI / 12) * corner.Y), corner.Y * 0.5f);
            local += 10 * new Vector2(MathF.Cos(MathF.PI / 9), MathF.Sin(MathF.PI / 9));
            var expected = Vector2.Transform(local, placement.Transform);

            Vector2 p = Vector2.Transform(corner, placement.Transform) - center;
            p = new Vector2(p.X * effect.ScaleX, p.Y * effect.ScaleY);
            p = new Vector2(p.X + (MathF.Tan(effect.SkewX) * p.Y), p.Y + (MathF.Tan(effect.SkewY) * p.X));
            p += center + (effect.Distance * new Vector2(MathF.Cos(effect.Direction), MathF.Sin(effect.Direction)));
            GradientScene.AssertPoint(expected.X, expected.Y, new PointF(p.X, p.Y), 0.01f);
        }
    }

    /// <summary>
    /// A reflection below a square of 100 that is turned by 45°: the fade over the 100 points of the square is the middle part of the 200 points
    /// that the upright rectangle of 141.42 has along the diagonal.
    /// </summary>
    [TestMethod]
    public void Reflection_OfATurnedShape_FadesAlongTheShape()
    {
        var reflection = new Reflection(default, new Ratio(50_000), default, default, new Ratio(100_000), default, Degrees(90), Degrees(90), Ratio.One, new Ratio(-100_000), default, default, RectAlignment.Bottom, true);
        var placement = new EffectPlacement(GradientScene.Place(0, 0, 100, 100, 45).BoxToPage, new SizeF(100, 100), 0);

        ReflectionEffect effect = Map<ReflectionEffect>(new EffectList(Reflection: reflection), placement);

        AssertDegrees(135, effect.FadeDirection);
        Assert.AreEqual(0.25f, effect.StartPosition, Tolerance);
        Assert.AreEqual(0.75f, effect.EndPosition, Tolerance);
    }

    [TestMethod]
    public void InvisibleEffects_AreLeftOut()
    {
        var hidden = new EffectList(
            new Blur(default),
            new FillOverlay(Fill.None, Formatting.BlendMode.Over),
            new Glow(s_red, default),
            new InnerShadow(s_red, default, default, default),
            new OuterShadow(s_red, default, default, default, Ratio.One, Ratio.One, default, default, RectAlignment.Bottom, false),
            null,
            new Reflection(default, default, default, default, Ratio.One, default, default, default, Ratio.One, Ratio.One, default, default, RectAlignment.Bottom, false),
            new SoftEdge(default));

        Assert.IsTrue(MapAll(hidden, Turned(0)).IsEmpty);
    }

    [TestMethod]
    public void Layer_ContainsFillTextAndLineInThatOrder()
    {
        using var scene = new TestSceneEnvironment(slides: 1)
        {
            Builder = new SceneBuilder(new SceneComponents
            {
                Effects = new EffectLayerEmitter(),
                Fill = new TestPart(static element => element.Builder.BeginArtifact(ArtifactKind.Background)),
                Line = new LineEmitter(),
            }),
        };
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "Box", 20, 30, 100, 50);
        shape.Format.Line = new LineProperties(Points(6), fill: Fill.Solid(s_red));
        shape.Format.Effects = new EffectList(Glow: new Glow(s_red, Points(8)));

        ScenePage page = scene.BuildSlide(0);

        Opcode[] order = [.. page.DisplayList.Commands.ToArray().Select(static command => command.Opcode)];
        int layer = Array.IndexOf(order, Opcode.PushLayer);
        int fill = Array.IndexOf(order, Opcode.BeginArtifact);
        int line = Array.IndexOf(order, Opcode.StrokePath);
        int end = Array.IndexOf(order, Opcode.PopLayer);
        Assert.IsTrue(layer >= 0 && layer < fill && fill < line && line < end, string.Join(' ', order));
        LayerParams parameters = page.Commands(Opcode.PushLayer).Single().AsPushLayer(page.DisplayList.Payloads).Parameters;
        Assert.IsTrue(parameters.Isolated);
        Assert.AreEqual(new RectangleF(17, 27, 106, 56), parameters.Bounds);
        scene.Sink.AssertNone();
    }

    private static T Map<T>(EffectList effects, EffectPlacement? placement = null)
        where T : Effect
    {
        EffectStack stack = MapAll(effects, placement ?? Turned(0));
        Assert.AreEqual(1, stack.Count);
        return (T)stack[0];
    }

    private static EffectStack MapAll(EffectList effects, EffectPlacement placement)
    {
        return EffectStackMapper.Map(effects, GradientScene.NewTheme(), placement, static _ => new PaintId(5));
    }

    private static EffectPlacement Turned(double degrees, bool flip = false)
    {
        return new EffectPlacement(degrees == 0 ? Matrix3x2.CreateTranslation(20, 30) : GradientScene.Place(20, 30, 100, 40, degrees, flip).BoxToPage, new SizeF(100, 40), 0);
    }

    private static Length Points(double points)
    {
        return Length.FromPoints(points);
    }

    private static Angle Degrees(double degrees)
    {
        return Angle.FromDegrees(degrees);
    }

    private static void AssertColor(ColorF actual)
    {
        Assert.AreEqual(s_redColor.R, actual.R, Tolerance);
        Assert.AreEqual(s_redColor.G, actual.G, Tolerance);
        Assert.AreEqual(s_redColor.A, actual.A, Tolerance);
    }

    /// <summary>Compares directions, which can differ by full turns.</summary>
    private static void AssertDegrees(double expected, float radians)
    {
        double difference = Math.IEEERemainder((radians * 180 / Math.PI) - expected, 360);
        Assert.AreEqual(0, difference, 0.001);
    }
}
