// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Conversion;

/// <summary>
/// The normalization of extracted text (spec 34 FR-LOW-129) and the three output forms of <see cref="PresentationText"/>: plain text,
/// Markdown and JSON (spec 34 section 6.7, FR-LOW-128).
/// </summary>
/// <remarks>
/// <para>
/// <b>Normalization</b> (<see cref="NormalizeText"/>) makes every line break LF (CR LF, CR and the vertical tab U+000B that
/// a line break inside a paragraph is written as), removes the white space (<see cref="char.IsWhiteSpace(char)"/>) at the end of every
/// line, removes the LF characters at the end of the text, and, when asked, applies Unicode NFC (UAX #15) with
/// <see cref="Normalizer"/>, which does not depend on the platform or on ICU. The form feed U+000C is not a line break here and is kept
/// inside a line, where the plain-text form would read it as a slide separator.
/// </para>
/// <para>
/// <b>Plain text.</b> The slides are separated by one form feed (U+000C); a slide with no text is an empty block, so the number of
/// form feeds is one less than the number of slides. A slide is its text, then the notes, comments, master and layout text, each under
/// its heading line (<c>--- notes ---</c>, <c>--- comments ---</c>, <c>--- master ---</c>, <c>--- layout ---</c>) and only when it is
/// not empty. The parts are joined by LF, and the output has no trailing LF.
/// </para>
/// <para>
/// <b>Markdown.</b> Each slide is the heading <c>## Slide {number}</c>, then each line of its text as a paragraph, then the notes as one
/// block quote (each line a paragraph of the quote), then the comments as a bullet list in which a reply is nested one level under
/// its comment. Blocks are separated by one empty line and the output has no trailing LF. The master and layout text are not part of
/// this form (the specification lists only the text, the notes and the comments). The form is for reading: empty lines and the white
/// space at the start of a line are dropped, and every character that Markdown would read as markup is escaped with a backslash, so
/// document text never becomes a heading, a list, a link, emphasis or HTML.
/// </para>
/// <para>
/// <b>JSON.</b> A compact array with one object per slide in slide order, the members of <see cref="SlideText"/> in camelCase
/// (<c>index</c>, <c>number</c>, <c>slideId</c>, <c>hidden</c>, <c>text</c>, <c>masterText</c>, <c>layoutText</c>, <c>notesText</c>,
/// <c>commentsText</c>, <c>contentHash</c>), all always present. It validates against <c>schemas/agent/presentation-text.schema.json</c>.
/// Strings use the escaping of <see cref="JavaScriptEncoder"/> for all Unicode ranges, so the output is ASCII-safe for markup
/// characters and readable for other scripts; a UTF-16 code unit that is not part of a valid pair becomes U+FFFD.
/// </para>
/// </remarks>
internal static class TextFormatters
{
    private const char FormFeed = '\u000C';
    private const char VerticalTab = '\u000B';

