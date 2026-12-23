// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>
/// The Unicode text of glyph names (T31.11.02, FR-IMP-185): section 2 of the Adobe Glyph List Specification. A name loses everything from its first
/// period; its parts between underscores are looked up in the Adobe Glyph List, or read as <c>uniXXXX...</c> or <c>uXXXX</c> to <c>uXXXXXX</c>.
/// </summary>
internal static class GlyphNames
{
    private const int MaxNameLength = 1024;

    private static readonly SearchValues<char> s_capitalHexDigits = SearchValues.Create("0123456789ABCDEF");
    private static readonly Lazy<Dictionary<string, string>> s_adobe = new(static () => Read(GlyphList.Adobe), LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<Dictionary<string, string>> s_dingbats = new(static () => Read(GlyphList.ZapfDingbats), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Gets the text of a glyph name.</summary>
    /// <param name="name">The name.</param>
    /// <param name="isZapfDingbats">Whether the font is ITC Zapf Dingbats, whose own names come before the Adobe Glyph List.</param>
    /// <returns>The text, or <see langword="null"/> when the name says nothing about a character.</returns>
    public static string? ToUnicode(string? name, bool isZapfDingbats = false)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength)
        {
            return null;
        }

        int period = name.IndexOf('.', StringComparison.Ordinal);
        ReadOnlySpan<char> rest = period < 0 ? name : name.AsSpan(0, period);
        if (rest.IndexOf('_') < 0)
        {
            return MapComponent(rest, isZapfDingbats);
        }

        var text = new StringBuilder();
        foreach (Range part in rest.Split('_'))
        {
            text.Append(MapComponent(rest[part], isZapfDingbats));
        }

        return text.Length == 0 ? null : text.ToString();
    }

    private static string? MapComponent(ReadOnlySpan<char> name, bool isZapfDingbats)
    {
        if (name.IsEmpty)
        {
            return null;
        }

        if (isZapfDingbats && s_dingbats.Value.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name, out string? text))
        {
            return text;
        }

        if (s_adobe.Value.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name, out text))
        {
            return text;
        }

        if (name.Length >= 7 && name.StartsWith("uni", StringComparison.Ordinal) && (name.Length - 3) % 4 == 0)
        {
            return MapUtf16(name[3..]);
        }

        return name.Length is >= 5 and <= 7 && name[0] == 'u' && TryReadHex(name[1..], out int codePoint) && Rune.IsValid(codePoint)
            ? char.ConvertFromUtf32(codePoint)
            : null;
    }

    // Groups of four digits, none of them a surrogate.
    private static string? MapUtf16(ReadOnlySpan<char> digits)
    {
        var text = new StringBuilder(digits.Length / 4);
        for (int i = 0; i < digits.Length; i += 4)
        {
            if (!TryReadHex(digits.Slice(i, 4), out int value) || char.IsSurrogate((char)value))
            {
                return null;
            }

            text.Append((char)value);
        }

        return text.ToString();
    }

    // The specification allows capital digits only, so that a name such as "uacute" or "ubreve" is no number.
    private static bool TryReadHex(ReadOnlySpan<char> digits, out int value)
    {
        value = 0;
        return !digits.ContainsAnyExcept(s_capitalHexDigits) && int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
    }

    private static Dictionary<string, string> Read(ReadOnlySpan<byte> lines)
    {
        var names = new Dictionary<string, string>(4400, StringComparer.Ordinal);
        Span<char> characters = stackalloc char[16];
        foreach (Range line in lines.Split((byte)'\n'))
        {
            ReadOnlySpan<byte> entry = lines[line];
            int separator = entry.IndexOf((byte)';');
            if (separator < 0)
            {
                continue;
            }

            int count = 0;
            for (int i = separator + 1; i + 4 <= entry.Length; i += 5)
            {
                characters[count++] = (char)int.Parse(entry.Slice(i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            }

            names[Encoding.ASCII.GetString(entry[..separator])] = new string(characters[..count]);
        }

        return names;
    }
}
