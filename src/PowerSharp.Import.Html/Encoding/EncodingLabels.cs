// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Import.Html;

/// <summary>The encodings of the WHATWG Encoding Standard (section 4.2, "Names and labels"), the set that HTML input can select.</summary>
internal enum WhatwgEncoding
{
    /// <summary><c>UTF-8</c>.</summary>
    Utf8 = 0,

    /// <summary><c>IBM866</c>.</summary>
    Ibm866,

    /// <summary><c>ISO-8859-2</c>.</summary>
    Iso8859_2,

    /// <summary><c>ISO-8859-3</c>.</summary>
    Iso8859_3,

    /// <summary><c>ISO-8859-4</c>.</summary>
    Iso8859_4,

    /// <summary><c>ISO-8859-5</c>.</summary>
    Iso8859_5,

    /// <summary><c>ISO-8859-6</c>.</summary>
    Iso8859_6,

    /// <summary><c>ISO-8859-7</c>.</summary>
    Iso8859_7,

    /// <summary><c>ISO-8859-8</c>.</summary>
    Iso8859_8,

    /// <summary><c>ISO-8859-8-I</c>.</summary>
    Iso8859_8I,

    /// <summary><c>ISO-8859-10</c>.</summary>
    Iso8859_10,

    /// <summary><c>ISO-8859-13</c>.</summary>
    Iso8859_13,

    /// <summary><c>ISO-8859-14</c>.</summary>
    Iso8859_14,

    /// <summary><c>ISO-8859-15</c>.</summary>
    Iso8859_15,

    /// <summary><c>ISO-8859-16</c>.</summary>
    Iso8859_16,

    /// <summary><c>KOI8-R</c>.</summary>
    Koi8R,

    /// <summary><c>KOI8-U</c>.</summary>
    Koi8U,

    /// <summary><c>macintosh</c>.</summary>
    Macintosh,

    /// <summary><c>windows-874</c>.</summary>
    Windows874,

    /// <summary><c>windows-1250</c>.</summary>
    Windows1250,

    /// <summary><c>windows-1251</c>.</summary>
    Windows1251,

    /// <summary><c>windows-1252</c>.</summary>
    Windows1252,

    /// <summary><c>windows-1253</c>.</summary>
    Windows1253,

    /// <summary><c>windows-1254</c>.</summary>
    Windows1254,

    /// <summary><c>windows-1255</c>.</summary>
    Windows1255,

    /// <summary><c>windows-1256</c>.</summary>
    Windows1256,

    /// <summary><c>windows-1257</c>.</summary>
    Windows1257,

    /// <summary><c>windows-1258</c>.</summary>
    Windows1258,

    /// <summary><c>x-mac-cyrillic</c>.</summary>
    XMacCyrillic,

    /// <summary><c>GBK</c>.</summary>
    Gbk,

    /// <summary><c>gb18030</c>.</summary>
    Gb18030,

    /// <summary><c>Big5</c>.</summary>
    Big5,

    /// <summary><c>EUC-JP</c>.</summary>
    EucJp,

    /// <summary><c>ISO-2022-JP</c>.</summary>
    Iso2022Jp,

    /// <summary><c>Shift_JIS</c>.</summary>
    ShiftJis,

    /// <summary><c>EUC-KR</c>.</summary>
    EucKr,

    /// <summary><c>replacement</c>: the encoding of the labels that stand for encodings that are unsafe to decode; its decoder outputs one U+FFFD.</summary>
    Replacement,

    /// <summary><c>UTF-16BE</c>.</summary>
    Utf16BE,

    /// <summary><c>UTF-16LE</c>.</summary>
    Utf16LE,

    /// <summary><c>x-user-defined</c>.</summary>
    XUserDefined,
}

