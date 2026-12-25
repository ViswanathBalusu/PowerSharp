// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Prompts;

/// <summary>Tests of the prompt profiles (T39.06.06, FR-AIS-151).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-151")]
public sealed class PromptProfileTests
{
    [TestMethod]
    public void Instructions_OfEveryTemplate_FitTheLimit()
    {
        Assert.AreEqual(1500, AiPromptProfile.MaxInstructionTokens);
        foreach (PromptTemplate template in PromptTemplate.All)
        {
            int tokens = HeuristicTokenEstimator.Default.Count(template.Instructions);
            Assert.IsLessThanOrEqualTo(AiPromptProfile.MaxInstructionTokens, tokens, template.Name);
        }
    }

    [TestMethod]
    public void Profile_IsChosenForEachFeature()
    {
        Assert.AreSame(AiPromptProfile.Standard, new Options().Profile);
        Assert.AreSame(PromptProfiles.Compact, new Options { Profile = AiPromptProfile.Compact }.Profile.View);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => _ = AiPromptProfile.Compact with { View = null! });
    }

    [TestMethod]
    public void CompactView_OfALargeDeck_StaysWithinItsTokens()
    {
        using var deck = Presentation.Create();
        for (int i = 0; i < 80; i++)
        {
            AutoShape shape = deck.Slides.Add(deck.Masters[0].Layouts[6]).Shapes.Shapes.AddAutoShape(
                PresetShape.Rectangle, new Rect2D(Length.Zero, Length.Zero, Length.FromPoints(400), Length.FromPoints(300)));
            shape.EnsureTextBody().SetText(string.Concat(Enumerable.Repeat("Sales grew in every region of the country. ", 12)));
        }

        int compact = HeuristicTokenEstimator.Default.Count(deck.Describe(AiPromptProfile.Compact.View).ToJson());
        int standard = HeuristicTokenEstimator.Default.Count(deck.Describe(AiPromptProfile.Standard.View).ToJson());

        Assert.IsLessThanOrEqualTo(PromptProfiles.CompactTokens, compact);
        Assert.IsGreaterThan(compact, standard);
    }

    private sealed record Options : AiFeatureOptions;
}
