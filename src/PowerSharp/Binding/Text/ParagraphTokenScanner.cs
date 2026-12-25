// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Binding.Expressions;
using PowerSharp.RichText;

namespace PowerSharp.Binding;

/// <summary>Where a character of a joined paragraph text is.</summary>
/// <param name="Item">The index of the inline item.</param>
/// <param name="Offset">The offset in the text of the item.</param>
internal readonly record struct InlinePosition(int Item, int Offset);

/// <summary>A tag of a paragraph with its place in the runs.</summary>
/// <param name="Node">The tag. Its offsets count in the joined text of the paragraph.</param>
/// <param name="Start">Where the first character of the tag is.</param>
/// <param name="End">The place after the last character of the tag, in the item that holds that character.</param>
internal readonly record struct ScannedToken(BindingNode Node, InlinePosition Start, InlinePosition End);

/// <summary>
/// Finds the binding tags of a paragraph (FR-ENH-051). The texts of its runs are joined first, because a tag is often split across runs by a spelling
/// check or by formatting. A line break counts as a line feed, and every other item, such as a field, as U+FFFC, which no tag can contain.
/// </summary>
internal static class ParagraphTokenScanner
{
    /// <summary>The characters that every tag and every escape begins with.</summary>
    internal const string TagStart = "{{";

    /// <summary>Scans a paragraph.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The scan, or <see langword="null"/> when the paragraph has nothing that starts a tag.</returns>
    /// <exception cref="BindingSyntaxException">A tag does not follow the grammar. The offset counts in the joined text.</exception>
    public static ParagraphScan? Scan(Paragraph paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        IReadOnlyList<InlineItem> items = paragraph.Items;
        if (items.Count == 0)
        {
            return null;
        }

        int[] starts = new int[items.Count + 1];
        var builder = new StringBuilder();
        for (int i = 0; i < items.Count; i++)
        {
            starts[i] = builder.Length;
            _ = items[i] switch
            {
                Run run => builder.Append(run.Text),
                LineBreak => builder.Append('\n'),
                _ => builder.Append(TextValidation.ObjectReplacement),
            };
        }

        starts[^1] = builder.Length;
        string text = builder.ToString();
        return text.Contains(TagStart, StringComparison.Ordinal) ? new ParagraphScan(text, starts, BindingParser.ParseFragment(text)) : null;
    }
}

/// <summary>The joined text of a paragraph, its nodes, and the way back to the inline items.</summary>
/// <param name="text">The joined text.</param>
/// <param name="starts">The offset at which each item starts, and the length of the text at the end.</param>
/// <param name="nodes">The nodes, which cover the text.</param>
internal sealed class ParagraphScan(string text, int[] starts, IReadOnlyList<BindingNode> nodes)
{
    /// <summary>Gets the joined text.</summary>
    public string Text => text;

    /// <summary>Gets the nodes in their order.</summary>
    public IReadOnlyList<BindingNode> Nodes => nodes;

    /// <summary>Gets the number of inline items.</summary>
    public int ItemCount => starts.Length - 1;

    /// <summary>Gets the tags with their places.</summary>
    public IEnumerable<ScannedToken> Tokens
    {
        get
        {
            foreach (BindingNode node in nodes)
            {
                if (node.Kind != BindingNodeKind.Text)
                {
                    InlinePosition last = Locate(node.End - 1);
                    yield return new ScannedToken(node, Locate(node.Offset), last with { Offset = last.Offset + 1 });
                }
            }
        }
    }

    /// <summary>Gets the offset at which an item starts.</summary>
    /// <param name="item">The index of the item.</param>
    /// <returns>The offset in the joined text.</returns>
    public int StartOf(int item)
    {
        return starts[item];
    }

    /// <summary>Gets the offset after an item.</summary>
    /// <param name="item">The index of the item.</param>
    /// <returns>The offset in the joined text.</returns>
    public int EndOf(int item)
    {
        return starts[item + 1];
    }

    /// <summary>Finds the item that holds a character.</summary>
    /// <param name="offset">The offset of the character in the joined text.</param>
    /// <returns>The place. Empty items hold no character.</returns>
    public InlinePosition Locate(int offset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(offset, text.Length);
        int low = 0;
        int high = ItemCount - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (starts[middle] <= offset)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return new InlinePosition(low, offset - starts[low]);
    }

    /// <summary>Tells whether a part of the text is only white space.</summary>
    /// <param name="start">The first offset.</param>
    /// <param name="end">The offset after the last character.</param>
    /// <returns><see langword="true"/> when nothing else is there.</returns>
    public bool IsBlank(int start, int end)
    {
        return text.AsSpan(start, end - start).IsWhiteSpace();
    }
}
