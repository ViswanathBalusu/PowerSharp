// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Effects;

// The expected order is written out from spec 03 section 4.5: soft edge, blur, inner shadow and fill overlay act on the content;
// then the output layers bottom to top are reflection, outer shadow, glow, and the content is on top.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-041")]
public sealed class EffectCompositionPlanTests
{
    private static readonly ColorF s_color = new(0f, 0f, 0f, 0.5f);

    private static readonly EffectKind[] s_expectedOrder =
    [
        EffectKind.SoftEdge,
        EffectKind.Blur,
        EffectKind.InnerShadow,
        EffectKind.FillOverlay,
        EffectKind.Reflection,
        EffectKind.OuterShadow,
        EffectKind.Glow,
    ];

    private static Effect Make(EffectKind kind)
    {
        return kind switch
        {
            EffectKind.SoftEdge => new SoftEdgeEffect(2f),
            EffectKind.Blur => new BlurEffect(3f, true),
            EffectKind.InnerShadow => new InnerShadowEffect(s_color, 2f, 1f, 0.5f),
            EffectKind.FillOverlay => new FillOverlayEffect(new PaintId(1), BlendMode.Multiply),
            EffectKind.Reflection => new ReflectionEffect(1f, 0.5f, 0f, 0f, 1f, 0f, 1.5f, 1.5f, 1f, -1f),
            EffectKind.OuterShadow => new OuterShadowEffect(s_color, 4f, 5f, 0.7f),
            EffectKind.Glow => new GlowEffect(s_color, 6f),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    private static void AssertPlan(EffectCompositionPlan plan, Effect[] expectedEffects, string message = "")
    {
        // Expected passes: the given effects, then the content.
        Assert.AreEqual(expectedEffects.Length + 1, plan.Count, message);
        for (int i = 0; i < expectedEffects.Length; i++)
        {
            Assert.AreSame(expectedEffects[i], plan[i].Effect, message + " pass " + i);
            Assert.IsFalse(plan[i].IsContent, message);
        }

        Assert.IsTrue(plan[^1].IsContent, message);
        Assert.IsNull(plan[^1].Effect, message);
        Assert.AreEqual(EffectPassStage.Content, plan[^1].Stage, message);
    }

    private static IEnumerable<Effect[]> Permutations(Effect[] items)
    {
        // Heap's algorithm; yields a copy of every arrangement.
        int[] counters = new int[items.Length];
        var work = (Effect[])items.Clone();
        yield return (Effect[])work.Clone();
        int i = 1;
        while (i < work.Length)
        {
            if (counters[i] < i)
            {
                int swapWith = i % 2 == 0 ? 0 : counters[i];
                (work[swapWith], work[i]) = (work[i], work[swapWith]);
                yield return (Effect[])work.Clone();
                counters[i]++;
                i = 1;
            }
            else
            {
                counters[i] = 0;
                i++;
            }
        }
    }

    [TestMethod]
    public void Create_NullOrEmptyStack_HasOnlyTheContentPass()
    {
        foreach (EffectCompositionPlan plan in new[] { EffectCompositionPlan.Create(null), EffectCompositionPlan.Create(EffectStack.Empty) })
        {
            Assert.AreEqual(1, plan.Count);
            Assert.IsTrue(plan.IsContentOnly);
            Assert.IsTrue(plan[0].IsContent);
            Assert.IsNull(plan[0].Effect);
            Assert.AreEqual("EffectCompositionPlan [content]", plan.ToString());
        }
    }

    [TestMethod]
    public void Create_FullStackInSpecOrder_FollowsTheCompositionOrder()
    {
        Effect[] effects = s_expectedOrder.Select(Make).ToArray();

        var plan = EffectCompositionPlan.Create(EffectStack.Create(effects));

        AssertPlan(plan, effects);
        Assert.IsFalse(plan.IsContentOnly);
        Assert.AreEqual(8, plan.Count);
    }

    [TestMethod]
    public void Create_Passes_HaveTheStagesOfTheSpec()
    {
        Effect[] effects = s_expectedOrder.Select(Make).ToArray();
        EffectPassStage[] expected =
        [
            EffectPassStage.ContentFilter,
            EffectPassStage.ContentFilter,
            EffectPassStage.ContentFilter,
            EffectPassStage.ContentFilter,
            EffectPassStage.OutputLayer,
            EffectPassStage.OutputLayer,
            EffectPassStage.OutputLayer,
            EffectPassStage.Content,
        ];

        var plan = EffectCompositionPlan.Create(EffectStack.Create(effects));

        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], plan[i].Stage, "pass " + i);
        }

