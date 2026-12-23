// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Animation;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Agent.Views;

[TestClass]
public sealed class AnimationStepSummaryTests
{
    [TestMethod]
    public void EntranceAndExit_GiveTheClickStepOfEach()
    {
        using var deck = new AnimationViewDeck();

        DeckView view = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Full));

        DeckViewNode first = Node(view, deck.First);
        Assert.AreEqual(1, first["appearsAtStep"].AsInteger());
        Assert.AreEqual(3, first["hiddenAtStep"].AsInteger());

        // A motion path alone leaves the shape there from the start; the trigger sequence has no step.
        Assert.AreEqual(0, Node(view, deck.Second)["appearsAtStep"].AsInteger());
        Assert.IsFalse(Node(view, deck.Second).TryGetField("hiddenAtStep", out _));
        Assert.IsFalse(Node(view, deck.Button).TryGetField("appearsAtStep", out _));
    }

    [TestMethod]
    public void HideOnNextClick_HidesOneStepLater()
    {
        using var deck = new AnimationViewDeck();
        deck.Slide.Timing!.MainSequence.Effects[2].AfterAnimation = AfterAnimation.HideOnNextClick;

        DeckView view = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Full));

        Assert.AreEqual(3, Node(view, deck.Second)["hiddenAtStep"].AsInteger());
    }

    [TestMethod]
    public void AnEffectOnAParagraph_DoesNotHideTheShape()
    {
        using var deck = new AnimationViewDeck();
        _ = deck.Button.TextBody!.AddParagraph("another");
        _ = deck.Slide.Timing!.MainSequence.AddEffect(deck.Button.TextBody.Paragraphs[1], AnimationViewDeck.Named("wipe"), EffectTrigger.OnClick);

        DeckView view = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Full));

        Assert.IsFalse(Node(view, deck.Button).TryGetField("appearsAtStep", out _));
    }

    private static DeckViewNode Node(DeckView view, Shape shape)
    {
        DeckViewNode slide = view.Deck["slides"].AsArray()[0].AsNode();
        return slide["shapes"].AsArray().Select(static value => value.AsNode()).Single(node => node.Ref == ElementRef.Of(shape));
    }
}
