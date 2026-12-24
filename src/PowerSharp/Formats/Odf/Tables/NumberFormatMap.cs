// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Tables;

/// <summary>The three attributes of an ODF list level that make up the label of a numbered paragraph: <c>style:num-format</c>, <c>style:num-prefix</c> and <c>style:num-suffix</c>.</summary>
/// <param name="Format"><c>style:num-format</c>.</param>
/// <param name="Prefix"><c>style:num-prefix</c>, empty when there is none.</param>
/// <param name="Suffix"><c>style:num-suffix</c>, empty when there is none.</param>
internal readonly record struct OdfNumberFormat(string Format, string Prefix, string Suffix);

/// <summary>The auto-number scheme an ODF number format maps to.</summary>
/// <param name="Scheme">The scheme of the model.</param>
/// <param name="Approximated">
/// Whether the scheme is not exactly the ODF label: the format has no scheme (it numbers with <see cref="AutoNumberScheme.ArabicPeriod"/>), the scheme has no form for the
/// prefix and suffix (a nearer form was taken), or the prefix and suffix are text that no form of the model has. The reader reports PS2326.
/// </param>
internal readonly record struct NumberFormatMapping(AutoNumberScheme Scheme, bool Approximated);

/// <summary>
/// The table of spec 23 section 5.8 (FR-ODP-198, SR-ODP-030): ODF number formats (<c>style:num-format</c> with <c>style:num-prefix</c> and
/// <c>style:num-suffix</c>) and the auto-number schemes of the model, forward and reverse, as static data.
/// </summary>
/// <remarks>
/// <para>
/// <b>Rows.</b> A scheme is a counting system with a punctuation form. The form follows from prefix and suffix: none and none is <em>plain</em>, a
/// period is <em>period</em>, a closing parenthesis is <em>parenR</em>, an opening and a closing parenthesis are <em>parenBoth</em>, and a hyphen is
/// <em>minus</em>; a full-width period (U+FF0E) counts as a period, and a full-width parenthesis as the parenthesis. The counting systems and the formats
/// that name them are the Latin digits <c>1</c>, the Latin letters <c>a</c> and <c>A</c>, the Roman numerals <c>i</c> and <c>I</c> (spec 23 section
/// 5.8), and, for the other formats of that section, the circled digits <c>①</c>, <c>❶</c> and <c>➀</c>, the full-width digits <c>１</c>, the Chinese and
/// Japanese numerals <c>一</c>, the Hebrew letters <c>א</c>, the Arabic letters <c>أ</c>, the Thai letters <c>ก</c> and digits <c>๑</c>, and the
/// Devanagari consonants <c>क</c>, vowels <c>अ</c> and digits <c>१</c>. Every scheme of the model has one row.
/// </para>
/// <para>
/// <b>Format text.</b> A producer may write the format as the first items of the sequence it stands for (<c>一, 二, 三, ...</c>); the forward lookup
/// reads the first item, and for the Arabic letters the third as well, because the hijāʾī order (<c>أ, ب, ت</c>) and the abjad order (<c>أ, ب, ج</c>, or
/// <c>ا, ب, ج</c> as LibreOffice writes it) differ there. The reverse lookup gives the sequence, which is the only form that LibreOffice knows. Spec 23 does not list the strings, so this is the default chosen for them (see the report of T23.08.02).
/// </para>
/// <para>
/// <b>Not told apart.</b> ODF 1.4 has no value that tells traditional from simplified Chinese numerals or Japanese or Korean from either (all are
/// <c>一</c>), so the forward lookup produces <see cref="AutoNumberScheme.Ea1ChsPlain"/> and <see cref="AutoNumberScheme.Ea1ChsPeriod"/> for them, and
/// <see cref="AutoNumberScheme.Ea1JpnChsDbPeriod"/> for the full-width period, and never the traditional and Japanese-Korean schemes. The reverse lookup
/// still gives <c>一</c> for those, flagged as inexact. On every scheme the forward lookup produces, the reverse lookup is the inverse (SR-ODP-030).
/// </para>
/// </remarks>
internal static class NumberFormatMap
{
    private const string Wide = "\uFF0E";

