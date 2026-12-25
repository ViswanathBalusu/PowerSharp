// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Primitives;

namespace PowerSharp.Benchmarks.Animation;

/// <summary>
/// Reading and writing the timing of a slide against NFR-ANI-001 and 002 (T20.29.01). The library reads a timing when it loads the deck and writes it when it saves, so a result is the difference between a deck with the
/// effects and the same deck without them.
/// </summary>
public static class TimingReadWriteBenchmarks
{
    /// <summary>Loads the deck.</summary>
    /// <param name="effects">The number of effects; 200 in the budget.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result, which includes the reading of the XML of the timing.</returns>
    public static BudgetResult Read(int effects = 200, int runs = 30)
    {
        (double plainTime, long plainBytes) = Load(0, runs);
        (double time, long bytes) = Load(effects, runs);
        return new BudgetResult("NFR-ANI-001 read timing", Math.Max(time - plainTime, 0), bytes - plainBytes, 3, 1_500_000);
    }

    /// <summary>Saves the deck after a change of the slide and of one effect, so that both are written anew.</summary>
    /// <param name="effects">The number of effects; 200 in the budget.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result, which includes the compression of the timing.</returns>
    public static BudgetResult Write(int effects = 200, int runs = 30)
    {
        (double plainTime, long plainBytes) = Save(0, runs);
        (double time, long bytes) = Save(effects, runs);
        return new BudgetResult("NFR-ANI-002 write timing", Math.Max(time - plainTime, 0), bytes - plainBytes, 2, 512 * 1024);
    }

    private static (double Milliseconds, long Bytes) Load(int effects, int runs)
    {
        using Presentation deck = AnimationBenchmarkDeck.Create(effects);
        byte[] file = AnimationBenchmarkDeck.Save(deck);
        return BudgetResult.Best(
            runs,
            () => file,
            static data =>
            {
                using var loaded = Presentation.Load(data);
                _ = loaded.Slides[0].Timing;
            });
    }

    private static (double Milliseconds, long Bytes) Save(int effects, int runs)
    {
        using Presentation created = AnimationBenchmarkDeck.Create(effects);
        using var deck = Presentation.Load(AnimationBenchmarkDeck.Save(created));
        using var stream = new MemoryStream(4 * 1024 * 1024);
        int edit = 0;
        return BudgetResult.Best(
            runs,
            () =>
            {
                edit++;
                deck.Slides[0].Shapes.Shapes[0].Name = edit % 2 == 0 ? "Box a" : "Box b";
                if (effects > 0)
                {
                    deck.Slides[0].Timing!.MainSequence.Effects[0].Timing.Accelerate = Ratio.FromFraction(edit % 2 == 0 ? 0.25 : 0.5);
                }

                stream.SetLength(0);
                return deck;
            },
            target => target.Save(stream, DocumentFormat.Pptx),
            dispose: false);
    }
}
