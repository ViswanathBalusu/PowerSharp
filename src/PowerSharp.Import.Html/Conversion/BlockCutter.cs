// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.Import.Html;

/// <summary>Cuts a paragraph that is too much for a slide at the ends of sentences, else at spaces (FR-IMP-384).</summary>
internal sealed class BlockCutter
{
    private readonly HtmlTextBlock _block;
    private readonly int[] _starts;

    /// <summary>Initializes the cutter of a paragraph.</summary>
    /// <param name="block">The paragraph.</param>
    internal BlockCutter(HtmlTextBlock block)
    {
        _block = block;
        _starts = new int[block.Items.Count + 1];
        for (int i = 0; i < block.Items.Count; i++)
        {
            _starts[i + 1] = _starts[i] + (block.Items[i].Text?.Length ?? 1);
        }
    }

    /// <summary>Gets the number of characters, a line break counted as one.</summary>
    internal int Length => _starts[^1];

    /// <summary>Gets a part of the paragraph.</summary>
    /// <param name="start">The first character.</param>
    /// <param name="end">The end.</param>
    /// <returns>The part; only the one from 0 on has the marker of a list item.</returns>
    internal HtmlTextBlock Slice(int start, int end)
    {
        var items = new List<HtmlInline>();
        for (int i = IndexOf(start); i < _block.Items.Count && _starts[i] < end; i++)
        {
            HtmlInline item = _block.Items[i];
            int from = Math.Max(start - _starts[i], 0);
            int to = Math.Min(end - _starts[i], _starts[i + 1] - _starts[i]);
            items.Add(item.Text is { } text && (from > 0 || to < text.Length) ? item with { Text = text[from..to] } : item);
        }

        return _block.With(items, start == 0, end == Length);
    }

    /// <summary>Finds the places where a part of the paragraph can end.</summary>
    /// <param name="start">The first character of the part.</param>
    /// <param name="most">The largest number of characters to look at.</param>
    /// <returns>The ends of sentences and those of words, both ascending; none is the end of the paragraph.</returns>
    internal (List<int> Sentences, List<int> Words) FindEnds(int start, int most)
    {
        int end = Math.Min(Length, start + most);
        var text = new StringBuilder();
        for (int i = IndexOf(start); i < _block.Items.Count && _starts[i] < end + 2; i++)
        {
            int from = Math.Max(start - _starts[i], 0);
            int to = Math.Min(end + 2 - _starts[i], _starts[i + 1] - _starts[i]);
            text.Append(_block.Items[i].Text is { } own ? own.AsSpan(from, to - from) : "\n");
        }

        var sentences = new List<int>();
        var words = new List<int>();
        string window = text.ToString();
        for (int i = 1; i < window.Length && start + i < end; i++)
        {
            char c = window[i];
            char before = window[i - 1];
            if (before == '\u3002')
            {
                sentences.Add(start + i);
            }
            else if (c is ' ' or '\n' && before is not (' ' or '\n'))
            {
                words.Add(start + i);
                if (c == '\n' || (before is '.' or '?' or '!' && i + 1 < window.Length && StartsSentence(window, i + 1)))
                {
                    sentences.Add(start + i);
                }
            }
        }

        return (sentences, words);
    }

    /// <summary>Gets where the next part starts after one that ends at a place: the space or the line break there belongs to neither.</summary>
    /// <param name="end">The end of a part.</param>
    /// <returns>The first character of the next part.</returns>
    internal int SkipSpace(int end)
    {
        while (end < Length)
        {
            int index = IndexOf(end);
            char c = _block.Items[index].Text is { } text ? text[end - _starts[index]] : '\n';
            if (c is not (' ' or '\n'))
            {
                break;
            }

            end++;
        }

        return end;
    }

    private static bool StartsSentence(string text, int index)
    {
        return Rune.TryGetRuneAt(text, index, out Rune rune) && Rune.GetUnicodeCategory(rune) is UnicodeCategory.UppercaseLetter or UnicodeCategory.TitlecaseLetter;
    }

    private int IndexOf(int position)
    {
        int index = Array.BinarySearch(_starts, position);
        return index >= 0 ? index : ~index - 1;
    }
}
