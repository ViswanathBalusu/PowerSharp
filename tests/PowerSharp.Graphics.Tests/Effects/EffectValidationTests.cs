// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Effects;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-043")]
public sealed class EffectValidationTests
{
    private static readonly ColorF s_color = new(0.2f, 0.4f, 0.6f, 0.5f);

    [TestMethod]
    public void EffectKind_HasTheSevenEffectsWithStableNumbers()
    {
        string[] names = ["OuterShadow", "InnerShadow", "Glow", "SoftEdge", "Reflection", "Blur", "FillOverlay"];
        EffectKind[] kinds = Enum.GetValues<EffectKind>();

        Assert.HasCount(7, kinds);
        for (int i = 0; i < names.Length; i++)
        {
            Assert.AreEqual(names[i], kinds[i].ToString());
            Assert.AreEqual(i, (int)kinds[i]);
        }
    }

    [TestMethod]
    public void EffectAlignment_HasNinePositionsWithStableNumbers()
    {
        string[] names = ["TopLeft", "Top", "TopRight", "Left", "Center", "Right", "BottomLeft", "Bottom", "BottomRight"];
        EffectAlignment[] values = Enum.GetValues<EffectAlignment>();

        Assert.HasCount(9, values);
        for (int i = 0; i < names.Length; i++)
        {
            Assert.AreEqual(names[i], values[i].ToString());
            Assert.AreEqual(i, (int)values[i]);
        }
    }

    [TestMethod]
    public void Constructors_StoreEveryFieldAndReportTheirKind()
    {
        var outer = new OuterShadowEffect(s_color, 4f, 3f, 0.75f, 0.9f, -0.8f, 0.1f, -0.2f, EffectAlignment.TopRight, false);
        Assert.AreEqual(EffectKind.OuterShadow, outer.Kind);
        Assert.AreEqual(s_color, outer.Color);
        Assert.AreEqual(4f, outer.BlurRadius);
        Assert.AreEqual(3f, outer.Distance);
        Assert.AreEqual(0.75f, outer.Direction);
        Assert.AreEqual(0.9f, outer.ScaleX);
        Assert.AreEqual(-0.8f, outer.ScaleY);
        Assert.AreEqual(0.1f, outer.SkewX);
        Assert.AreEqual(-0.2f, outer.SkewY);
        Assert.AreEqual(EffectAlignment.TopRight, outer.Alignment);
        Assert.IsFalse(outer.RotateWithShape);

        var inner = new InnerShadowEffect(s_color, 2f, 1f, 3f);
        Assert.AreEqual(EffectKind.InnerShadow, inner.Kind);
        Assert.AreEqual(s_color, inner.Color);
        Assert.AreEqual(2f, inner.BlurRadius);
        Assert.AreEqual(1f, inner.Distance);
        Assert.AreEqual(3f, inner.Direction);

        var glow = new GlowEffect(s_color, 8f);
        Assert.AreEqual(EffectKind.Glow, glow.Kind);
        Assert.AreEqual(s_color, glow.Color);
        Assert.AreEqual(8f, glow.Radius);

        var soft = new SoftEdgeEffect(5f);
        Assert.AreEqual(EffectKind.SoftEdge, soft.Kind);
        Assert.AreEqual(5f, soft.Radius);

        var reflection = new ReflectionEffect(0.5f, 0.6f, 0.1f, 0.05f, 0.95f, 2f, 1.5f, 1.25f, 1.1f, -1f, 0.3f, -0.3f, EffectAlignment.Top, false);
        Assert.AreEqual(EffectKind.Reflection, reflection.Kind);
        Assert.AreEqual(0.5f, reflection.BlurRadius);
        Assert.AreEqual(0.6f, reflection.StartOpacity);
        Assert.AreEqual(0.1f, reflection.EndOpacity);
        Assert.AreEqual(0.05f, reflection.StartPosition);
        Assert.AreEqual(0.95f, reflection.EndPosition);
        Assert.AreEqual(2f, reflection.Distance);
        Assert.AreEqual(1.5f, reflection.Direction);
        Assert.AreEqual(1.25f, reflection.FadeDirection);
        Assert.AreEqual(1.1f, reflection.ScaleX);
        Assert.AreEqual(-1f, reflection.ScaleY);
        Assert.AreEqual(0.3f, reflection.SkewX);
        Assert.AreEqual(-0.3f, reflection.SkewY);
        Assert.AreEqual(EffectAlignment.Top, reflection.Alignment);
        Assert.IsFalse(reflection.RotateWithShape);

        var blur = new BlurEffect(6f, true);
        Assert.AreEqual(EffectKind.Blur, blur.Kind);
        Assert.AreEqual(6f, blur.Radius);
        Assert.IsTrue(blur.GrowBounds);

        var overlay = new FillOverlayEffect(new PaintId(3), BlendMode.Multiply);
        Assert.AreEqual(EffectKind.FillOverlay, overlay.Kind);
        Assert.AreEqual(new PaintId(3), overlay.Paint);
        Assert.AreEqual(BlendMode.Multiply, overlay.Blend);
    }

