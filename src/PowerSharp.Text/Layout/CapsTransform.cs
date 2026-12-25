// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Layout;

/// <summary>
/// Maps the UTF-16 offsets of a transformed text back to the text that it was made from (FR-LYT-192). Transforms that change the number
/// of characters, such as the capitals <c>SS</c> for <c>ß</c>, keep one, so that every glyph still knows its place in the model.
/// </summary>
internal sealed class OffsetMap
{
    // The source index of each code unit of the output, then the length of the source. Never decreasing.
    private readonly int[] _sources;

    /// <summary>Initializes a map.</summary>
    /// <param name="sources">The source index of each code unit of the output, never decreasing, followed by the length of the source.</param>
    internal OffsetMap(int[] sources)
    {
        _sources = sources;
    }

    /// <summary>Gets the length of the transformed text.</summary>
    internal int Length => _sources.Length - 1;

    /// <summary>Gets the source index of a code unit of the transformed text, or the length of the source for its end.</summary>
    /// <param name="index">The index, 0 to <see cref="Length"/>.</param>
    internal int this[int index] => _sources[index];

    /// <summary>Gets the source text that a range of the transformed text comes from.</summary>
    /// <param name="start">The first code unit of the range.</param>
    /// <param name="length">The number of code units.</param>
    /// <returns>The source range; it covers a source character wholly when the range has only a part of its expansion.</returns>
    internal (int Start, int Length) GetSourceRange(int start, int length)
    {
        int first = _sources[start];
        if (length == 0)
        {
            return (first, 0);
        }

        int last = _sources[start + length - 1];
        int end = start + length;
        while (end < Length && _sources[end] == last)
        {
            end++;
        }

        return (first, _sources[end] - first);
    }
}

/// <summary>
/// The caps transformations that run before shaping (chapter 12 section 6.11.1 step 3, FR-LYT-192): full upper case mapping in the
/// language of the run for <c>cap="all"</c> and for the lower-case letters of synthesized small capitals.
/// </summary>
internal static class CapsTransform
{
    /// <summary>Converts text to capitals.</summary>
    /// <param name="text">The text.</param>
    /// <param name="language">The language tag of the run; Turkish, Azerbaijani and Lithuanian have mappings of their own.</param>
    /// <param name="map">The offsets back to <paramref name="text"/>, or <see langword="null"/> when nothing changed.</param>
    /// <returns>The capitals; <paramref name="text"/> itself when nothing changed.</returns>
    internal static string ToCapitals(string text, string? language, out OffsetMap? map)
    {
        string upper = CaseMapping.ToUpper(text, CaseMapping.GetLanguage(language), out int[] sources);
        map = ReferenceEquals(upper, text) ? null : new OffsetMap(sources);
        return upper;
    }

    /// <summary>
    /// Converts the lower-case letters of some ranges of a text to capitals for synthesized small capitals (FR-LYT-293), and tells which
    /// parts of the result are such letters: they are laid out smaller, the capitals, digits and punctuation around them are not.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="ranges">The ranges to convert, in text order: the parts whose face has no small capitals of its own.</param>
    /// <param name="language">The language tag of the run.</param>
    /// <param name="reduced">Receives the ranges of the result that are laid out smaller, in text order.</param>
    /// <param name="map">The offsets back to <paramref name="text"/>, or <see langword="null"/> when nothing changed.</param>
    /// <returns>The converted text; <paramref name="text"/> itself when nothing changed.</returns>
    internal static string ToSmallCapitals(string text, IReadOnlyList<(int Start, int Length)> ranges, string? language, List<(int Start, int Length)> reduced, out OffsetMap? map)
    {
        map = null;
        if (ranges.Count == 0)
        {
            return text;
        }

        string upper = ToCapitals(text, language, out OffsetMap? upperMap);
        if (upperMap is null)
        {
            return text;
        }

        var result = new StringBuilder(text.Length + 4);
        var sources = new List<int>(text.Length + 5);
        int range = 0;
        int upperIndex = 0;
        var clusters = new GraphemeEnumerator(text);
        while (clusters.MoveNext())
        {
            int start = clusters.Start;
            int end = clusters.End;
            int upperStart = upperIndex;
            while (upperIndex < upper.Length && upperMap[upperIndex] < end)
            {
                upperIndex++;
            }

            while (range < ranges.Count && ranges[range].Start + ranges[range].Length <= start)
            {
                range++;
            }

            ReadOnlySpan<char> capital = upper.AsSpan(upperStart, upperIndex - upperStart);
            bool inRange = range < ranges.Count && ranges[range].Start <= start;
            if (!inRange || capital.SequenceEqual(clusters.Current))
            {
                for (int i = start; i < end; i++)
                {
                    sources.Add(i);
                }

                _ = result.Append(clusters.Current);
                continue;
            }

            if (reduced.Count > 0 && reduced[^1].Start + reduced[^1].Length == result.Length)
            {
                reduced[^1] = (reduced[^1].Start, reduced[^1].Length + capital.Length);
            }
            else
            {
                reduced.Add((result.Length, capital.Length));
            }

            for (int i = upperStart; i < upperIndex; i++)
            {
                sources.Add(upperMap[i]);
            }

            _ = result.Append(capital);
        }

        if (reduced.Count == 0)
        {
            return text;
        }

        sources.Add(text.Length);
        map = new OffsetMap([.. sources]);
        return result.ToString();
    }
}
