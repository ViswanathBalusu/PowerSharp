// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.RichText;

/// <summary>
/// The agent text of paragraphs and text bodies and the conversion of offsets in it (spec 11 section 6.5, FR-TXT-320): the string
/// that DeckView shows and the coordinate space of every text range and offset-based operation.
/// </summary>
/// <remarks>
/// <para>
/// The agent text of a paragraph is the concatenation of the agent text of its items: a run contributes its text, a line break
/// <c>\n</c>, a field its cached text, and math and preserved content what <see cref="InlineItem.AppendAgentText(StringBuilder)"/> of
/// the item appends (U+FFFC until chapter 19 defines more). The agent text of a body joins its paragraphs with <c>\n</c>, so the body
/// offset of paragraph <i>k</i> is the sum of the lengths of the paragraphs 0 to <i>k</i> - 1 plus <i>k</i>.
/// </para>
/// <para>
/// Offsets are UTF-16 code units. Nothing here reads the culture, the time zone or the platform: the same model gives the same text
/// and the same numbers everywhere (FR-TXT-323). Lengths come from <see cref="InlineItem.AgentLength"/>, so a longer agent text of an
/// item (math in LaTeX) changes every offset in one place.
/// </para>
/// <para>
/// A boundary offset is valid when it is in the text and does not fall strictly inside a surrogate pair or an item that is longer than
/// one unit and is not a run (a field, later math): spec 11 section 3.2 invariant 5. <see cref="IsBoundary(Paragraph, int)"/> and
/// <see cref="IsBoundary(TextBody, int)"/> test that; ranges are rejected with PSA1103 when a boundary is not valid. The conversions
/// do not apply the test, they only map numbers.
/// </para>
/// </remarks>
public static class AgentText
{
    /// <summary>Gets the length in UTF-16 code units of the agent text of a paragraph: the sum of the agent lengths of its items.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The length, 0 for a paragraph without text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paragraph"/> is <see langword="null"/>.</exception>
    public static int GetLength(Paragraph paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        return SumLengths(paragraph.Items, paragraph.Items.Count);
    }

    /// <summary>
    /// Gets the length in UTF-16 code units of the agent text of a text body: the lengths of its paragraphs plus one <c>\n</c> between
    /// each two of them.
    /// </summary>
    /// <param name="body">The text body.</param>
    /// <returns>The length; a body with one empty paragraph has 0.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    public static int GetLength(TextBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
        int length = 0;
        for (int k = 0; k < paragraphs.Count; k++)
        {
            length += GetLength(paragraphs[k]);
        }

