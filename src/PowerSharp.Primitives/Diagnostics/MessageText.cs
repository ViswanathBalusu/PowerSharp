// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// Makes text that comes from a document safe to put into a diagnostic message, an argument or an exception
/// message (FR-DIA-006, FR-DIA-007, FR-DIA-114).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Sanitize(ReadOnlySpan{char})"/> first <b>truncates</b> a value of more than <see cref="MaxValueLength"/>
/// characters to its first 64 characters followed by <see cref="Ellipsis"/>, then <b>escapes</b> what could mislead a
/// reader or a model: every control character, the line and paragraph separators U+2028 and U+2029, the bidirectional
/// control characters of Unicode Standard Annex #9 (U+061C, U+200E, U+200F, U+202A to U+202E and U+2066 to U+2069) and
/// unpaired surrogates. Each becomes a visible <c>\uXXXX</c> sequence with four uppercase hexadecimal digits. Text
/// that passes through unchanged includes the backslash, so a Windows path stays readable.
/// </para>
/// <para>
/// Spec 38 section 5.4 escapes control characters other than tab and newline, because it protects multi-line text
/// fields. A diagnostic message is one line (FR-DIA-006) and the text sink writes one line per diagnostic (FR-DIA-024),
/// so this class escapes tab, carriage return and line feed as well. Truncation counts characters of the original
/// value, so an escaped result can be longer than 64 characters. A surrogate pair is never split: when the cut would
/// fall between its two halves, the pair is dropped.
/// </para>
/// <para>
/// All methods are culture-invariant and deterministic.
/// </para>
/// </remarks>
public static class MessageText
{
    /// <summary>The longest document-derived value that a message or argument keeps, in characters (FR-DIA-007).</summary>
    public const int MaxValueLength = 64;

    /// <summary>The marker appended to a truncated value: U+2026 HORIZONTAL ELLIPSIS.</summary>
    public const string Ellipsis = "\u2026";

    /// <summary>Truncates a document-derived value to <see cref="MaxValueLength"/> characters and escapes it.</summary>
    /// <param name="value">The value, or <see langword="null"/>.</param>
    /// <returns>The safe text; empty for <see langword="null"/>. The same instance when nothing had to change.</returns>
    public static string Sanitize(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        if (value.Length <= MaxValueLength && !NeedsEscape(value))
        {
            return value;
        }

        return Sanitize(value.AsSpan());
    }

    /// <summary>Truncates a document-derived value to <see cref="MaxValueLength"/> characters and escapes it.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The safe text.</returns>
    public static string Sanitize(ReadOnlySpan<char> value)
    {
        bool truncated = false;
        if (value.Length > MaxValueLength)
        {
            int keep = MaxValueLength;
            if (char.IsHighSurrogate(value[keep - 1]) && char.IsLowSurrogate(value[keep]))
            {
                keep--;
            }

            value = value[..keep];
            truncated = true;
        }

        string escaped = Escape(value);
        return truncated ? escaped + Ellipsis : escaped;
    }

    /// <summary>Truncates a value to <see cref="MaxValueLength"/> characters without escaping it.</summary>
    /// <param name="value">The value, or <see langword="null"/>.</param>
    /// <returns>The value, or its first characters followed by <see cref="Ellipsis"/>; empty for <see langword="null"/>.</returns>
    public static string Truncate(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        if (value.Length <= MaxValueLength)
        {
            return value;
        }

        int keep = MaxValueLength;
        if (char.IsHighSurrogate(value[keep - 1]) && char.IsLowSurrogate(value[keep]))
        {
            keep--;
        }

        return string.Concat(value.AsSpan(0, keep), Ellipsis);
    }

    /// <summary>Escapes control characters, bidirectional control characters and unpaired surrogates as <c>\uXXXX</c> without truncating.</summary>
    /// <param name="value">The text.</param>
    /// <returns>The escaped text, equal to the input when nothing needs escaping.</returns>
    public static string Escape(ReadOnlySpan<char> value)
    {
        int first = IndexOfEscapable(value, 0);
        if (first < 0)
        {
            return new string(value);
        }

        var builder = new StringBuilder(value.Length + 12);
        int copied = 0;
        int index = first;
        while (index >= 0)
        {
            builder.Append(value[copied..index]);
            builder.Append("\\u");
            builder.Append(((int)value[index]).ToString("X4", CultureInfo.InvariantCulture));
            copied = index + 1;
            index = IndexOfEscapable(value, copied);
        }

        builder.Append(value[copied..]);
        return builder.ToString();
    }

    /// <summary>Formats a value with the invariant culture, for message arguments (FR-DIA-006).</summary>
    /// <typeparam name="T">The type of the value, for example <see cref="int"/>, <see cref="long"/> or <see cref="double"/>.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>Its invariant text, independent of the host culture.</returns>
    public static string Invariant<T>(T value)
        where T : IFormattable
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.ToString(null, CultureInfo.InvariantCulture);
    }

    /// <summary>Tells whether <see cref="Escape"/> would change the text.</summary>
    /// <param name="value">The text.</param>
    /// <returns><see langword="true"/> when the text holds a character that is escaped.</returns>
    internal static bool NeedsEscape(ReadOnlySpan<char> value)
    {
        return IndexOfEscapable(value, 0) >= 0;
    }

    private static int IndexOfEscapable(ReadOnlySpan<char> value, int start)
    {
        for (int i = start; i < value.Length; i++)
        {
            char c = value[i];
            if (c < 0x20 || (c >= 0x7F && c <= 0x9F) || IsBidiOrSeparator(c))
            {
                return i;
            }

            if (char.IsHighSurrogate(c))
            {
                if (i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    i++;
                    continue;
                }

                return i;
            }

            if (char.IsLowSurrogate(c))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool IsBidiOrSeparator(char c)
    {
        // U+061C ARABIC LETTER MARK, U+200E and U+200F (LRM, RLM), U+2028 and U+2029 (line and paragraph separators),
        // U+202A to U+202E (LRE, RLE, PDF, LRO, RLO), U+2066 to U+2069 (LRI, RLI, FSI, PDI).
        return c == (char)0x061C
            || c == (char)0x200E
            || c == (char)0x200F
            || (c >= (char)0x2028 && c <= (char)0x202E)
            || (c >= (char)0x2066 && c <= (char)0x2069);
    }
}
