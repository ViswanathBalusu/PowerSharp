// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The language of a shaping item as the OpenType language system tags shaping looks for in the font, in order of preference
/// (chapter 12 sections 3.4 and 4.5, FR-LYT-144). <see cref="FromLanguage"/> maps a BCP 47 language tag with a table generated from
/// the OpenType language system tag registry; <see cref="FromOpenTypeTag"/> names a language system directly.
/// </summary>
/// <remarks>
/// <para>
/// The default value is <see cref="Default"/>: no language system tag, so shaping uses the default language system of the script.
/// It does the same when the font has none of the tags.
/// </para>
/// <para>
/// Mapping a BCP 47 tag uses its primary language subtag (or its extended language subtag, so <c>zh-yue</c> is Cantonese). A
/// two-letter subtag stands for its ISO 639-3 identifier. The registry tags that list the identifier come first when they name this
/// language alone, then those that name a group of languages, deprecated tags last; an identifier the registry does not list falls back
/// to its macrolanguage, and a macrolanguage to its individual languages. Chinese takes the script and region subtags into account:
/// <c>zh-Hant</c> and <c>zh-TW</c> map to <c>ZHT </c>, <c>zh-HK</c> to <c>ZHH </c> then <c>ZHT </c>, <c>zh-MO</c> to <c>ZHTM</c>,
/// <c>ZHH </c> then <c>ZHT </c>, and other Chinese to <c>ZHS </c>. The deprecated subtags <c>iw</c>, <c>in</c>, <c>ji</c>, <c>jw</c>
/// and <c>mo</c> are read as <c>he</c>, <c>id</c>, <c>yi</c>, <c>jv</c> and <c>ro</c>, and the macrolanguage <c>no</c> as Norwegian
/// Bokmål (<c>nb</c>). A tag without a known language subtag maps to no tag; it is not an error, because language tags in documents
/// are often private or malformed.
/// </para>
/// <para>Two values are equal when they hold the same tags in the same order, whatever language tag they were made from.</para>
/// </remarks>
public readonly struct LanguageSystemTag : IEquatable<LanguageSystemTag>
{
    private readonly uint[]? _tags;
    private readonly string? _language;

    private LanguageSystemTag(uint[]? tags, string? language)
    {
        _tags = tags;
        _language = language;
    }

    /// <summary>Gets the default language system: no tag.</summary>
    public static LanguageSystemTag Default => default;

    /// <summary>Gets the BCP 47 tag the value was made from, as given; <see langword="null"/> for <see cref="Default"/> and for <see cref="FromOpenTypeTag"/>.</summary>
    public string? Language => _language;

    /// <summary>Gets a value indicating whether the value holds no tag, so that shaping uses the default language system.</summary>
    public bool IsDefault => _tags is null || _tags.Length == 0;

    /// <summary>Gets the tags as their big-endian values, in order of preference.</summary>
    internal ReadOnlySpan<uint> TagValues => _tags;

    /// <summary>Tells whether two values hold the same tags.</summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns><see langword="true"/> when the tags are equal and in the same order.</returns>
    public static bool operator ==(LanguageSystemTag left, LanguageSystemTag right)
    {
        return left.Equals(right);
    }

    /// <summary>Tells whether two values hold different tags.</summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns><see langword="true"/> when the tags differ.</returns>
    public static bool operator !=(LanguageSystemTag left, LanguageSystemTag right)
    {
        return !left.Equals(right);
    }

    /// <summary>Maps a BCP 47 language tag, such as <c>tr-TR</c>, <c>sr-Cyrl</c> or <c>zh-Hant-HK</c>, to language system tags.</summary>
    /// <param name="language">The language tag; subtags are separated by hyphens (underscores are accepted too) and letter case does not matter. <see langword="null"/> or white space gives <see cref="Default"/>.</param>
    /// <returns>The language system tags, possibly none.</returns>
    public static LanguageSystemTag FromLanguage(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return Default;
        }

        string trimmed = language.Trim();
        uint[]? tags = LanguageSystemTags.Map(trimmed);
        return new LanguageSystemTag(tags, trimmed);
    }

    /// <summary>Names a language system by its OpenType tag, such as <c>TRK </c>, registered or not.</summary>
    /// <param name="tag">The tag; <c>dflt</c> gives <see cref="Default"/>.</param>
    /// <returns>The language system.</returns>
    public static LanguageSystemTag FromOpenTypeTag(OpenTypeTag tag)
    {
        return tag.Value == LanguageSystemTags.DefaultLanguageTag ? Default : new LanguageSystemTag([tag.Value], null);
    }

    /// <summary>Gets the language system tags, in the order shaping looks for them in a font.</summary>
    /// <returns>The tags; none for <see cref="Default"/> and for a language the registry has no tag for.</returns>
    public IReadOnlyList<OpenTypeTag> GetOpenTypeTags()
    {
        ReadOnlySpan<uint> values = TagValues;
        var tags = new OpenTypeTag[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            tags[i] = new OpenTypeTag(values[i]);
        }

        return tags;
    }

    /// <summary>Tells whether another value holds the same tags.</summary>
    /// <param name="other">The other value.</param>
    /// <returns><see langword="true"/> when the tags are equal and in the same order.</returns>
    public bool Equals(LanguageSystemTag other)
    {
        return TagValues.SequenceEqual(other.TagValues);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is LanguageSystemTag other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        foreach (uint tag in TagValues)
        {
            hash.Add(tag);
        }

        return hash.ToHashCode();
    }

    /// <summary>Formats the value: the language tag it was made from, else its tags separated by commas, else <c>dflt</c>.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        if (_language is not null)
        {
            return _language;
        }

        return IsDefault ? "dflt" : string.Join(",", Array.ConvertAll(_tags!, SfntTag.ToText));
    }
}

