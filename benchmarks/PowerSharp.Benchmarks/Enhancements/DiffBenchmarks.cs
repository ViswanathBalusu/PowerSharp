// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.Shapes;

namespace PowerSharp.Benchmarks.Enhancements;

/// <summary>T40.38.01: the difference of two decks of 50 slides of which five differ (under 150 ms after warm-up, NFR-ENH-001). Nothing is rendered.</summary>
internal static class DiffBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of("enh.diff.50", "enhancements", static () => new Decks(), static decks =>
        {
            if (Presentation.Diff(decks.Before, decks.After).Changes.Count == 0)
            {
                throw new InvalidOperationException("The difference was not found.");
            }
        }, "NFR-ENH-001");
    }

    private sealed class Decks : IDisposable
    {
        public Decks()
        {
            for (int i = 0; i < 50; i += 10)
            {
                AutoShape shape = After.Slides[i].Shapes.Shapes.OfType<AutoShape>().First(static s => s.TextBody is not null);
                _ = shape.TextBody!.Paragraphs[0].AppendRun(" changed");
            }
        }

        public Presentation Before { get; } = BenchmarkDeck.Create(50, seed: 1);

        public Presentation After { get; } = BenchmarkDeck.Create(50, seed: 1);

        public void Dispose()
        {
            Before.Dispose();
            After.Dispose();
        }
    }
}
