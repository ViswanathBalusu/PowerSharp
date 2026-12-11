// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// A content type of a part: a media type with its optional parameters (ECMA-376-2:2021 clause 9.1.2, RFC 9110 section 8.3.1; FR-PKG-135).
/// </summary>
/// <remarks>
/// <para>
/// The grammar is <c>type "/" subtype *( OWS ";" OWS [ parameter ] )</c> with <c>parameter = name "=" value</c>, where type, subtype and name
/// are tokens and the value is a token or a quoted string. Spaces and tabs around the whole text and around the semicolons are allowed and are
/// not kept. The parameter values are kept without the quotes of a quoted string and without its backslash escapes.
/// </para>
/// <para>
/// Two content types are equal when their types, subtypes and parameter names agree up to the case of ASCII letters and their parameter values
/// agree exactly, parameters in the same order (FR-PKG-135). <see cref="Original"/> keeps the text as it was read, so that an unchanged content
/// type is written back as read; it is not part of the equality. The value <c>default</c> has no type and no parameters and equals no parsed
/// content type.
/// </para>
/// </remarks>
/// <param name="Type">The type, such as <c>image</c>, in the case in which it was read.</param>
/// <param name="Subtype">The subtype, such as <c>png</c>, in the case in which it was read.</param>
/// <param name="Parameters">The parameters in the order in which they were read; a parameter without a name and a value is not kept.</param>
public readonly record struct ContentType(string Type, string Subtype, IReadOnlyList<KeyValuePair<string, string>> Parameters)
{
    // The most parameters that a content type may have; a longer list is not a content type that any producer writes.
    private const int MaxParameters = 64;

    private readonly string? _original;

    // Used by TryParse: keeps the text that was read.
    private ContentType(string type, string subtype, IReadOnlyList<KeyValuePair<string, string>> parameters, string original)
        : this(type, subtype, parameters)
    {
        _original = original;
    }

    /// <summary>Gets the text that was parsed, unchanged; the empty string for <c>default</c>.</summary>
    public string Original => _original ?? string.Empty;

    /// <summary>
    /// Tries to parse a content type. The text is read once, never beyond its length, and nothing is allocated for text that is not a media
    /// type before its first violation of the grammar.
    /// </summary>
    /// <param name="value">The text, for example <c>image/png</c> or <c>text/plain; charset="utf-8"</c>.</param>
    /// <param name="contentType">The content type, or <c>default</c> when the text is not a media type.</param>
    /// <returns><see langword="true"/> when the text is a media type.</returns>
    public static bool TryParse(ReadOnlySpan<char> value, out ContentType contentType)
    {
        contentType = default;
        ReadOnlySpan<char> text = TrimWhitespace(value);
        int slash = text.IndexOf('/');
        if (slash <= 0)
        {
            return false;
        }

        int end = text.IndexOf(';');
        ReadOnlySpan<char> typeAndSubtype = TrimWhitespace(end < 0 ? text : text[..end]);
        slash = typeAndSubtype.IndexOf('/');
        if (slash <= 0 || slash == typeAndSubtype.Length - 1)
        {
            return false;
        }

        ReadOnlySpan<char> type = typeAndSubtype[..slash];
        ReadOnlySpan<char> subtype = typeAndSubtype[(slash + 1)..];
        if (!IsToken(type) || !IsToken(subtype))
        {
            return false;
        }

        List<KeyValuePair<string, string>>? parameters = null;
        if (end >= 0 && !TryParseParameters(text[end..], out parameters))
        {
            return false;
        }

        contentType = new ContentType(
            new string(type),
            new string(subtype),
            (IReadOnlyList<KeyValuePair<string, string>>?)parameters ?? [],
            new string(value));
        return true;
    }

    /// <summary>Tells whether this content type and another are the same media type (FR-PKG-135).</summary>
    /// <param name="other">The other content type.</param>
    /// <returns><see langword="true"/> when type, subtype and parameter names agree up to ASCII case and the parameter values agree exactly.</returns>
    public bool Equals(ContentType other)
    {
        if (!string.Equals(Type, other.Type, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Subtype, other.Subtype, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        IReadOnlyList<KeyValuePair<string, string>> mine = Parameters ?? [];
        IReadOnlyList<KeyValuePair<string, string>> theirs = other.Parameters ?? [];
        if (mine.Count != theirs.Count)
        {
            return false;
        }

        for (int i = 0; i < mine.Count; i++)
        {
            if (!string.Equals(mine[i].Key, theirs[i].Key, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(mine[i].Value, theirs[i].Value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets a hash code that is the same for content types that are equal.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(Type, StringComparer.OrdinalIgnoreCase);
        hash.Add(Subtype, StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> parameter in Parameters ?? [])
        {
            hash.Add(parameter.Key, StringComparer.OrdinalIgnoreCase);
            hash.Add(parameter.Value, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }

    /// <summary>Gets the text that was parsed.</summary>
    /// <returns><see cref="Original"/>.</returns>
    public override string ToString()
    {
        return Original;
    }

    // The text after the first semicolon of the media type, starting with it: ( OWS ";" OWS [ parameter ] )*.
    private static bool TryParseParameters(ReadOnlySpan<char> text, out List<KeyValuePair<string, string>>? parameters)
    {
        parameters = null;
        int position = 0;
        while (position < text.Length)
        {
            // text[position] is a semicolon here.
            position++;
            while (position < text.Length && IsWhitespace(text[position]))
            {
                position++;
            }

            if (position >= text.Length)
            {
                // A trailing semicolon: the parameter is optional.
                break;
            }

            if (text[position] == ';')
            {
                continue;
            }

            int equals = text[position..].IndexOf('=');
            if (equals <= 0)
            {
                return false;
            }

            ReadOnlySpan<char> name = text.Slice(position, equals);
            if (!IsToken(name))
            {
                return false;
            }

            position += equals + 1;
            if (!TryReadValue(text, ref position, out string? parsedValue))
            {
                return false;
            }

            parameters ??= [];
            if (parameters.Count >= MaxParameters)
            {
                return false;
            }

            parameters.Add(new KeyValuePair<string, string>(new string(name), parsedValue));

            while (position < text.Length && IsWhitespace(text[position]))
            {
                position++;
            }

            if (position < text.Length && text[position] != ';')
            {
                return false;
            }
        }

        return true;
    }

    // A token or a quoted string; leaves the position after it.
    private static bool TryReadValue(ReadOnlySpan<char> text, ref int position, out string value)
    {
        value = string.Empty;
        if (position >= text.Length)
        {
            return false;
        }

        if (text[position] != '"')
        {
            int start = position;
            while (position < text.Length && IsTokenChar(text[position]))
            {
                position++;
            }

            if (position == start)
            {
                return false;
            }

            value = new string(text.Slice(start, position - start));
            return true;
        }

        var builder = new StringBuilder();
        position++;
        while (position < text.Length)
        {
            char c = text[position++];
            if (c == '"')
            {
                value = builder.ToString();
                return true;
            }

            if (c == '\\')
            {
                if (position >= text.Length)
                {
                    return false;
                }

                c = text[position++];
            }

            if (!IsQuotedChar(c))
            {
                return false;
            }

            builder.Append(c);
        }

        // The closing quote is missing.
        return false;
    }

    private static ReadOnlySpan<char> TrimWhitespace(ReadOnlySpan<char> text)
    {
        int start = 0;
        int end = text.Length;
        while (start < end && IsWhitespace(text[start]))
        {
            start++;
        }

        while (end > start && IsWhitespace(text[end - 1]))
        {
            end--;
        }

        return text[start..end];
    }

    private static bool IsWhitespace(char c)
    {
        return c is ' ' or '\t';
    }

    // RFC 9110 section 5.6.2: tchar.
    private static bool IsTokenChar(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '!' or '#' or '$' or '%' or '&' or '\'' or '*' or '+' or '-' or '.' or '^' or '_' or '`' or '|' or '~';
    }

    private static bool IsToken(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return false;
        }

        foreach (char c in text)
        {
            if (!IsTokenChar(c))
            {
                return false;
            }
        }

        return true;
    }

    // RFC 9110 section 5.6.4: qdtext and the character after a backslash (tab, space, visible characters and obs-text).
    private static bool IsQuotedChar(char c)
    {
        return c is '\t' or ' ' or (>= '!' and <= '~') or (>= '\u0080' and <= 'ÿ');
    }
}
