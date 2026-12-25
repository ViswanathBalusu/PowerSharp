// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Conversion;

namespace PowerSharp.Benchmarks.Pptx;

/// <summary>
/// Measures the text of a 500-slide PPTX deck without a model against the budget of NFR-PPTX-005 (T21.13.03): under 150 ms and under 30 MB of allocations after warm-up on the reference machine of chapter 35.
/// </summary>
/// <remarks>
/// The scanner is internal, so it is called through <see cref="PresentationText.Extract(Stream, TextExtractionOptions?, LoadOptions?)"/> with options that its fast path answers (FR-LOW-127). The result therefore includes what the
/// extraction does with the text: joining, normalizing and hashing it.
/// </remarks>
public static class TextScannerBenchmarks
{
    /// <summary>The number of slides of the deck (NFR-PPTX-005).</summary>
    public const int SlideCount = 500;

    /// <summary>The number of body paragraphs on each slide, beside the title.</summary>
    public const int ParagraphsPerSlide = 10;

    /// <summary>The time budget of one extraction in milliseconds (NFR-PPTX-005).</summary>
    public const double BudgetMilliseconds = 150.0;

    /// <summary>The allocation budget of one extraction in bytes: 30 MB (NFR-PPTX-005).</summary>
    public const long BudgetAllocatedBytes = 30L * 1024 * 1024;

    /// <summary>What the scanner answers: no part of the text needs the model.</summary>
    private static readonly TextExtractionOptions s_options = new(
        IncludeComments: false,
        IncludeMasterText: false,
        IncludeLayoutText: false,
        IncludeTables: false,
        IncludeSmartArt: false);

    /// <summary>Builds the deck of the benchmark.</summary>
    /// <returns>The bytes of the PPTX package.</returns>
    public static byte[] CreateDeck()
    {
        return PptxBenchmarkSupport.CreateTextHeavyDeck(SlideCount, ParagraphsPerSlide);
    }

    /// <summary>Extracts the text of the deck once.</summary>
    /// <param name="deck">The deck of <see cref="CreateDeck"/>, at its start.</param>
    /// <exception cref="InvalidOperationException">The text is not that of the deck.</exception>
    public static void Extract(Stream deck)
    {
        var text = PresentationText.Extract(deck, s_options);
        if (text.Slides.Count != SlideCount)
        {
            throw new InvalidOperationException(FormattableString.Invariant($"The text has {text.Slides.Count} slides, expected {SlideCount}."));
        }
    }

    /// <summary>Times and counts the allocations of extracting the text.</summary>
    /// <param name="warmup">The extractions that are not measured.</param>
    /// <param name="iterations">The measured extractions; the median of them is the result.</param>
    /// <returns>The median time and allocation of one extraction, with the budgets.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="warmup"/> is negative or <paramref name="iterations"/> is below 1.</exception>
    public static LoadResult Measure(int warmup = 3, int iterations = 15)
    {
        byte[] deck = CreateDeck();
        (double milliseconds, long allocated) = PptxBenchmarkSupport.Time(_ => Extract(new MemoryStream(deck, writable: false)), warmup, iterations);
        return new LoadResult(deck.LongLength, milliseconds, allocated);
    }
}
