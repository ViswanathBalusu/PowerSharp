// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Effects;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-043")]
[Requirement("IR-DLS-001")]
public sealed class EffectEqualityTests
{
    private static readonly ColorF s_color = new(0.2f, 0.4f, 0.6f, 0.5f);

    [TestMethod]
    public void EqualEffects_AreEqualAndHaveEqualHashCodes()
    {
        foreach ((Effect first, Effect second) in CreatePairs())
        {
            Assert.AreNotSame(first, second);
            Assert.AreEqual(first, second, first.ToString());
            Assert.IsTrue(first == second, first.ToString());
            Assert.IsFalse(first != second, first.ToString());
            Assert.IsTrue(first.Equals(second), first.ToString());
            Assert.AreEqual(first.GetHashCode(), second.GetHashCode(), first.ToString());
            Assert.AreEqual(first.ToString(), second.ToString());
        }
    }

    [TestMethod]
    public void EffectsThatDifferInOneField_AreNotEqual()
    {
        foreach ((string name, Effect left, Effect right) in CreateDifferingPairs())
        {
            Assert.AreNotEqual(left, right, name);
            Assert.IsFalse(left == right, name);
            Assert.IsTrue(left != right, name);
            Assert.IsFalse(left.Equals(right), name);
            Assert.IsFalse(right.Equals(left), name);
        }
    }

    [TestMethod]
    public void EffectsOfDifferentKinds_AreNotEqual()
    {
        Effect[] effects =
        [
            new OuterShadowEffect(s_color, 1f, 1f, 0f),
            new InnerShadowEffect(s_color, 1f, 1f, 0f),
            new GlowEffect(s_color, 1f),
            new SoftEdgeEffect(1f),
            new ReflectionEffect(1f, 1f, 0f, 0f, 1f, 1f, 0f, 0f),
            new BlurEffect(1f, true),
            new FillOverlayEffect(new PaintId(1)),
        ];

        for (int i = 0; i < effects.Length; i++)
        {
            Assert.AreEqual((EffectKind)i, effects[i].Kind);
            Assert.IsFalse(effects[i].Equals(null));
            Assert.IsFalse(effects[i].Equals((object)"effect"));
            for (int j = 0; j < effects.Length; j++)
            {
                Assert.AreEqual(i == j, effects[i].Equals(effects[j]), $"{i} vs {j}");
            }
        }

    }

    [TestMethod]
    public void PositiveAndNegativeZero_AreEqualWithEqualHashCodes()
    {
        var positive = new OuterShadowEffect(s_color, 0f, 0f, 0f, skewX: 0f);
        var negative = new OuterShadowEffect(s_color, -0f, -0f, -0f, skewX: -0f);

        Assert.AreEqual(positive, negative);
        Assert.AreEqual(positive.GetHashCode(), negative.GetHashCode());
        Assert.AreEqual(new SoftEdgeEffect(0f), new SoftEdgeEffect(-0f));
        Assert.AreEqual(new SoftEdgeEffect(0f).GetHashCode(), new SoftEdgeEffect(-0f).GetHashCode());
    }

    [TestMethod]
    public void Effects_AreImmutable()
    {
        Type[] types =
        [
            typeof(Effect),
            typeof(OuterShadowEffect),
            typeof(InnerShadowEffect),
            typeof(GlowEffect),
            typeof(SoftEdgeEffect),
            typeof(ReflectionEffect),
            typeof(BlurEffect),
            typeof(FillOverlayEffect),
            typeof(EffectStack),
            typeof(EffectKind),
            typeof(EffectAlignment),
        ];

        foreach (Type type in types)
        {
            ImmutabilityAssert.IsImmutable(type);
        }
    }

    [TestMethod]
    public void Effects_AreSealedRecordsOfAClosedHierarchy()
    {
        Type[] sealedTypes =
        [
            typeof(OuterShadowEffect),
            typeof(InnerShadowEffect),
            typeof(GlowEffect),
            typeof(SoftEdgeEffect),
            typeof(ReflectionEffect),
            typeof(BlurEffect),
            typeof(FillOverlayEffect),
        ];

        foreach (Type type in sealedTypes)
        {
            Assert.IsTrue(type.IsSealed, type.Name);
            Assert.AreSame(typeof(Effect), type.BaseType, type.Name);
            Assert.IsNotNull(type.GetMethod("<Clone>$"), type.Name + " is a record");
        }

        Assert.IsTrue(typeof(Effect).IsAbstract);
        System.Reflection.ConstructorInfo? constructor = typeof(Effect).GetConstructor(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, Type.EmptyTypes);
        Assert.IsNotNull(constructor);
        Assert.IsTrue(constructor.IsFamilyAndAssembly, "The parameterless constructor of the base record must be private protected.");
    }

