// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Animation.Morph;
using PowerSharp.Tests.Agent.Views;

namespace PowerSharp.Tests.Animation;

[TestClass]
public sealed class MorphMatcherTests
{
    [TestMethod]
    public void ForcedNamesComeFirst_ThenNames_AndEachShapeIsUsedOnce()
    {
        using var deck = new AnimationViewDeck();
        Slide second = deck.Presentation.Slides.AddClone(deck.Slide);
        deck.First.Name = "!!hero";
        second.Shapes.Shapes[2].Name = "!!hero";

        MorphPair[] pairs = [.. MorphMatcher.Match(deck.Slide, second)];

        Assert.AreSame(deck.First, pairs.Single(one => one.Incoming == second.Shapes.Shapes[2]).Outgoing);
        Assert.AreEqual(pairs.Length, pairs.Select(static one => one.Outgoing).Distinct().Count());
    }
}
