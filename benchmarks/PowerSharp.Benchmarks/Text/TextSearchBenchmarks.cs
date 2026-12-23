// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Benchmarks.Text;

/// <summary>
/// Measures (T11.26.03) literal and regular-expression search over 100,000 paragraphs (NFR-TXT-004: under 50 ms and 200 ms), run normalization at two sizes
/// (NFR-TXT-006: linear, so ten times the items may take about ten times as long) and the agent text of every body of the 50-slide deck (NFR-TXT-007: under 10 ms).
/// </summary>
public static class TextSearchBenchmarks
{
    /// <summary>The budget of the literal search in milliseconds (NFR-TXT-004).</summary>
    public const double LiteralBudgetMilliseconds = 50;

    /// <summary>The budget of the regular-expression search in milliseconds (NFR-TXT-004).</summary>
    public const double RegexBudgetMilliseconds = 200;

    /// <summary>The budget of the agent text of the deck in milliseconds (NFR-TXT-007).</summary>
    public const double AgentTextBudgetMilliseconds = 10;

    /// <summary>Times each operation once after one warm-up; the median of the iterations is the result.</summary>
    /// <param name="paragraphs">The paragraphs of the search deck.</param>
    /// <param name="iterations">The measured iterations.</param>
    /// <returns>The times.</returns>
    public static TextSearchResult Measure(int paragraphs = 100_000, int iterations = 5)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(paragraphs, 100);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        using var presentation = Presentation.Create();
        TextBody? body = null;
        for (int i = 0; i < paragraphs; i++)
        {
            if (i % 1000 == 0)
            {
                Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
                body = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(600), Length.FromPoints(400)), "start").EnsureTextBody();
            }

            body!.AddParagraph(i % 100 == 7 ? "the needle of region 42 is here" : "revenue grew in every region of the plan");
        }

        var options = new TextSearchOptions { MaxMatches = paragraphs };
        var regex = new TextSearchOptions { MaxMatches = paragraphs, UseRegex = true };
        double literal = Median(iterations, () => Require(presentation.FindText("needle", options).Count == paragraphs / 100));
        double pattern = Median(iterations, () => Require(presentation.FindText(@"region \d+", regex).Count == paragraphs / 100));

        using Presentation deck = EffectiveTextBenchmarks.CreateDeck();
        int length = 0;
        double agent = Median(iterations, () =>
        {
            foreach (Slide slide in deck.Slides)
            {
                foreach (Shape shape in slide.Shapes.Descendants())
                {
                    if (shape is AutoShape { TextBody: { } text })
                    {
                        length += text.GetPlainText().Length;
                    }
                }
            }
        });

        return new TextSearchResult(literal, pattern, agent, Normalize(2_000, iterations), Normalize(20_000, iterations));
    }

    private static double Normalize(int runs, int iterations)
    {
        double[] times = new double[iterations];
        for (int i = -1; i < iterations; i++)
        {
            using var presentation = Presentation.Create();
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
            TextBody body = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(600), Length.FromPoints(400)), "x").EnsureTextBody();
            for (int r = 0; r < runs; r++)
            {
                body.Paragraphs[0].AppendRun("word ");
            }

            var clock = Stopwatch.StartNew();
            body.Paragraphs[0].NormalizeRuns();
            clock.Stop();
            if (i >= 0)
            {
                times[i] = clock.Elapsed.TotalMilliseconds;
            }
        }

        Array.Sort(times);
        return times[iterations / 2];
    }

    private static double Median(int iterations, Action action)
    {
        double[] times = new double[iterations];
        action();
        for (int i = 0; i < iterations; i++)
        {
            var clock = Stopwatch.StartNew();
            action();
            times[i] = clock.Elapsed.TotalMilliseconds;
        }

        Array.Sort(times);
        return times[iterations / 2];
    }

    private static void Require(bool condition)
    {
        if (!condition)
        {
            throw new InvalidOperationException("A benchmarked operation gave another result than expected.");
        }
    }
}

/// <summary>The result of <see cref="TextSearchBenchmarks.Measure"/>, in milliseconds.</summary>
/// <param name="Literal">The literal search.</param>
/// <param name="Regex">The regular-expression search.</param>
/// <param name="AgentText">The agent text of every body of the 50-slide deck.</param>
/// <param name="NormalizeSmall">Normalizing a paragraph of 2,000 equal runs.</param>
/// <param name="NormalizeLarge">Normalizing a paragraph of 20,000 equal runs.</param>
public readonly record struct TextSearchResult(double Literal, double Regex, double AgentText, double NormalizeSmall, double NormalizeLarge)
{
    /// <summary>Gets a value indicating whether the searches and the agent text are within their budgets.</summary>
    public bool WithinBudget => Literal < TextSearchBenchmarks.LiteralBudgetMilliseconds && Regex < TextSearchBenchmarks.RegexBudgetMilliseconds
        && AgentText < TextSearchBenchmarks.AgentTextBudgetMilliseconds;
}
