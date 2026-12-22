// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;

namespace PowerSharp.RichText.Markdown;

/// <summary>Backslash escapes and entity and numeric character references (CommonMark 0.31.2 sections 2.4 and 2.5).</summary>
internal static class MarkdownEscapes
{
    /// <summary>Tells whether a backslash escapes a character: ASCII punctuation.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool IsEscapable(char c)
    {
        return char.IsAscii(c) && (char.IsPunctuation(c) || char.IsSymbol(c));
    }

    /// <summary>Resolves the escapes and references of a link destination or title.</summary>
    /// <param name="text">The text as written.</param>
    /// <returns>The resolved text.</returns>
    public static string Resolve(string text)
    {
        if (text.AsSpan().IndexOfAny('\\', '&') < 0)
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length;)
        {
            if (text[i] == '\\' && i + 1 < text.Length && IsEscapable(text[i + 1]))
            {
                _ = builder.Append(text[i + 1]);
                i += 2;
            }
            else if (text[i] == '&' && TryReadReference(text.AsSpan(i), out string resolved, out int length))
            {
                _ = builder.Append(resolved);
                i += length;
            }
            else
            {
                _ = builder.Append(text[i]);
                i++;
            }
        }

        return builder.ToString();
    }

    /// <summary>Reads a reference such as <c>&amp;amp;</c>, <c>&amp;#35;</c> or <c>&amp;#x22;</c>; it never looks further than 34 characters.</summary>
    /// <param name="text">The text from the ampersand on.</param>
    /// <param name="resolved">
    /// The characters it stands for: U+FFFD for a number that is no character, and also for a control character other than tab and line feed, which
    /// text of a presentation cannot hold.
    /// </param>
    /// <param name="length">The length of the reference.</param>
    /// <returns><see langword="true"/> when the text starts with a reference.</returns>
    public static bool TryReadReference(ReadOnlySpan<char> text, out string resolved, out int length)
    {
        resolved = string.Empty;
        length = 0;
        if (text.Length < 3)
        {
            return false;
        }

        int end = text[..Math.Min(text.Length, MarkdownEntities.MaxNameLength + 1)].IndexOf(';');
        if (end < 0)
        {
            return false;
        }

        if (text[1] == '#')
        {
            bool isHex = text[2] is 'x' or 'X';
            ReadOnlySpan<char> digits = text[(isHex ? 3 : 2)..end];
            if (digits.Length == 0
                || digits.Length > (isHex ? 6 : 7)
                || !int.TryParse(digits, isHex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out int value))
            {
                return false;
            }

            bool isValid = Rune.IsValid(value) && value is '\t' or '\n' or (>= ' ' and not 0xFFFE and not 0xFFFF);
            resolved = isValid && Rune.IsValid(value) ? new Rune(value).ToString() : "\uFFFD";
        }
        else if (MarkdownEntities.TryGetValue(text[1..(end + 1)], out ReadOnlySpan<char> characters))
        {
            resolved = characters.ToString();
        }
        else
        {
            return false;
        }

        length = end + 1;
        return true;
    }
}
