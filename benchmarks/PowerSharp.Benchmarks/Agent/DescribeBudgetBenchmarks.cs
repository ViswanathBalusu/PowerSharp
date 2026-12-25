// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;

namespace PowerSharp.Benchmarks.Agent;

/// <summary>
/// T38.14.01: <c>Describe</c> at the level <c>Content</c> on 50 slides, under 30 ms after warm-up (NFR-AIX-001). <see cref="DeckViewBenchmarks"/> describes an unchanged deck again and again; here one slide
/// changes before each description, as between two looks of an agent, or something that every slide depends on, so that nothing of an earlier description can be used again.
/// </summary>
internal static class DescribeBudgetBenchmarks
{
    private static readonly DescribeOptions s_content = new(DetailLevel.Content);

    public static IEnumerable<IBenchmark> Create()
    {
        var deck = Input.Deck(SizeClass.M);
        yield return Describe(deck, "agent.describe.budget.slide-changed.M", static (presentation, count) =>
            presentation.Slides[count % presentation.Slides.Count].Name = "Look " + count.ToString(CultureInfo.InvariantCulture));
        yield return Describe(deck, "agent.describe.budget.master-changed.M", static (presentation, _) => Input.ChangeSharedContent(presentation));
    }

    private static Case<Presentation> Describe(Input deck, string id, Action<Presentation, int> change)
    {
        int count = 0;
        return new Case<Presentation>(
            () => deck.Describe(id, "agent", "NFR-AIX-001"),
            () =>
            {
                var presentation = Presentation.Load(deck.Bytes);
                int slides = presentation.Slides.Count;
                return slides == 50 ? presentation : throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The deck of the budget has 50 slides, and this one {slides}."));
            },
            static presentation => _ = presentation.Describe(s_content),
            before: presentation => change(presentation, ++count));
    }
}
