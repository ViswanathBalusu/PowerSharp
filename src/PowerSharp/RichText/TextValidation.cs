// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.RichText;

/// <summary>
/// The character rules of text in the text model (spec 11 section 3.2 invariants 2 and 3, FR-TXT-003, FR-TXT-004): run text
/// never holds a line or paragraph separator, and no text holds a character outside the XML 1.0 <c>Char</c> production or an
/// unpaired surrogate. U+0009 (tab) is allowed everywhere.
/// </summary>
/// <remarks>
/// Every failure is an <see cref="ArgumentException"/> whose message names the code point and its UTF-16 index, so that a caller
/// can find it in a long string. The checks validate the whole string before anything changes.
/// </remarks>
internal static class TextValidation
{
    /// <summary>The object replacement character that items without text contribute to agent text (spec 11 section 6.5).</summary>
    internal const char ObjectReplacement = '\uFFFC';

    /// <summary>The line tabulation (vertical tab) that a paragraph-level text turns into a line break (spec 11 section 6.6.1).</summary>
    internal const char LineTabulation = '\u000B';

    /// <summary>The line separator that a paragraph-level text turns into a line break (spec 11 section 6.6.1).</summary>
    internal const char LineSeparator = '\u2028';

    /// <summary>The paragraph separator, which separates paragraphs and never appears in a paragraph (spec 11 section 6.6.1).</summary>
    internal const char ParagraphSeparator = '\u2029';

    /// <summary>
    /// Checks the text of a run or of a field's cached value (<c>a:t</c>): it must hold no U+000A, U+000D, U+000B, U+2028 or
    /// U+2029 (invariant 2, FR-TXT-003) and only characters that XML 1.0 allows, with no unpaired surrogate (invariant 3,
    /// FR-TXT-004).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="parameterName">The name of the parameter or property that received the text.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The text breaks a rule; the message names the code point and its index.</exception>
    internal static void ThrowIfInvalidRunText(string text, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(text, parameterName);
        int index = FindInvalid(text, allowLineBreaks: false, out bool separator);
        if (index >= 0)
        {
            throw Invalid(text, index, separator, runText: true, parameterName);
        }
    }

    /// <summary>
    /// Checks the text of one paragraph given to a paragraph-level API such as <see cref="TextBody.AddParagraph(string?)"/>:
    /// U+000B and U+2028 are allowed because they become <see cref="LineBreak"/> items, U+000A, U+000D and U+2029 are refused
    /// because they would start another paragraph, and the XML rules of <see cref="ThrowIfInvalidRunText"/> apply.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="parameterName">The name of the parameter that received the text.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The text breaks a rule; the message names the code point and its index.</exception>
    internal static void ThrowIfInvalidParagraphText(string text, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(text, parameterName);
        int index = FindInvalid(text, allowLineBreaks: true, out bool separator);
        if (index >= 0)
        {
            throw Invalid(text, index, separator, runText: false, parameterName);
        }
    }

    /// <summary>Returns whether <paramref name="c"/> is one of the two characters a paragraph-level text turns into a line break.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for U+000B and U+2028.</returns>
    internal static bool IsLineBreak(char c)
    {
        return c is LineTabulation or LineSeparator;
    }

    /// <summary>Formats a UTF-16 code unit as <c>U+XXXX</c>.</summary>
    /// <param name="c">The code unit.</param>
    /// <returns>The text.</returns>
    internal static string FormatCodePoint(char c)
    {
        return "U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture);
    }

    // Returns the index of the first character that breaks a rule, or -1. separator tells whether it is a line or paragraph
    // separator rather than a character that XML does not allow.
    private static int FindInvalid(string text, bool allowLineBreaks, out bool separator)
    {
        separator = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is >= ' ' and < '\uD800' and not LineSeparator and not ParagraphSeparator)
            {
                continue;
            }

            switch (c)
            {
                case '\t':
                    continue;
                case '\n' or '\r' or ParagraphSeparator:
                    separator = true;
                    return i;
                case LineTabulation or LineSeparator:
                    if (allowLineBreaks)
                    {
                        continue;
                    }

                    separator = true;
                    return i;
                case < ' ' or '\uFFFE' or '\uFFFF':
                    return i;
                case >= '\uD800' and <= '\uDBFF':
                    if (i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    {
                        i++;
                        continue;
                    }

                    return i;
                case >= '\uDC00' and <= '\uDFFF':
                    return i;
                default:
                    continue;
            }
        }

        return -1;
    }

    private static ArgumentException Invalid(string text, int index, bool separator, bool runText, string parameterName)
    {
        char c = text[index];
        string where = " at index " + index.ToString(CultureInfo.InvariantCulture);
        string message;
        if (separator)
        {
            message = runText
                ? "Run text cannot contain " + FormatCodePoint(c) + " (" + SeparatorName(c) + ")" + where
                    + ". Start a new paragraph for a paragraph break, or insert a LineBreak item for a line break."
                : "The text of one paragraph cannot contain " + FormatCodePoint(c) + " (" + SeparatorName(c) + ")" + where
                    + ". Add one paragraph per line, or use U+000B or U+2028 for a line break inside the paragraph.";
        }
        else if (char.IsSurrogate(c))
        {
            message = "Text cannot contain the unpaired surrogate " + FormatCodePoint(c) + where
                + ". Every high surrogate must be followed by a low surrogate.";
        }
        else
        {
            message = "Text cannot contain " + FormatCodePoint(c) + where
                + ", which is not a character that XML 1.0 allows. Remove it or replace it with a printable character.";
        }

        return new ArgumentException(message, parameterName);
    }

    private static string SeparatorName(char c)
    {
        return c switch
        {
            '\n' => "line feed",
            '\r' => "carriage return",
            LineTabulation => "line tabulation",
            LineSeparator => "line separator",
            _ => "paragraph separator",
        };
    }
}
