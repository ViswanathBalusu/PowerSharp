// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.Import.Markdown.Parsing;

/// <summary>
/// Resolves backslash escapes and entity and numeric character references (CommonMark 0.31.2, sections 2.4 and
/// 2.5): in the strings the block phase resolves itself (link destinations and titles of link reference
/// definitions, the info string of a fenced code block) and, through <see cref="TryReadReference"/>, in the inline
/// phase.
/// </summary>
/// <remarks>
/// Named references are looked up in <see cref="HtmlEntities"/>, the generated WHATWG table. As CommonMark
/// requires, only names that end with a semicolon are recognized; an unknown name stays literal text.
/// </remarks>
internal static class CharacterReferences
{
    /// <summary>The longest name of an entity reference that CommonMark matches: a letter and up to 31 letters or digits.</summary>
    private const int MaxEntityNameLength = 32;

    /// <summary>Tells whether a character can be escaped with a backslash: an ASCII punctuation character.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for the 32 ASCII punctuation characters.</returns>
    public static bool IsEscapable(char c)
    {
        return c is >= '!' and <= '/' or >= ':' and <= '@' or >= '[' and <= '`' or >= '{' and <= '~';
    }

    /// <summary>Looks up a named character reference.</summary>
    /// <param name="name">The name without <c>&amp;</c> and <c>;</c>.</param>
    /// <param name="value">The characters the name stands for.</param>
    /// <returns><see langword="true"/> when <c>&amp;name;</c> is a named character reference of HTML.</returns>
    public static bool TryGetNamed(string name, out string value)
    {
        ArgumentNullException.ThrowIfNull(name);
        value = string.Empty;
        if (name.Length == 0 || name.Length > HtmlEntities.MaxNameLength - 1)
        {
            return false;
        }

        Span<char> withSemicolon = stackalloc char[name.Length + 1];
        name.AsSpan().CopyTo(withSemicolon);
        withSemicolon[name.Length] = ';';
        if (!HtmlEntities.TryGetValue(withSemicolon, out ReadOnlySpan<char> characters))
        {
            return false;
        }

        value = characters.ToString();
        return true;
    }

    /// <summary>Resolves the escapes and references in a string.</summary>
    /// <param name="text">The text as written.</param>
    /// <returns>The resolved text; <paramref name="text"/> itself when it holds nothing to resolve.</returns>
    public static string Resolve(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.AsSpan().IndexOfAny('\\', '&') < 0)
        {
            return text;
        }

        StringBuilder builder = new(text.Length);
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '\\' && i + 1 < text.Length && IsEscapable(text[i + 1]))
            {
                builder.Append(text[i + 1]);
                i += 2;
            }
            else if (c == '&' && TryReadReference(text, i, out string resolved, out int length))
            {
                builder.Append(resolved);
                i += length;
            }
            else
            {
                builder.Append(c);
                i++;
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Reads an entity or numeric character reference: <c>&amp;name;</c> with a name of the HTML table,
    /// <c>&amp;#</c> and 1 to 7 decimal digits and <c>;</c>, or <c>&amp;#x</c> and 1 to 6 hexadecimal digits and
    /// <c>;</c>. A numeric reference to U+0000, a surrogate or a value above U+10FFFF gives U+FFFD.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The offset of the <c>&amp;</c>.</param>
    /// <param name="resolved">The characters the reference stands for.</param>
    /// <param name="length">The number of characters of the reference, the <c>&amp;</c> and <c>;</c> included.</param>
    /// <returns><see langword="true"/> when a reference starts at <paramref name="start"/>.</returns>
    /// <remarks>The read never looks further than 34 characters past <paramref name="start"/>.</remarks>
    public static bool TryReadReference(string text, int start, out string resolved, out int length)
    {
        resolved = string.Empty;
        length = 0;
        int i = start + 1;
        if (i >= text.Length)
        {
            return false;
        }

        if (text[i] == '#')
        {
            i++;
            bool hex = i < text.Length && (text[i] == 'x' || text[i] == 'X');
            if (hex)
            {
                i++;
            }

            int digitsStart = i;
            long value = 0;
            int maxDigits = hex ? 6 : 7;
            while (i < text.Length && i - digitsStart < maxDigits && TryDigit(text[i], hex, out int digit))
            {
                value = (value * (hex ? 16 : 10)) + digit;
                i++;
            }

            if (i == digitsStart || i >= text.Length || text[i] != ';')
            {
                return false;
            }

            bool valid = value is > 0 and <= 0x10FFFF && value is not (>= 0xD800 and <= 0xDFFF);
            resolved = valid ? char.ConvertFromUtf32((int)value) : "\uFFFD";
            length = i + 1 - start;
            return true;
        }

        int nameStart = i;
        if (!char.IsAsciiLetter(text[i]))
        {
            return false;
        }

        while (i < text.Length && i - nameStart < MaxEntityNameLength && char.IsAsciiLetterOrDigit(text[i]))
        {
            i++;
        }

        if (i - nameStart < 2 || i >= text.Length || text[i] != ';')
        {
            return false;
        }

        if (!HtmlEntities.TryGetValue(text.AsSpan(nameStart, i + 1 - nameStart), out ReadOnlySpan<char> characters))
        {
            return false;
        }

        resolved = characters.ToString();
        length = i + 1 - start;
        return true;
    }

    private static bool TryDigit(char c, bool hex, out int digit)
    {
        if (c is >= '0' and <= '9')
        {
            digit = c - '0';
            return true;
        }

        if (hex && c is >= 'a' and <= 'f')
        {
            digit = c - 'a' + 10;
            return true;
        }

        if (hex && c is >= 'A' and <= 'F')
        {
            digit = c - 'A' + 10;
            return true;
        }

        digit = 0;
        return false;
    }
}
