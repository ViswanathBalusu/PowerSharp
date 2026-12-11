// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Fonts.OpenType.Cff;

/// <summary>
/// The predefined data of CFF (Adobe Technical Note #5176, Appendices A, B and C): the 391 standard strings, the Standard and Expert
/// encodings and the Expert and Expert Subset charsets. A string ID (SID) below <see cref="Count"/> names a standard string; higher SIDs
/// index the String INDEX of the font.
/// </summary>
internal static class CffStandardStrings
{
    /// <summary>The number of standard strings; the first SID of the String INDEX.</summary>
    public const int Count = 391;

    private static readonly string[] s_strings =
    [
        ".notdef", "space", "exclam", "quotedbl", "numbersign", "dollar", "percent", "ampersand", "quoteright", "parenleft",
        "parenright", "asterisk", "plus", "comma", "hyphen", "period", "slash", "zero", "one", "two",
        "three", "four", "five", "six", "seven", "eight", "nine", "colon", "semicolon", "less",
        "equal", "greater", "question", "at", "A", "B", "C", "D", "E", "F",
        "G", "H", "I", "J", "K", "L", "M", "N", "O", "P",
        "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z",
        "bracketleft", "backslash", "bracketright", "asciicircum", "underscore", "quoteleft", "a", "b", "c", "d",
        "e", "f", "g", "h", "i", "j", "k", "l", "m", "n",
        "o", "p", "q", "r", "s", "t", "u", "v", "w", "x",
        "y", "z", "braceleft", "bar", "braceright", "asciitilde", "exclamdown", "cent", "sterling", "fraction",
        "yen", "florin", "section", "currency", "quotesingle", "quotedblleft", "guillemotleft", "guilsinglleft", "guilsinglright", "fi",
        "fl", "endash", "dagger", "daggerdbl", "periodcentered", "paragraph", "bullet", "quotesinglbase", "quotedblbase", "quotedblright",
        "guillemotright", "ellipsis", "perthousand", "questiondown", "grave", "acute", "circumflex", "tilde", "macron", "breve",
        "dotaccent", "dieresis", "ring", "cedilla", "hungarumlaut", "ogonek", "caron", "emdash", "AE", "ordfeminine",
        "Lslash", "Oslash", "OE", "ordmasculine", "ae", "dotlessi", "lslash", "oslash", "oe", "germandbls",
        "onesuperior", "logicalnot", "mu", "trademark", "Eth", "onehalf", "plusminus", "Thorn", "onequarter", "divide",
        "brokenbar", "degree", "thorn", "threequarters", "twosuperior", "registered", "minus", "eth", "multiply", "threesuperior",
        "copyright", "Aacute", "Acircumflex", "Adieresis", "Agrave", "Aring", "Atilde", "Ccedilla", "Eacute", "Ecircumflex",
        "Edieresis", "Egrave", "Iacute", "Icircumflex", "Idieresis", "Igrave", "Ntilde", "Oacute", "Ocircumflex", "Odieresis",
        "Ograve", "Otilde", "Scaron", "Uacute", "Ucircumflex", "Udieresis", "Ugrave", "Yacute", "Ydieresis", "Zcaron",
        "aacute", "acircumflex", "adieresis", "agrave", "aring", "atilde", "ccedilla", "eacute", "ecircumflex", "edieresis",
        "egrave", "iacute", "icircumflex", "idieresis", "igrave", "ntilde", "oacute", "ocircumflex", "odieresis", "ograve",
        "otilde", "scaron", "uacute", "ucircumflex", "udieresis", "ugrave", "yacute", "ydieresis", "zcaron", "exclamsmall",
        "Hungarumlautsmall", "dollaroldstyle", "dollarsuperior", "ampersandsmall", "Acutesmall", "parenleftsuperior", "parenrightsuperior", "twodotenleader", "onedotenleader", "zerooldstyle",
        "oneoldstyle", "twooldstyle", "threeoldstyle", "fouroldstyle", "fiveoldstyle", "sixoldstyle", "sevenoldstyle", "eightoldstyle", "nineoldstyle", "commasuperior",
        "threequartersemdash", "periodsuperior", "questionsmall", "asuperior", "bsuperior", "centsuperior", "dsuperior", "esuperior", "isuperior", "lsuperior",
        "msuperior", "nsuperior", "osuperior", "rsuperior", "ssuperior", "tsuperior", "ff", "ffi", "ffl", "parenleftinferior",
        "parenrightinferior", "Circumflexsmall", "hyphensuperior", "Gravesmall", "Asmall", "Bsmall", "Csmall", "Dsmall", "Esmall", "Fsmall",
        "Gsmall", "Hsmall", "Ismall", "Jsmall", "Ksmall", "Lsmall", "Msmall", "Nsmall", "Osmall", "Psmall",
        "Qsmall", "Rsmall", "Ssmall", "Tsmall", "Usmall", "Vsmall", "Wsmall", "Xsmall", "Ysmall", "Zsmall",
        "colonmonetary", "onefitted", "rupiah", "Tildesmall", "exclamdownsmall", "centoldstyle", "Lslashsmall", "Scaronsmall", "Zcaronsmall", "Dieresissmall",
        "Brevesmall", "Caronsmall", "Dotaccentsmall", "Macronsmall", "figuredash", "hypheninferior", "Ogoneksmall", "Ringsmall", "Cedillasmall", "questiondownsmall",
        "oneeighth", "threeeighths", "fiveeighths", "seveneighths", "onethird", "twothirds", "zerosuperior", "foursuperior", "fivesuperior", "sixsuperior",
        "sevensuperior", "eightsuperior", "ninesuperior", "zeroinferior", "oneinferior", "twoinferior", "threeinferior", "fourinferior", "fiveinferior", "sixinferior",
        "seveninferior", "eightinferior", "nineinferior", "centinferior", "dollarinferior", "periodinferior", "commainferior", "Agravesmall", "Aacutesmall", "Acircumflexsmall",
        "Atildesmall", "Adieresissmall", "Aringsmall", "AEsmall", "Ccedillasmall", "Egravesmall", "Eacutesmall", "Ecircumflexsmall", "Edieresissmall", "Igravesmall",
        "Iacutesmall", "Icircumflexsmall", "Idieresissmall", "Ethsmall", "Ntildesmall", "Ogravesmall", "Oacutesmall", "Ocircumflexsmall", "Otildesmall", "Odieresissmall",
        "OEsmall", "Oslashsmall", "Ugravesmall", "Uacutesmall", "Ucircumflexsmall", "Udieresissmall", "Yacutesmall", "Thornsmall", "Ydieresissmall", "001.000",
        "001.001", "001.002", "001.003", "Black", "Bold", "Book", "Light", "Medium", "Regular", "Roman",
        "Semibold",
    ];

