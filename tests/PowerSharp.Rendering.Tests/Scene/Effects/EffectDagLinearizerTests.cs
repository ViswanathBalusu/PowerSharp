// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Effects;

/// <summary>Chains and trees of effects as one effect stack (T24.24.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-183")]
public sealed class EffectDagLinearizerTests
{
    private static readonly ColorSpec s_black = ColorSpec.FromSrgb(0, 0, 0);
    private static readonly EffectList s_shadow = new(OuterShadow: new OuterShadow(s_black, Length.FromPoints(2), Length.FromPoints(8), default, Ratio.One, Ratio.One, default, default, RectAlignment.Bottom, false));
    private static readonly EffectList s_glow = new(Glow: new Glow(s_black, Length.FromPoints(5)));
    private static readonly EffectList s_wideGlow = new(Glow: new Glow(s_black, Length.FromPoints(9)));
    private static readonly EffectList s_blur = new(Blur: new Blur(Length.FromPoints(3), true));
    private static readonly EffectList s_softEdge = new(SoftEdge: new SoftEdge(Length.FromPoints(4)));
    private static readonly EffectList s_all = s_shadow with { Glow = s_glow.Glow, Blur = s_blur.Blur, SoftEdge = s_softEdge.SoftEdge };
    private static readonly DagEffectReference s_shape = new("fillLine");

    public static IEnumerable<(string Name, EffectDag Graph, EffectList Expected)> LinearGraphs()
    {
        // The order of the file does not matter: a stack has an order of its own.
        yield return ("chain", Graph(EffectContainerType.Tree, Of(s_softEdge), Of(s_blur), Of(s_glow), Of(s_shadow)), s_all);
        yield return ("chain in another order", Graph(EffectContainerType.Tree, Of(s_shadow), Of(s_glow), Of(s_softEdge), Of(s_blur)), s_all);
        yield return ("chain from the shape", Graph(EffectContainerType.Tree, s_shape, Of(s_blur), Of(s_glow)), s_blur with { Glow = s_glow.Glow });
        yield return ("siblings", Graph(EffectContainerType.Sibling, Of(s_shadow), Of(s_glow), Of(s_blur), Of(s_softEdge)), s_all);
        yield return ("siblings below the shape", Graph(EffectContainerType.Sibling, Of(s_shadow), Of(s_glow), s_shape), s_shadow with { Glow = s_glow.Glow });
        yield return ("siblings in containers", Graph(EffectContainerType.Sibling, Tree(s_shape, Of(s_shadow)), Siblings(Tree(Of(s_glow))), s_shape), s_shadow with { Glow = s_glow.Glow });
        yield return ("chain of containers", Graph(EffectContainerType.Tree, Siblings(Of(s_blur)), Tree(Tree(Of(s_glow)), Of(s_shadow))), s_shadow with { Glow = s_glow.Glow, Blur = s_blur.Blur });
        yield return ("reference", Graph(EffectContainerType.Tree, Named("a", Of(s_glow)), new DagEffectReference("a"), Of(s_blur)), s_blur with { Glow = s_glow.Glow });
        yield return ("nothing", Graph(EffectContainerType.Sibling), EffectList.Empty);
    }

    public static IEnumerable<(string Name, EffectDag Graph, EffectList Expected)> OtherGraphs()
    {
        EffectList both = s_shadow with { Glow = s_glow.Glow };
        yield return ("blend", Graph(EffectContainerType.Tree, Of(s_glow), new DagBlend(BlendMode.Multiply, new EffectContainer(children: [Of(s_shadow)]))), s_glow);
        yield return ("changed opacity", Graph(EffectContainerType.Tree, Of(s_glow), new DagImageEffect(new AlphaModulateEffect(new EffectContainer(children: [Of(s_shadow)])))), s_glow);
        yield return ("other effect", Graph(EffectContainerType.Tree, new DagAlphaOutset(Length.FromPoints(2)), Of(s_glow)), s_glow);
        yield return ("two of a kind", Graph(EffectContainerType.Sibling, Of(s_glow), Of(s_wideGlow), Of(s_shadow)), both);
        yield return ("two of a kind in a chain", Graph(EffectContainerType.Tree, Of(s_wideGlow), Of(s_glow)), s_wideGlow);
        yield return ("two branches", Graph(EffectContainerType.Sibling, Tree(Of(s_blur), Of(s_glow)), Of(s_shadow)), both with { Blur = s_blur.Blur });
        yield return ("shape below an effect", Graph(EffectContainerType.Sibling, s_shape, Of(s_glow)), s_glow);
        yield return ("effect that nothing takes", Graph(EffectContainerType.Tree, Of(s_shadow), s_shape, Of(s_glow)), both);
        yield return ("fill without the line", Graph(EffectContainerType.Tree, new DagEffectReference("fill"), Of(s_glow)), s_glow);
        yield return ("reference to nothing", Graph(EffectContainerType.Sibling, Of(s_glow), new DagEffectReference("nowhere")), s_glow);
        yield return ("cycle", Graph(EffectContainerType.Sibling, Named("a", Of(s_glow), new DagEffectReference("a")), Of(s_shadow)), both);
        yield return ("effect of a container twice", Graph(EffectContainerType.Sibling, Named("a", Of(s_glow)), new DagEffectReference("a")), s_glow);
    }

