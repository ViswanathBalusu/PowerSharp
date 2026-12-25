// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The locale and currency tags of number-format codes and the language lookups of <see cref="NumberFormatCulture"/> (spec 16 section 6.13.12,
/// FR-CHM-370, FR-CHM-372). <c>[$sym-LCID]</c> and <c>[$-LCID]</c> select the month and day names and the AM and PM designators of a section
/// from the LCID table when it lists the LCID, and the names of the context culture otherwise. The system tags <c>[$-F800]</c> and
/// <c>[$-F400]</c> (and their <c>x-sysdate</c> and <c>x-systime</c> forms) are expanded by <see cref="DateTimeSectionFormatter"/> with the long
/// date and long time patterns of the context culture. Nothing here reads the host culture.
/// </summary>
internal static class LocaleTags
{
    /// <summary>The LCID of <c>[$-F800]</c>: the system long date.</summary>
    public const int SystemLongDate = 0xF800;

    /// <summary>The LCID of <c>[$-F400]</c>: the system long time.</summary>
    public const int SystemLongTime = 0xF400;

    /// <summary>The token <see cref="NumberFormatToken.Char"/> of the system long date tags.</summary>
    public const char LongDateMarker = 'D';

    /// <summary>The token <see cref="NumberFormatToken.Char"/> of the system long time tags.</summary>
    public const char LongTimeMarker = 'T';

    /// <summary>Gets the culture of the language tag, as <see cref="NumberFormatCulture.FromLanguageTag"/> returns it.</summary>
    /// <param name="languageTag">The tag: a listed tag such as <c>de-DE</c>, a bare language such as <c>de</c>, or a script form such as <c>zh-Hans</c>.</param>
    /// <returns>The table of the language, or <see cref="NumberFormatCulture.Invariant"/> for any other tag.</returns>
    public static NumberFormatCulture FromLanguageTag(string languageTag)
    {
        ArgumentNullException.ThrowIfNull(languageTag);
        int index = IndexOfLanguageTag(languageTag);
        return index < 0 ? NumberFormatCulture.Invariant : CultureTables.Get(index);
    }

    /// <summary>Gets the culture of an LCID, as <see cref="NumberFormatCulture.FromLcid"/> returns it.</summary>
    /// <param name="lcid">The LCID; the bits above the low 16 are ignored.</param>
    /// <returns>The table of the language, or <see cref="NumberFormatCulture.Invariant"/> when the table does not list the LCID.</returns>
    public static NumberFormatCulture FromLcid(int lcid)
    {
        int index = CultureTables.IndexOfLcid(lcid);
        return index < 0 ? NumberFormatCulture.Invariant : CultureTables.Get(index);
    }

    /// <summary>
    /// Tells whether the bits above the LCID of a tag ask for a calendar other than the Gregorian one, or for digits other than the Western ones:
    /// <c>[$-1070000]</c> is the Thai Buddhist calendar with Western digits. The engine always shows the Gregorian calendar with Western digits.
    /// </summary>
    /// <param name="lcid">The number of the tag, or -1 when it has none.</param>
    /// <returns><see langword="true"/> when the tag asks for something that the engine does not have.</returns>
    public static bool AsksForCalendarOrDigits(int lcid)
    {
        if (lcid < 0)
        {
            return false;
        }

        // 1, 2 and 9 to 12 are the Gregorian calendars of a language, such as the US English and the Arabic one.
        int calendar = (lcid >> 16) & 0xFF;
        return (lcid >> 24) > 1 || calendar is not (0 or 1 or 2 or 9 or 10 or 11 or 12);
    }

    /// <summary>
    /// Gets the culture whose names a section uses: the table of the first <c>[$-LCID]</c> or <c>[$sym-LCID]</c> tag of the section that the
    /// LCID table lists, or the context culture (rule 5 of section 6.13.12). System tags and tags without an LCID do not select names.
    /// </summary>
    /// <param name="section">The section.</param>
    /// <param name="context">The culture of the context.</param>
    /// <returns>The culture that supplies month and day names and the AM and PM designators.</returns>
    public static NumberFormatCulture NamesCulture(NumberFormatSection section, NumberFormatCulture context)
    {
        foreach (NumberFormatToken token in section.Tokens)
        {
            if (token.Kind == NumberFormatTokenKind.Locale && token.Char == '\0' && token.Count >= 0)
            {
                int index = CultureTables.IndexOfLcid(token.Count);
                if (index >= 0)
                {
                    return CultureTables.Get(index);
                }
            }
        }

        return context;
    }

