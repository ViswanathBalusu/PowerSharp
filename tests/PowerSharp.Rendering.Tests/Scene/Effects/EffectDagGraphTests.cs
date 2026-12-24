// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Effects;

/// <summary>The graph of an <c>a:effectDag</c> (T24.24.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-183")]
public sealed class EffectDagGraphTests
{
    private static readonly DagListEffect s_glow = new(new EffectList(Glow: new Glow(ColorSpec.FromSrgb(0, 0, 0), Length.FromPoints(5))));
    private static readonly DagListEffect s_blur = new(new EffectList(Blur: new Blur(Length.FromPoints(3), true)));
    private static readonly DagEffectReference s_shape = new("fillLine");

    [TestMethod]
    public void Chain_GivesTheOutputOfAChildToTheNext()
    {
        EffectDagGraph graph = Create(EffectContainerType.Tree, s_blur, s_glow);

        Assert.AreEqual("0 Source; 1 Effect(0); 2 Effect(1); 3 Tree(2)", Describe(graph));
        Assert.AreEqual(3, graph.Root);
        Assert.AreSame(s_glow, graph.Nodes[2].Effect);
        AssertPlain(graph);
    }

    [TestMethod]
    public void Siblings_WorkOnTheSameInput()
    {
        EffectDagGraph graph = Create(EffectContainerType.Sibling, s_glow, s_blur, s_shape);

        Assert.AreEqual("0 Source; 1 Effect(0); 2 Effect(0); 3 Source; 4 Siblings(1 2 3)", Describe(graph));
        Assert.AreEqual(4, graph.Root);
        AssertPlain(graph);
    }

    /// <summary>The example of ECMA-376 with a second branch: both branches start at the shape, and the shape is above them.</summary>
    [TestMethod]
    public void TreeWithTwoBranches_JoinsThemInTheContainer()
    {
        EffectDagGraph graph = Create(
            EffectContainerType.Tree,
            Container(EffectContainerType.Sibling, null, Container(EffectContainerType.Tree, null, s_shape, s_glow), Container(EffectContainerType.Tree, null, s_blur, s_glow)),
            s_blur);

        Assert.AreEqual("0 Source; 1 Source; 2 Effect(1); 3 Tree(2); 4 Effect(0); 5 Effect(4); 6 Tree(5); 7 Siblings(3 6); 8 Effect(7); 9 Tree(8)", Describe(graph));
        Assert.AreEqual(9, graph.Root);
        AssertPlain(graph);
    }

    [TestMethod]
    public void Reference_TakesTheOutputOfTheContainerWithTheName()
    {
        // The reference comes first; the second container with the name does not count.
        EffectDagGraph graph = Create(EffectContainerType.Sibling, new DagEffectReference("a"), Container(EffectContainerType.Tree, "a", s_glow), Container(EffectContainerType.Tree, "a", s_blur));

        Assert.AreEqual("0 Source; 1 Reference(3); 2 Effect(0); 3 Tree(2); 4 Effect(0); 5 Tree(4); 6 Siblings(1 3 5)", Describe(graph));
        AssertPlain(graph);
    }

    [TestMethod]
    public void ReferenceToAContainerAroundIt_IsACycle()
    {
        Assert.IsTrue(Create(EffectContainerType.Sibling, Container(EffectContainerType.Tree, "a", s_glow, new DagEffectReference("a"))).HasCycle);
    }

    [TestMethod]
    public void ContainersThatReferToEachOther_AreACycle()
    {
        EffectDagGraph graph = Create(
            EffectContainerType.Sibling,
            Container(EffectContainerType.Tree, "a", new DagEffectReference("b"), s_glow),
            Container(EffectContainerType.Tree, "b", new DagEffectReference("a"), s_blur));

        Assert.IsTrue(graph.HasCycle);
        Assert.IsFalse(graph.HasUnsupportedNodes);
    }

    [TestMethod]
    public void OtherEffects_AreUnsupported()
    {
        DagEffect[] effects =
        [
            new DagAlphaOutset(Length.FromPoints(2)),
            new DagRelativeOffset(Ratio.One, Ratio.One),
            new DagImageEffect(new AlphaCeilingEffect()),
            new DagEffectReference("nowhere"),
            new DagEffectReference(null),
        ];
        foreach (DagEffect effect in effects)
        {
            EffectDagGraph graph = Create(EffectContainerType.Sibling, s_glow, effect);

            Assert.IsTrue(graph.HasUnsupportedNodes, effect.ToString());
            Assert.IsFalse(graph.HasCycle, effect.ToString());
            Assert.IsFalse(graph.Nodes[2].IsSupported, effect.ToString());
        }
    }

    [TestMethod]
    public void Blend_TakesItsInputAndItsContainer()
    {
        EffectDagGraph graph = Create(EffectContainerType.Tree, s_blur, new DagBlend(BlendMode.Multiply, new EffectContainer(children: [s_glow])));

        Assert.AreEqual("0 Source; 1 Effect(0); 2 Effect(1); 3 Siblings(2); 4 Effect(1 3); 5 Tree(4)", Describe(graph));
        Assert.IsTrue(graph.HasUnsupportedNodes);
        Assert.IsFalse(graph.Nodes[4].IsSupported);
    }

    [TestMethod]
    public void EmptyContainers_HaveNoEffect()
    {
        Assert.AreEqual("0 Source; 1 Siblings()", Describe(Create(EffectContainerType.Sibling)));
        Assert.AreEqual("0 Source; 1 Tree(0)", Describe(Create(EffectContainerType.Tree)));
    }

    [TestMethod]
    public void GraphThatWasNotReadCompletely_HasUnsupportedNodes()
    {
        var effects = new EffectDag(new EffectContainer(children: [s_glow]), new EffectDagSource("<a:effectDag/>", []), isComplete: false);

        Assert.IsTrue(EffectDagGraph.Create(effects).HasUnsupportedNodes);
    }

    private static void AssertPlain(EffectDagGraph graph)
    {
        Assert.IsFalse(graph.HasCycle);
        Assert.IsFalse(graph.HasUnsupportedNodes);
    }

    private static string Describe(EffectDagGraph graph)
    {
        return string.Join("; ", graph.Nodes.Select(static (node, index) => FormattableString.Invariant($"{index} {node.Kind}") + (node.Kind == EffectDagNodeKind.Source ? string.Empty : $"({string.Join(' ', node.Inputs)})")));
    }

    private static DagContainer Container(EffectContainerType type, string? name, params DagEffect[] children)
    {
        return new DagContainer(new EffectContainer(type, name, children));
    }

    private static EffectDagGraph Create(EffectContainerType type, params DagEffect[] children)
    {
        return EffectDagGraph.Create(new EffectDag(new EffectContainer(type, children: children), new EffectDagSource("<a:effectDag/>", []), isComplete: true));
    }
}
