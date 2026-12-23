// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Animation;

namespace PowerSharp.Tests.Agent.Views;

[TestClass]
public sealed class AnimationViewTests
{
    [TestMethod]
    public void Full_ListsEveryEffectWithRefsAndCatalogNames()
    {
        using var deck = new AnimationViewDeck();

        string json = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Full)).ToJson();

        string root = ElementRef.Of(deck.Slide) + "/timing/";
        Assert.Contains(root + "main/effect:0", json);
        Assert.Contains(root + "main/effect:3", json);
        Assert.Contains(root + "interactiveSequence:0/effect:0", json.Replace("interactive:", "interactiveSequence:", StringComparison.Ordinal));
        Assert.Contains("\"preset\":\"fly\"", json);
        Assert.Contains("\"subtype\":\"bottom\"", json);
        Assert.Contains("\"class\":\"exit\"", json);
        Assert.Contains("\"trigger\":\"afterPrevious\"", json);
        Assert.Contains("\"effectCount\":5", json);
        Assert.Contains("\"kind\":\"push\",\"options\":{\"direction\":\"left\"}", json);
        Assert.Contains("\"advanceAfterMs\":5000", json);
        Assert.DoesNotContain("\"custom\":true", json);
        Assert.AreEqual(json, deck.Presentation.Describe(new DescribeOptions(DetailLevel.Full)).ToJson());
    }

    [TestMethod]
    public void ChangedBehaviors_AreMarkedCustomWithTheirNumbers()
    {
        using var deck = new AnimationViewDeck();
        AnimationEffect effect = deck.Slide.Timing!.MainSequence.Effects[0];
        _ = effect.Node.Timing.Children.Remove(effect.Node.Timing.Children[^1]);

        string json = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Full)).ToJson();

        Assert.Contains("\"custom\":true,\"presetId\":2,\"presetSubtype\":4", json);
    }

    [TestMethod]
    public void AnimationFields_HoldNoDocumentText()
    {
        using var deck = new AnimationViewDeck();

        DeckView view = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Full));

        DeckViewNode slide = view.Deck["slides"].AsArray()[0].AsNode();
        string fields = string.Join('|', slide.Fields.Where(static pair => pair.Key.Name is "animation" or "transition")
            .Select(static pair => Text(pair.Value)));
        Assert.DoesNotContain("Secret", fields);
        Assert.Contains("fly", fields);
    }

    private static string Text(DeckViewValue value)
    {
        return value.Kind switch
        {
            DeckViewValueKind.Array => string.Join(',', value.AsArray().Select(Text)),
            DeckViewValueKind.Object => string.Join(',', value.AsObject().Members.Select(static member => member.Key + "=" + Text(member.Value))),
            DeckViewValueKind.Text or DeckViewValueKind.Token => value.AsString(),
            _ => string.Empty,
        };
    }
}
