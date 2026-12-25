// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Benchmarks.Text;
using PowerSharp.CorpusGen;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;

namespace PowerSharp.Benchmarks.Harness;

/// <summary>
/// The benchmarks of earlier epics on the harness: placeholder chains, clone and import (T07.26.02, NFR-DOM-002, 003) and effective text values
/// (T11.26.01, NFR-TXT-001, 002). The lookup of NFR-TXT-002 is the time of <c>text.effective.cached</c> divided by its 20,000 runs. The load of
/// T21.19.01 is <see cref="PptxLoadBenchmark"/>.
/// </summary>
internal static class EarlierEpicBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        yield return new Case<Deck>(
            static () => Describe("model.chains.500", "model", "built:500-slides", "NFR-DOM-002"),
            static () => new Deck(),
            static deck => PlaceholderAndImportBenchmarks.ResolveChains(deck.Value!),
            before: static deck => deck.Value = SlideEditingBenchmarks.Deck(500),
            after: static deck => deck.Dispose());

        yield return new Case<Deck>(
            static () => Describe("model.clone.50shapes", "model", "built:50-shapes", "NFR-DOM-003"),
            static () => new Deck(),
            static deck => _ = deck.Value!.Slides.AddClone(deck.Value.Slides[0]),
            before: static deck => deck.Value = FiftyShapes(),
            after: static deck => deck.Dispose());

        yield return new Case<Tuple<Presentation, Slide[], Deck>>(
            static () => Describe("model.import.100", "model", "built:100-slides", "NFR-DOM-003"),
            static () =>
            {
                Presentation source = SlideEditingBenchmarks.Deck(100);
                return Tuple.Create(source, source.Slides.ToArray(), new Deck());
            },
            static state => state.Item3.Value!.Importer.ImportSlides(state.Item1, state.Item2, 0),
            before: static state => state.Item3.Value = Presentation.Create(),
            after: static state => state.Item3.Dispose());

        yield return new Case<Deck>(
            static () => Describe("text.effective.resolve", "text", "built:20000-runs", "NFR-TXT-001"),
            static () => new Deck(),
            static deck => EffectiveTextBenchmarks.Resolve(deck.Runs!),
            before: static deck =>
            {
                deck.Value = EffectiveTextBenchmarks.CreateDeck();
                deck.Runs = EffectiveTextBenchmarks.Runs(deck.Value);
            },
            after: static deck => deck.Dispose());

        yield return new Case<Deck>(
            static () => Describe("text.effective.cached", "text", "built:20000-runs", "NFR-TXT-002"),
            static () =>
            {
                var deck = new Deck { Value = EffectiveTextBenchmarks.CreateDeck() };
                deck.Runs = EffectiveTextBenchmarks.Runs(deck.Value);
                EffectiveTextBenchmarks.Resolve(deck.Runs);
                return deck;
            },
            static deck => EffectiveTextBenchmarks.Resolve(deck.Runs!));
    }

    // These decks are built by the builder of their class and hold random IDs, so they have no content hash (FR-NFR-052): the ID names the shape.
    private static BenchmarkDescriptor Describe(string id, string category, string input, string budget)
    {
        return new BenchmarkDescriptor(id, category, "none", input, "not-hashed", [budget]);
    }

    private static Presentation FiftyShapes()
    {
        (Presentation presentation, Slide slide) = Input.OneSlide();
        for (int i = 0; i < 50; i++)
        {
            _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(10 + i), Length.FromPoints(10 + i), Length.FromPoints(100), Length.FromPoints(40)), "Box");
        }

        return presentation;
    }

    private sealed class Deck : IDisposable
    {
        public Presentation? Value { get; set; }

        public IReadOnlyList<Run>? Runs { get; set; }

        public void Dispose()
        {
            Value?.Dispose();
            Value = null;
            Runs = null;
        }
    }
}
