// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// The character remapping of the symbol fonts Symbol, Wingdings, Wingdings 2, Wingdings 3 and Webdings (chapter 12 section 6.6,
/// FR-LYT-072): when such a font is not installed, the characters that its text uses are replaced by the Unicode characters that stand
/// for the glyphs of the font, so that a bullet such as the small black square of Wingdings keeps its shape in any font that has it.
/// </summary>
/// <remarks>
/// <para>
/// A symbol font has its glyphs at the character codes U+0020 to U+00FF, which Windows also reaches as U+F020 to U+F0FF (the private-use
/// offset of the symbol <c>cmap</c>, FR-LYT-011); an OOXML run names either form (<c>buChar</c> of a Wingdings bullet is usually U+00A7
/// or U+F0A7). Both forms give the same result. A code that the table has no entry for is not remapped, and neither is a character
/// outside the two ranges.
/// </para>
/// <para>
/// The table is the team-authored data file <c>Data/WingdingsToUnicode.json</c> (embedded in the assembly, read on first use with
/// <see cref="Utf8JsonReader"/>, so that the class is safe for trimming and NativeAOT). It is built from the glyph tables that
/// Unicode publishes for Wingdings and Webdings (UTC L2/12-368) and from the Adobe Symbol encoding to Unicode table; the file says
/// how. A character that a font lacks is added to the file, without a code change. The class is thread-safe.
/// </para>
/// </remarks>
internal static class SymbolFontRemapping
{
    /// <summary>The logical name of the embedded table.</summary>
    internal const string ResourceName = "PowerSharp.Text.Fonts.WingdingsToUnicode.json";

    /// <summary>The first character code that a symbol font has glyphs for.</summary>
    internal const int FirstCode = 0x20;

    /// <summary>The last character code that a symbol font has glyphs for.</summary>
    internal const int LastCode = 0xFF;

    private const int PrivateUseOffset = 0xF000;

    private static readonly Lazy<FrozenDictionary<string, int[]>> s_tables = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Gets the names of the fonts that the table has, in the order of the file.</summary>
    internal static IReadOnlyCollection<string> Families => s_tables.Value.Keys;

    /// <summary>Tells whether a family is one of the symbol fonts that the table remaps.</summary>
    /// <param name="family">The family name; spaces around it and case do not matter.</param>
    /// <returns><see langword="true"/> for Symbol, Wingdings, Wingdings 2, Wingdings 3 and Webdings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    internal static bool IsRemapped(string family)
    {
        return BuiltInSubstitutions.RemapsCharacters(family);
    }

    /// <summary>Gets the number of characters that the table maps for a font.</summary>
    /// <param name="family">The family name.</param>
    /// <returns>The number of character codes with an entry; 0 for a family that is not a symbol font.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    internal static int Count(string family)
    {
        ArgumentNullException.ThrowIfNull(family);
        if (!s_tables.Value.TryGetValue(family.Trim(), out int[]? table))
        {
            return 0;
        }

        int count = 0;
        foreach (int value in table)
        {
            if (value != 0)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Maps one character of a symbol font to the Unicode character that stands for its glyph.</summary>
    /// <param name="family">The family name of the symbol font, such as <c>Wingdings</c>.</param>
    /// <param name="codePoint">The character: U+0020 to U+00FF, or U+F020 to U+F0FF.</param>
    /// <param name="mapped">The Unicode code point; <paramref name="codePoint"/> when there is no entry.</param>
    /// <returns><see langword="true"/> when the table has an entry for the character in that font.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    internal static bool TryMap(string family, int codePoint, out int mapped)
    {
        ArgumentNullException.ThrowIfNull(family);
        mapped = codePoint;
        int code = ToCode(codePoint);
        if (code < 0 || !s_tables.Value.TryGetValue(family.Trim(), out int[]? table))
        {
            return false;
        }

        int value = table[code - FirstCode];
        if (value == 0)
        {
            return false;
        }

        mapped = value;
        return true;
    }

    /// <summary>Maps the characters of a text; characters without an entry stay as they are.</summary>
    /// <param name="family">The family name of the symbol font.</param>
    /// <param name="text">The text, UTF-16.</param>
    /// <returns>The mapped text, or <see langword="null"/> when no character of the text has an entry (the text is used as it is).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    internal static string? Map(string family, ReadOnlySpan<char> text)
    {
        ArgumentNullException.ThrowIfNull(family);
        if (!s_tables.Value.TryGetValue(family.Trim(), out int[]? table))
        {
            return null;
        }

        StringBuilder? builder = null;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            int code = ToCode(c);
            int value = code < 0 ? 0 : table[code - FirstCode];
            if (value != 0)
            {
                builder ??= new StringBuilder(text.Length + 2).Append(text[..i]);
                builder.Append(char.ConvertFromUtf32(value));
            }
            else
            {
                builder?.Append(c);
            }
        }

        return builder?.ToString();
    }

    private static int ToCode(int codePoint)
    {
        if (codePoint is >= FirstCode and <= LastCode)
        {
            return codePoint;
        }

        return codePoint is >= PrivateUseOffset + FirstCode and <= PrivateUseOffset + LastCode ? codePoint - PrivateUseOffset : -1;
    }

    private static FrozenDictionary<string, int[]> Load()
    {
        using Stream stream = typeof(SymbolFontRemapping).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The symbol font table " + ResourceName + " is not embedded in the PowerSharp.Text assembly.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return Parse(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }

    /// <summary>Reads the table file: the <c>fonts</c> object holds one object per font, with the character code as the name and the code point as the value (both hexadecimal).</summary>
    internal static FrozenDictionary<string, int[]> Parse(ReadOnlySpan<byte> json)
    {
        var tables = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Disallow });
        try
        {
            ExpectToken(ref reader, JsonTokenType.StartObject);
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                bool isFonts = reader.ValueTextEquals("fonts"u8);
                _ = reader.Read();
                if (!isFonts)
                {
                    reader.Skip();
                    continue;
                }

                ExpectCurrent(in reader, JsonTokenType.StartObject);
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    string family = reader.GetString()!;
                    _ = reader.Read();
                    tables[family] = ParseFont(family, ref reader);
                }
            }
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException("The symbol font table " + ResourceName + " is not valid: " + exception.Message, exception);
        }

        return tables.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static int[] ParseFont(string family, ref Utf8JsonReader reader)
    {
        ExpectCurrent(in reader, JsonTokenType.StartObject);
        int[] table = new int[LastCode - FirstCode + 1];
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            string key = reader.GetString()!;
            _ = reader.Read();
            string value = reader.GetString() ?? string.Empty;
            if (!int.TryParse(key, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int code)
                || code is < FirstCode or > LastCode
                || !int.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int codePoint)
                || codePoint is <= 0 or > 0x10FFFF
                || codePoint is >= 0xD800 and <= 0xDFFF)
            {
                throw new JsonException("The entry " + key + " of " + family + " is not a character code with a code point.");
            }

            table[code - FirstCode] = codePoint;
        }

        return table;
    }

    private static void ExpectToken(ref Utf8JsonReader reader, JsonTokenType expected)
    {
        if (!reader.Read())
        {
            throw new JsonException("The file is empty.");
        }

        ExpectCurrent(in reader, expected);
    }

    private static void ExpectCurrent(in Utf8JsonReader reader, JsonTokenType expected)
    {
        if (reader.TokenType != expected)
        {
            throw new JsonException("Expected " + expected + " but found " + reader.TokenType + ".");
        }
    }
}
