// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.AgentInterface;

namespace PowerSharp.Conversion;

/// <summary>
/// Writes the prefix-stable prompt text of <see cref="PresentationText"/> (spec 34 section 6.8, FR-LOW-130) and computes the content hash
/// of a slide block (FR-LOW-131).
/// </summary>
/// <remarks>
/// <para>
/// <b>Shape of the output.</b> The output is the slide blocks in slide order, each preceded by one empty line except the first, and then
/// the deck block. A slide block is the line <c>[slide {number} {ref}]</c> with the canonical ref of the slide (spec 38 section 4,
/// <c>slide:{id}</c>), then the slide text, and when they are not empty the notes under <c>[notes]</c> and the comments under
/// <c>[comments]</c>. Every text is inside a <c>&lt;document_content&gt;</c> block, so the line between the tags is always data
/// (spec 38 section 5.4). The master and layout text are not part of a block (spec 34 section 6.8 rule 1). The deck block is the line
/// <c>[deck]</c>, the line <c>slides: {count}</c> and, when the presentation has a title, <c>[title]</c> with the title in a
/// <c>&lt;document_content&gt;</c> block. A block has no LF at its end, and a slide without any text is the header line alone.
/// </para>
/// <para>
/// <b>Prefix stability.</b> A block depends on its own slide only: its number, its id and its three texts. Nothing that comes before it
/// depends on it, so the output up to the start of block k (the empty line before it included) is the same whatever slide k and the
/// slides after it hold, and appending slides changes only what follows the last old block. The count and the title are in the last
/// block, which is why they are the only deck-level facts. There are no timestamps, versions, counts of later items or random values.
/// </para>
/// <para>
/// <b>Escaping</b> (spec 38 section 5.4). Document text is normalized as in FR-LOW-129 (LF line breaks, no trailing white space on a
/// line, no LF at the end) and then written with these escapes: a backslash is <c>\\</c>; the <c>&lt;</c> of every
/// <c>&lt;document_content</c> and <c>&lt;/document_content</c> (any letter case) is <c>\u003C</c>, so the delimiter cannot be closed
/// or opened from inside; a control character other than tab and LF, a bidirectional embedding, override or isolate character
/// (U+202A to U+202E, U+2066 to U+2069) and a UTF-16 code unit that is not part of a valid pair are <c>\uXXXX</c> with four upper-case
/// hexadecimal digits. The escaping is injective (the backslash is always doubled, so a <c>\u</c> in the output is always an escape),
/// which keeps <see cref="SlideText.ContentHash"/> from treating two different texts as one.
/// </para>
/// </remarks>
internal static class PromptTextWriter
{
    private const string DelimiterName = "document_content";

    // What a block has beside the texts: the header, the tags and the delimiters.
    private const int BlockOverhead = 256;

