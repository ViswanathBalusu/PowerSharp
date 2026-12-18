// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Benchmarks.Pptx;

/// <summary>
/// Measures the save of the 100-slide text-heavy deck of <see cref="LoadBenchmarks"/> against the budgets of NFR-PPTX-002 (T21.19.02): an unchanged
/// presentation saves in under 40 ms through verbatim copy, and one that had one slide edited saves in under 80 ms, after warm-up on the reference
/// machine of chapter 35.
/// </summary>
/// <remarks>
/// <para>
/// The benchmark uses the public API only. The deck is loaded once from memory; every unchanged save writes it again with
/// <see cref="Presentation.Save(Stream, DocumentFormat, SaveOptions?)"/> to a reused memory stream, so that the measurement is the writer and not the
/// file system. Every edited save first renames the slide at <see cref="EditedSlideIndex"/> to a new name, which marks that slide part as changed,
/// and then saves; the 99 other slides stay verbatim.
/// </para>
/// <para>
/// Until the presentation-level mapping of E21 has landed (S21.04 onward, S21.02 for the writer), loading or saving a PPTX throws
/// <see cref="FeatureNotSupportedException"/> and so does <see cref="Measure"/>; the nightly budget check reports that as a missing measurement,
/// not as a pass.
/// </para>
/// </remarks>
public static class SaveBenchmarks
{
    /// <summary>The zero-based index of the slide that the edited save changes.</summary>
    public const int EditedSlideIndex = 49;

    /// <summary>The time budget of an unchanged save in milliseconds (NFR-PPTX-002).</summary>
    public const double UnchangedBudgetMilliseconds = 40.0;

    /// <summary>The time budget of a save after editing one slide in milliseconds (NFR-PPTX-002).</summary>
    public const double EditedBudgetMilliseconds = 80.0;

    /// <summary>Loads the deck of <see cref="LoadBenchmarks.CreateDeck"/> for the saves.</summary>
    /// <param name="deck">The bytes of the deck.</param>
    /// <returns>The loaded presentation; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="deck"/> is <see langword="null"/>.</exception>
    /// <exception cref="FeatureNotSupportedException">The PPTX reader is not wired to the presentation model yet.</exception>
    public static Presentation LoadDeck(byte[] deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        return Presentation.Load(deck, new LoadOptions { Format = DocumentFormat.Pptx });
    }

    /// <summary>Saves <paramref name="presentation"/> without changing it, to <paramref name="target"/> from its start.</summary>
    /// <param name="presentation">The loaded presentation of <see cref="LoadDeck"/>.</param>
    /// <param name="target">The stream to write to; it is emptied first.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="FeatureNotSupportedException">The PPTX writer is not wired to the presentation model yet.</exception>
    public static void SaveUnchanged(Presentation presentation, MemoryStream target)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(target);
        target.SetLength(0);
        presentation.Save(target, DocumentFormat.Pptx);
    }

    /// <summary>Renames one slide, so that its part is written anew, and saves <paramref name="presentation"/> to <paramref name="target"/> from its start.</summary>
    /// <param name="presentation">The loaded presentation of <see cref="LoadDeck"/>.</param>
    /// <param name="target">The stream to write to; it is emptied first.</param>
    /// <param name="edit">The number of the edit, which makes the new name differ from the one of the previous edit.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="FeatureNotSupportedException">The PPTX writer is not wired to the presentation model yet.</exception>
    public static void SaveEdited(Presentation presentation, MemoryStream target, int edit)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(target);
        presentation.Slides[EditedSlideIndex].Name = string.Create(CultureInfo.InvariantCulture, $"Edited {edit}");
        target.SetLength(0);
        presentation.Save(target, DocumentFormat.Pptx);
    }

    /// <summary>Times the unchanged save and the save after one slide edit.</summary>
    /// <param name="warmup">The saves of each kind that are not measured.</param>
    /// <param name="iterations">The measured saves of each kind; the median of them is the result.</param>
    /// <returns>The median time of each kind of save, with the budgets.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="warmup"/> is negative or <paramref name="iterations"/> is below 1.</exception>
    /// <exception cref="FeatureNotSupportedException">The PPTX reader or writer is not wired to the presentation model yet.</exception>
    public static SaveResult Measure(int warmup = 3, int iterations = 15)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(warmup);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        byte[] deck = LoadBenchmarks.CreateDeck();
        using Presentation presentation = LoadDeck(deck);
        var target = new MemoryStream(deck.Length * 2);

        // The unchanged saves come first: an edit marks a part as changed for good, and the verbatim copy of the 99 others is what the budget is about.
        (double unchanged, _) = PptxBenchmarkSupport.Time(_ => SaveUnchanged(presentation, target), warmup, iterations);
        (double edited, _) = PptxBenchmarkSupport.Time(edit => SaveEdited(presentation, target, edit), warmup, iterations);
        return new SaveResult(deck.LongLength, unchanged, edited);
    }
}

/// <summary>The result of <see cref="SaveBenchmarks.Measure"/>.</summary>
/// <param name="DeckBytes">The size of the loaded deck package in bytes.</param>
/// <param name="UnchangedMilliseconds">The median time of saving the presentation unchanged.</param>
/// <param name="EditedMilliseconds">The median time of saving it after editing one slide.</param>
public readonly record struct SaveResult(long DeckBytes, double UnchangedMilliseconds, double EditedMilliseconds)
{
    /// <summary>Gets a value indicating whether the unchanged save is within <see cref="SaveBenchmarks.UnchangedBudgetMilliseconds"/>.</summary>
    public bool UnchangedWithinBudget => UnchangedMilliseconds < SaveBenchmarks.UnchangedBudgetMilliseconds;

    /// <summary>Gets a value indicating whether the edited save is within <see cref="SaveBenchmarks.EditedBudgetMilliseconds"/>.</summary>
    public bool EditedWithinBudget => EditedMilliseconds < SaveBenchmarks.EditedBudgetMilliseconds;

    /// <summary>Gets a value indicating whether both budgets of NFR-PPTX-002 hold.</summary>
    public bool WithinBudget => UnchangedWithinBudget && EditedWithinBudget;
}
