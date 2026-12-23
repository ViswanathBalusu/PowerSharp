// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Paints;
using PowerSharp.Objects;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Objects;

/// <summary>The procedural textures of the ink effects (T15.15.06, RR-MED-012).</summary>
[TestClass]
public sealed class InkEffectTextureTests
{
    [TestMethod]
    public void EveryEffect_HasAPatternOfItsOwn_TheSameInEveryBuild()
    {
        var seen = new List<string>();
        foreach (InkEffect effect in Enum.GetValues<InkEffect>().Where(static e => e is not (InkEffect.None or InkEffect.Unknown)))
        {
            string first = Draw(effect);

            Assert.AreEqual(first, Draw(effect), effect.ToString());
            CollectionAssert.DoesNotContain(seen, first, effect.ToString());
            seen.Add(first);
        }

        Assert.HasCount(8, seen);
    }

    private static string Draw(InkEffect effect)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = scene.Presentation.Slides[0].Shapes.Shapes.AddInk([ObjectTestScene.Trace(ObjectTestScene.Brush(6, effect: effect), (10, 10, null), (90, 40, null))]);
        ScenePage page = scene.BuildSlide(0);
        _ = Assert.ContainsSingle(page.Paints<PatternPaint>());
        return PowerSharp.Graphics.Debug.DisplayListTextWriter.ToText(page.DisplayList);
    }
}
