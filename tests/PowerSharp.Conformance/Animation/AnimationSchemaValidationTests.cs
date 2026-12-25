// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Integration.Tests.Animation;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.Animation;

/// <summary>What is written for timings and transitions is valid against ECMA-376 Transitional and the extension schemas of [MS-PPTX] (T20.27.03, TR-ANI-003).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-ANI-003")]
public sealed class AnimationSchemaValidationTests
{
    public static IEnumerable<string> Files()
    {
        return AnimationCorpus.Decks().Select(static deck => deck.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void ADeckOfTheCorpus_IsValid_WhenItIsWrittenFromTheModel(string id)
    {
        using Presentation presentation = TimingParts.Load(AnimationCorpus.Decks().Single(deck => deck.Id == id).ReadAllBytes());
        foreach (SlideTiming timing in TimingParts.TimingsOf(presentation).Where(static timing => !timing.IsReadOnly && timing.HasRoot))
        {
            timing.Root.Timing.TimeFilter = "0,0; 1,1";
        }

        CheckDecks.AssertValid(TimingParts.Save(presentation, rewrite: true));
    }

    [TestMethod]
    public void EveryPresetThatIsCreated_IsValid()
    {
        using Presentation deck = CheckDecks.Presets();
        CheckDecks.AssertValid(TimingParts.Save(deck));
    }

    [TestMethod]
    public void EveryTransitionThatIsCreated_IsValid()
    {
        using Presentation deck = CheckDecks.Transitions();
        CheckDecks.AssertValid(TimingParts.Save(deck));
    }

    [TestMethod]
    public void EveryBuildThatIsCreated_IsValid()
    {
        using Presentation deck = CheckDecks.Builds();
        CheckDecks.AssertValid(TimingParts.Save(deck));
    }
}
