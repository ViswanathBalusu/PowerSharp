// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Equations;

namespace PowerSharp.RichText;

/// <summary>Inserting display math as a paragraph of its own (spec 19 section 3.3, FR-MTH-076).</summary>
public sealed partial class TextBody
{
    /// <summary>
    /// Inserts a paragraph that holds only <paramref name="item"/> at <paramref name="index"/> (FR-MTH-076): display math is a paragraph
    /// of its own. The paragraph takes its paragraph properties and end-of-paragraph run properties from the neighbour that
    /// <paramref name="formatFrom"/> selects, as <see cref="InsertParagraph(int, string?, FormatSource)"/> does. The call records one
    /// change. An inline item is accepted too and gives a paragraph that holds one inline equation.
    /// </summary>
    /// <param name="index">The position of the new paragraph, from 0 to the number of paragraphs inclusive.</param>
    /// <param name="item">A detached math item; the paragraph owns it afterwards.</param>
    /// <param name="formatFrom"><see cref="FormatSource.Neighbor"/> to copy the formatting of the previous paragraph, or of the next one at index 0; <see cref="FormatSource.None"/> to declare nothing.</param>
    /// <returns>The new paragraph.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="index"/> is negative or greater than the number of paragraphs, or <paramref name="formatFrom"/> is not a member
    /// of <see cref="FormatSource"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException"><paramref name="item"/> already has an owner; the message names it. Nothing changes.</exception>
    public Paragraph InsertMathParagraph(int index, MathItem item, FormatSource formatFrom = FormatSource.Neighbor)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _paragraphs.Count);
        ModelProperty.ThrowIfUndefined(formatFrom, nameof(formatFrom));
        Paragraph paragraph = formatFrom == FormatSource.Neighbor
            ? _paragraphs[index > 0 ? index - 1 : 0].CreateEmptyWithSameFormatting()
            : new Paragraph();

        // The paragraph is detached, so filling it records nothing; inserting it is the one recorded change.
        paragraph.InsertItem(0, item);
        return InsertParagraph(index, paragraph);
    }
}
