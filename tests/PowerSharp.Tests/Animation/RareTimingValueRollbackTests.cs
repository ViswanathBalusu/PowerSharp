// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

/// <summary>A node keeps the values that few nodes have in an object of their own (T20.29.06). A transaction that is rolled back gives them back all the same (FR-AIX-140).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-140")]
public sealed class RareTimingValueRollbackTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Rollback_RestoresTheValuesThatFewNodesHave(bool hasValuesBefore)
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];
        AnimationEffect effect = slide.GetOrCreateTiming().MainSequence.AddEffect(slide.Shapes.FindById(2)!, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
        CommonTimeNode timing = effect.Node.Timing;
        BehaviorNode behavior = effect.Behaviors[^1];
        if (hasValuesBefore)
        {
            timing.RepeatCount = RepeatCount.One;
            timing.Display = false;
            behavior.From = "0";
            behavior.RuntimeContext = "PPT";
        }

        byte[] before = AnimationDeck.Save(presentation);
        using (var transaction = DeckTransaction.Begin(presentation))
        {
            timing.RepeatCount = RepeatCount.Indefinite;
            timing.Display = true;
            timing.EndSync = new TimeCondition();
            timing.EventFilter = "cancelBubble";
            behavior.From = "1";
            behavior.To = "2";
            behavior.RuntimeContext = null;
            Assert.IsTrue(transaction.IsReversible);
            transaction.Rollback();
        }

        Assert.AreEqual(hasValuesBefore ? RepeatCount.One : null, timing.RepeatCount);
        Assert.AreEqual(hasValuesBefore ? false : null, timing.Display);
        Assert.IsNull(timing.EndSync);
        Assert.IsNull(timing.EventFilter);
        Assert.AreEqual(hasValuesBefore ? "0" : null, behavior.From);
        Assert.IsNull(behavior.To);
        Assert.AreEqual(hasValuesBefore ? "PPT" : null, behavior.RuntimeContext);
        Assert.AreEqual(AnimationDeck.Tail(before, "/ppt/slides/slide1.xml"), AnimationDeck.Tail(AnimationDeck.Save(presentation), "/ppt/slides/slide1.xml"));
    }
}
