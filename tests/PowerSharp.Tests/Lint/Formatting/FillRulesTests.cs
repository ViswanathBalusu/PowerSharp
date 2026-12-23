// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Lint.Shapes;
using static PowerSharp.Tests.Lint.Formatting.FormattingFixtures;

namespace PowerSharp.Tests.Lint.Formatting;

/// <summary>PSL1001, PSL1003 and PSL1010.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FillRulesTests
{
    [TestMethod]
    public void AGradientOfOneColor_IsMadeSolid()
    {
        using var deck = new ShapeLintDeck();
        AutoShape shape = Gradient(deck, 30);

        _ = deck.FixAndRecheck("PSL1001");

        Assert.IsInstanceOfType<SolidFill>(shape.Format.Fill);
    }

    [TestMethod]
    public void AGradientOfTwoColors_IsNoFinding()
    {
        using var deck = new ShapeLintDeck();
        _ = Gradient(deck, 200);

        Assert.IsEmpty(deck.Findings("PSL1001"));
    }

    [TestMethod]
    public void AnAlmostTransparentFill_IsRemoved()
    {
        using var deck = new ShapeLintDeck();
        AutoShape shape = Bare(deck);
        shape.Format.Fill = Solid(0, 0, 0, 0.02);

        _ = deck.FixAndRecheck("PSL1003");
    }

    [TestMethod]
    public void AHalfTransparentFill_IsNoFinding()
    {
        using var deck = new ShapeLintDeck();
        Bare(deck).Format.Fill = Solid(0, 0, 0, 0.5);

        Assert.IsEmpty(deck.Findings("PSL1003"));
    }

    [TestMethod]
    public void FourEffects_LoseOne()
    {
        using var deck = new ShapeLintDeck();
        deck.Rectangle(100, 100).Format.Effects = Four();

        _ = deck.FixAndRecheck("PSL1010");
    }

    [TestMethod]
    public void ThreeEffects_AreNoFinding()
    {
        using var deck = new ShapeLintDeck();
        deck.Rectangle(100, 100).Format.Effects = Four() with { Glow = null };

        Assert.IsEmpty(deck.Findings("PSL1010"));
    }

    internal static EffectList Four()
    {
        var black = ColorSpec.FromSrgb(0, 0, 0);
        return new EffectList(
            OuterShadow: new OuterShadow(black, Length.FromPoints(2), Length.FromPoints(2), Angle.FromDegrees(45), Ratio.One, Ratio.One, default, default, RectAlignment.Bottom, false), Glow: new Glow(black, Length.FromPoints(2)), SoftEdge: new SoftEdge(Length.FromPoints(1)), Reflection: Reflection.Default);
    }
}
