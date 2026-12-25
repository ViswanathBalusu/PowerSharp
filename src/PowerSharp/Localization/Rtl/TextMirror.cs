// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.Localization;

/// <summary>
/// Makes text run from right to left (spec 40 FR-ENH-143, T40.21.02): each paragraph gets the direction, and text at the left goes to the right and the other way round. Centered and justified text stays.
/// </summary>
/// <remarks>
/// Margins, indents and tab stops of a paragraph are measured from the side where its lines start (spec 12 section 6.11.5), so the bullets and their distance to the text change sides with the direction and
/// their numbers stay. The alignment is a side of the page and not of the line, therefore it is exchanged. What a paragraph inherits is written into it, since the styles of masters are not changed.
/// </remarks>
internal static class TextMirror
{
    /// <summary>Mirrors the paragraphs, insets and columns of a text body.</summary>
    /// <param name="body">The text body.</param>
    public static void Apply(TextBody body)
    {
        ArgumentNullException.ThrowIfNull(body);

        // Read before the first change: the direction of a paragraph can change what its alignment is by default.
        TextAlignment[] alignments = [.. body.Paragraphs.Select(static paragraph => paragraph.GetEffective().Alignment)];
        EffectiveTextBodyProperties frame = body.GetEffective();
        for (int i = 0; i < alignments.Length; i++)
        {
            ParagraphProperties properties = body.Paragraphs[i].Properties;
            properties.RightToLeft = true;
            if (Swap(alignments[i]) is { } alignment)
            {
                properties.Alignment = alignment;
            }
        }

        // The insets of a table cell are the margins of the cell, which its table mirrors, and a cell has no columns of text.
        if (body.Owner is TableCell)
        {
            return;
        }

        if (frame.InsetLeft != frame.InsetRight)
        {
            body.Properties.InsetLeft = frame.InsetRight;
            body.Properties.InsetRight = frame.InsetLeft;
        }

        if (frame.ColumnCount > 1)
        {
            body.Properties.RightToLeftColumns = true;
        }
    }

    private static TextAlignment? Swap(TextAlignment alignment)
    {
        return alignment switch
        {
            TextAlignment.Left => TextAlignment.Right,
            TextAlignment.Right => TextAlignment.Left,
            _ => null,
        };
    }
}