/// <summary>
/// The label table of the WHATWG Encoding Standard and the decoders that .NET offers for its encodings (spec 31 FR-IMP-340): the "get an encoding"
/// algorithm, the standard names, and the creation of a decoder whose invalid input becomes U+FFFD.
/// </summary>
/// <remarks>
/// <para>
/// A label is matched after the removal of leading and trailing ASCII white space and without regard to ASCII case, as the standard says; a label with a
/// non-ASCII character is unknown. The table lists every label of the standard (<c>encodings.json</c> of the Encoding Standard, 228 labels of 40 encodings).
/// </para>
/// <para>
/// The UTF-8 and UTF-16 decoders are those of .NET, which replace each maximal invalid subpart with U+FFFD as the standard does. The legacy encodings come from
/// <see cref="CodePagesEncodingProvider"/>, which is used without registering it, so the process-wide encoding registry is not touched. The standard says that the
/// decoder of <c>GBK</c> is that of <c>gb18030</c>, so both use code page 54936. <c>EUC-KR</c> uses 949 (the unified Hangul code, which is what the standard's
/// decoder reads), and <c>x-user-defined</c> is read as <c>windows-1252</c>, the encoding that HTML 13.2.3.2 and 13.2.3.4 substitute for it. The encodings
/// ISO-8859-10, ISO-8859-14 and ISO-8859-16 have no .NET decoder: <see cref="CreateDecoder"/> returns <see langword="null"/> and the sniffer uses the
/// fallback encoding for them. The tables of the single-byte code pages differ from the standard's indexes in a few positions (ISO-8859-7, ISO-8859-8,
/// macintosh and x-mac-cyrillic); bytes that a code page leaves unassigned come out as U+FFFD, as in the standard.
/// </para>
/// </remarks>
internal static class EncodingLabels
{
    private const int MaxLabelLength = 32;