    private static readonly JsonWriterOptions s_jsonOptions = new()
    {
        Indented = false,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    // ---- Normalization (FR-LOW-129) ----

    /// <summary>Normalizes one extracted text: LF line breaks, no trailing white space on a line, no trailing LF, optionally NFC.</summary>
    /// <param name="text">The text.</param>
    /// <param name="nfc">Whether to apply Unicode NFC.</param>
    /// <returns>The normalized text; <paramref name="text"/> itself when nothing changes.</returns>
    internal static string NormalizeText(string text, bool nfc)
    {
        if (text.Length == 0)
        {
            return text;
        }

        if (HasNormalLines(text))
        {
            return nfc ? Normalizer.Normalize(text, UnicodeNormalizationForm.Nfc) : text;
        }

        // The output is never longer than the input: CR LF shrinks to LF and everything else is one character for one character.
        char[] buffer = ArrayPool<char>.Shared.Rent(text.Length);
        int length = 0;
        int index = 0;
        while (index < text.Length)
        {
            char c = text[index++];
            if (c == '\r')
            {
                if (index < text.Length && text[index] == '\n')
                {
                    index++;
                }

                length = TrimLine(buffer, length);
                buffer[length++] = '\n';
            }
            else if (c is '\n' or VerticalTab)
            {
                length = TrimLine(buffer, length);
                buffer[length++] = '\n';
            }
            else
            {
                buffer[length++] = c;
            }
        }

        length = TrimLine(buffer, length);
        while (length > 0 && buffer[length - 1] == '\n')
        {
            length--;
        }

        string result = length == text.Length && text.AsSpan().SequenceEqual(buffer.AsSpan(0, length)) ? text : new string(buffer, 0, length);
        ArrayPool<char>.Shared.Return(buffer);
        return nfc ? Normalizer.Normalize(result, UnicodeNormalizationForm.Nfc) : result;
    }

    // Whether every line ends with LF and without white space, and the last line has a character, which is so for most texts: they are not copied.
    private static bool HasNormalLines(string text)
    {
        if (char.IsWhiteSpace(text[^1]) || text.AsSpan().IndexOfAny('\r', VerticalTab) >= 0)
        {
            return false;
        }

        for (int end = text.IndexOf('\n', StringComparison.Ordinal); end >= 0; end = text.IndexOf('\n', end + 1))
        {
            if (end > 0 && text[end - 1] != '\n' && char.IsWhiteSpace(text[end - 1]))
            {
                return false;
            }
        }

        return true;
    }

    // Drops the white space at the end of the line that ends at length; returns the new length.
    private static int TrimLine(char[] buffer, int length)
    {
        while (length > 0 && buffer[length - 1] != '\n' && char.IsWhiteSpace(buffer[length - 1]))
        {
            length--;
        }

        return length;
    }

    /// <summary>Normalizes the five texts of a slide and recomputes its content hash.</summary>
    /// <param name="slide">The slide text as extracted.</param>
    /// <param name="nfc">Whether to apply Unicode NFC.</param>
    /// <returns>The slide text with normalized parts; <paramref name="slide"/> itself when no part changes.</returns>
    internal static SlideText Normalize(SlideText slide, bool nfc)
    {
        string text = NormalizeText(slide.Text, nfc);
        string master = NormalizeText(slide.MasterText, nfc);
        string layout = NormalizeText(slide.LayoutText, nfc);
        string notes = NormalizeText(slide.NotesText, nfc);
        string comments = NormalizeText(slide.CommentsText, nfc);
        if (ReferenceEquals(text, slide.Text)
            && ReferenceEquals(master, slide.MasterText)
            && ReferenceEquals(layout, slide.LayoutText)
            && ReferenceEquals(notes, slide.NotesText)
            && ReferenceEquals(comments, slide.CommentsText))
        {
            return slide;
        }

        return slide with
        {
            Text = text,
            MasterText = master,
            LayoutText = layout,
            NotesText = notes,
            CommentsText = comments,
            ContentHash = SlideText.ComputeContentHash(slide.Number, slide.SlideId, text, notes, comments),
        };
    }

    // ---- Plain text (section 6.7) ----

    /// <summary>Formats the slides as plain text.</summary>
    internal static string ToPlainText(IReadOnlyList<SlideText> slides)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < slides.Count; i++)
        {
            if (i > 0)
            {
                _ = builder.Append(FormFeed);
            }

            SlideText slide = slides[i];
            bool first = true;
            AppendPlainPart(builder, ref first, null, slide.Text);
            AppendPlainPart(builder, ref first, "--- notes ---", slide.NotesText);
            AppendPlainPart(builder, ref first, "--- comments ---", slide.CommentsText);
            AppendPlainPart(builder, ref first, "--- master ---", slide.MasterText);
            AppendPlainPart(builder, ref first, "--- layout ---", slide.LayoutText);
        }