    private enum Counting
    {
        Arabic,
        AlphaLower,
        AlphaUpper,
        RomanLower,
        RomanUpper,
        CircleDb,
        CircleWdBlack,
        CircleWdWhite,
        ArabicDb,
        Chinese,
        Japanese,
        Hebrew,
        ArabicHijai,
        ArabicAbjad,
        ThaiAlpha,
        ThaiNumber,
        HindiAlpha,
        HindiVowel,
        HindiNumber,
    }

    private enum Form
    {
        Plain,
        Period,
        ParenR,
        ParenBoth,
        Minus,
        WidePeriod,
    }

    private static readonly Row[] s_rows =
    [
        new(AutoNumberScheme.ArabicPlain, Counting.Arabic, Form.Plain),
        new(AutoNumberScheme.ArabicPeriod, Counting.Arabic, Form.Period),
        new(AutoNumberScheme.ArabicParenR, Counting.Arabic, Form.ParenR),
        new(AutoNumberScheme.ArabicParenBoth, Counting.Arabic, Form.ParenBoth),
        new(AutoNumberScheme.AlphaLcPeriod, Counting.AlphaLower, Form.Period),
        new(AutoNumberScheme.AlphaLcParenR, Counting.AlphaLower, Form.ParenR),
        new(AutoNumberScheme.AlphaLcParenBoth, Counting.AlphaLower, Form.ParenBoth),
        new(AutoNumberScheme.AlphaUcPeriod, Counting.AlphaUpper, Form.Period),
        new(AutoNumberScheme.AlphaUcParenR, Counting.AlphaUpper, Form.ParenR),
        new(AutoNumberScheme.AlphaUcParenBoth, Counting.AlphaUpper, Form.ParenBoth),
        new(AutoNumberScheme.RomanLcPeriod, Counting.RomanLower, Form.Period),
        new(AutoNumberScheme.RomanLcParenR, Counting.RomanLower, Form.ParenR),
        new(AutoNumberScheme.RomanLcParenBoth, Counting.RomanLower, Form.ParenBoth),
        new(AutoNumberScheme.RomanUcPeriod, Counting.RomanUpper, Form.Period),
        new(AutoNumberScheme.RomanUcParenR, Counting.RomanUpper, Form.ParenR),
        new(AutoNumberScheme.RomanUcParenBoth, Counting.RomanUpper, Form.ParenBoth),
        new(AutoNumberScheme.CircleNumDbPlain, Counting.CircleDb, Form.Plain),
        new(AutoNumberScheme.CircleNumWdBlackPlain, Counting.CircleWdBlack, Form.Plain),
        new(AutoNumberScheme.CircleNumWdWhitePlain, Counting.CircleWdWhite, Form.Plain),
        new(AutoNumberScheme.ArabicDbPlain, Counting.ArabicDb, Form.Plain),
        new(AutoNumberScheme.ArabicDbPeriod, Counting.ArabicDb, Form.WidePeriod),
        new(AutoNumberScheme.Ea1ChsPlain, Counting.Chinese, Form.Plain),
        new(AutoNumberScheme.Ea1ChsPeriod, Counting.Chinese, Form.Period),
        new(AutoNumberScheme.Ea1ChtPlain, Counting.Chinese, Form.Plain, Exact: false),
        new(AutoNumberScheme.Ea1ChtPeriod, Counting.Chinese, Form.Period, Exact: false),
        new(AutoNumberScheme.Ea1JpnChsDbPeriod, Counting.Japanese, Form.WidePeriod),
        new(AutoNumberScheme.Ea1JpnKorPlain, Counting.Japanese, Form.Plain, Exact: false),
        new(AutoNumberScheme.Ea1JpnKorPeriod, Counting.Japanese, Form.Period, Exact: false),
        new(AutoNumberScheme.Arabic1Minus, Counting.ArabicHijai, Form.Minus),
        new(AutoNumberScheme.Arabic2Minus, Counting.ArabicAbjad, Form.Minus),
        new(AutoNumberScheme.Hebrew2Minus, Counting.Hebrew, Form.Minus),
        new(AutoNumberScheme.ThaiAlphaPeriod, Counting.ThaiAlpha, Form.Period),
        new(AutoNumberScheme.ThaiAlphaParenR, Counting.ThaiAlpha, Form.ParenR),
        new(AutoNumberScheme.ThaiAlphaParenBoth, Counting.ThaiAlpha, Form.ParenBoth),
        new(AutoNumberScheme.ThaiNumPeriod, Counting.ThaiNumber, Form.Period),
        new(AutoNumberScheme.ThaiNumParenR, Counting.ThaiNumber, Form.ParenR),
        new(AutoNumberScheme.ThaiNumParenBoth, Counting.ThaiNumber, Form.ParenBoth),
        new(AutoNumberScheme.HindiAlphaPeriod, Counting.HindiAlpha, Form.Period),
        new(AutoNumberScheme.HindiAlpha1Period, Counting.HindiVowel, Form.Period),
        new(AutoNumberScheme.HindiNumPeriod, Counting.HindiNumber, Form.Period),
        new(AutoNumberScheme.HindiNumParenR, Counting.HindiNumber, Form.ParenR),
    ];