    private static readonly Dictionary<string, WhatwgEncoding> s_labels = new(228, StringComparer.Ordinal)
    {
        ["866"] = WhatwgEncoding.Ibm866,
        ["ansi_x3.4-1968"] = WhatwgEncoding.Windows1252,
        ["arabic"] = WhatwgEncoding.Iso8859_6,
        ["ascii"] = WhatwgEncoding.Windows1252,
        ["asmo-708"] = WhatwgEncoding.Iso8859_6,
        ["big5"] = WhatwgEncoding.Big5,
        ["big5-hkscs"] = WhatwgEncoding.Big5,
        ["chinese"] = WhatwgEncoding.Gbk,
        ["cn-big5"] = WhatwgEncoding.Big5,
        ["cp1250"] = WhatwgEncoding.Windows1250,
        ["cp1251"] = WhatwgEncoding.Windows1251,
        ["cp1252"] = WhatwgEncoding.Windows1252,
        ["cp1253"] = WhatwgEncoding.Windows1253,
        ["cp1254"] = WhatwgEncoding.Windows1254,
        ["cp1255"] = WhatwgEncoding.Windows1255,
        ["cp1256"] = WhatwgEncoding.Windows1256,
        ["cp1257"] = WhatwgEncoding.Windows1257,
        ["cp1258"] = WhatwgEncoding.Windows1258,
        ["cp819"] = WhatwgEncoding.Windows1252,
        ["cp866"] = WhatwgEncoding.Ibm866,
        ["csbig5"] = WhatwgEncoding.Big5,
        ["cseuckr"] = WhatwgEncoding.EucKr,
        ["cseucpkdfmtjapanese"] = WhatwgEncoding.EucJp,
        ["csgb2312"] = WhatwgEncoding.Gbk,
        ["csibm866"] = WhatwgEncoding.Ibm866,
        ["csiso2022jp"] = WhatwgEncoding.Iso2022Jp,
        ["csiso2022kr"] = WhatwgEncoding.Replacement,
        ["csiso58gb231280"] = WhatwgEncoding.Gbk,
        ["csiso88596e"] = WhatwgEncoding.Iso8859_6,
        ["csiso88596i"] = WhatwgEncoding.Iso8859_6,
        ["csiso88598e"] = WhatwgEncoding.Iso8859_8,
        ["csiso88598i"] = WhatwgEncoding.Iso8859_8I,
        ["csisolatin1"] = WhatwgEncoding.Windows1252,
        ["csisolatin2"] = WhatwgEncoding.Iso8859_2,
        ["csisolatin3"] = WhatwgEncoding.Iso8859_3,
        ["csisolatin4"] = WhatwgEncoding.Iso8859_4,
        ["csisolatin5"] = WhatwgEncoding.Windows1254,
        ["csisolatin6"] = WhatwgEncoding.Iso8859_10,
        ["csisolatin9"] = WhatwgEncoding.Iso8859_15,
        ["csisolatinarabic"] = WhatwgEncoding.Iso8859_6,
        ["csisolatincyrillic"] = WhatwgEncoding.Iso8859_5,
        ["csisolatingreek"] = WhatwgEncoding.Iso8859_7,
        ["csisolatinhebrew"] = WhatwgEncoding.Iso8859_8,
        ["cskoi8r"] = WhatwgEncoding.Koi8R,
        ["csksc56011987"] = WhatwgEncoding.EucKr,
        ["csmacintosh"] = WhatwgEncoding.Macintosh,
        ["csshiftjis"] = WhatwgEncoding.ShiftJis,
        ["csunicode"] = WhatwgEncoding.Utf16LE,
        ["cyrillic"] = WhatwgEncoding.Iso8859_5,
        ["dos-874"] = WhatwgEncoding.Windows874,
        ["ecma-114"] = WhatwgEncoding.Iso8859_6,
        ["ecma-118"] = WhatwgEncoding.Iso8859_7,
        ["elot_928"] = WhatwgEncoding.Iso8859_7,
        ["euc-jp"] = WhatwgEncoding.EucJp,
        ["euc-kr"] = WhatwgEncoding.EucKr,
        ["gb18030"] = WhatwgEncoding.Gb18030,
        ["gb2312"] = WhatwgEncoding.Gbk,
        ["gb_2312"] = WhatwgEncoding.Gbk,
        ["gb_2312-80"] = WhatwgEncoding.Gbk,
        ["gbk"] = WhatwgEncoding.Gbk,
        ["greek"] = WhatwgEncoding.Iso8859_7,
        ["greek8"] = WhatwgEncoding.Iso8859_7,
        ["hebrew"] = WhatwgEncoding.Iso8859_8,
        ["hz-gb-2312"] = WhatwgEncoding.Replacement,
        ["ibm819"] = WhatwgEncoding.Windows1252,
        ["ibm866"] = WhatwgEncoding.Ibm866,
        ["iso-10646-ucs-2"] = WhatwgEncoding.Utf16LE,
        ["iso-2022-cn"] = WhatwgEncoding.Replacement,
        ["iso-2022-cn-ext"] = WhatwgEncoding.Replacement,
        ["iso-2022-jp"] = WhatwgEncoding.Iso2022Jp,
        ["iso-2022-kr"] = WhatwgEncoding.Replacement,
        ["iso-8859-1"] = WhatwgEncoding.Windows1252,
        ["iso-8859-10"] = WhatwgEncoding.Iso8859_10,
        ["iso-8859-11"] = WhatwgEncoding.Windows874,
        ["iso-8859-13"] = WhatwgEncoding.Iso8859_13,
        ["iso-8859-14"] = WhatwgEncoding.Iso8859_14,
        ["iso-8859-15"] = WhatwgEncoding.Iso8859_15,
        ["iso-8859-16"] = WhatwgEncoding.Iso8859_16,
        ["iso-8859-2"] = WhatwgEncoding.Iso8859_2,
        ["iso-8859-3"] = WhatwgEncoding.Iso8859_3,
        ["iso-8859-4"] = WhatwgEncoding.Iso8859_4,
        ["iso-8859-5"] = WhatwgEncoding.Iso8859_5,
        ["iso-8859-6"] = WhatwgEncoding.Iso8859_6,
        ["iso-8859-6-e"] = WhatwgEncoding.Iso8859_6,
        ["iso-8859-6-i"] = WhatwgEncoding.Iso8859_6,
        ["iso-8859-7"] = WhatwgEncoding.Iso8859_7,
        ["iso-8859-8"] = WhatwgEncoding.Iso8859_8,
        ["iso-8859-8-e"] = WhatwgEncoding.Iso8859_8,
        ["iso-8859-8-i"] = WhatwgEncoding.Iso8859_8I,
        ["iso-8859-9"] = WhatwgEncoding.Windows1254,
        ["iso-ir-100"] = WhatwgEncoding.Windows1252,
        ["iso-ir-101"] = WhatwgEncoding.Iso8859_2,
        ["iso-ir-109"] = WhatwgEncoding.Iso8859_3,
        ["iso-ir-110"] = WhatwgEncoding.Iso8859_4,
        ["iso-ir-126"] = WhatwgEncoding.Iso8859_7,
        ["iso-ir-127"] = WhatwgEncoding.Iso8859_6,
        ["iso-ir-138"] = WhatwgEncoding.Iso8859_8,
        ["iso-ir-144"] = WhatwgEncoding.Iso8859_5,
        ["iso-ir-148"] = WhatwgEncoding.Windows1254,
        ["iso-ir-149"] = WhatwgEncoding.EucKr,
        ["iso-ir-157"] = WhatwgEncoding.Iso8859_10,
        ["iso-ir-58"] = WhatwgEncoding.Gbk,
        ["iso8859-1"] = WhatwgEncoding.Windows1252,
        ["iso8859-10"] = WhatwgEncoding.Iso8859_10,
        ["iso8859-11"] = WhatwgEncoding.Windows874,
        ["iso8859-13"] = WhatwgEncoding.Iso8859_13,
        ["iso8859-14"] = WhatwgEncoding.Iso8859_14,
        ["iso8859-15"] = WhatwgEncoding.Iso8859_15,
        ["iso8859-2"] = WhatwgEncoding.Iso8859_2,
        ["iso8859-3"] = WhatwgEncoding.Iso8859_3,
        ["iso8859-4"] = WhatwgEncoding.Iso8859_4,
        ["iso8859-5"] = WhatwgEncoding.Iso8859_5,
        ["iso8859-6"] = WhatwgEncoding.Iso8859_6,
        ["iso8859-7"] = WhatwgEncoding.Iso8859_7,
        ["iso8859-8"] = WhatwgEncoding.Iso8859_8,
        ["iso8859-9"] = WhatwgEncoding.Windows1254,
        ["iso88591"] = WhatwgEncoding.Windows1252,
        ["iso885910"] = WhatwgEncoding.Iso8859_10,
        ["iso885911"] = WhatwgEncoding.Windows874,
        ["iso885913"] = WhatwgEncoding.Iso8859_13,
        ["iso885914"] = WhatwgEncoding.Iso8859_14,
        ["iso885915"] = WhatwgEncoding.Iso8859_15,
        ["iso88592"] = WhatwgEncoding.Iso8859_2,
        ["iso88593"] = WhatwgEncoding.Iso8859_3,
        ["iso88594"] = WhatwgEncoding.Iso8859_4,
        ["iso88595"] = WhatwgEncoding.Iso8859_5,
        ["iso88596"] = WhatwgEncoding.Iso8859_6,
        ["iso88597"] = WhatwgEncoding.Iso8859_7,
        ["iso88598"] = WhatwgEncoding.Iso8859_8,
        ["iso88599"] = WhatwgEncoding.Windows1254,
        ["iso_8859-1"] = WhatwgEncoding.Windows1252,
        ["iso_8859-15"] = WhatwgEncoding.Iso8859_15,
        ["iso_8859-1:1987"] = WhatwgEncoding.Windows1252,
        ["iso_8859-2"] = WhatwgEncoding.Iso8859_2,
        ["iso_8859-2:1987"] = WhatwgEncoding.Iso8859_2,
        ["iso_8859-3"] = WhatwgEncoding.Iso8859_3,
        ["iso_8859-3:1988"] = WhatwgEncoding.Iso8859_3,
        ["iso_8859-4"] = WhatwgEncoding.Iso8859_4,
        ["iso_8859-4:1988"] = WhatwgEncoding.Iso8859_4,
        ["iso_8859-5"] = WhatwgEncoding.Iso8859_5,
        ["iso_8859-5:1988"] = WhatwgEncoding.Iso8859_5,
        ["iso_8859-6"] = WhatwgEncoding.Iso8859_6,
        ["iso_8859-6:1987"] = WhatwgEncoding.Iso8859_6,
        ["iso_8859-7"] = WhatwgEncoding.Iso8859_7,
        ["iso_8859-7:1987"] = WhatwgEncoding.Iso8859_7,
        ["iso_8859-8"] = WhatwgEncoding.Iso8859_8,
        ["iso_8859-8:1988"] = WhatwgEncoding.Iso8859_8,
        ["iso_8859-9"] = WhatwgEncoding.Windows1254,
        ["iso_8859-9:1989"] = WhatwgEncoding.Windows1254,
        ["koi"] = WhatwgEncoding.Koi8R,
        ["koi8"] = WhatwgEncoding.Koi8R,
        ["koi8-r"] = WhatwgEncoding.Koi8R,
        ["koi8-ru"] = WhatwgEncoding.Koi8U,
        ["koi8-u"] = WhatwgEncoding.Koi8U,
        ["koi8_r"] = WhatwgEncoding.Koi8R,
        ["korean"] = WhatwgEncoding.EucKr,
        ["ks_c_5601-1987"] = WhatwgEncoding.EucKr,
        ["ks_c_5601-1989"] = WhatwgEncoding.EucKr,
        ["ksc5601"] = WhatwgEncoding.EucKr,
        ["ksc_5601"] = WhatwgEncoding.EucKr,
        ["l1"] = WhatwgEncoding.Windows1252,
        ["l2"] = WhatwgEncoding.Iso8859_2,
        ["l3"] = WhatwgEncoding.Iso8859_3,
        ["l4"] = WhatwgEncoding.Iso8859_4,
        ["l5"] = WhatwgEncoding.Windows1254,
        ["l6"] = WhatwgEncoding.Iso8859_10,
        ["l9"] = WhatwgEncoding.Iso8859_15,
        ["latin1"] = WhatwgEncoding.Windows1252,
        ["latin2"] = WhatwgEncoding.Iso8859_2,
        ["latin3"] = WhatwgEncoding.Iso8859_3,
        ["latin4"] = WhatwgEncoding.Iso8859_4,
        ["latin5"] = WhatwgEncoding.Windows1254,
        ["latin6"] = WhatwgEncoding.Iso8859_10,
        ["logical"] = WhatwgEncoding.Iso8859_8I,
        ["mac"] = WhatwgEncoding.Macintosh,
        ["macintosh"] = WhatwgEncoding.Macintosh,
        ["ms932"] = WhatwgEncoding.ShiftJis,
        ["ms_kanji"] = WhatwgEncoding.ShiftJis,
        ["replacement"] = WhatwgEncoding.Replacement,
        ["shift-jis"] = WhatwgEncoding.ShiftJis,
        ["shift_jis"] = WhatwgEncoding.ShiftJis,
        ["sjis"] = WhatwgEncoding.ShiftJis,
        ["sun_eu_greek"] = WhatwgEncoding.Iso8859_7,
        ["tis-620"] = WhatwgEncoding.Windows874,
        ["ucs-2"] = WhatwgEncoding.Utf16LE,
        ["unicode"] = WhatwgEncoding.Utf16LE,
        ["unicode-1-1-utf-8"] = WhatwgEncoding.Utf8,
        ["unicode11utf8"] = WhatwgEncoding.Utf8,
        ["unicode20utf8"] = WhatwgEncoding.Utf8,
        ["unicodefeff"] = WhatwgEncoding.Utf16LE,
        ["unicodefffe"] = WhatwgEncoding.Utf16BE,
        ["us-ascii"] = WhatwgEncoding.Windows1252,
        ["utf-16"] = WhatwgEncoding.Utf16LE,
        ["utf-16be"] = WhatwgEncoding.Utf16BE,
        ["utf-16le"] = WhatwgEncoding.Utf16LE,
        ["utf-8"] = WhatwgEncoding.Utf8,
        ["utf8"] = WhatwgEncoding.Utf8,
        ["visual"] = WhatwgEncoding.Iso8859_8,
        ["windows-1250"] = WhatwgEncoding.Windows1250,
        ["windows-1251"] = WhatwgEncoding.Windows1251,
        ["windows-1252"] = WhatwgEncoding.Windows1252,
        ["windows-1253"] = WhatwgEncoding.Windows1253,
        ["windows-1254"] = WhatwgEncoding.Windows1254,
        ["windows-1255"] = WhatwgEncoding.Windows1255,
        ["windows-1256"] = WhatwgEncoding.Windows1256,
        ["windows-1257"] = WhatwgEncoding.Windows1257,
        ["windows-1258"] = WhatwgEncoding.Windows1258,
        ["windows-31j"] = WhatwgEncoding.ShiftJis,
        ["windows-874"] = WhatwgEncoding.Windows874,
        ["windows-949"] = WhatwgEncoding.EucKr,
        ["x-cp1250"] = WhatwgEncoding.Windows1250,
        ["x-cp1251"] = WhatwgEncoding.Windows1251,
        ["x-cp1252"] = WhatwgEncoding.Windows1252,
        ["x-cp1253"] = WhatwgEncoding.Windows1253,
        ["x-cp1254"] = WhatwgEncoding.Windows1254,
        ["x-cp1255"] = WhatwgEncoding.Windows1255,
        ["x-cp1256"] = WhatwgEncoding.Windows1256,
        ["x-cp1257"] = WhatwgEncoding.Windows1257,
        ["x-cp1258"] = WhatwgEncoding.Windows1258,
        ["x-euc-jp"] = WhatwgEncoding.EucJp,
        ["x-gbk"] = WhatwgEncoding.Gbk,
        ["x-mac-cyrillic"] = WhatwgEncoding.XMacCyrillic,
        ["x-mac-roman"] = WhatwgEncoding.Macintosh,
        ["x-mac-ukrainian"] = WhatwgEncoding.XMacCyrillic,
        ["x-sjis"] = WhatwgEncoding.ShiftJis,
        ["x-unicode20utf8"] = WhatwgEncoding.Utf8,
        ["x-user-defined"] = WhatwgEncoding.XUserDefined,
        ["x-x-big5"] = WhatwgEncoding.Big5,
    };