    /// <summary>Writes the prompt text of slides.</summary>
    /// <param name="slides">The slides in slide order.</param>
    /// <param name="deckTitle">The title of the presentation, or <see langword="null"/> or empty when it has none.</param>
    /// <param name="options">The options.</param>
    /// <returns>The prompt text; empty only when there are no slides and the deck block is left out.</returns>
    internal static string Write(IReadOnlyList<SlideText> slides, string? deckTitle, PromptTextOptions options)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < slides.Count; i++)
        {
            SlideText slide = slides[i];
            if (i > 0)
            {
                _ = builder.Append("\n\n");
            }

            AppendSlideBlock(builder, slide.Number, slide.SlideId, slide.Text, slide.NotesText, slide.CommentsText, options.IncludeNotes, options.IncludeComments);
        }

        if (options.IncludeDeckBlock)
        {
            if (slides.Count > 0)
            {
                _ = builder.Append("\n\n");
            }

            AppendDeckBlock(builder, slides.Count, deckTitle);
        }

        return builder.ToString();
    }

    /// <summary>Computes the content hash of a slide: the SHA-256 digest of its complete slide block (FR-LOW-131).</summary>
    /// <param name="number">The number of the slide.</param>
    /// <param name="slideId">The id of the slide.</param>
    /// <param name="text">The text of the slide.</param>
    /// <param name="notesText">The notes text.</param>
    /// <param name="commentsText">The comments text.</param>
    /// <returns>The digest as 64 lowercase hexadecimal digits.</returns>
    internal static string ComputeBlockHash(int number, uint slideId, string text, string notesText, string commentsText)
    {
        var builder = new StringBuilder(text.Length + notesText.Length + commentsText.Length + BlockOverhead);
        AppendSlideBlock(builder, number, slideId, text, notesText, commentsText, includeNotes: true, includeComments: true);

        // The block is as long as the text of the slide, so it is hashed in pieces and without a copy.
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Encoder encoder = Encoding.UTF8.GetEncoder();
        Span<byte> bytes = stackalloc byte[1024];
        foreach (ReadOnlyMemory<char> chunk in builder.GetChunks())
        {
            ReadOnlySpan<char> rest = chunk.Span;
            while (!rest.IsEmpty)
            {
                encoder.Convert(rest, bytes, flush: false, out int used, out int written, out _);
                hash.AppendData(bytes[..written]);
                rest = rest[used..];
            }
        }

        encoder.Convert([], bytes, flush: true, out _, out int left, out _);
        hash.AppendData(bytes[..left]);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>Appends one slide block, without a separator before it and without a LF at its end.</summary>
    internal static void AppendSlideBlock(StringBuilder builder, int number, uint slideId, string text, string notesText, string commentsText, bool includeNotes, bool includeComments)
    {
        _ = builder.Append("[slide ")
            .Append(number.ToString(CultureInfo.InvariantCulture))
            .Append(' ')
            .Append(new ElementRef(RefScope.Slide(slideId)).ToString())
            .Append(']');
        AppendPart(builder, null, text);
        if (includeNotes)
        {
            AppendPart(builder, "[notes]", notesText);
        }

        if (includeComments)
        {
            AppendPart(builder, "[comments]", commentsText);
        }
    }

    // The deck block: the number of slide blocks and the title, the only deck-level facts (spec 34 section 6.8 rule 1).
    private static void AppendDeckBlock(StringBuilder builder, int slideCount, string? title)
    {
        _ = builder.Append("[deck]\nslides: ").Append(slideCount.ToString(CultureInfo.InvariantCulture));
        AppendPart(builder, "[title]", title ?? string.Empty);
    }

    // Appends "\n{tag}" (when there is a tag) and the text in its delimiters, or nothing when the text is empty.
    private static void AppendPart(StringBuilder builder, string? tag, string text)
    {
        string normalized = TextFormatters.NormalizeText(text, nfc: false);
        if (normalized.Length == 0)
        {
            return;
        }

        if (tag is not null)
        {
            _ = builder.Append('\n').Append(tag);
        }

        _ = builder.Append("\n<").Append(DelimiterName).Append(">\n");
        AppendEscaped(builder, normalized);
        _ = builder.Append("\n</").Append(DelimiterName).Append('>');
    }

    /// <summary>Appends document text with the escapes of spec 38 section 5.4 (see the remarks of this class).</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="text">The text.</param>
    internal static void AppendEscaped(StringBuilder builder, string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\\')
            {
                _ = builder.Append("\\\\");
            }
            else if (c == '<' && IsDelimiterAt(text, i))
            {
                _ = builder.Append("\\u003C");
            }
            else if (c is '\t' or '\n')
            {
                _ = builder.Append(c);
            }
            else if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = builder.Append(c).Append(text[++i]);
            }
            else if (char.IsControl(c) || char.IsSurrogate(c) || IsBidiControl(c))
            {
                AppendUnicodeEscape(builder, c);
            }
            else
            {
                _ = builder.Append(c);
            }
        }
    }

    // True when the '<' at the index opens or closes the delimiter: "<document_content" or "</document_content", in any letter case.
    private static bool IsDelimiterAt(string text, int index)
    {
        ReadOnlySpan<char> rest = text.AsSpan(index + 1);
        if (rest.Length > 0 && rest[0] == '/')
        {
            rest = rest[1..];
        }

        return rest.StartsWith(DelimiterName, StringComparison.OrdinalIgnoreCase);
    }

    // The bidirectional embeddings, overrides and isolates that spec 38 section 5.4 names: U+202A to U+202E and U+2066 to U+2069.
    private static bool IsBidiControl(char c)
    {
        return c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069';
    }

    private static void AppendUnicodeEscape(StringBuilder builder, char c)
    {
        const string HexDigits = "0123456789ABCDEF";
        _ = builder.Append("\\u")
            .Append(HexDigits[(c >> 12) & 0xF])
            .Append(HexDigits[(c >> 8) & 0xF])
            .Append(HexDigits[(c >> 4) & 0xF])
            .Append(HexDigits[c & 0xF]);
    }
}