    // The forms a system falls back to when it has no row for the form of the level, indexed by that form, strongest wish first.
    private static readonly Form[][] s_fallbacks =
    [
        [Form.Plain, Form.Period, Form.ParenR, Form.ParenBoth, Form.Minus, Form.WidePeriod],
        [Form.Period, Form.WidePeriod, Form.Plain, Form.ParenR, Form.ParenBoth, Form.Minus],
        [Form.ParenR, Form.ParenBoth, Form.Period, Form.Plain, Form.Minus, Form.WidePeriod],
        [Form.ParenBoth, Form.ParenR, Form.Period, Form.Plain, Form.Minus, Form.WidePeriod],
        [Form.Minus, Form.Period, Form.Plain, Form.ParenR, Form.ParenBoth, Form.WidePeriod],
        [Form.WidePeriod, Form.Period, Form.Plain, Form.ParenR, Form.ParenBoth, Form.Minus],
    ];

    /// <summary>Gets every row of the table: the scheme that each of the model's schemes is.</summary>
    public static IReadOnlyList<AutoNumberScheme> Schemes { get; } = BuildSchemes();

    /// <summary>Tells whether a <c>style:num-format</c> is the empty format, which shows no number (ODF 1.4 part 3 section 19.504).</summary>
    /// <param name="format">The attribute value, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for a missing or blank value.</returns>
    public static bool IsEmpty(string? format)
    {
        return string.IsNullOrWhiteSpace(format);
    }

    /// <summary>Maps an ODF number format to the auto-number scheme of the model (spec 23 section 5.8).</summary>
    /// <param name="format"><c>style:num-format</c>, which must not be <see cref="IsEmpty"/>.</param>
    /// <param name="prefix"><c>style:num-prefix</c>, or <see langword="null"/>.</param>
    /// <param name="suffix"><c>style:num-suffix</c>, or <see langword="null"/>.</param>
    /// <returns>The scheme; <see cref="AutoNumberScheme.ArabicPeriod"/> flagged as approximated when the format has no counterpart.</returns>
    public static NumberFormatMapping FromOdf(string? format, string? prefix, string? suffix)
    {
        if (!TryDetect(format, out Counting counting))
        {
            return new NumberFormatMapping(AutoNumberScheme.ArabicPeriod, Approximated: true);
        }

        bool recognized = TryClassify(prefix, suffix, out Form form);
        bool approximated = !recognized;

        // The full-width digits have no ASCII period, and the full-width period names the Japanese scheme of the numerals that the Chinese rows share.
        if (counting == Counting.ArabicDb && form == Form.Period)
        {
            form = Form.WidePeriod;
        }
        else if (counting == Counting.Chinese && form == Form.WidePeriod)
        {
            counting = Counting.Japanese;
        }
        Form[] order = s_fallbacks[(int)form];
        foreach (Form candidate in order)
        {
            if (TryFindRow(counting, candidate, forward: true, out Row row))
            {
                return new NumberFormatMapping(row.Scheme, approximated || candidate != form);
            }
        }

        return new NumberFormatMapping(AutoNumberScheme.ArabicPeriod, Approximated: true);
    }

