// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.RichText;

/// <summary>
/// The searchable text of a paragraph (spec 11 section 6.8.1, FR-TXT-294, FR-TXT-295): its agent text in which each field stands for
/// its cached text when fields are included and for U+FFFC otherwise, and each math and preserved item for U+FFFC. A snapshot: it
/// does not follow later edits.
/// </summary>
internal sealed class SearchableText
{
    private readonly Entry[] _entries;

    private SearchableText(string text, Entry[] entries)
    {
        Text = text;
        _entries = entries;
    }

    internal string Text { get; }

    internal static SearchableText Create(Paragraph paragraph, bool includeFields)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        var builder = new StringBuilder();
        var entries = new List<Entry>(paragraph.Items.Count);
        int agentStart = 0;
        foreach (InlineItem item in paragraph.Items)
        {
            int start = builder.Length;
            bool opaque = item switch
            {
                Run or LineBreak => false,
                TextField => !includeFields,
                _ => true,
            };
            if (opaque)
            {
                builder.Append(TextValidation.ObjectReplacement);
            }
            else
            {
                item.AppendAgentText(builder);
            }

            entries.Add(new Entry(item, start, builder.Length - start, agentStart, opaque));
            agentStart += item.AgentLength;
        }

        return new SearchableText(builder.ToString(), [.. entries]);
    }

    /// <summary>
    /// Gets the first item standing as U+FFFC that the range covers, which no match may include, or <see langword="null"/>. A U+FFFC
    /// typed in a run is ordinary text.
    /// </summary>
    internal InlineItem? FindBarrier(int start, int length)
    {
        CheckRange(start, length);
        foreach (Entry entry in _entries)
        {
            if (entry.Opaque && entry.Start >= start && entry.Start < start + length)
            {
                return entry.Item;
            }
        }

        return null;
    }

    /// <summary>
    /// Maps an offset of the searchable text to the offset in the agent text of the paragraph. The two differ only behind a field that
    /// stands as U+FFFC.
    /// </summary>
    internal int ToAgentOffset(int offset)
    {
        CheckRange(offset, 0);
        int end = 0;
        foreach (Entry entry in _entries)
        {
            if (offset < entry.Start + entry.Length)
            {
                return entry.AgentStart + (offset - entry.Start);
            }

            end = entry.AgentStart + entry.Item.AgentLength;
        }

        return end;
    }

    private void CheckRange(int start, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, Text.Length - start);
    }

    private readonly record struct Entry(InlineItem Item, int Start, int Length, int AgentStart, bool Opaque);
}
