// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Benchmarks.Text;

/// <summary>
/// Measures effective run properties (T11.26.01) on a deck of 50 slides and 20,000 runs: every run resolved once (NFR-TXT-001, under 25 ms and 8 MB after warm-up)
/// and a lookup that was resolved before (NFR-TXT-002, under 100 ns).
/// </summary>
public static class EffectiveTextBenchmarks
{
    /// <summary>The budget of resolving every run, in milliseconds (NFR-TXT-001).</summary>
    public const double ResolveBudgetMilliseconds = 25;

    /// <summary>The allocation budget of resolving every run, in bytes (NFR-TXT-001).</summary>
    public const long ResolveBudgetBytes = 8 * 1024 * 1024;

    /// <summary>The budget of one cached lookup, in nanoseconds (NFR-TXT-002).</summary>
    public const double CachedBudgetNanoseconds = 100;

    private const int Slides = 50;

    private const int RunsPerSlide = 400;

    /// <summary>Builds the deck of the text benchmarks: 50 slides, each with 4 boxes of 10 paragraphs of 10 runs.</summary>
    /// <returns>The deck, which the caller disposes.</returns>
    public static Presentation CreateDeck()
    {
        var presentation = Presentation.Create();
        for (int s = 0; s < Slides; s++)
        {
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
            for (int b = 0; b < 4; b++)
            {
                AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(10), Length.FromPoints(10 + (b * 100)), Length.FromPoints(600), Length.FromPoints(90)), "x");
                TextBody body = box.EnsureTextBody();
                body.Paragraphs[0].RemoveItemAt(0);
                for (int p = 0; p < RunsPerSlide / 40; p++)
                {
                    Paragraph paragraph = p == 0 ? body.Paragraphs[0] : body.AddParagraph();
                    for (int r = 0; r < 10; r++)
                    {
                        Run run = paragraph.AppendRun("revenue grew in region " + (char)('a' + r) + ". ");
                        run.Properties.Bold = r % 2 == 0;
                    }
                }
            }
        }

        return presentation;
    }

    /// <summary>Times the resolution of every run of a fresh deck and the lookups after it. The medians of the iterations are the result.</summary>
    /// <param name="warmup">The decks that are resolved and not measured.</param>
    /// <param name="iterations">The measured decks.</param>
    /// <returns>The times and the allocation.</returns>
    public static EffectiveTextResult Measure(int warmup = 2, int iterations = 7)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(warmup);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        double[] resolve = new double[iterations];
        double[] cached = new double[iterations];
        long[] bytes = new long[iterations];
        int runs = 0;
        for (int i = -warmup; i < iterations; i++)
        {
            using Presentation presentation = CreateDeck();
            System.Collections.Generic.List<Run> all = Runs(presentation);

            runs = all.Count;
            GC.Collect();
            long before = GC.GetAllocatedBytesForCurrentThread();
            var clock = Stopwatch.StartNew();
            Resolve(all);
            clock.Stop();
            long after = GC.GetAllocatedBytesForCurrentThread();
            var again = Stopwatch.StartNew();
            Resolve(all);
            again.Stop();
            if (i >= 0)
            {
                resolve[i] = clock.Elapsed.TotalMilliseconds;
                bytes[i] = after - before;
                cached[i] = again.Elapsed.TotalNanoseconds / runs;
            }
        }

        Array.Sort(resolve);
        Array.Sort(cached);
        Array.Sort(bytes);
        return new EffectiveTextResult(runs, resolve[iterations / 2], bytes[iterations / 2], cached[iterations / 2]);
    }

    /// <summary>Lists every run of every shape of the deck.</summary>
    /// <param name="presentation">The deck.</param>
    /// <returns>The runs in slide order.</returns>
    public static System.Collections.Generic.List<Run> Runs(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        var all = new System.Collections.Generic.List<Run>(Slides * RunsPerSlide);
        foreach (Slide slide in presentation.Slides)
        {
            foreach (Shape shape in slide.Shapes.Descendants())
            {
                if (shape is AutoShape { TextBody: { } body })
                {
                    foreach (Paragraph paragraph in body.Paragraphs)
                    {
                        all.AddRange(paragraph.Runs);
                    }
                }
            }
        }

        return all;
    }

    /// <summary>Reads the effective size of every run.</summary>
    /// <param name="runs">The runs.</param>
    public static void Resolve(System.Collections.Generic.IReadOnlyList<Run> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        for (int i = 0; i < runs.Count; i++)
        {
            _ = runs[i].GetEffective().Size;
        }
    }
}

/// <summary>The result of <see cref="EffectiveTextBenchmarks.Measure"/>.</summary>
/// <param name="Runs">The runs of the deck.</param>
/// <param name="ResolveMilliseconds">The median time of resolving every run once.</param>
/// <param name="ResolveAllocatedBytes">The median bytes allocated by that.</param>
/// <param name="CachedNanoseconds">The median time of one lookup of a resolved run.</param>
public readonly record struct EffectiveTextResult(int Runs, double ResolveMilliseconds, long ResolveAllocatedBytes, double CachedNanoseconds)
{
    /// <summary>Gets a value indicating whether the three measurements are within their budgets.</summary>
    public bool WithinBudget => ResolveMilliseconds < EffectiveTextBenchmarks.ResolveBudgetMilliseconds
        && ResolveAllocatedBytes < EffectiveTextBenchmarks.ResolveBudgetBytes && CachedNanoseconds < EffectiveTextBenchmarks.CachedBudgetNanoseconds;
}
