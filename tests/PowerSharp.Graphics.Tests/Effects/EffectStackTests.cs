// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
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
[Requirement("FR-DLS-045")]
public sealed class EffectStackTests
{
    private static readonly ColorF s_color = new(0f, 0f, 0f, 0.5f);

    [TestMethod]
    public void Empty_HasNoEffects()
    {
        Assert.AreEqual(0, EffectStack.Empty.Count);
        Assert.IsTrue(EffectStack.Empty.IsEmpty);
        Assert.IsTrue(EffectStack.Empty.AsSpan().IsEmpty);
        Assert.AreEqual("EffectStack []", EffectStack.Empty.ToString());
        Assert.IsEmpty(EffectStack.Empty);
    }

    [TestMethod]
    public void Create_OfNothing_ReturnsTheEmptyStack()
    {
        Assert.AreSame(EffectStack.Empty, EffectStack.Create());
        Assert.AreSame(EffectStack.Empty, EffectStack.Create(Array.Empty<Effect>()));
        Assert.AreSame(EffectStack.Empty, EffectStack.Create(new List<Effect>()));
        Assert.AreSame(EffectStack.Empty, EffectStack.Create(ReadOnlySpan<Effect>.Empty));
    }

    [TestMethod]
    public void Create_KeepsTheEffectsInTheGivenOrder()
    {
        var blur = new BlurEffect(2f, true);
        var glow = new GlowEffect(s_color, 4f);
        var soft = new SoftEdgeEffect(1f);

        var fromParams = EffectStack.Create(glow, soft, blur);
        var fromList = EffectStack.Create(new List<Effect> { glow, soft, blur });
        var fromSequence = EffectStack.Create(Sequence(glow, soft, blur));

        foreach (EffectStack stack in new[] { fromParams, fromList, fromSequence })
        {
            Assert.AreEqual(3, stack.Count);
            Assert.IsFalse(stack.IsEmpty);
            Assert.AreSame(glow, stack[0]);
            Assert.AreSame(soft, stack[1]);
            Assert.AreSame(blur, stack[2]);
            Assert.AreEqual(fromParams, stack);
        }

        Assert.AreEqual(EffectKind.Glow, fromParams.AsSpan()[0].Kind);
        Assert.AreEqual(EffectKind.SoftEdge, fromParams.AsSpan()[1].Kind);
        Assert.AreEqual(EffectKind.Blur, fromParams.AsSpan()[2].Kind);
    }

    [TestMethod]
    public void Create_CopiesTheGivenList()
    {
        var first = new SoftEdgeEffect(1f);
        var second = new SoftEdgeEffect(2f);
        Effect[] array = [first, second];
        var list = new List<Effect> { first, second };

        var fromArray = EffectStack.Create(array);
        var fromList = EffectStack.Create(list);
        array[0] = second;
        list.Clear();

        Assert.AreSame(first, fromArray[0]);
        Assert.AreEqual(2, fromList.Count);
        Assert.AreSame(first, fromList[0]);
    }

    [TestMethod]
    public void Create_RejectsANullEffect()
    {
        Effect?[] withNull = [new SoftEdgeEffect(1f), null, new SoftEdgeEffect(2f)];

        ArgumentException fromArray = Assert.ThrowsExactly<ArgumentException>(() => EffectStack.Create(withNull!));
        Assert.AreEqual("effects", fromArray.ParamName);
        StringAssert.Contains(fromArray.Message, "position 1");
        ArgumentException fromList = Assert.ThrowsExactly<ArgumentException>(() => EffectStack.Create(new List<Effect?>(withNull)!));
        Assert.AreEqual("effects", fromList.ParamName);
        StringAssert.Contains(fromList.Message, "position 1");
        ArgumentNullException fromNull = Assert.ThrowsExactly<ArgumentNullException>(() => EffectStack.Create((IEnumerable<Effect>)null!));
        Assert.AreEqual("effects", fromNull.ParamName);
        Assert.ThrowsExactly<ArgumentNullException>(() => EffectStack.Empty.Add(null!));
    }

    [TestMethod]
    public void Add_ReturnsANewStackAndLeavesTheOldOneUnchanged()
    {
        var soft = new SoftEdgeEffect(1f);
        var glow = new GlowEffect(s_color, 2f);
        EffectStack one = EffectStack.Empty.Add(soft);
        EffectStack two = one.Add(glow);

        Assert.AreEqual(0, EffectStack.Empty.Count);
        Assert.AreEqual(1, one.Count);
        Assert.AreEqual(2, two.Count);
        Assert.AreSame(soft, two[0]);
        Assert.AreSame(glow, two[1]);
        Assert.AreEqual(EffectStack.Create(soft, glow), two);
    }