    /// <summary>Maps a scheme of the model to the ODF number format that names it (the reverse of <see cref="FromOdf"/>).</summary>
    /// <param name="scheme">The scheme.</param>
    /// <param name="format">The format, when the method returns <see langword="true"/>.</param>
    /// <param name="exact">
    /// Whether <see cref="FromOdf"/> maps the format back to <paramref name="scheme"/>: <see langword="false"/> for the traditional Chinese and the
    /// Japanese-Korean schemes, which ODF 1.4 cannot tell from the simplified Chinese ones.
    /// </param>
    /// <returns><see langword="true"/> when the scheme has a row; <see langword="false"/> for <see cref="AutoNumberScheme.Unknown"/> and a value outside the enumeration.</returns>
    public static bool TryToOdf(AutoNumberScheme scheme, out OdfNumberFormat format, out bool exact)
    {
        foreach (Row row in s_rows)
        {
            if (row.Scheme == scheme)
            {
                (string prefix, string suffix) = Punctuation(row.Form);
                format = new OdfNumberFormat(FormatOf(row.Counting), prefix, suffix);
                exact = row.Exact;
                return true;
            }
        }

        format = default;
        exact = false;
        return false;
    }

    private static List<AutoNumberScheme> BuildSchemes()
    {
        var schemes = new List<AutoNumberScheme>(s_rows.Length);
        foreach (Row row in s_rows)
        {
            schemes.Add(row.Scheme);
        }

        return schemes;
    }

    private static bool TryFindRow(Counting counting, Form form, bool forward, out Row found)
    {
        foreach (Row row in s_rows)
        {
            if (row.Counting == counting && row.Form == form && (!forward || row.Exact))
            {
                found = row;
                return true;
            }
        }

        found = default;
        return false;
    }

    // Beyond the five formats of the standard, a format is the start of its sequence: LibreOffice 26.8 reads the first item alone as the format 1.
    private static string FormatOf(Counting counting)
    {
        return counting switch
        {
            Counting.Arabic => "1",
            Counting.AlphaLower => "a",
            Counting.AlphaUpper => "A",
            Counting.RomanLower => "i",
            Counting.RomanUpper => "I",
            Counting.CircleDb => "\u2460, \u2461, \u2462, ...",
            Counting.CircleWdBlack => "\u2776, \u2777, \u2778, ...",
            Counting.CircleWdWhite => "\u2780, \u2781, \u2782, ...",
            Counting.ArabicDb => "\uFF11, \uFF12, \uFF13, ...",
            Counting.Chinese or Counting.Japanese => "\u4E00, \u4E8C, \u4E09, ...",
            Counting.Hebrew => "\u05D0, \u05D1, \u05D2, ...",
            Counting.ArabicHijai => "\u0623, \u0628, \u062A, ...",
            Counting.ArabicAbjad => "\u0627, \u0628, \u062C, ...",
            Counting.ThaiAlpha => "\u0E01, \u0E02, \u0E04, ...",
            Counting.ThaiNumber => "\u0E51, \u0E52, \u0E53, ...",
            Counting.HindiAlpha => "\u0915, \u0916, \u0917, ...",
            Counting.HindiVowel => "\u0905, \u0906, \u0907, ...",
            _ => "\u0967, \u0968, \u0969, ...",
        };
    }