/// <summary>Maps BCP 47 language tags to OpenType language system tags (FR-LYT-144); the table is in <c>LanguageSystemTags.g.cs</c>.</summary>
internal static partial class LanguageSystemTags
{
    /// <summary>The tag of the default language system in diagnostics and plans, <c>dflt</c>.</summary>
    public const uint DefaultLanguageTag = 0x64666C74;

    private static readonly uint s_zhs = SfntTag.Make("ZHS");
    private static readonly uint s_zht = SfntTag.Make("ZHT");
    private static readonly uint s_zhh = SfntTag.Make("ZHH");
    private static readonly uint s_zhtm = SfntTag.Make("ZHTM");
    private static readonly uint s_pgr = SfntTag.Make("PGR");
    private static readonly uint s_kge = SfntTag.Make("KGE");

    /// <summary>Maps a BCP 47 language tag to language system tags.</summary>
    /// <param name="language">The tag, trimmed and not empty.</param>
    /// <returns>The tags in order of preference, or <see langword="null"/> when the tag has no known language subtag.</returns>
    public static uint[]? Map(string language)
    {
        ArgumentNullException.ThrowIfNull(language);
        Span<char> code = stackalloc char[3];
        Span<char> script = stackalloc char[4];
        Span<char> region = stackalloc char[3];
        int codeLength = 0;
        int scriptLength = 0;
        int regionLength = 0;
        int index = 0;
        bool polytonic = false;
        ReadOnlySpan<char> rest = language;
        while (!rest.IsEmpty)
        {
            int separator = rest.IndexOfAny('-', '_');
            ReadOnlySpan<char> subtag = separator < 0 ? rest : rest[..separator];
            rest = separator < 0 ? [] : rest[(separator + 1)..];
            if (index == 0)
            {
                // The primary language subtag: two or three letters; anything else (private use 'x', grandfathered 'i', five to
                // eight letters) has no registry tag.
                if (subtag.Length is < 2 or > 3 || !IsLetters(subtag))
                {
                    return null;
                }

                codeLength = Lower(subtag, code);
            }
            else if (index == 1 && subtag.Length == 3 && IsLetters(subtag))
            {
                // An extended language subtag names the language itself (zh-yue is Cantonese).
                codeLength = Lower(subtag, code);
            }
            else if (subtag.Length == 4 && IsLetters(subtag) && scriptLength == 0 && regionLength == 0)
            {
                scriptLength = Lower(subtag, script);
            }
            else if (((subtag.Length == 2 && IsLetters(subtag)) || (subtag.Length == 3 && IsDigits(subtag))) && regionLength == 0)
            {
                regionLength = Lower(subtag, region);
            }
            else if (subtag.Equals("polyton", StringComparison.OrdinalIgnoreCase))
            {
                // The registered variant of polytonic Greek (el-polyton).
                polytonic = true;
            }
            else if (subtag.Length == 1)
            {
                // A singleton starts extensions or private use; nothing after it is a script or region.
                break;
            }

            index++;
        }

        ReadOnlySpan<char> primary = Alias(code[..codeLength]);
        ReadOnlySpan<uint> found = Find(primary);
        if (found.IsEmpty)
        {
            return null;
        }

        if (found.Contains(s_zhs))
        {
            return ChineseTags(primary, script[..scriptLength], region[..regionLength]);
        }

        // The registry gives Greek and Georgian a second tag for a historic orthography. A font that has only that language system means it for texts in it, not
        // for the language as such: monotonic Greek would get polytonic accents.
        uint historic = found.Contains(s_pgr) ? s_pgr : found.Contains(s_kge) ? s_kge : 0;
        if (historic == 0)
        {
            return found.ToArray();
        }

        uint[] modern = Array.FindAll(found.ToArray(), tag => tag != historic);
        return polytonic || script[..scriptLength].SequenceEqual("geok") ? [historic, .. modern] : modern;
    }