        return paragraphs.Count > 1 ? length + paragraphs.Count - 1 : length;
    }

    /// <summary>Gets the agent text of a paragraph (spec 11 section 6.5): the agent text of its items in document order.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The text, empty for a paragraph without items; exactly <see cref="GetLength(Paragraph)"/> code units.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paragraph"/> is <see langword="null"/>.</exception>
    public static string GetText(Paragraph paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        var builder = new StringBuilder();
        AppendText(builder, paragraph);
        return builder.ToString();
    }

    /// <summary>Gets the agent text of a text body (spec 11 section 6.5): the agent text of its paragraphs joined by <c>\n</c>.</summary>
    /// <param name="body">The text body.</param>
    /// <returns>The text; exactly <see cref="GetLength(TextBody)"/> code units.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    public static string GetText(TextBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        var builder = new StringBuilder();
        IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
        for (int k = 0; k < paragraphs.Count; k++)
        {
            if (k > 0)
            {
                builder.Append('\n');
            }

            AppendText(builder, paragraphs[k]);
        }

        return builder.ToString();
    }

    /// <summary>Gets the offset in the agent text of a paragraph where an item starts.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="itemIndex">
    /// The index of the item, from 0 to the number of items inclusive; the number of items gives the end of the paragraph text.
    /// </param>
    /// <returns>The sum of the agent lengths of the items before <paramref name="itemIndex"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paragraph"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="itemIndex"/> is negative or greater than the number of items.</exception>
    public static int GetItemStart(Paragraph paragraph, int itemIndex)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        ArgumentOutOfRangeException.ThrowIfNegative(itemIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(itemIndex, paragraph.Items.Count);
        return SumLengths(paragraph.Items, itemIndex);
    }

    /// <summary>Gets the offset in the agent text of a body where a paragraph starts.</summary>
    /// <param name="body">The text body.</param>
    /// <param name="paragraphIndex">The index of the paragraph, from 0 to the number of paragraphs minus 1.</param>
    /// <returns>The sum of the lengths of the paragraphs before it plus <paramref name="paragraphIndex"/> for the <c>\n</c> that join them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="paragraphIndex"/> is negative or not less than the number of paragraphs.</exception>
    public static int GetParagraphStart(TextBody body, int paragraphIndex)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentOutOfRangeException.ThrowIfNegative(paragraphIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(paragraphIndex, body.Paragraphs.Count);
        int start = paragraphIndex;
        for (int k = 0; k < paragraphIndex; k++)
        {
            start += GetLength(body.Paragraphs[k]);
        }

        return start;
    }

    /// <summary>Converts an offset in the agent text of a paragraph of a body into an offset in the agent text of the body.</summary>
    /// <param name="body">The text body.</param>
    /// <param name="paragraphIndex">The index of the paragraph in the body.</param>
    /// <param name="paragraphOffset">
    /// The offset in the agent text of that paragraph, from 0 to its length inclusive; the end of a paragraph is a valid offset.
    /// </param>
    /// <returns>The offset in the agent text of the body: <see cref="GetParagraphStart(TextBody, int)"/> plus <paramref name="paragraphOffset"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="paragraphIndex"/> is not the index of a paragraph, or <paramref name="paragraphOffset"/> is negative or greater
    /// than the length of that paragraph.
    /// </exception>
    public static int ToBodyOffset(TextBody body, int paragraphIndex, int paragraphOffset)
    {
        int start = GetParagraphStart(body, paragraphIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(paragraphOffset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(paragraphOffset, GetLength(body.Paragraphs[paragraphIndex]));
        return start + paragraphOffset;
    }

    /// <summary>
    /// Converts an offset in the agent text of a body into the paragraph that holds it and an offset in that paragraph. The end of a
    /// paragraph (before the <c>\n</c> that joins it to the next) belongs to that paragraph; the offset after the <c>\n</c> is offset 0
    /// of the next one. The two directions of <see cref="ToBodyOffset(TextBody, int, int)"/> are inverse for every offset of the text.
    /// </summary>
    /// <param name="body">The text body.</param>
    /// <param name="bodyOffset">The offset in the agent text of the body.</param>
    /// <param name="paragraphIndex">The index of the paragraph; 0 when the result is <see langword="false"/>.</param>
    /// <param name="paragraphOffset">The offset in the agent text of that paragraph; 0 when the result is <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="bodyOffset"/> is from 0 to the length of the body text inclusive.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    public static bool TryGetParagraphOffset(TextBody body, int bodyOffset, out int paragraphIndex, out int paragraphOffset)
    {
        ArgumentNullException.ThrowIfNull(body);
        paragraphIndex = 0;
        paragraphOffset = 0;
        if (bodyOffset < 0)
        {
            return false;
        }

        IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
        int start = 0;
        for (int k = 0; k < paragraphs.Count; k++)
        {
            int length = GetLength(paragraphs[k]);
            if (bodyOffset <= start + length)
            {
                paragraphIndex = k;
                paragraphOffset = bodyOffset - start;
                return true;
            }

            start += length + 1;
        }

        return false;
    }

    /// <summary>
    /// Converts an offset in the agent text of a paragraph into the item that holds it and an offset in the agent text of that item.
    /// An offset on the edge between two items belongs to the later one (item offset 0), and the end of the paragraph text is the
    /// number of items with item offset 0. Items without agent text, such as an empty run, are never chosen.
    /// </summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="offset">The offset in the agent text of the paragraph.</param>
    /// <param name="itemIndex">The index of the item, or the number of items for the end of the text; 0 when the result is <see langword="false"/>.</param>
    /// <param name="itemOffset">The offset in the agent text of the item; 0 when the result is <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="offset"/> is from 0 to the length of the paragraph text inclusive.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paragraph"/> is <see langword="null"/>.</exception>
    public static bool TryGetItemOffset(Paragraph paragraph, int offset, out int itemIndex, out int itemOffset)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        itemIndex = 0;
        itemOffset = 0;
        if (offset < 0)
        {
            return false;
        }

        IReadOnlyList<InlineItem> items = paragraph.Items;
        int start = 0;
        for (int i = 0; i < items.Count; i++)
        {
            int length = items[i].AgentLength;
            if (offset < start + length)
            {
                itemIndex = i;
                itemOffset = offset - start;
                return true;
            }

            start += length;
        }

        if (offset == start)
        {
            itemIndex = items.Count;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Tells whether an offset in the agent text of a paragraph can bound a range: it is from 0 to the length of the text and does not
    /// fall strictly inside a surrogate pair or an item that is not a run and is longer than one unit (a field).
    /// </summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="offset">The offset in the agent text of the paragraph.</param>
    /// <returns><see langword="true"/> when the offset is a valid boundary.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paragraph"/> is <see langword="null"/>.</exception>
    public static bool IsBoundary(Paragraph paragraph, int offset)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        if (!TryGetItemOffset(paragraph, offset, out int itemIndex, out int itemOffset))
        {
            return false;
        }

        // An offset at the start of an item, or at the end of the text, is on an edge.
        if (itemOffset == 0)
        {
            return true;
        }

        return paragraph.Items[itemIndex] is Run run && !IsInsideSurrogatePair(run.Text, itemOffset);
    }

    /// <summary>
    /// Tells whether an offset in the agent text of a body can bound a range: it is from 0 to the length of the text, and its offset
    /// in the paragraph that holds it is a valid boundary (<see cref="IsBoundary(Paragraph, int)"/>). The <c>\n</c> that joins two
    /// paragraphs is never divided: the offsets before and after it are both valid.
    /// </summary>
    /// <param name="body">The text body.</param>
    /// <param name="bodyOffset">The offset in the agent text of the body.</param>
    /// <returns><see langword="true"/> when the offset is a valid boundary.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    public static bool IsBoundary(TextBody body, int bodyOffset)
    {
        return TryGetParagraphOffset(body, bodyOffset, out int paragraphIndex, out int paragraphOffset)
            && IsBoundary(body.Paragraphs[paragraphIndex], paragraphOffset);
    }

    private static void AppendText(StringBuilder builder, Paragraph paragraph)
    {
        IReadOnlyList<InlineItem> items = paragraph.Items;
        for (int i = 0; i < items.Count; i++)
        {
            items[i].AppendAgentText(builder);
        }
    }

    private static int SumLengths(IReadOnlyList<InlineItem> items, int count)
    {
        int length = 0;
        for (int i = 0; i < count; i++)
        {
            length += items[i].AgentLength;
        }

        return length;
    }

    // The offset is strictly inside the text, so both neighbours exist.
    private static bool IsInsideSurrogatePair(string text, int offset)
    {
        return char.IsHighSurrogate(text[offset - 1]) && char.IsLowSurrogate(text[offset]);
    }
}