    private static List<(Effect First, Effect Second)> CreatePairs()
    {
        return
        [
            (new OuterShadowEffect(s_color, 4f, 3f, 0.75f, 0.9f, -0.8f, 0.1f, -0.2f, EffectAlignment.TopRight, false), new OuterShadowEffect(s_color, 4f, 3f, 0.75f, 0.9f, -0.8f, 0.1f, -0.2f, EffectAlignment.TopRight, false)),
            (new InnerShadowEffect(s_color, 2f, 1f, 3f), new InnerShadowEffect(s_color, 2f, 1f, 3f)),
            (new GlowEffect(s_color, 8f), new GlowEffect(s_color, 8f)),
            (new SoftEdgeEffect(5f), new SoftEdgeEffect(5f)),
            (new ReflectionEffect(0.5f, 0.6f, 0.1f, 0.05f, 0.95f, 2f, 1.5f, 1.25f, 1.1f, -1f, 0.3f, -0.3f, EffectAlignment.Top, false), new ReflectionEffect(0.5f, 0.6f, 0.1f, 0.05f, 0.95f, 2f, 1.5f, 1.25f, 1.1f, -1f, 0.3f, -0.3f, EffectAlignment.Top, false)),
            (new BlurEffect(6f, true), new BlurEffect(6f, true)),
            (new FillOverlayEffect(new PaintId(3), BlendMode.Multiply), new FillOverlayEffect(new PaintId(3), BlendMode.Multiply)),
        ];
    }