    /// <summary>Finds the registry tags of a two- or three-letter language subtag in lowercase.</summary>
    /// <param name="code">The subtag.</param>
    /// <returns>The tags in order of preference; empty when there is none.</returns>
    public static ReadOnlySpan<uint> Find(ReadOnlySpan<char> code)
    {
        if (code.Length is < 2 or > 3)
        {
            return [];
        }

        uint key = ((uint)code[0] << 16) | ((uint)code[1] << 8) | (code.Length > 2 ? code[2] : 0u);
        ReadOnlySpan<uint> keys = SubtagKeys;
        int found = keys.BinarySearch(key);
        return found < 0 ? [] : TagPool.Slice(ListStarts[found], ListLengths[found]);
    }

    private static uint[] ChineseTags(ReadOnlySpan<char> code, ReadOnlySpan<char> script, ReadOnlySpan<char> region)
    {
        bool hongKong = region.SequenceEqual("hk") || (region.IsEmpty && script.IsEmpty && code.SequenceEqual("yue"));
        if (region.SequenceEqual("mo"))
        {
            return [s_zhtm, s_zhh, s_zht];
        }

        if (script.SequenceEqual("hans"))
        {
            return [s_zhs];
        }

        if (hongKong)
        {
            return [s_zhh, s_zht];
        }

        return script.SequenceEqual("hant") || region.SequenceEqual("tw") ? [s_zht] : [s_zhs];
    }

    private static ReadOnlySpan<char> Alias(ReadOnlySpan<char> code)
    {
        return code switch
        {
            "iw" => "he",
            "in" => "id",
            "ji" => "yi",
            "jw" => "jv",
            "mo" => "ro",
            "no" => "nb",
            _ => code,
        };
    }

    private static int Lower(ReadOnlySpan<char> subtag, Span<char> destination)
    {
        for (int i = 0; i < subtag.Length; i++)
        {
            destination[i] = char.ToLowerInvariant(subtag[i]);
        }

        return subtag.Length;
    }

    private static bool IsLetters(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiLetter(c))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsDigits(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }
}
