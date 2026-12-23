// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Tests.Agent.Views;

[TestClass]
public sealed class AnimationViewBudgetTests
{
    [TestMethod]
    public void Outline_HasTheTransitionKindAndTheEffectCount()
    {
        using var deck = new AnimationViewDeck();

        string json = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Outline)).ToJson();

        Assert.Contains("\"transition\":\"push\"", json);
        Assert.Contains("\"effectCount\":5", json);
        Assert.DoesNotContain("\"animation\"", json);
        Assert.DoesNotContain("appearsAtStep", json);
    }

    [TestMethod]
    public void UnderABudget_AnimationDetailsGoBeforeText()
    {
        using var deck = new AnimationViewDeck();
        DescribeOptions full = new(DetailLevel.Full);
        int size = HeuristicTokenEstimator.Default.Count(deck.Presentation.Describe(full).ToJson());

        string json = deck.Presentation.Describe(full with { MaxTokens = size - 50 }).ToJson();

        Assert.DoesNotContain("\"animation\"", json);
        Assert.Contains("Secret document text", json);
        Assert.Contains("\"effectCount\":5", json);
        Assert.Contains("push", json);
    }
}