        return builder.ToString();
    }

    private static void AppendPlainPart(StringBuilder builder, ref bool first, string? heading, string body)
    {
        if (body.Length == 0)
        {
            return;
        }

        if (!first)
        {
            _ = builder.Append('\n');
        }

        first = false;
        if (heading is not null)
        {
            _ = builder.Append(heading).Append('\n');
        }

        _ = builder.Append(body);
    }

    // ---- Markdown (section 6.7) ----

    /// <summary>Formats the slides as Markdown.</summary>
    internal static string ToMarkdown(IReadOnlyList<SlideText> slides)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < slides.Count; i++)
        {
            SlideText slide = slides[i];
            if (i > 0)
            {
                _ = builder.Append("\n\n");
            }

            _ = builder.Append("## Slide ").Append(slide.Number.ToString(CultureInfo.InvariantCulture));
            foreach (string line in slide.Text.Split('\n'))
            {
                if (TrimStart(line) is { Length: > 0 } content)
                {
                    _ = builder.Append("\n\n");
                    AppendEscaped(builder, content);
                }
            }

            bool firstNote = true;
            foreach (string line in slide.NotesText.Split('\n'))
            {
                if (TrimStart(line) is { Length: > 0 } content)
                {
                    _ = builder.Append(firstNote ? "\n\n> " : "\n>\n> ");
                    firstNote = false;
                    AppendEscaped(builder, content);
                }
            }

            bool firstComment = true;
            foreach (string line in slide.CommentsText.Split('\n'))
            {
                string content = TrimStart(line);
                if (content.Length == 0)
                {
                    continue;
                }

                // The comment text indents a reply by two spaces per level, which is the indent of a nested bullet.
                _ = builder.Append(firstComment ? "\n\n" : "\n").Append(' ', line.Length - content.Length).Append("- ");
                firstComment = false;
                AppendEscaped(builder, content);
            }
        }

        return builder.ToString();
    }

    private static string TrimStart(string line)
    {
        int start = 0;
        while (start < line.Length && char.IsWhiteSpace(line[start]))
        {
            start++;
        }

        return start == 0 ? line : line[start..];
    }

    // Appends one line with Markdown markup escaped. The line has no leading white space.
    private static void AppendEscaped(StringBuilder builder, string line)
    {
        int digits = 0;
        while (digits < line.Length && line[digits] is >= '0' and <= '9')
        {
            digits++;
        }

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            bool escape = c switch
            {
                '\\' or '`' or '*' or '_' or '[' or ']' or '<' or '>' or '~' => true,
                '#' or '-' or '+' => i == 0,
                '.' or ')' => i > 0 && i == digits && digits <= 9 && (i + 1 == line.Length || line[i + 1] == ' '),
                '&' => i + 1 < line.Length && (line[i + 1] == '#' || char.IsAsciiLetter(line[i + 1])),
                _ => false,
            };
            if (escape)
            {
                _ = builder.Append('\\');
            }

            _ = builder.Append(c);
        }
    }

    // ---- JSON (section 6.7) ----

    /// <summary>Formats the slides as the JSON array of <c>schemas/agent/presentation-text.schema.json</c>.</summary>
    internal static string ToJson(IReadOnlyList<SlideText> slides)
    {
        var output = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(output, s_jsonOptions))
        {
            writer.WriteStartArray();
            foreach (SlideText slide in slides)
            {
                writer.WriteStartObject();
                writer.WriteNumber("index", slide.Index);
                writer.WriteNumber("number", slide.Number);
                writer.WriteNumber("slideId", slide.SlideId);
                writer.WriteBoolean("hidden", slide.Hidden);
                writer.WriteString("text", WellFormed(slide.Text));
                writer.WriteString("masterText", WellFormed(slide.MasterText));
                writer.WriteString("layoutText", WellFormed(slide.LayoutText));
                writer.WriteString("notesText", WellFormed(slide.NotesText));
                writer.WriteString("commentsText", WellFormed(slide.CommentsText));
                writer.WriteString("contentHash", slide.ContentHash);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(output.WrittenSpan);
    }

    // A document can hold a high or low surrogate that has no partner, which JSON text in UTF-8 cannot express: it becomes U+FFFD.
    private static string WellFormed(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(c))
            {
                return Repair(text, i);
            }
        }

        return text;
    }

    private static string Repair(string text, int firstBad)
    {
        var builder = new StringBuilder(text.Length);
        _ = builder.Append(text, 0, firstBad);
        for (int i = firstBad; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = builder.Append(c).Append(text[++i]);
            }
            else
            {
                _ = builder.Append(char.IsSurrogate(c) ? '\uFFFD' : c);
            }
        }

        return builder.ToString();
    }
}
