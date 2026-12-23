// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Effects;

/// <summary>Graphs of effects as lists (T10.10.07, FR-FMT-130).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-130")]
[Requirement("RR-FMT-040")]
public sealed class EffectDagMapperTests
{
    private static readonly ColorSpec s_black = ColorSpec.FromSrgb(0, 0, 0);
    private static readonly EffectList s_shadow = new(OuterShadow: new OuterShadow(s_black, default, Length.FromPoints(8), default, Ratio.One, Ratio.One, default, default, RectAlignment.Bottom, false));
    private static readonly EffectList s_glow = new(Glow: new Glow(s_black, Length.FromPoints(5)));
    private static readonly DagEffectReference s_shape = new("fillLine");

    public static IEnumerable<(string Name, EffectDag Graph, EffectList Expected, bool IsExact)> Graphs()
    {
        DagListEffect shadow = new(s_shadow);
        DagListEffect glow = new(s_glow);
        EffectList both = s_shadow with { Glow = s_glow.Glow };

        // The example of ECMA-376: the shadow of the shape, and the shape above it.
        yield return ("shadow below the shape", Graph(EffectContainerType.Sibling, Tree(s_shape, shadow), s_shape), s_shadow, true);
        yield return ("shadow, then the shape", Graph(EffectContainerType.Sibling, shadow, s_shape), s_shadow, true);

        // PowerPoint hides the shape of these; the list shows it.
        yield return ("one effect", Graph(EffectContainerType.Sibling, shadow), s_shadow, false);
        yield return ("two effects", Graph(EffectContainerType.Sibling, shadow, glow), both, false);
        yield return ("glow of a shadow", Graph(EffectContainerType.Tree, shadow, glow), both, false);
        yield return ("two shadows", Graph(EffectContainerType.Sibling, shadow, new DagListEffect(s_shadow with { OuterShadow = s_shadow.OuterShadow! with { Distance = default } })), s_shadow, false);
        yield return ("other effects", Graph(EffectContainerType.Sibling, new DagAlphaOutset(Length.FromPoints(2)), glow, s_shape), s_glow, false);
        yield return ("nothing", Graph(EffectContainerType.Sibling), EffectList.Empty, false);
    }

    [TestMethod]
    [DynamicData(nameof(Graphs))]
    public void Graph_BecomesTheListOfItsEffects(string name, EffectDag graph, EffectList expected, bool isExact)
    {
        EffectList list = EffectDagMapper.ToList(graph, out bool isSame);

        Assert.AreEqual(expected, list, name);
        Assert.AreEqual(isExact, isSame, name);
    }

    [TestMethod]
    public void Graph_LikeAList_IsDrawnAsTheList()
    {
        EffectDag graph = Graph(EffectContainerType.Sibling, Tree(s_shape, new DagListEffect(s_shadow)), s_shape);

        string drawn = Draw(graph);

        Assert.AreEqual(Draw(s_shadow), drawn);
        Assert.Contains("PushLayer", drawn);
    }

    [TestMethod]
    public void OtherGraph_IsReportedOncePerElement()
    {
        _ = Draw(Graph(EffectContainerType.Tree, new DagListEffect(s_shadow), new DagListEffect(s_glow)), "PS1004");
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

    private static DagContainer Tree(params DagEffect[] children)
    {
        return new DagContainer(new EffectContainer(EffectContainerType.Tree, children: children));
    }

    private static EffectDag Graph(EffectContainerType type, params DagEffect[] children)
    {
        return new EffectDag(new EffectContainer(type, children: children), new EffectDagSource("<a:effectDag/>", []), isComplete: true);
    }
}