        Assert.AreEqual(EffectKind.SoftEdge, plan[0].Effect!.Kind);
        Assert.AreEqual(EffectKind.Glow, plan[6].Effect!.Kind);
    }

    [TestMethod]
    public void Create_EveryPermutationOfAFullStack_GivesTheSamePlan()
    {
        Effect[] effects = s_expectedOrder.Select(Make).ToArray();
        var expected = EffectCompositionPlan.Create(EffectStack.Create(effects));
        int count = 0;

        foreach (Effect[] permutation in Permutations(Enumerable.Reverse(effects).ToArray()))
        {
            var plan = EffectCompositionPlan.Create(EffectStack.Create(permutation));

            Assert.AreEqual(expected, plan, string.Join(", ", permutation.Select(e => e.Kind)));
            Assert.AreEqual(expected.GetHashCode(), plan.GetHashCode());
            AssertPlan(plan, effects);
            count++;
        }

        Assert.AreEqual(5040, count, "7! arrangements");
    }

    [TestMethod]
    public void Create_EverySubsetOfTheEffects_OmitsTheMissingOnesAndKeepsTheOrder()
    {
        Effect[] all = s_expectedOrder.Select(Make).ToArray();

        for (int mask = 0; mask < (1 << all.Length); mask++)
        {
            Effect[] chosen = all.Where((_, index) => (mask & (1 << index)) != 0).ToArray();
            Effect[] reversed = Enumerable.Reverse(chosen).ToArray();

            AssertPlan(EffectCompositionPlan.Create(EffectStack.Create(chosen)), chosen, "mask " + mask);
            AssertPlan(EffectCompositionPlan.Create(EffectStack.Create(reversed)), chosen, "reversed mask " + mask);
        }
    }

    [TestMethod]
    public void Create_ShadowAndReflectionBeforeBlurInTheStack_StillDrawTheBlurFirst()
    {
        Effect glow = Make(EffectKind.Glow);
        Effect shadow = Make(EffectKind.OuterShadow);
        Effect blur = Make(EffectKind.Blur);

        var plan = EffectCompositionPlan.Create(EffectStack.Create(glow, shadow, blur));

        AssertPlan(plan, [blur, shadow, glow]);
        Assert.AreEqual("EffectCompositionPlan [" + blur + "; " + shadow + "; " + glow + "; content]", plan.ToString());
    }

    [TestMethod]
    public void Create_SeveralEffectsOfOneKind_KeepTheirRelativeOrderAtTheSlotOfTheirKind()
    {
        var blur1 = new BlurEffect(1f, true);
        var blur2 = new BlurEffect(2f, false);
        var glow = new GlowEffect(s_color, 5f);
        var shadowA = new OuterShadowEffect(s_color, 1f, 1f, 0f);
        var shadowB = new OuterShadowEffect(s_color, 2f, 2f, 0f);
        var soft = new SoftEdgeEffect(3f);

        var plan = EffectCompositionPlan.Create(EffectStack.Create(shadowB, blur2, glow, shadowA, soft, blur1));

        AssertPlan(plan, [soft, blur2, blur1, shadowB, shadowA, glow]);
    }

    [TestMethod]
    public void Create_PassesShareTheEffectsOfTheStack()
    {
        Effect glow = Make(EffectKind.Glow);

        var plan = EffectCompositionPlan.Create(EffectStack.Create(glow));

        Assert.AreSame(glow, plan[0].Effect);
        Assert.AreEqual(EffectPassStage.OutputLayer, plan[0].Stage);
    }

    [TestMethod]
    public void Plan_ComparesByValue()
    {
        Effect[] effects = [new SoftEdgeEffect(2f), new GlowEffect(s_color, 4f)];
        var a = EffectCompositionPlan.Create(EffectStack.Create(effects));
        var b = EffectCompositionPlan.Create(EffectStack.Create(new SoftEdgeEffect(2f), new GlowEffect(s_color, 4f)));
        var other = EffectCompositionPlan.Create(EffectStack.Create(new SoftEdgeEffect(3f), new GlowEffect(s_color, 4f)));
        var fewer = EffectCompositionPlan.Create(EffectStack.Create(new SoftEdgeEffect(2f)));

        Assert.AreEqual(a, b);
        Assert.IsTrue(a == b);
        Assert.IsTrue(a.Equals((object)b));
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(a, other);
        Assert.IsTrue(a != other);
        Assert.AreNotEqual(a, fewer);
        Assert.IsFalse(a.Equals(null));
        Assert.IsFalse(a.Equals((object?)"plan"));
        Assert.IsTrue((EffectCompositionPlan?)null == null);
        Assert.IsFalse(a == null);
        Assert.IsTrue(null != a);
        Assert.AreEqual(a, a);
    }

    [TestMethod]
    public void Plan_ExposesItsPassesAsAListAndASpan()
    {
        Effect[] effects = [new SoftEdgeEffect(2f), new GlowEffect(s_color, 4f)];
        var plan = EffectCompositionPlan.Create(EffectStack.Create(effects));

        Assert.AreEqual(3, plan.Count);
        Assert.AreEqual(3, plan.AsSpan().Length);
        int enumerated = 0;
        foreach (EffectPass pass in plan)
        {
            Assert.AreSame(plan[enumerated], pass);
            enumerated++;
        }

        Assert.AreEqual(3, enumerated);
        Assert.AreEqual(3, ((IEnumerable)plan).Cast<EffectPass>().Count());
        Assert.AreEqual(plan.AsSpan()[1], plan[1]);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => plan[3]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => plan[-1]);
    }

    [TestMethod]
    public void Pass_ComparesByValue()
    {
        var a = EffectCompositionPlan.Create(EffectStack.Create(new GlowEffect(s_color, 4f)));
        var b = EffectCompositionPlan.Create(EffectStack.Create(new GlowEffect(s_color, 4f)));
        var c = EffectCompositionPlan.Create(EffectStack.Create(new GlowEffect(s_color, 5f)));

        Assert.AreEqual(a[0], b[0]);
        Assert.AreEqual(a[1], b[1]);
        Assert.AreNotEqual(a[0], c[0]);
        Assert.AreNotEqual(a[0], a[1]);
    }
}