    // The codes 161 and above of the Standard encoding with their SIDs; codes 32 to 126 map to SIDs 1 to 95 (Appendix B).
    private static readonly ushort[] s_standardHigh =
    [
        161, 96, 162, 97, 163, 98, 164, 99, 165, 100, 166, 101, 167, 102, 168, 103, 169, 104, 170, 105,
        171, 106, 172, 107, 173, 108, 174, 109, 175, 110, 177, 111, 178, 112, 179, 113, 180, 114, 182, 115,
        183, 116, 184, 117, 185, 118, 186, 119, 187, 120, 188, 121, 189, 122, 191, 123, 193, 124, 194, 125,
        195, 126, 196, 127, 197, 128, 198, 129, 199, 130, 200, 131, 202, 132, 203, 133, 205, 134, 206, 135,
        207, 136, 208, 137, 225, 138, 227, 139, 232, 140, 233, 141, 234, 142, 235, 143, 241, 144, 245, 145,
        248, 146, 249, 147, 250, 148, 251, 149,
    ];

    // The Expert encoding as (code, SID) pairs (Appendix B).
    private static readonly ushort[] s_expertPairs =
    [
        32, 1, 33, 229, 34, 230, 36, 231, 37, 232, 38, 233, 39, 234, 40, 235, 41, 236, 42, 237,
        43, 238, 44, 13, 45, 14, 46, 15, 47, 99, 48, 239, 49, 240, 50, 241, 51, 242, 52, 243,
        53, 244, 54, 245, 55, 246, 56, 247, 57, 248, 58, 27, 59, 28, 60, 249, 61, 250, 62, 251,
        63, 252, 65, 253, 66, 254, 67, 255, 68, 256, 69, 257, 73, 258, 76, 259, 77, 260, 78, 261,
        79, 262, 82, 263, 83, 264, 84, 265, 86, 266, 87, 109, 88, 110, 89, 267, 90, 268, 91, 269,
        93, 270, 94, 271, 95, 272, 96, 273, 123, 300, 124, 301, 125, 302, 126, 303, 161, 304, 162, 305,
        163, 306, 166, 307, 167, 308, 168, 309, 169, 310, 170, 311, 172, 312, 175, 313, 178, 314, 179, 315,
        182, 316, 183, 317, 184, 318, 188, 158, 189, 155, 190, 163, 191, 319, 192, 320, 193, 321, 194, 322,
        195, 323, 196, 324, 197, 325, 200, 326, 201, 150, 202, 164, 203, 169, 204, 327, 205, 328, 206, 329,
        207, 330, 208, 331, 209, 332, 210, 333, 211, 334, 212, 335, 213, 336, 214, 337, 215, 338, 216, 339,
        217, 340, 218, 341, 219, 342, 220, 343, 221, 344, 222, 345, 223, 346,
    ];

