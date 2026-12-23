// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Primitives.Unicode;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The default estimate of tokens (spec 38 section 5.3): one for every Han, Hiragana, Katakana or Hangul code point, and one for every four UTF-8
/// bytes of the rest, rounded up. It allocates nothing and needs no tokenizer.
/// </summary>
public sealed class HeuristicTokenEstimator : ITokenEstimator
{
    /// <summary>Gets the estimator.</summary>
    public static HeuristicTokenEstimator Default { get; } = new();

    /// <inheritdoc/>
    public int Count(ReadOnlySpan<char> text)
    {
        long wide = 0;
        long bytes = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (rune.Value >= 0x1100 && CoreUnicode.GetScript(rune.Value) is UnicodeScript.Han or UnicodeScript.Hiragana or UnicodeScript.Katakana or UnicodeScript.Hangul)
            {
                wide++;
            }
            else
            {
                bytes += rune.Utf8SequenceLength;
            }
        }

        return (int)Math.Min(int.MaxValue, wide + ((bytes + 3) / 4));
    }
}