    [TestMethod]
    public void Indexer_RejectsPositionsOutsideTheStack()
    {
        var stack = EffectStack.Create(new SoftEdgeEffect(1f));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => stack[-1]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => stack[1]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => EffectStack.Empty[0]);
    }

    [TestMethod]
    public void Enumeration_ListsTheEffectsInOrder()
    {
        var soft = new SoftEdgeEffect(1f);
        var blur = new BlurEffect(2f, false);
        var stack = EffectStack.Create(blur, soft);

        var seen = new List<Effect>();
        foreach (Effect effect in stack)
        {
            seen.Add(effect);
        }

        CollectionAssert.AreEqual(new Effect[] { blur, soft }, seen);

        Assert.AreEqual(2, ((IReadOnlyCollection<Effect>)stack).Count);
        Assert.AreSame(soft, ((IReadOnlyList<Effect>)stack)[1]);

        var untyped = new List<object?>();
        IEnumerator enumerator = ((IEnumerable)stack).GetEnumerator();
        while (enumerator.MoveNext())
        {
            untyped.Add(enumerator.Current);
        }

        CollectionAssert.AreEqual(new object[] { blur, soft }, untyped);
    }

    [TestMethod]
    public void Equality_IsStructuralAndDependsOnOrder()
    {
        var first = EffectStack.Create(new GlowEffect(s_color, 4f), new SoftEdgeEffect(1f));
        var same = EffectStack.Create(new GlowEffect(s_color, 4f), new SoftEdgeEffect(1f));
        var reordered = EffectStack.Create(new SoftEdgeEffect(1f), new GlowEffect(s_color, 4f));
        var shorter = EffectStack.Create(new GlowEffect(s_color, 4f));
        EffectStack longer = first.Add(new BlurEffect(1f, true));
        var differentField = EffectStack.Create(new GlowEffect(s_color, 5f), new SoftEdgeEffect(1f));

        Assert.AreEqual(first, same);
        Assert.IsTrue(first == same);
        Assert.IsTrue(first.Equals((object)same));
        Assert.AreEqual(first.GetHashCode(), same.GetHashCode());
        Assert.IsTrue(first.Equals(first));

        foreach (EffectStack other in new[] { reordered, shorter, longer, differentField, EffectStack.Empty })
        {
            Assert.AreNotEqual(first, other);
            Assert.IsTrue(first != other);
            Assert.IsFalse(first.Equals((object)other));
        }

        Assert.IsFalse(first.Equals(null));
        Assert.IsFalse(first.Equals((object)"stack"));
        Assert.IsFalse(first == null);
        Assert.IsTrue(first != null);
        Assert.IsTrue((EffectStack?)null == null);
        Assert.AreEqual(EffectStack.Empty, EffectStack.Create());
        Assert.AreNotEqual(EffectStack.Create(new SoftEdgeEffect(1f)), EffectStack.Create(new SoftEdgeEffect(1f), new SoftEdgeEffect(1f)));
    }

    [TestMethod]
    public void AStackMayHoldSeveralEffectsOfOneKind()
    {
        var stack = EffectStack.Create(new GlowEffect(s_color, 1f), new GlowEffect(s_color, 2f));

        Assert.AreEqual(2, stack.Count);
        Assert.AreNotEqual(stack[0], stack[1]);
    }

    [TestMethod]
    public void AFullStackHoldsEveryEffectKind()
    {
        EffectStack stack = CreateFullStack();

        Assert.AreEqual(7, stack.Count);
        for (int i = 0; i < stack.Count; i++)
        {
            Assert.AreEqual((EffectKind)i, stack[i].Kind);
        }
    }

    [TestMethod]
    public void Layers_TreatAnEmptyStackLikeNoStack_AndAFilledStackAsNotPassThrough()
    {
        Assert.IsTrue(new LayerParams(1f, effects: EffectStack.Empty).IsPassThrough);
        Assert.IsFalse(new LayerParams(1f, effects: EffectStack.Create(new BlurEffect(1f, false))).IsPassThrough);
        Assert.AreEqual(new LayerParams(1f, effects: CreateFullStack()), new LayerParams(1f, effects: CreateFullStack()));
        Assert.AreNotEqual(new LayerParams(1f, effects: CreateFullStack()), new LayerParams(1f, effects: CreateFullStack().Add(new SoftEdgeEffect(1f))));
    }

    [TestMethod]
    public void ToString_ListsTheEffectsWithTheInvariantCulture()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var stack = EffectStack.Create(new GlowEffect(new ColorF(1f, 0f, 0f, 0.5f), 4.5f), new SoftEdgeEffect(2.5f));

            Assert.AreEqual("EffectStack [GlowEffect color (1, 0, 0, 0.5), radius 4.5; SoftEdgeEffect radius 2.5]", stack.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static EffectStack CreateFullStack()
    {
        return EffectStack.Create(
            new OuterShadowEffect(s_color, 4f, 3f, 0.75f),
            new InnerShadowEffect(s_color, 2f, 1f, 3f),
            new GlowEffect(s_color, 8f),
            new SoftEdgeEffect(5f),
            new ReflectionEffect(0.5f, 0.6f, 0.1f, 0f, 1f, 2f, 0f, 1.5f, 1f, -1f),
            new BlurEffect(6f, true),
            new FillOverlayEffect(new PaintId(0), BlendMode.Multiply));
    }

    private static IEnumerable<Effect> Sequence(params Effect[] effects)
    {
        foreach (Effect effect in effects)
        {
            yield return effect;
        }
    }
}
