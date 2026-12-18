// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Benchmarks.Pptx;

/// <summary>
/// Measures the load of a 100-slide text-heavy PPTX deck without media against the budget of NFR-PPTX-001 (T21.19.01): under 250 ms and under
/// 60 MB of allocations after warm-up on the reference machine of chapter 35.
/// </summary>
/// <remarks>
/// The benchmark uses the public API only: <see cref="Presentation.Load(ReadOnlyMemory{byte}, LoadOptions?)"/> on the bytes of the generated deck
/// (<see cref="PptxBenchmarkSupport.CreateTextHeavyDeck"/>), so the time is the load itself and not the file system. Until the presentation-level
/// mapping of E21 has landed (S21.04 onward), loading a PPTX throws <see cref="FeatureNotSupportedException"/> and so does <see cref="Measure"/>;
/// the nightly budget check reports that as a missing measurement, not as a pass.
/// </remarks>
public static class LoadBenchmarks
{
    /// <summary>The number of slides of the deck.</summary>
    public const int SlideCount = PptxBenchmarkSupport.SlideCount;

    /// <summary>The time budget of one load in milliseconds (NFR-PPTX-001).</summary>
    public const double BudgetMilliseconds = 250.0;

    /// <summary>The allocation budget of one load in bytes: 60 MB (NFR-PPTX-001).</summary>
    public const long BudgetAllocatedBytes = 60L * 1024 * 1024;

    /// <summary>Builds the deck of the benchmark: <see cref="SlideCount"/> text-heavy slides, no media.</summary>
    /// <returns>The bytes of the PPTX package.</returns>
    public static byte[] CreateDeck()
    {
        return PptxBenchmarkSupport.CreateTextHeavyDeck();
    }

    /// <summary>Loads <paramref name="deck"/> once and disposes the presentation.</summary>
    /// <param name="deck">The bytes of the deck of <see cref="CreateDeck"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="deck"/> is <see langword="null"/>.</exception>
    /// <exception cref="FeatureNotSupportedException">The PPTX reader is not wired to the presentation model yet.</exception>
    public static void Load(byte[] deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        using var presentation = Presentation.Load(deck, new LoadOptions { Format = DocumentFormat.Pptx });
        if (presentation.Slides.Count != SlideCount)
        {
            throw new InvalidOperationException(FormattableString.Invariant($"The deck loaded with {presentation.Slides.Count} slides, expected {SlideCount}."));
        }
    }

    /// <summary>Times and counts the allocations of loading the deck.</summary>
    /// <param name="warmup">The loads that are not measured.</param>
    /// <param name="iterations">The measured loads; the median of them is the result.</param>
    /// <returns>The median time and allocation of one load, with the budgets.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="warmup"/> is negative or <paramref name="iterations"/> is below 1.</exception>
    /// <exception cref="FeatureNotSupportedException">The PPTX reader is not wired to the presentation model yet.</exception>
    public static LoadResult Measure(int warmup = 3, int iterations = 15)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(warmup);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        byte[] deck = CreateDeck();
        (double milliseconds, long allocated) = PptxBenchmarkSupport.Time(_ => Load(deck), warmup, iterations);
        return new LoadResult(deck.LongLength, milliseconds, allocated);
    }
}

/// <summary>The result of <see cref="LoadBenchmarks.Measure"/>.</summary>
/// <param name="DeckBytes">The size of the deck package in bytes.</param>
/// <param name="Milliseconds">The median time of one load.</param>
/// <param name="AllocatedBytes">The median number of bytes allocated by one load, on all threads.</param>
public readonly record struct LoadResult(long DeckBytes, double Milliseconds, long AllocatedBytes)
{
    /// <summary>Gets a value indicating whether the time is within <see cref="LoadBenchmarks.BudgetMilliseconds"/>.</summary>
    public bool TimeWithinBudget => Milliseconds < LoadBenchmarks.BudgetMilliseconds;

    /// <summary>Gets a value indicating whether the allocation is within <see cref="LoadBenchmarks.BudgetAllocatedBytes"/>.</summary>
    public bool AllocationWithinBudget => AllocatedBytes < LoadBenchmarks.BudgetAllocatedBytes;

    /// <summary>Gets a value indicating whether both budgets of NFR-PPTX-001 hold.</summary>
    public bool WithinBudget => TimeWithinBudget && AllocationWithinBudget;
}