    private static (string Prefix, string Suffix) Punctuation(Form form)
    {
        return form switch
        {
            Form.Period => (string.Empty, "."),
            Form.ParenR => (string.Empty, ")"),
            Form.ParenBoth => ("(", ")"),
            Form.Minus => (string.Empty, "-"),
            Form.WidePeriod => (string.Empty, Wide),
            _ => (string.Empty, string.Empty),
        };
    }

    // The punctuation of a level as one of the forms; false when the prefix or suffix is text that no form has (the form is then the nearest one).
    private static bool TryClassify(string? prefix, string? suffix, out Form form)
    {
        string p = prefix ?? string.Empty;
        string s = suffix ?? string.Empty;
        bool openParen = p is "(" or "\uFF08";
        bool closeParen = s is ")" or "\uFF09";
        if (p.Length == 0)
        {
            switch (s)
            {
                case "":
                    form = Form.Plain;
                    return true;
                case ".":
                    form = Form.Period;
                    return true;
                case Wide:
                    form = Form.WidePeriod;
                    return true;
                case "-":
                    form = Form.Minus;
                    return true;
                default:
                    if (closeParen)
                    {
                        form = Form.ParenR;
                        return true;
                    }

                    break;
            }
        }
        else if (openParen && closeParen)
        {
            form = Form.ParenBoth;
            return true;
        }

        // Text of the document's own: the nearest form is the one of its suffix.
        form = s switch
        {
            "." => Form.Period,
            ")" => Form.ParenR,
            "-" => Form.Minus,
            _ => Form.Plain,
        };
        return false;
    }

    // The counting system a format names: its first item (a producer may write the format as the start of the sequence it stands for).
    private static bool TryDetect(string? format, out Counting counting)
    {
        counting = Counting.Arabic;
        if (string.IsNullOrWhiteSpace(format))
        {
            return false;
        }

        string[] items = format.Split(',', 4, StringSplitOptions.TrimEntries);
        string first = items[0];
        switch (first)
        {
            case "1":
                counting = Counting.Arabic;
                return true;
            case "a":
                counting = Counting.AlphaLower;
                return true;
            case "A":
                counting = Counting.AlphaUpper;
                return true;
            case "i":
                counting = Counting.RomanLower;
                return true;
            case "I":
                counting = Counting.RomanUpper;
                return true;
            case "\u2460":
                counting = Counting.CircleDb;
                return true;
            case "\u2776":
                counting = Counting.CircleWdBlack;
                return true;
            case "\u2780":
                counting = Counting.CircleWdWhite;
                return true;
            case "\uFF11":
                counting = Counting.ArabicDb;
                return true;
            case "\u4E00":
                counting = Counting.Chinese;
                return true;
            case "\u05D0":
                counting = Counting.Hebrew;
                return true;
            case "\u0623":
                // The hijāʾī order goes on with the letter ت, the abjad order with ج; a format that names only the first letter is the hijāʾī order.
                counting = items.Length > 2 && items[2] == "\u062C" ? Counting.ArabicAbjad : Counting.ArabicHijai;
                return true;
            case "\u0627":
                counting = Counting.ArabicAbjad;
                return true;
            case "\u0E01":
                counting = Counting.ThaiAlpha;
                return true;
            case "\u0E51":
                counting = Counting.ThaiNumber;
                return true;
            case "\u0915":
                counting = Counting.HindiAlpha;
                return true;
            case "\u0905":
                counting = Counting.HindiVowel;
                return true;
            case "\u0967":
                counting = Counting.HindiNumber;
                return true;
            default:
                return false;
        }
    }

    private readonly record struct Row(AutoNumberScheme Scheme, Counting Counting, Form Form, bool Exact = true);
}
