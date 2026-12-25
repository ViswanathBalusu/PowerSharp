// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.RichText;

namespace PowerSharp.Binding;

/// <summary>One part of the new text of a paragraph: a part of the old text, or a value.</summary>
/// <param name="Start">The first offset of the old text; for a value, the offset of its tag.</param>
/// <param name="End">The offset after the last character of the old text.</param>
/// <param name="Value">The value, or <see langword="null"/> for old text.</param>
internal readonly record struct TextPiece(int Start, int End, string? Value);

/// <summary>
/// Writes a paragraph anew from parts of its old text and values (FR-ENH-040, FR-ENH-050). A value takes the formatting of the run in which its tag starts, a line feed in it is
/// a line break, and a run without any text left goes away. Runs, fields and equations that nothing changes stay the same objects.
/// </summary>
internal static class TokenReplacer
{
    /// <summary>Writes the paragraph.</summary>
    /// <param name="paragraph">The paragraph that was scanned, or a copy of it.</param>
    /// <param name="scan">The scan.</param>
    /// <param name="pieces">The parts in the order of the new text. An old part can come several times.</param>
    public static void Replace(Paragraph paragraph, ParagraphScan scan, IReadOnlyList<TextPiece> pieces)
    {
        List<Output> outputs = Plan(paragraph, scan, pieces);
        InlineItem[] originals = [.. paragraph.Items];
        int position = 0;
        int next = 0;
        foreach (Output output in outputs)
        {
            InlineItem original = originals[output.Source];
            if (output.IsBreak)
            {
                paragraph.InsertItem(position++, new LineBreak(((Run)original).Properties));
                continue;
            }

            if (output.Source >= next)
            {
                for (; next < output.Source; next++)
                {
                    paragraph.RemoveItemAt(position);
                }

                next++;
                SetText(original, output.Text);
            }
            else
            {
                InlineItem copy = Paragraph.CloneItem(original, null);
                SetText(copy, output.Text);
                paragraph.InsertItem(position, copy);
            }

            position++;
        }

        while (paragraph.Items.Count > position)
        {
            paragraph.RemoveItemAt(paragraph.Items.Count - 1);
        }
    }

    private static void SetText(InlineItem item, string? text)
    {
        if (item is Run run && text is not null && run.Text != text)
        {
            run.Text = text;
        }
    }

    private static List<Output> Plan(Paragraph paragraph, ParagraphScan scan, IReadOnlyList<TextPiece> pieces)
    {
        IReadOnlyList<InlineItem> items = paragraph.Items;
        var outputs = new List<Output>();
        var text = new StringBuilder();
        int source = -1;
        foreach (TextPiece piece in pieces)
        {
            if (piece.Value is { } value)
            {
                AppendValue(scan.Locate(piece.Start).Item, value);
            }
            else
            {
                AppendOld(piece.Start, piece.End);
            }
        }

        Flush();
        return outputs;

        void Use(int item)
        {
            if (source != item)
            {
                Flush();
                source = item;
            }
        }

        void Flush()
        {
            if (text.Length > 0)
            {
                outputs.Add(new Output(source, text.ToString(), IsBreak: false));
                _ = text.Clear();
            }
        }

        void AppendValue(int item, string value)
        {
            Use(item);
            int start = 0;
            for (int end = value.IndexOf('\n', StringComparison.Ordinal); end >= 0; end = value.IndexOf('\n', start))
            {
                _ = text.Append(value, start, end - start);
                Flush();
                outputs.Add(new Output(item, null, IsBreak: true));
                start = end + 1;
            }

            _ = text.Append(value, start, value.Length - start);
        }

        void AppendOld(int start, int end)
        {
            if (start >= end)
            {
                return;
            }

            int item = scan.Locate(start).Item;
            while (item > 0 && scan.StartOf(item) == start && scan.EndOf(item - 1) == start && scan.StartOf(item - 1) == start)
            {
                // A run that was empty before belongs to the text after it, and stays.
                item--;
            }

            for (; item < scan.ItemCount && (scan.StartOf(item) < end || (end == scan.Text.Length && scan.StartOf(item) == end)); item++)
            {
                if (items[item] is not Run || scan.StartOf(item) == scan.EndOf(item))
                {
                    Flush();
                    source = -1;
                    outputs.Add(new Output(item, null, IsBreak: false));
                    continue;
                }

                int from = Math.Max(start, scan.StartOf(item));
                int to = Math.Min(end, scan.EndOf(item));
                Use(item);
                _ = text.Append(scan.Text, from, to - from);
            }
        }
    }

    // A null text keeps the item as it is.
    private readonly record struct Output(int Source, string? Text, bool IsBreak);
}