    private static readonly Dictionary<string, WhatwgEncoding>.AlternateLookup<ReadOnlySpan<char>> s_lookup = s_labels.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>The "get an encoding" algorithm of the Encoding Standard: finds the encoding of a label.</summary>
    /// <param name="label">The label; leading and trailing ASCII white space (tab, line feed, form feed, carriage return, space) is ignored, and ASCII case is not significant.</param>
    /// <param name="encoding">The encoding when the label is known; otherwise <see cref="WhatwgEncoding.Utf8"/>.</param>
    /// <returns><see langword="true"/> when the label is in the table of the standard.</returns>
    internal static bool TryGetEncoding(ReadOnlySpan<char> label, out WhatwgEncoding encoding)
    {
        label = TrimAsciiWhitespace(label);
        if (label.IsEmpty || label.Length > MaxLabelLength)
        {
            encoding = WhatwgEncoding.Utf8;
            return false;
        }

        Span<char> lower = stackalloc char[MaxLabelLength];
        for (int i = 0; i < label.Length; i++)
        {
            char c = label[i];
            if (c > 0x7F)
            {
                encoding = WhatwgEncoding.Utf8;
                return false;
            }

            lower[i] = c is >= 'A' and <= 'Z' ? (char)(c + 0x20) : c;
        }

        return s_lookup.TryGetValue(lower[..label.Length], out encoding);
    }

