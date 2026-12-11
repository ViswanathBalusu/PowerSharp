// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Unicode;

/// <summary>The kinds of segment that <see cref="EmojiSequenceEnumerator"/> reports (UTS #51 section 1.4).</summary>
public enum EmojiSequenceKind
{
    /// <summary>Text that is not an emoji sequence: one or more grapheme clusters.</summary>
    None = 0,

    /// <summary>One emoji character, with or without a variation selector (an emoji presentation sequence).</summary>
    Character = 1,

    /// <summary>A keycap sequence: <c>0-9 # *</c>, an optional U+FE0F and U+20E3.</summary>
    Keycap = 2,

    /// <summary>An emoji modifier sequence: an Emoji_Modifier_Base and an Emoji_Modifier (a skin tone).</summary>
    Modifier = 3,

    /// <summary>A flag sequence: two regional indicators.</summary>
    Flag = 4,

    /// <summary>A tag sequence: an emoji, tag characters U+E0020 to U+E007E and the cancel tag U+E007F (subdivision flags).</summary>
    Tag = 5,

    /// <summary>A ZWJ sequence: two or more emoji elements joined by U+200D.</summary>
    Zwj = 6,
}

/// <summary>How an emoji sequence is to be shown (UTS #51 section 4).</summary>
public enum EmojiPresentation
{
    /// <summary>As text: a monochrome glyph that follows the text color. Also the value of segments that are not emoji.</summary>
    Text = 0,

    /// <summary>As an emoji: a color glyph or an emoji font's glyph.</summary>
    Emoji = 1,
}

