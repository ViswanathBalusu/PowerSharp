// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Import.Markdown.Parsing;

/// <summary>
/// Resolves backslash escapes and entity and numeric character references (CommonMark 0.31.2, sections 2.4 and
/// 6.2) in the strings the block phase has to resolve itself: link destinations and titles of link reference
/// definitions, and the info string of a fenced code block.
/// </summary>
/// <remarks>
/// Named references are looked up in <see cref="TryGetNamed"/>. T40.10.03 replaces that table with the generated
/// WHATWG list (<c>HtmlEntities</c>); until then it holds the references that the specification examples use and a
/// few common ones, and an unknown name stays literal text.
/// </remarks>
internal static class CharacterReferences
{
    private static readonly FrozenDictionary<string, string> s_named = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["amp"] = "&",
        ["lt"] = "<",
        ["gt"] = ">",
        ["quot"] = "\"",
        ["apos"] = "'",
        ["nbsp"] = " ",
        ["copy"] = "©",
        ["reg"] = "®",
        ["auml"] = "ä",
        ["Auml"] = "Ä",
        ["ouml"] = "ö",
        ["Ouml"] = "Ö",
        ["uuml"] = "ü",
        ["Uuml"] = "Ü",
        ["szlig"] = "ß",
        ["eacute"] = "é",
        ["egrave"] = "è",
        ["AElig"] = "Æ",
        ["ndash"] = "–",
        ["mdash"] = "—",
        ["lsquo"] = "‘",
        ["rsquo"] = "’",
        ["ldquo"] = "“",
        ["rdquo"] = "”",
        ["hellip"] = "…",
        ["bull"] = "•",
        ["trade"] = "™",
        ["euro"] = "€",
        ["Dcaron"] = "Ď",
        ["HilbertSpace"] = "ℋ",
        ["DifferentialD"] = "ⅆ",
        ["ClockwiseContourIntegral"] = "∲",
        ["ngE"] = "≧̸",
    }.ToFrozenDictionary(StringComparer.Ordinal);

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
    /// <returns><see langword="true"/> when the name is known.</returns>
    public static bool TryGetNamed(string name, out string value)
    {
        return s_named.TryGetValue(name, out value!);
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
            else if (c == '&' && TryReadReference(text, i, out string? resolved, out int length))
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

    private static bool TryReadReference(string text, int start, out string? resolved, out int length)
    {
        resolved = null;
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
            resolved = valid ? char.ConvertFromUtf32((int)value) : "�";
            length = i + 1 - start;
            return true;
        }

        int nameStart = i;
        while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i])))
        {
            i++;
        }

        if (i == nameStart || i >= text.Length || text[i] != ';' || !char.IsAsciiLetter(text[nameStart]))
        {
            return false;
        }

        if (!TryGetNamed(text.Substring(nameStart, i - nameStart), out string? value2))
        {
            return false;
        }

        resolved = value2;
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