    /// <summary>Gets the standard name of an encoding, such as <c>windows-1252</c> or <c>Shift_JIS</c>.</summary>
    /// <param name="encoding">The encoding.</param>
    /// <returns>The name that the Encoding Standard gives it.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="encoding"/> is not a member of <see cref="WhatwgEncoding"/>.</exception>
    internal static string GetName(WhatwgEncoding encoding)
    {
        return encoding switch
        {
            WhatwgEncoding.Utf8 => "UTF-8",
            WhatwgEncoding.Ibm866 => "IBM866",
            WhatwgEncoding.Iso8859_2 => "ISO-8859-2",
            WhatwgEncoding.Iso8859_3 => "ISO-8859-3",
            WhatwgEncoding.Iso8859_4 => "ISO-8859-4",
            WhatwgEncoding.Iso8859_5 => "ISO-8859-5",
            WhatwgEncoding.Iso8859_6 => "ISO-8859-6",
            WhatwgEncoding.Iso8859_7 => "ISO-8859-7",
            WhatwgEncoding.Iso8859_8 => "ISO-8859-8",
            WhatwgEncoding.Iso8859_8I => "ISO-8859-8-I",
            WhatwgEncoding.Iso8859_10 => "ISO-8859-10",
            WhatwgEncoding.Iso8859_13 => "ISO-8859-13",
            WhatwgEncoding.Iso8859_14 => "ISO-8859-14",
            WhatwgEncoding.Iso8859_15 => "ISO-8859-15",
            WhatwgEncoding.Iso8859_16 => "ISO-8859-16",
            WhatwgEncoding.Koi8R => "KOI8-R",
            WhatwgEncoding.Koi8U => "KOI8-U",
            WhatwgEncoding.Macintosh => "macintosh",
            WhatwgEncoding.Windows874 => "windows-874",
            WhatwgEncoding.Windows1250 => "windows-1250",
            WhatwgEncoding.Windows1251 => "windows-1251",
            WhatwgEncoding.Windows1252 => "windows-1252",
            WhatwgEncoding.Windows1253 => "windows-1253",
            WhatwgEncoding.Windows1254 => "windows-1254",
            WhatwgEncoding.Windows1255 => "windows-1255",
            WhatwgEncoding.Windows1256 => "windows-1256",
            WhatwgEncoding.Windows1257 => "windows-1257",
            WhatwgEncoding.Windows1258 => "windows-1258",
            WhatwgEncoding.XMacCyrillic => "x-mac-cyrillic",
            WhatwgEncoding.Gbk => "GBK",
            WhatwgEncoding.Gb18030 => "gb18030",
            WhatwgEncoding.Big5 => "Big5",
            WhatwgEncoding.EucJp => "EUC-JP",
            WhatwgEncoding.Iso2022Jp => "ISO-2022-JP",
            WhatwgEncoding.ShiftJis => "Shift_JIS",
            WhatwgEncoding.EucKr => "EUC-KR",
            WhatwgEncoding.Replacement => "replacement",
            WhatwgEncoding.Utf16BE => "UTF-16BE",
            WhatwgEncoding.Utf16LE => "UTF-16LE",
            WhatwgEncoding.XUserDefined => "x-user-defined",
            _ => throw new ArgumentOutOfRangeException(nameof(encoding), encoding, "The value is not a member of WhatwgEncoding."),
        };
    }

