// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;

namespace PowerSharp.Benchmarks.Agent;

/// <summary>T35.06.01: <c>Describe</c> at each detail level, prompt text, budgeted truncation and ref resolution on 50 slides (NFR-NFR-080 to 082).</summary>
internal static class DeckViewBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        var deck = Input.Deck(SizeClass.M);
        foreach (DetailLevel level in new[] { DetailLevel.Outline, DetailLevel.Content, DetailLevel.Layout, DetailLevel.Style, DetailLevel.Full })
        {
            var options = new DescribeOptions(level);
            yield return new Case<Presentation>(
                () => deck.Describe("agent.describe." + level + ".M", "agent", "NFR-NFR-080"),
                () => Presentation.Load(deck.Bytes),
                presentation => _ = presentation.Describe(options));
        }

        yield return new Case<DeckView>(
            () => deck.Describe("agent.prompttext.M", "agent", "NFR-NFR-081"),
            () => Describe(deck.Bytes, null),
            static view => _ = view.ToPromptText());
        yield return new Case<Presentation>(
            () => deck.Describe("agent.describe.budgeted4000.M", "agent", "NFR-NFR-081"),
            () => Presentation.Load(deck.Bytes),
            static presentation => _ = presentation.Describe(new DescribeOptions { MaxTokens = 4000 }).ToPromptText());

        yield return new Case<Tuple<Presentation, string>>(
            () => deck.Describe("agent.ref.M", "agent", "NFR-NFR-082"),
            () =>
            {
                var presentation = Presentation.Load(deck.Bytes);
                Slide slide = presentation.Slides[25];
                string reference = string.Create(CultureInfo.InvariantCulture, $"slide:{slide.Id}/shape:{slide.Shapes.Shapes[0].Id}");
                if (!ElementRef.Parse(reference).Resolve(presentation).Succeeded)
                {
                    throw new InvalidOperationException("The reference of the benchmark does not resolve.");
                }

                return Tuple.Create(presentation, reference);
            },
            static state => _ = ElementRef.Parse(state.Item2).Resolve(state.Item1));
    }

    private static DeckView Describe(byte[] deck, DescribeOptions? options)
    {
        using var presentation = Presentation.Load(deck);
        return presentation.Describe(options);
    }
}