    /// <summary>Finds the row of a language tag; see <see cref="FromLanguageTag"/>.</summary>
    private static int IndexOfLanguageTag(string tag)
    {
        // A tag is language [-script] [-region]: the language has 2 or 3 letters, a script 4 letters, a region 2 letters or 3 digits.
        // Other subtags (variants, extensions) are not listed and give Invariant.
        ReadOnlySpan<char> text = tag;
        int dash = text.IndexOf('-');
        ReadOnlySpan<char> language = dash < 0 ? text : text[..dash];
        if (language.Length is not (2 or 3) || !IsLetters(language))
        {
            return -1;
        }

        ReadOnlySpan<char> script = default;
        ReadOnlySpan<char> region = default;
        if (dash >= 0)
        {
            ReadOnlySpan<char> rest = text[(dash + 1)..];
            if (rest.IsEmpty)
            {
                return -1;
            }

            int next = rest.IndexOf('-');
            ReadOnlySpan<char> first = next < 0 ? rest : rest[..next];
            ReadOnlySpan<char> last = next < 0 ? default : rest[(next + 1)..];
            if (first.Length == 4 && IsLetters(first))
            {
                script = first;
                region = last;
                if (next >= 0 && last.IndexOf('-') >= 0)
                {
                    return -1;
                }
            }
            else
            {
                if (next >= 0)
                {
                    return -1;
                }

                region = first;
            }
        }

        if (region.Length > 0)
        {
            return RegionIndex(language, region);
        }

        if (script.Length > 0 && language.Equals("zh", StringComparison.OrdinalIgnoreCase))
        {
            // The script forms of the table: zh-Hans is zh-CN and zh-Hant is zh-TW.
            if (script.Equals("Hans", StringComparison.OrdinalIgnoreCase))
            {
                return CultureTables.IndexOfTag("zh-CN");
            }

            return script.Equals("Hant", StringComparison.OrdinalIgnoreCase) ? CultureTables.IndexOfTag("zh-TW") : -1;
        }

        return DefaultRegionIndex(language);
    }

    private static int RegionIndex(ReadOnlySpan<char> language, ReadOnlySpan<char> region)
    {
        if (region.Length is not (2 or 3))
        {
            return -1;
        }

        Span<char> full = stackalloc char[language.Length + 1 + region.Length];
        language.CopyTo(full);
        full[language.Length] = '-';
        region.CopyTo(full[(language.Length + 1)..]);
        return CultureTables.IndexOfTag(full);
    }

    /// <summary>The listed region of a bare language: the first listed region in the table of section 6.13.12 (en-US, pt-BR, zh-CN), and the only one otherwise.</summary>
    private static int DefaultRegionIndex(ReadOnlySpan<char> language)
    {
        if (language.Equals("en", StringComparison.OrdinalIgnoreCase))
        {
            return CultureTables.IndexOfTag("en-US");
        }

        if (language.Equals("pt", StringComparison.OrdinalIgnoreCase))
        {
            return CultureTables.IndexOfTag("pt-BR");
        }

        if (language.Equals("zh", StringComparison.OrdinalIgnoreCase))
        {
            return CultureTables.IndexOfTag("zh-CN");
        }

        if (language.Equals("no", StringComparison.OrdinalIgnoreCase))
        {
            // The macrolanguage Norwegian is written in Bokmal in the table.
            return CultureTables.IndexOfTag("nb-NO");
        }

        for (int i = 0; i < CultureTables.Count; i++)
        {
            string tag = CultureTables.GetTag(i);
            if (tag.Length == language.Length + 3 && tag[language.Length] == '-' && language.Equals(tag.AsSpan(0, language.Length), StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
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
}