    /// <summary>Tells whether a legacy single-byte decoder of this encoding may return private-use characters that stand for unassigned bytes, which must read as U+FFFD.</summary>
    /// <param name="encoding">The encoding.</param>
    /// <returns><see langword="true"/> for the single-byte encodings whose standard index has no character in the private-use area U+F700 to U+F8FF.</returns>
    internal static bool MapsUnassignedToPrivateUse(WhatwgEncoding encoding)
    {
        return encoding is WhatwgEncoding.Ibm866
            or (>= WhatwgEncoding.Iso8859_2 and <= WhatwgEncoding.Koi8U)
            or (>= WhatwgEncoding.Windows874 and <= WhatwgEncoding.Windows1258);
    }

    /// <summary>
    /// Creates the decoder of an encoding: invalid input decodes to U+FFFD, and no byte order mark is consumed (the caller sniffs it).
    /// </summary>
    /// <param name="encoding">The encoding. <c>x-user-defined</c> is read as <c>windows-1252</c> (HTML 13.2.3.4).</param>
    /// <returns>
    /// The decoder, or <see langword="null"/> for <see cref="WhatwgEncoding.Replacement"/> (whose output is a single U+FFFD, not a decoding) and for an encoding that
    /// .NET has no decoder for (ISO-8859-10, ISO-8859-14 and ISO-8859-16).
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="encoding"/> is not a member of <see cref="WhatwgEncoding"/>.</exception>
    internal static Encoding? CreateDecoder(WhatwgEncoding encoding)
    {
        int codePage = encoding switch
        {
            WhatwgEncoding.Utf8 => 65001,
            WhatwgEncoding.Utf16LE => 1200,
            WhatwgEncoding.Utf16BE => 1201,
            WhatwgEncoding.Replacement => 0,
            WhatwgEncoding.Ibm866 => 866,
            WhatwgEncoding.Iso8859_2 => 28592,
            WhatwgEncoding.Iso8859_3 => 28593,
            WhatwgEncoding.Iso8859_4 => 28594,
            WhatwgEncoding.Iso8859_5 => 28595,
            WhatwgEncoding.Iso8859_6 => 28596,
            WhatwgEncoding.Iso8859_7 => 28597,
            WhatwgEncoding.Iso8859_8 => 28598,
            WhatwgEncoding.Iso8859_8I => 38598,
            WhatwgEncoding.Iso8859_10 => 28600,
            WhatwgEncoding.Iso8859_13 => 28603,
            WhatwgEncoding.Iso8859_14 => 28604,
            WhatwgEncoding.Iso8859_15 => 28605,
            WhatwgEncoding.Iso8859_16 => 28606,
            WhatwgEncoding.Koi8R => 20866,
            WhatwgEncoding.Koi8U => 21866,
            WhatwgEncoding.Macintosh => 10000,
            WhatwgEncoding.Windows874 => 874,
            WhatwgEncoding.Windows1250 => 1250,
            WhatwgEncoding.Windows1251 => 1251,
            WhatwgEncoding.Windows1252 or WhatwgEncoding.XUserDefined => 1252,
            WhatwgEncoding.Windows1253 => 1253,
            WhatwgEncoding.Windows1254 => 1254,
            WhatwgEncoding.Windows1255 => 1255,
            WhatwgEncoding.Windows1256 => 1256,
            WhatwgEncoding.Windows1257 => 1257,
            WhatwgEncoding.Windows1258 => 1258,
            WhatwgEncoding.XMacCyrillic => 10007,
            WhatwgEncoding.Gbk or WhatwgEncoding.Gb18030 => 54936,
            WhatwgEncoding.Big5 => 950,
            WhatwgEncoding.EucJp => 51932,
            WhatwgEncoding.Iso2022Jp => 50220,
            WhatwgEncoding.ShiftJis => 932,
            WhatwgEncoding.EucKr => 949,
            _ => throw new ArgumentOutOfRangeException(nameof(encoding), encoding, "The value is not a member of WhatwgEncoding."),
        };

        switch (codePage)
        {
            case 0:
                return null;
            case 65001:
                return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);
            case 1200:
                return new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: false);
            case 1201:
                return new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: false);
            default:
                return CodePagesEncodingProvider.Instance.GetEncoding(codePage, EncoderFallback.ReplacementFallback, new DecoderReplacementFallback("\uFFFD"));
        }
    }

    private static ReadOnlySpan<char> TrimAsciiWhitespace(ReadOnlySpan<char> text)
    {
        int start = 0;
        int end = text.Length;
        while (start < end && IsAsciiWhitespace(text[start]))
        {
            start++;
        }

        while (end > start && IsAsciiWhitespace(text[end - 1]))
        {
            end--;
        }

        return text[start..end];
    }

    /// <summary>Tells whether a character is ASCII white space for the Encoding Standard: tab, line feed, form feed, carriage return or space.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for those five characters.</returns>
    internal static bool IsAsciiWhitespace(char c)
    {
        return c is '\t' or '\n' or '\f' or '\r' or ' ';
    }
}
