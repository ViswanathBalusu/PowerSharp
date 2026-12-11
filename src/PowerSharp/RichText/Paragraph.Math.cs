// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Equations;

namespace PowerSharp.RichText;

/// <summary>Inserting math into a paragraph (spec 19 section 3.3, FR-MTH-076; spec 11 section 6.5 for the offsets).</summary>
public sealed partial class Paragraph
{
    /// <summary>
    /// Inserts inline math at an agent-text offset of the paragraph (FR-MTH-076, spec 11 section 6.5): the item goes between the items
    /// that the offset separates. An offset inside a run splits the run in two runs with the same properties around the item. The call
    /// records one change.
    /// </summary>
    /// <param name="offset">
    /// The offset in UTF-16 code units, from 0 to the agent length of the paragraph inclusive. It must not fall inside a field, a math
    /// item or another item that is longer than one unit, nor between the two halves of a surrogate pair.
    /// </param>
    /// <param name="item">A detached inline math item (<see cref="MathItem.IsDisplay"/> is <see langword="false"/>); use <see cref="TextBody.InsertMathParagraph(int, MathItem, FormatSource)"/> for display math.</param>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> is negative or greater than the agent length of the paragraph.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="item"/> is display math, or <paramref name="offset"/> falls inside a field, a math item, another item or a surrogate
    /// pair; the message names the range that the offset splits. Nothing changes.
    /// </exception>
    /// <exception cref="InvalidOperationException"><paramref name="item"/> already has an owner; the message names it. Nothing changes.</exception>
    public void InsertMath(int offset, MathItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (item.IsDisplay)
        {
            throw new ArgumentException(
                "Display math is a paragraph of its own. Insert it with TextBody.InsertMathParagraph; Paragraph.InsertMath takes inline math.",
                nameof(item));
        }

        item.ThrowIfCannotAttachTo(this);

        int itemStart = 0;
        int index = 0;
        Run? split = null;
        while (index < _items.Count)
        {
            InlineItem current = _items[index];
            int length = current.AgentLength;
            if (offset <= itemStart)
            {
                break;
            }

            if (offset < itemStart + length)
            {
                if (current is not Run run)
                {
                    throw new ArgumentException(
                        "Offset " + offset + " falls inside " + current.DiagnosticName + " (agent-text range " + itemStart + " to " + (itemStart + length)
                        + "), which is never split. Use " + itemStart + " or " + (itemStart + length) + ".",
                        nameof(offset));
                }

                int inside = offset - itemStart;
                if (char.IsHighSurrogate(run.Text[inside - 1]) && char.IsLowSurrogate(run.Text[inside]))
                {
                    throw new ArgumentException(
                        "Offset " + offset + " falls between the two halves of a surrogate pair. Use " + (offset - 1) + " or " + (offset + 1) + ".",
                        nameof(offset));
                }

                split = run;
                break;
            }

            itemStart += length;
            index++;
        }

        if (split is null && offset > itemStart)
        {
            throw new ArgumentOutOfRangeException(
                nameof(offset),
                offset,
                "The paragraph has " + itemStart + " units of agent text, so the offset is at most " + itemStart + ".");
        }

        if (split is null)
        {
            Attach(index, item);
            return;
        }

        string text = split.Text;
        int cut = offset - itemStart;
        using var batch = ChangeBatch.Begin(this);
        var right = new Run(text[cut..], split.Properties);
        split.Text = text[..cut];
        Attach(index + 1, item);
        Attach(index + 2, right);
    }
}