    [TestMethod]
    public void Constructors_UseTheDrawingMlDefaultsForOptionalArguments()
    {
        var outer = new OuterShadowEffect(s_color, 4f, 3f, 0f);
        Assert.AreEqual(1f, outer.ScaleX);
        Assert.AreEqual(1f, outer.ScaleY);
        Assert.AreEqual(0f, outer.SkewX);
        Assert.AreEqual(0f, outer.SkewY);
        Assert.AreEqual(EffectAlignment.Bottom, outer.Alignment);
        Assert.IsTrue(outer.RotateWithShape);

        var reflection = new ReflectionEffect(0f, 1f, 0f, 0f, 1f, 0f, 0f, 0f);
        Assert.AreEqual(1f, reflection.ScaleX);
        Assert.AreEqual(1f, reflection.ScaleY);
        Assert.AreEqual(0f, reflection.SkewX);
        Assert.AreEqual(0f, reflection.SkewY);
        Assert.AreEqual(EffectAlignment.Bottom, reflection.Alignment);
        Assert.IsTrue(reflection.RotateWithShape);

        Assert.AreEqual(BlendMode.Normal, new FillOverlayEffect(new PaintId(0)).Blend);
    }

    [TestMethod]
    public void Constructors_RejectEveryInvalidField()
    {
        var rows = new List<(string Name, string Param, Func<Effect> Create)>();
        AddOuterShadowRows(rows);
        AddInnerShadowRows(rows);
        AddGlowRows(rows);
        AddSoftEdgeRows(rows);
        AddReflectionRows(rows);
        AddBlurRows(rows);
        AddFillOverlayRows(rows);

        foreach ((string name, string param, Func<Effect> create) in rows)
        {
            ArgumentOutOfRangeException error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => create(), name);
            Assert.AreEqual(param, error.ParamName, name);
        }