/// <summary>
/// Enumerates the emoji sequences of UTF-16 text and the text between them (UTS #51, chapter 12 section 6.3, FR-LYT-111): each
/// segment is either one emoji sequence with its presentation or a stretch of text without emoji, so that font fallback can send
/// an emoji sequence to an emoji font as one unit.
/// </summary>
/// <remarks>
/// <para>
/// Segments are made of whole extended grapheme clusters (<see cref="GraphemeEnumerator"/>), so a boundary of this enumerator is
/// always a grapheme boundary. A grapheme cluster that is exactly one emoji sequence, as the grammar of UTS #51 ED-17 to ED-20
/// defines it (emoji character, emoji presentation sequence, keycap, modifier, flag, tag and ZWJ sequences), is one segment of
/// that kind; this covers every fully-qualified, minimally-qualified and unqualified sequence of <c>emoji-test.txt</c> and
/// every sequence of <c>emoji-zwj-sequences.txt</c>, and also well-formed sequences that no vendor supports yet. Any other
/// cluster, including an emoji with trailing characters that do not belong to a sequence, is text, and consecutive text clusters
/// are one <see cref="EmojiSequenceKind.None"/> segment.
/// </para>
/// <para>
/// The presentation of a ZWJ, keycap, modifier, flag and tag sequence is <see cref="EmojiPresentation.Emoji"/>. An emoji
/// character is shown as an emoji when U+FE0F follows it, as text when U+FE0E follows it, and otherwise as its default: emoji
/// when it has Emoji_Presentation, text when it has only Emoji. The characters <c>0-9 # *</c> are emoji only inside a keycap
/// sequence, and a lone regional indicator is an emoji character that is shown as an emoji. A flag sequence is any pair of
/// regional indicators: whether the region exists is not decided here. The enumerator is a forward-only
/// <see langword="ref struct"/> over the caller's memory and does not allocate.
/// </para>
/// </remarks>
public ref struct EmojiSequenceEnumerator
{
    private const char VariationSelector15 = '\uFE0E';
    private const char VariationSelector16 = '\uFE0F';
    private const char ZeroWidthJoiner = '\u200D';
    private const char CombiningEnclosingKeycap = '\u20E3';
    private const int TagSpaceCodePoint = 0xE0020;
    private const int TagLastCodePoint = 0xE007E;
    private const int CancelTagCodePoint = 0xE007F;

    private readonly ReadOnlySpan<char> _text;
    private int _start;
    private int _end;
    private EmojiSequenceKind _kind;
    private EmojiPresentation _presentation;

    /// <summary>Initializes an enumerator over text.</summary>
    /// <param name="text">The text, UTF-16.</param>
    public EmojiSequenceEnumerator(ReadOnlySpan<char> text)
    {
        _text = text;
        _start = 0;
        _end = 0;
        _kind = EmojiSequenceKind.None;
        _presentation = EmojiPresentation.Text;
    }

    /// <summary>Gets the UTF-16 index of the first code unit of the current segment.</summary>
    public readonly int Start => _start;

    /// <summary>Gets the number of UTF-16 code units of the current segment.</summary>
    public readonly int Length => _end - _start;

    /// <summary>Gets the UTF-16 index after the last code unit of the current segment.</summary>
    public readonly int End => _end;

    /// <summary>Gets the current segment.</summary>
    public readonly ReadOnlySpan<char> Current => _text[_start.._end];

    /// <summary>Gets the kind of the current segment.</summary>
    public readonly EmojiSequenceKind Kind => _kind;

    /// <summary>Gets how the current segment is to be shown; <see cref="EmojiPresentation.Text"/> for a segment of kind <see cref="EmojiSequenceKind.None"/>.</summary>
    public readonly EmojiPresentation Presentation => _presentation;

    /// <summary>Gets this enumerator, so that <see langword="foreach"/> works on it.</summary>
    /// <returns>This enumerator.</returns>
    public readonly EmojiSequenceEnumerator GetEnumerator()
    {
        return this;
    }

    /// <summary>Moves to the next segment.</summary>
    /// <returns><see langword="true"/> when there is a next segment.</returns>
    public bool MoveNext()
    {
        if (_end >= _text.Length)
        {
            return false;
        }

        _start = _end;
        int end = GraphemeEnumerator.NextBoundary(_text, _start);
        EmojiSequenceKind kind = Classify(_text[_start..end], out EmojiPresentation presentation);
        if (kind == EmojiSequenceKind.None)
        {
            while (end < _text.Length)
            {
                int nextEnd = GraphemeEnumerator.NextBoundary(_text, end);
                if (Classify(_text[end..nextEnd], out _) != EmojiSequenceKind.None)
                {
                    break;
                }

                end = nextEnd;
            }
        }

        _end = end;
        _kind = kind;
        _presentation = presentation;
        return true;
    }

    /// <summary>Decides whether a grapheme cluster is exactly one emoji sequence.</summary>
    private static EmojiSequenceKind Classify(ReadOnlySpan<char> cluster, out EmojiPresentation presentation)
    {
        presentation = EmojiPresentation.Text;
        int first = GraphemeEnumerator.Decode(cluster, 0, out int firstLength);
        int index = firstLength;

        if (IsKeycapBase(first))
        {
            if (index < cluster.Length && cluster[index] == VariationSelector16)
            {
                index++;
            }

            if (index + 1 == cluster.Length && cluster[index] == CombiningEnclosingKeycap)
            {
                presentation = EmojiPresentation.Emoji;
                return EmojiSequenceKind.Keycap;
            }

            return EmojiSequenceKind.None;
        }

        if (UnicodeTables.IsRegionalIndicator(first))
        {
            if (index == cluster.Length)
            {
                presentation = EmojiPresentation.Emoji;
                return EmojiSequenceKind.Character;
            }

            int second = GraphemeEnumerator.Decode(cluster, index, out int secondLength);
            if (UnicodeTables.IsRegionalIndicator(second) && index + secondLength == cluster.Length)
            {
                presentation = EmojiPresentation.Emoji;
                return EmojiSequenceKind.Flag;
            }

            return EmojiSequenceKind.None;
        }

        index = 0;
        if (!TryReadElement(cluster, ref index, out bool isModifierSequence, out EmojiPresentation elementPresentation))
        {
            return EmojiSequenceKind.None;
        }

        if (index == cluster.Length)
        {
            presentation = elementPresentation;
            if (isModifierSequence)
            {
                return EmojiSequenceKind.Modifier;
            }

            return EmojiSequenceKind.Character;
        }

        if (cluster[index] == ZeroWidthJoiner)
        {
            while (index < cluster.Length && cluster[index] == ZeroWidthJoiner)
            {
                index++;
                if (!TryReadElement(cluster, ref index, out _, out _))
                {
                    return EmojiSequenceKind.None;
                }
            }

            if (index == cluster.Length)
            {
                presentation = EmojiPresentation.Emoji;
                return EmojiSequenceKind.Zwj;
            }

            return EmojiSequenceKind.None;
        }

        if (IsTagSpecification(cluster, index))
        {
            presentation = EmojiPresentation.Emoji;
            return EmojiSequenceKind.Tag;
        }

        return EmojiSequenceKind.None;
    }

    /// <summary>Reads an emoji character with its variation selector, or an emoji modifier sequence, at an index.</summary>
    private static bool TryReadElement(ReadOnlySpan<char> cluster, ref int index, out bool isModifierSequence, out EmojiPresentation presentation)
    {
        isModifierSequence = false;
        presentation = EmojiPresentation.Text;
        if (index >= cluster.Length)
        {
            return false;
        }

        int codePoint = GraphemeEnumerator.Decode(cluster, index, out int length);
        if (!UnicodeTables.IsEmoji(codePoint) || IsKeycapBase(codePoint) || UnicodeTables.IsRegionalIndicator(codePoint))
        {
            return false;
        }

        index += length;
        presentation = UnicodeTables.IsEmojiPresentation(codePoint) ? EmojiPresentation.Emoji : EmojiPresentation.Text;
        if (index < cluster.Length && cluster[index] == VariationSelector16)
        {
            index++;
            presentation = EmojiPresentation.Emoji;
        }
        else if (index < cluster.Length && cluster[index] == VariationSelector15)
        {
            index++;
            presentation = EmojiPresentation.Text;
        }
        else if (index < cluster.Length && UnicodeTables.IsEmojiModifierBase(codePoint))
        {
            int modifier = GraphemeEnumerator.Decode(cluster, index, out int modifierLength);
            if (UnicodeTables.IsEmojiModifier(modifier))
            {
                index += modifierLength;
                isModifierSequence = true;
                presentation = EmojiPresentation.Emoji;
            }
        }

        return true;
    }

    /// <summary>Gets whether the rest of the cluster from an index is one or more tag characters and the cancel tag.</summary>
    private static bool IsTagSpecification(ReadOnlySpan<char> cluster, int index)
    {
        int tags = 0;
        while (index < cluster.Length)
        {
            int codePoint = GraphemeEnumerator.Decode(cluster, index, out int length);
            index += length;
            if (codePoint is >= TagSpaceCodePoint and <= TagLastCodePoint)
            {
                tags++;
            }
            else
            {
                return codePoint == CancelTagCodePoint && tags > 0 && index == cluster.Length;
            }
        }

        return false;
    }

    private static bool IsKeycapBase(int codePoint)
    {
        return codePoint is >= '0' and <= '9' or '#' or '*';
    }
}
