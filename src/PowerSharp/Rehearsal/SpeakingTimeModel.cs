// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Primitives.Unicode;

namespace PowerSharp.Rehearsal;

/// <summary>Estimates how long it takes to say the notes of a slide (spec 40 EN-15, FR-ENH-280).</summary>
/// <remarks>
/// A word is a run of characters without white space that has a letter or a digit. Han, kana, bopomofo and Hangul characters are counted by themselves:
/// <see cref="RehearsalOptions.CjkCharactersPerWord"/> of them are one word, and text around them is counted as words. The members keep no state.
/// </remarks>
public static class SpeakingTimeModel
{
    /// <summary>Counts the words of a text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The number of words, which has a fraction when the text has an odd number of CJK characters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid.</exception>
    public static double CountWords(string text, RehearsalOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        RehearsalOptions effective = options ?? RehearsalOptions.Default;
        effective.Validate();
        long words = 0;
        long cjk = 0;
        bool isInWord = false;
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (IsCjk(rune))
            {
                cjk++;
                isInWord = false;
            }
            else if (Rune.IsWhiteSpace(rune))
            {
                isInWord = false;
            }
            else if (!isInWord && Rune.IsLetterOrDigit(rune))
            {
                words++;
                isInWord = true;
            }
        }

        return words + (cjk / effective.CjkCharactersPerWord);
    }

    /// <summary>Estimates the time to say a text.</summary>
    /// <param name="notes">The notes of a slide, or <see langword="null"/> when it has none.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The time; <see cref="RehearsalOptions.TimeWithoutNotes"/> for notes without a word.</returns>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid.</exception>
    public static TimeSpan Estimate(string? notes, RehearsalOptions? options = null)
    {
        RehearsalOptions effective = options ?? RehearsalOptions.Default;
        double words = CountWords(notes ?? string.Empty, effective);
        return words > 0 ? TimeSpan.FromMilliseconds(Math.Round(words / effective.WordsPerMinute * 60_000)) : effective.TimeWithoutNotes;
    }

    /// <summary>Estimates the time to say the notes of a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The time; <see cref="RehearsalOptions.TimeWithoutNotes"/> for a slide without notes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid.</exception>
    public static TimeSpan EstimateSlide(Slide slide, RehearsalOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(slide);
        return Estimate(slide.Notes?.Text, options);
    }

    private static bool IsCjk(Rune rune)
    {
        return rune.Value >= 0x1100
            && CoreUnicode.GetScript(rune.Value) is UnicodeScript.Han or UnicodeScript.Hiragana or UnicodeScript.Katakana or UnicodeScript.Hangul or UnicodeScript.Bopomofo;
    }
}