        Assert.IsGreaterThanOrEqualTo(100, rows.Count);
    }

    [TestMethod]
    public void Constructors_AcceptTheBoundaryValues()
    {
        var edge = new ColorF(-0.5f, 7f, 0f, 0f);
        Assert.AreEqual(0f, new OuterShadowEffect(edge, 0f, 0f, 0f).BlurRadius);
        Assert.AreEqual(1f, new OuterShadowEffect(new ColorF(0f, 0f, 0f, 1f), 0f, 0f, 0f).Color.A);
        Assert.AreEqual(-1000f, new OuterShadowEffect(s_color, 0f, 0f, -1000f).Direction);
        Assert.AreEqual(1000f, new OuterShadowEffect(s_color, 0f, 0f, 0f, skewX: 1000f).SkewX);
        Assert.AreEqual(-2f, new OuterShadowEffect(s_color, 0f, 0f, 0f, scaleX: -2f).ScaleX);
        Assert.AreEqual(float.Epsilon, new OuterShadowEffect(s_color, 0f, 0f, 0f, scaleY: float.Epsilon).ScaleY);
        Assert.AreEqual(float.MaxValue, new OuterShadowEffect(s_color, float.MaxValue, float.MaxValue, 0f).Distance);

        Assert.AreEqual(0f, new InnerShadowEffect(s_color, 0f, 0f, 0f).Distance);
        Assert.AreEqual(0f, new GlowEffect(s_color, 0f).Radius);
        Assert.AreEqual(0f, new SoftEdgeEffect(0f).Radius);
        Assert.AreEqual(0f, new BlurEffect(0f, false).Radius);

        var reflection = new ReflectionEffect(0f, 0f, 1f, 1f, 0f, 0f, 0f, 0f);
        Assert.AreEqual(0f, reflection.StartOpacity);
        Assert.AreEqual(1f, reflection.EndOpacity);
        Assert.AreEqual(1f, reflection.StartPosition);
        Assert.AreEqual(0f, reflection.EndPosition);

        Assert.AreEqual(0, new FillOverlayEffect(new PaintId(0)).Paint.Index);
        foreach (BlendMode mode in Enum.GetValues<BlendMode>())
        {
            Assert.AreEqual(mode, new FillOverlayEffect(new PaintId(1), mode).Blend);
        }

        foreach (EffectAlignment alignment in Enum.GetValues<EffectAlignment>())
        {
            Assert.AreEqual(alignment, new OuterShadowEffect(s_color, 0f, 0f, 0f, alignment: alignment).Alignment);
            Assert.AreEqual(alignment, new ReflectionEffect(0f, 1f, 0f, 0f, 1f, 0f, 0f, 0f, alignment: alignment).Alignment);
        }
    }

    [TestMethod]
    public void ToString_UsesTheInvariantCulture()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var color = new ColorF(0f, 0.25f, 0.5f, 0.75f);

            Assert.AreEqual(
                "OuterShadowEffect color (0, 0.25, 0.5, 0.75), blur 4.5, distance 3, direction 0.5, scale (1, -1.5), skew (0, 0.25), Bottom, rotate True",
                new OuterShadowEffect(color, 4.5f, 3f, 0.5f, 1f, -1.5f, 0f, 0.25f).ToString());
            Assert.AreEqual(
                "InnerShadowEffect color (0, 0.25, 0.5, 0.75), blur 1.5, distance 2, direction 0.25",
                new InnerShadowEffect(color, 1.5f, 2f, 0.25f).ToString());
            Assert.AreEqual("GlowEffect color (0, 0.25, 0.5, 0.75), radius 8.5", new GlowEffect(color, 8.5f).ToString());
            Assert.AreEqual("SoftEdgeEffect radius 2.5", new SoftEdgeEffect(2.5f).ToString());
            Assert.AreEqual("BlurEffect radius 6.5, grow True", new BlurEffect(6.5f, true).ToString());
            Assert.AreEqual("FillOverlayEffect paint 3, Multiply", new FillOverlayEffect(new PaintId(3), BlendMode.Multiply).ToString());
            Assert.AreEqual(
                "ReflectionEffect blur 0.5, opacity 0.5 to 0, position 0 to 0.75, distance 1.5, direction 0, fade 1.5, scale (1, -1), skew (0, 0), Bottom, rotate False",
                new ReflectionEffect(0.5f, 0.5f, 0f, 0f, 0.75f, 1.5f, 0f, 1.5f, 1f, -1f, 0f, 0f, EffectAlignment.Bottom, false).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static void AddOuterShadowRows(List<(string Name, string Param, Func<Effect> Create)> rows)
    {
        static OuterShadowEffect Make(
            ColorF? color = null,
            float blur = 1f,
            float distance = 1f,
            float direction = 0f,
            float scaleX = 1f,
            float scaleY = 1f,
            float skewX = 0f,
            float skewY = 0f,
            EffectAlignment alignment = EffectAlignment.Bottom)
        {
            return new OuterShadowEffect(color ?? s_color, blur, distance, direction, scaleX, scaleY, skewX, skewY, alignment);
        }

        AddColorRows(rows, "OuterShadow", "color", c => Make(color: c));
        AddNonNegativeRows(rows, "OuterShadow", "blurRadius", v => Make(blur: v));
        AddNonNegativeRows(rows, "OuterShadow", "distance", v => Make(distance: v));
        AddFiniteRows(rows, "OuterShadow", "direction", v => Make(direction: v));
        AddNonZeroRows(rows, "OuterShadow", "scaleX", v => Make(scaleX: v));
        AddNonZeroRows(rows, "OuterShadow", "scaleY", v => Make(scaleY: v));
        AddFiniteRows(rows, "OuterShadow", "skewX", v => Make(skewX: v));
        AddFiniteRows(rows, "OuterShadow", "skewY", v => Make(skewY: v));
        AddAlignmentRows(rows, "OuterShadow", "alignment", a => Make(alignment: a));
    }

    private static void AddInnerShadowRows(List<(string Name, string Param, Func<Effect> Create)> rows)
    {
        AddColorRows(rows, "InnerShadow", "color", c => new InnerShadowEffect(c, 1f, 1f, 0f));
        AddNonNegativeRows(rows, "InnerShadow", "blurRadius", v => new InnerShadowEffect(s_color, v, 1f, 0f));
        AddNonNegativeRows(rows, "InnerShadow", "distance", v => new InnerShadowEffect(s_color, 1f, v, 0f));
        AddFiniteRows(rows, "InnerShadow", "direction", v => new InnerShadowEffect(s_color, 1f, 1f, v));
    }

    private static void AddGlowRows(List<(string Name, string Param, Func<Effect> Create)> rows)
    {
        AddColorRows(rows, "Glow", "color", c => new GlowEffect(c, 1f));
        AddNonNegativeRows(rows, "Glow", "radius", v => new GlowEffect(s_color, v));
    }

    private static void AddSoftEdgeRows(List<(string Name, string Param, Func<Effect> Create)> rows)
    {
        AddNonNegativeRows(rows, "SoftEdge", "radius", v => new SoftEdgeEffect(v));
    }

    private static void AddBlurRows(List<(string Name, string Param, Func<Effect> Create)> rows)
    {
        AddNonNegativeRows(rows, "Blur", "radius", v => new BlurEffect(v, true));
    }

    private static void AddReflectionRows(List<(string Name, string Param, Func<Effect> Create)> rows)
    {
        static ReflectionEffect Make(
            float blur = 1f,
            float startOpacity = 0.5f,
            float endOpacity = 0f,
            float startPosition = 0f,
            float endPosition = 1f,
            float distance = 1f,
            float direction = 0f,
            float fade = 0f,
            float scaleX = 1f,
            float scaleY = 1f,
            float skewX = 0f,
            float skewY = 0f,
            EffectAlignment alignment = EffectAlignment.Bottom)
        {
            return new ReflectionEffect(blur, startOpacity, endOpacity, startPosition, endPosition, distance, direction, fade, scaleX, scaleY, skewX, skewY, alignment);
        }

        AddNonNegativeRows(rows, "Reflection", "blurRadius", v => Make(blur: v));
        AddUnitRows(rows, "Reflection", "startOpacity", v => Make(startOpacity: v));
        AddUnitRows(rows, "Reflection", "endOpacity", v => Make(endOpacity: v));
        AddUnitRows(rows, "Reflection", "startPosition", v => Make(startPosition: v));
        AddUnitRows(rows, "Reflection", "endPosition", v => Make(endPosition: v));
        AddNonNegativeRows(rows, "Reflection", "distance", v => Make(distance: v));
        AddFiniteRows(rows, "Reflection", "direction", v => Make(direction: v));
        AddFiniteRows(rows, "Reflection", "fadeDirection", v => Make(fade: v));
        AddNonZeroRows(rows, "Reflection", "scaleX", v => Make(scaleX: v));
        AddNonZeroRows(rows, "Reflection", "scaleY", v => Make(scaleY: v));
        AddFiniteRows(rows, "Reflection", "skewX", v => Make(skewX: v));
        AddFiniteRows(rows, "Reflection", "skewY", v => Make(skewY: v));
        AddAlignmentRows(rows, "Reflection", "alignment", a => Make(alignment: a));
    }

    private static void AddFillOverlayRows(List<(string Name, string Param, Func<Effect> Create)> rows)
    {
        rows.Add(("FillOverlay paint -1", "paint", () => new FillOverlayEffect(new PaintId(-1))));
        rows.Add(("FillOverlay paint int.MinValue", "paint", () => new FillOverlayEffect(new PaintId(int.MinValue))));
        rows.Add(("FillOverlay blend -1", "blend", () => new FillOverlayEffect(new PaintId(0), (BlendMode)(-1))));
        rows.Add(("FillOverlay blend 16", "blend", () => new FillOverlayEffect(new PaintId(0), (BlendMode)16)));
    }

    // Color: a non-finite red, green or blue component, or an alpha outside [0, 1].
    private static void AddColorRows(List<(string Name, string Param, Func<Effect> Create)> rows, string effect, string param, Func<ColorF, Effect> create)
    {
        float[] nonFinite = [float.NaN, float.PositiveInfinity, float.NegativeInfinity];
        foreach (float value in nonFinite)
        {
            rows.Add(($"{effect} {param} R {value}", param, () => create(new ColorF(value, 0f, 0f, 1f))));
            rows.Add(($"{effect} {param} G {value}", param, () => create(new ColorF(0f, value, 0f, 1f))));
            rows.Add(($"{effect} {param} B {value}", param, () => create(new ColorF(0f, 0f, value, 1f))));
            rows.Add(($"{effect} {param} A {value}", param, () => create(new ColorF(0f, 0f, 0f, value))));
        }

        rows.Add(($"{effect} {param} A -0.001", param, () => create(new ColorF(0f, 0f, 0f, -0.001f))));
        rows.Add(($"{effect} {param} A 1.001", param, () => create(new ColorF(0f, 0f, 0f, 1.001f))));
    }

    // Radii and distances: negative, NaN or infinite.
    private static void AddNonNegativeRows(List<(string Name, string Param, Func<Effect> Create)> rows, string effect, string param, Func<float, Effect> create)
    {
        float[] invalid = [-0.001f, -1f, float.MinValue, float.NegativeInfinity, float.PositiveInfinity, float.NaN];
        foreach (float value in invalid)
        {
            rows.Add(($"{effect} {param} {value}", param, () => create(value)));
        }
    }

    // Opacities and positions: outside [0, 1] or NaN.
    private static void AddUnitRows(List<(string Name, string Param, Func<Effect> Create)> rows, string effect, string param, Func<float, Effect> create)
    {
        float[] invalid = [-0.001f, 1.001f, 2f, float.NegativeInfinity, float.PositiveInfinity, float.NaN];
        foreach (float value in invalid)
        {
            rows.Add(($"{effect} {param} {value}", param, () => create(value)));
        }
    }

    // Angles: NaN or infinite.
    private static void AddFiniteRows(List<(string Name, string Param, Func<Effect> Create)> rows, string effect, string param, Func<float, Effect> create)
    {
        float[] invalid = [float.NaN, float.PositiveInfinity, float.NegativeInfinity];
        foreach (float value in invalid)
        {
            rows.Add(($"{effect} {param} {value}", param, () => create(value)));
        }
    }

    // Scale factors: zero (both signs), NaN or infinite.
    private static void AddNonZeroRows(List<(string Name, string Param, Func<Effect> Create)> rows, string effect, string param, Func<float, Effect> create)
    {
        float[] invalid = [0f, -0f, float.NaN, float.PositiveInfinity, float.NegativeInfinity];
        foreach (float value in invalid)
        {
            rows.Add(($"{effect} {param} {value}", param, () => create(value)));
        }
    }

    private static void AddAlignmentRows(List<(string Name, string Param, Func<Effect> Create)> rows, string effect, string param, Func<EffectAlignment, Effect> create)
    {
        foreach (int value in new[] { -1, 9, 255 })
        {
            rows.Add(($"{effect} {param} {value}", param, () => create((EffectAlignment)value)));
        }
    }
}
