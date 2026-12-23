// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.RichText;

/// <summary>The quotation marks of a language.</summary>
/// <param name="Start">The mark that opens a quotation.</param>
/// <param name="End">The mark that closes a quotation.</param>
/// <param name="InnerStart">The mark that opens a quotation inside another one.</param>
/// <param name="InnerEnd">The mark that closes a quotation inside another one.</param>
internal sealed record QuotationMarks(char Start, char End, char InnerStart, char InnerEnd)
{
    // The delimiters of Unicode CLDR 49.0.0 (cldr-misc-full, delimiters.json; Unicode-3.0), for the languages whose marks are not the English ones.
    private static readonly QuotationMarks s_english = Of("\u201C\u201D\u2018\u2019");
    private static readonly QuotationMarks s_german = Of("\u201E\u201C\u201A\u2018");
    private static readonly QuotationMarks s_guillemets = Of("\u00AB\u00BB\u00AB\u00BB");
    private static readonly QuotationMarks s_guillemetsSingle = Of("\u00AB\u00BB\u2039\u203A");
    private static readonly QuotationMarks s_guillemetsEnglish = Of("\u00AB\u00BB\u201C\u201D");
    private static readonly QuotationMarks s_guillemetsGerman = Of("\u00AB\u00BB\u201E\u201C");
    private static readonly QuotationMarks s_guillemetsNorwegian = Of("\u00AB\u00BB\u2018\u2019");
    private static readonly QuotationMarks s_lowGuillemets = Of("\u201E\u201D\u00AB\u00BB");
    private static readonly QuotationMarks s_lowTwice = Of("\u201E\u201C\u201E\u201C");
    private static readonly QuotationMarks s_closing = Of("\u201D\u201D\u2019\u2019");
    private static readonly QuotationMarks s_serbian = Of("\u201E\u201D\u2019\u2019");
    private static readonly QuotationMarks s_reversed = Of("\u201D\u201C\u2019\u2018");
    private static readonly QuotationMarks s_corner = Of("\u300C\u300D\u300E\u300F");

    private static readonly Dictionary<string, QuotationMarks> s_marks = new(StringComparer.OrdinalIgnoreCase)
    {
        ["am"] = s_guillemetsSingle,
        ["ar"] = s_reversed,
        ["be"] = s_guillemetsGerman,
        ["bg"] = s_lowTwice,
        ["bs"] = Of("\u201E\u201D\u2018\u2019"),
        ["ca"] = s_guillemetsEnglish,
        ["cs"] = s_german,
        ["de"] = s_german,
        ["el"] = s_guillemetsEnglish,
        ["et"] = s_german,
        ["eu"] = s_guillemetsEnglish,
        ["fa"] = s_guillemetsSingle,
        ["fi"] = s_closing,
        ["fr"] = s_guillemets,
        ["fr-CA"] = Of("\u00AB\u00BB\u201D\u201C"),
        ["fr-CH"] = s_guillemetsSingle,
        ["he"] = s_closing,
        ["hr"] = s_german,
        ["hu"] = Of("\u201E\u201D\u00BB\u00AB"),
        ["hy"] = s_guillemets,
        ["is"] = s_german,
        ["it"] = s_guillemetsEnglish,
        ["ja"] = s_corner,
        ["ka"] = Of("\u201E\u201C\u00AB\u00BB"),
        ["kk"] = s_guillemetsEnglish,
        ["lt"] = s_lowTwice,
        ["mk"] = s_german,
        ["nb"] = s_guillemetsNorwegian,
        ["nl"] = Of("\u2018\u2019\u2018\u2019"),
        ["nn"] = s_guillemetsNorwegian,
        ["no"] = s_guillemetsNorwegian,
        ["pl"] = s_lowGuillemets,
        ["pt-PT"] = s_guillemetsEnglish,
        ["ro"] = s_lowGuillemets,
        ["ru"] = s_guillemetsGerman,
        ["sk"] = s_german,
        ["sl"] = s_german,
        ["sr"] = s_serbian,
        ["sv"] = s_closing,
        ["uk"] = s_guillemetsGerman,
        ["ur"] = s_reversed,
        ["zh-Hant"] = s_corner,
        ["zh-HK"] = s_corner,
        ["zh-MO"] = s_corner,
        ["zh-TW"] = s_corner,
    };

    /// <summary>Gets the marks of a BCP 47 tag: those of the tag, of its shorter forms, or the English ones.</summary>
    public static QuotationMarks For(string language)
    {
        for (ReadOnlySpan<char> tag = language; ;)
        {
            if (s_marks.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(tag, out QuotationMarks? marks))
            {
                return marks;
            }

            int cut = tag.LastIndexOf('-');
            if (cut < 0)
            {
                return s_english;
            }

            tag = tag[..cut];
        }
    }

    private static QuotationMarks Of(string marks)
    {
        return new QuotationMarks(marks[0], marks[1], marks[2], marks[3]);
    }
}