    private static List<(string Name, Effect Left, Effect Right)> CreateDifferingPairs()
    {
        var other = new ColorF(0.2f, 0.4f, 0.6f, 0.6f);
        var rows = new List<(string, Effect, Effect)>();

        var outer = new OuterShadowEffect(s_color, 4f, 3f, 0.75f, 0.9f, 0.8f, 0.1f, 0.2f, EffectAlignment.TopRight, false);
        rows.Add(("outer color", outer, new OuterShadowEffect(other, 4f, 3f, 0.75f, 0.9f, 0.8f, 0.1f, 0.2f, EffectAlignment.TopRight, false)));
        rows.Add(("outer blur", outer, new OuterShadowEffect(s_color, 5f, 3f, 0.75f, 0.9f, 0.8f, 0.1f, 0.2f, EffectAlignment.TopRight, false)));
        rows.Add(("outer distance", outer, new OuterShadowEffect(s_color, 4f, 4f, 0.75f, 0.9f, 0.8f, 0.1f, 0.2f, EffectAlignment.TopRight, false)));
        rows.Add(("outer direction", outer, new OuterShadowEffect(s_color, 4f, 3f, 0.5f, 0.9f, 0.8f, 0.1f, 0.2f, EffectAlignment.TopRight, false)));
        rows.Add(("outer scaleX", outer, new OuterShadowEffect(s_color, 4f, 3f, 0.75f, 1f, 0.8f, 0.1f, 0.2f, EffectAlignment.TopRight, false)));
        rows.Add(("outer scaleY", outer, new OuterShadowEffect(s_color, 4f, 3f, 0.75f, 0.9f, 1f, 0.1f, 0.2f, EffectAlignment.TopRight, false)));
        rows.Add(("outer skewX", outer, new OuterShadowEffect(s_color, 4f, 3f, 0.75f, 0.9f, 0.8f, 0.3f, 0.2f, EffectAlignment.TopRight, false)));
        rows.Add(("outer skewY", outer, new OuterShadowEffect(s_color, 4f, 3f, 0.75f, 0.9f, 0.8f, 0.1f, 0.3f, EffectAlignment.TopRight, false)));
        rows.Add(("outer alignment", outer, new OuterShadowEffect(s_color, 4f, 3f, 0.75f, 0.9f, 0.8f, 0.1f, 0.2f, EffectAlignment.Top, false)));
        rows.Add(("outer rotate", outer, new OuterShadowEffect(s_color, 4f, 3f, 0.75f, 0.9f, 0.8f, 0.1f, 0.2f, EffectAlignment.TopRight, true)));

        var inner = new InnerShadowEffect(s_color, 2f, 1f, 3f);
        rows.Add(("inner color", inner, new InnerShadowEffect(other, 2f, 1f, 3f)));
        rows.Add(("inner blur", inner, new InnerShadowEffect(s_color, 3f, 1f, 3f)));
        rows.Add(("inner distance", inner, new InnerShadowEffect(s_color, 2f, 2f, 3f)));
        rows.Add(("inner direction", inner, new InnerShadowEffect(s_color, 2f, 1f, 2f)));

        rows.Add(("glow color", new GlowEffect(s_color, 8f), new GlowEffect(other, 8f)));
        rows.Add(("glow radius", new GlowEffect(s_color, 8f), new GlowEffect(s_color, 9f)));
        rows.Add(("soft edge radius", new SoftEdgeEffect(5f), new SoftEdgeEffect(6f)));
        rows.Add(("blur radius", new BlurEffect(6f, true), new BlurEffect(7f, true)));
        rows.Add(("blur grow", new BlurEffect(6f, true), new BlurEffect(6f, false)));
        rows.Add(("overlay paint", new FillOverlayEffect(new PaintId(3), BlendMode.Multiply), new FillOverlayEffect(new PaintId(4), BlendMode.Multiply)));
        rows.Add(("overlay blend", new FillOverlayEffect(new PaintId(3), BlendMode.Multiply), new FillOverlayEffect(new PaintId(3), BlendMode.Screen)));

        var reflection = new ReflectionEffect(0.5f, 0.6f, 0.1f, 0.05f, 0.95f, 2f, 1.5f, 1.25f, 1.1f, -1f, 0.3f, -0.3f, EffectAlignment.Top, false);
        rows.Add(("reflection blur", reflection, new ReflectionEffect(0.6f, 0.6f, 0.1f, 0.05f, 0.95f, 2f, 1.5f, 1.25f, 1.1f, -1f, 0.3f, -0.3f, EffectAlignment.Top, false)));
        rows.Add(("reflection startOpacity", reflection, new ReflectionEffect(0.5f, 0.7f, 0.1f, 0.05f, 0.95f, 2f, 1.5f, 1.25f, 1.1f, -1f, 0.3f, -0.3f, EffectAlignment.Top, false)));
        rows.Add(("reflection endOpacity", reflection, new ReflectionEffect(0.5f, 0.6f, 0.2f, 0.05f, 0.95f, 2f, 1.5f, 1.25f, 1.1f, -1f, 0.3f, -0.3f, EffectAlignment.Top, false)));
        rows.Add(("reflection startPosition", reflection, new ReflectionEffect(0.5f, 0.6f, 0.1f, 0.06f, 0.95f, 2f, 1.5f, 1.25f, 1.1f, -1f, 0.3f, -0.3f, EffectAlignment.Top, false)));
        rows.Add(("reflection endPosition", reflection, new ReflectionEffect(0.5f, 0.6f, 0.1f, 0.05f, 0.9f, 2f, 1.5f, 1.25f, 1.1f, -1f, 0.3f, -0.3f, EffectAlignment.Top, false)));
        rows.Add(("reflection distance", reflection, new ReflectionEffect(0.5f, 0.6f, 0.1f, 0.05f, 0.95f, 3f, 1.5f, 1.25f, 1.1f, -1f, 0.3f, -0.3f, EffectAlignment.Top, false)));
        rows.Add(("reflection direction", reflection, new ReflectionEffect(0.5f, 0.6f, 0.1f, 0.05f, 0.95f, 2f, 1.6f, 1.25f, 1.1f, -1f, 0.3f, -0.3f, EffectAlignment.Top, false)));
        rows.Add(("reflection fade", reflection, new ReflectionEffect(0.5f, 0.6f, 0.1f, 0.05f, 0.95f, 2f, 1.5f, 1.3f, 1.1f, -1f, 0.3f, -0.3f, EffectAlignment.Top, false)));
        rows.Add(("reflection scaleX", reflection, new ReflectionEffect(0.5f, 0.6f, 0.1f, 0.05f, 0.95f, 2f, 1.5f, 1.25f, 1.2f, -1f, 0.3f, -0.3f, EffectAlignment.Top, false)));
        rows.Add(("reflection scaleY", reflection, new ReflectionEffect(0.5f, 0.6f, 0.1f, 0.05f, 0.95f, 2f, 1.5f, 1.25f, 1.1f, 1f, 0.3f, -0.3f, EffectAlignment.Top, false)));
        rows.Add(("reflection skewX", reflection, new ReflectionEffect(0.5f, 0.6f, 0.1f, 0.05f, 0.95f, 2f, 1.5f, 1.25f, 1.1f, -1f, 0.4f, -0.3f, EffectAlignment.Top, false)));
        rows.Add(("reflection skewY", reflection, new ReflectionEffect(0.5f, 0.6f, 0.1f, 0.05f, 0.95f, 2f, 1.5f, 1.25f, 1.1f, -1f, 0.3f, -0.4f, EffectAlignment.Top, false)));
        rows.Add(("reflection alignment", reflection, new ReflectionEffect(0.5f, 0.6f, 0.1f, 0.05f, 0.95f, 2f, 1.5f, 1.25f, 1.1f, -1f, 0.3f, -0.3f, EffectAlignment.Bottom, false)));
        rows.Add(("reflection rotate", reflection, new ReflectionEffect(0.5f, 0.6f, 0.1f, 0.05f, 0.95f, 2f, 1.5f, 1.25f, 1.1f, -1f, 0.3f, -0.3f, EffectAlignment.Top, true)));

        return rows;
    }
}