    [TestMethod]
    [DynamicData(nameof(LinearGraphs))]
    public void ChainsAndIndependentSiblings_BecomeOneList(string name, EffectDag graph, EffectList expected)
    {
        LinearizedEffects linear = EffectDagLinearizer.Linearize(graph);

        Assert.AreEqual(expected, linear.Effects, name);
        Assert.IsTrue(linear.IsLinear, name);
    }

    [TestMethod]
    [DynamicData(nameof(OtherGraphs))]
    public void OtherGraphs_GiveTheirFirstSupportedEffects(string name, EffectDag graph, EffectList expected)
    {
        LinearizedEffects linear = EffectDagLinearizer.Linearize(graph);

        Assert.AreEqual(expected, linear.Effects, name);
        Assert.IsFalse(linear.IsLinear, name);
        Assert.IsFalse(linear.IsExact, name);
    }

    /// <summary>One effect below the shape, whatever is around it and however it is named, is what PowerPoint draws for the list.</summary>
    [TestMethod]
    public void OneEffectBelowTheShape_IsExact()
    {
        EffectDag[] graphs =
        [
            Graph(EffectContainerType.Sibling, Of(s_shadow), s_shape),
            Graph(EffectContainerType.Sibling, Tree(s_shape, Tree(Of(s_shadow))), Siblings(s_shape)),
            Graph(EffectContainerType.Tree, Siblings(Of(s_shadow), s_shape)),
        ];
        foreach (EffectDag graph in graphs)
        {
            Assert.AreEqual(new LinearizedEffects(s_shadow, IsLinear: true, IsExact: true), EffectDagLinearizer.Linearize(graph));
        }

        Assert.IsFalse(EffectDagLinearizer.Linearize(Graph(EffectContainerType.Sibling, Of(s_blur), s_shape)).IsExact);
    }

    [TestMethod]
    public void AGraphLikeAList_IsDrawnWithTheStackOfTheList()
    {
        Assert.AreEqual(Draw(s_shadow), Draw(Graph(EffectContainerType.Sibling, Tree(s_shape, Of(s_shadow)), s_shape)));

        // The same stack; PowerPoint shows only what the last effect gives (PS1004).
        string drawn = Draw(s_all);
        Assert.AreEqual(drawn, Draw(Graph(EffectContainerType.Tree, Of(s_softEdge), Of(s_blur), Of(s_glow), Of(s_shadow)), "PS1004"));
        Assert.Contains("SoftEdge", drawn);
    }

    [TestMethod]
    public void ABlend_IsReportedOncePerElement_AndLeavesTheOtherEffects()
    {
        EffectDag graph = Graph(EffectContainerType.Tree, Of(s_glow), new DagBlend(BlendMode.Multiply, new EffectContainer(children: [s_shape])));

        Assert.AreEqual(Draw(s_glow), Draw(graph, "PS1004", "PS2404"));
    }

    /// <summary>Text puts the effects into two layers, and each asks for them.</summary>
    [TestMethod]
    public void AShapeWithText_ReportsOnce()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 10, 10);
        shape.EnsureTextBody().SetText("text");
        shape.Format.Fill = Fill.Solid(s_black);
        shape.Format.Effects = Graph(EffectContainerType.Sibling, Of(s_glow), Of(s_wideGlow));

        _ = scene.BuildSlide(0);

        Assert.AreEqual(1, scene.Sink.Codes.Count(static code => code == "PS2404"));
    }

    private static string Draw(EffectProperties effects, params string[] codes)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 10, 10);
        shape.Format.Fill = Fill.Solid(s_black);
        shape.Format.Effects = effects;
        string text = TestSceneEnvironment.Text(scene.BuildSlide(0));
        scene.Sink.AssertCodes(codes);
        return text;
    }

    private static DagListEffect Of(EffectList effect)
    {
        return new DagListEffect(effect);
    }

    private static DagContainer Tree(params DagEffect[] children)
    {
        return new DagContainer(new EffectContainer(EffectContainerType.Tree, children: children));
    }

    private static DagContainer Siblings(params DagEffect[] children)
    {
        return new DagContainer(new EffectContainer(EffectContainerType.Sibling, children: children));
    }

    private static DagContainer Named(string name, params DagEffect[] children)
    {
        return new DagContainer(new EffectContainer(EffectContainerType.Tree, name, children));
    }

    private static EffectDag Graph(EffectContainerType type, params DagEffect[] children)
    {
        return new EffectDag(new EffectContainer(type, children: children), new EffectDagSource("<a:effectDag/>", []), isComplete: true);
    }
}
