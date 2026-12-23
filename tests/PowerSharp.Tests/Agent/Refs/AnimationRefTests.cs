// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Tests.Agent.Views;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Agent.Refs;

[TestClass]
public sealed class AnimationRefTests
{
    [TestMethod]
    [DataRow("timing")]
    [DataRow("timing/main")]
    [DataRow("timing/main/effect:1")]
    [DataRow("timing/interactive:0")]
    [DataRow("timing/interactive:0/effect:0")]
    [DataRow("transition")]
    public void EveryStepForm_ParsesFormatsAndResolves(string steps)
    {
        using var deck = new AnimationViewDeck();
        string text = ElementRef.Of(deck.Slide) + "/" + steps;

        var reference = ElementRef.Parse(text);
        RefResolution resolution = reference.Resolve(deck.Presentation);

        Assert.AreEqual(text, reference.ToString());
        Assert.IsTrue(resolution.Succeeded, resolution.Error?.ToString());
        object expected = steps switch
        {
            "timing" => deck.Slide.Timing!,
            "transition" => deck.Slide.Transition!,
            _ => resolution.Node!,
        };
        Assert.AreSame(expected, resolution.Node);
    }

    [TestMethod]
    public void EffectAndTransitionSteps_ResolveToTheirObjects()
    {
        using var deck = new AnimationViewDeck();
        string root = ElementRef.Of(deck.Slide) + "/";

        object? effect = ElementRef.Parse(root + "timing/main/effect:2").Resolve(deck.Presentation).Node;
        object? node = ElementRef.Parse(root + "timing/node:1").Resolve(deck.Presentation).Node;
        object? transition = ElementRef.Parse(root + "transition").Resolve(deck.Presentation).Node;

        Assert.AreEqual(deck.Second.Id, ((ShapeTarget)((AnimationEffect)effect!).Target!).ShapeId);
        Assert.IsInstanceOfType<TimeNode>(node);
        Assert.IsInstanceOfType<SlideTransition>(transition);
    }

    [TestMethod]
    public void AMissingEffect_NamesTheSequence()
    {
        using var deck = new AnimationViewDeck();
        string root = ElementRef.Of(deck.Slide) + "/timing/main";

        RefResolution resolution = ElementRef.Parse(root + "/effect:9").Resolve(deck.Presentation);

        Assert.IsFalse(resolution.Succeeded);
        Assert.Contains("4 effects", resolution.Error!.Message);
        Assert.AreEqual(root, resolution.Error.NearestAncestor?.ToString());
    }
}
