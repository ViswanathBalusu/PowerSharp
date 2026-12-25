// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Primitives.Unicode;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The default estimate of tokens (spec 38 section 5.3): one for every Han, Hiragana, Katakana or Hangul code point, one for every two ASCII digits
/// and punctuation marks, and one for every four UTF-8 bytes of the rest, rounded up. It allocates nothing and needs no tokenizer.
/// </summary>
/// <remarks>
/// JSON is a quarter punctuation, which byte pair tokenizers join only to short tokens: with four bytes for all text the estimate of a
/// <see cref="DeckView"/> was a fifth too low.
/// </remarks>
public sealed class HeuristicTokenEstimator : ITokenEstimator
{
    /// <summary>Gets the estimator.</summary>
    public static HeuristicTokenEstimator Default { get; } = new();

    /// <inheritdoc/>
    public int Count(ReadOnlySpan<char> text)
    {
        long wide = 0;
        long quarters = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (rune.Value >= 0x1100 && CoreUnicode.GetScript(rune.Value) is UnicodeScript.Han or UnicodeScript.Hiragana or UnicodeScript.Katakana or UnicodeScript.Hangul)
            {
                wide++;
            }
            else
            {
                quarters += rune.Value is > ' ' and < 0x7F && !char.IsAsciiLetter((char)rune.Value) ? 2 : rune.Utf8SequenceLength;
            }
        }

        return (int)Math.Min(int.MaxValue, wide + ((quarters + 3) / 4));
    }
}