    // The SIDs of the Expert Subset charset after .notdef (Appendix C).
    private static readonly ushort[] s_expertSubset =
    [
        1, 231, 232, 235, 236, 237, 238, 13, 14, 15, 99, 239, 240, 241, 242, 243, 244, 245, 246, 247,
        248, 27, 28, 249, 250, 251, 253, 254, 255, 256, 257, 258, 259, 260, 261, 262, 263, 264, 265, 266,
        109, 110, 267, 268, 269, 270, 272, 300, 301, 302, 305, 314, 315, 158, 155, 163, 320, 321, 322, 323,
        324, 325, 326, 150, 164, 169, 327, 328, 329, 330, 331, 332, 333, 334, 335, 336, 337, 338, 339, 340,
        341, 342, 343, 344, 345, 346,
    ];

    private static readonly ushort[] s_standardEncoding = BuildStandardEncoding();
    private static readonly ushort[] s_expertEncoding = BuildExpertEncoding();
    private static readonly ushort[] s_expertCharset = BuildExpertCharset();
    private static readonly ushort[] s_expertSubsetCharset = [0, .. s_expertSubset];

    /// <summary>Gets the Standard encoding: the SID of each code from 0 to 255, 0 (<c>.notdef</c>) for an unused code.</summary>
    public static ReadOnlySpan<ushort> StandardEncoding => s_standardEncoding;

    /// <summary>Gets the Expert encoding: the SID of each code from 0 to 255, 0 for an unused code.</summary>
    public static ReadOnlySpan<ushort> ExpertEncoding => s_expertEncoding;

    /// <summary>Gets the predefined Expert charset (charset ID 1): the SID of each glyph, starting with <c>.notdef</c>.</summary>
    public static ReadOnlySpan<ushort> ExpertCharset => s_expertCharset;

    /// <summary>Gets the predefined Expert Subset charset (charset ID 2): the SID of each glyph, starting with <c>.notdef</c>.</summary>
    public static ReadOnlySpan<ushort> ExpertSubsetCharset => s_expertSubsetCharset;

    /// <summary>Gets a standard string.</summary>
    /// <param name="sid">The SID, below <see cref="Count"/>.</param>
    /// <returns>The string, or <see langword="null"/> when the SID is not a standard string.</returns>
    public static string? Get(int sid)
    {
        return (uint)sid < (uint)s_strings.Length ? s_strings[sid] : null;
    }

    /// <summary>Finds the SID of a standard string.</summary>
    /// <param name="name">The string.</param>
    /// <returns>The SID, or -1 when the string is not a standard string.</returns>
    public static int IndexOf(string name)
    {
        return Array.IndexOf(s_strings, name);
    }

    private static ushort[] BuildStandardEncoding()
    {
        ushort[] map = new ushort[256];
        for (int code = 32; code <= 126; code++)
        {
            map[code] = (ushort)(code - 31);
        }

        for (int i = 0; i < s_standardHigh.Length; i += 2)
        {
            map[s_standardHigh[i]] = s_standardHigh[i + 1];
        }

        return map;
    }

    private static ushort[] BuildExpertEncoding()
    {
        ushort[] map = new ushort[256];
        for (int i = 0; i < s_expertPairs.Length; i += 2)
        {
            map[s_expertPairs[i]] = s_expertPairs[i + 1];
        }

        // Asmall to Zsmall (codes 97 to 122) and Agravesmall to Ydieresissmall (codes 224 to 255) are runs.
        for (int code = 97; code <= 122; code++)
        {
            map[code] = (ushort)(code + 177);
        }

        for (int code = 224; code <= 255; code++)
        {
            map[code] = (ushort)(code + 123);
        }

        return map;
    }

    private static ushort[] BuildExpertCharset()
    {
        // The Expert charset lists the glyphs of the Expert encoding in code order, with the small capitals of codes 97 to 122 after
        // Gravesmall (code 96), which is code order too.
        ushort[] encoding = BuildExpertEncoding();
        ushort[] charset = new ushort[166];
        int count = 1;
        for (int code = 0; code < 256; code++)
        {
            if (encoding[code] != 0)
            {
                charset[count++] = encoding[code];
            }
        }

        return charset;
    }
}
