// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Equations;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>The italic convention of letters whose run declares no <c>m:sty</c> (chapter 19 section 6.6.3).</summary>
internal enum MathItalicConvention
{
    /// <summary>Latin letters and lower-case Greek letters are italic; upper-case Greek letters are upright (the convention of TeX and the default).</summary>
    TeX = 0,

    /// <summary>Latin letters and all Greek letters, upper-case ones too, are italic (ISO 80000-2).</summary>
    Iso = 1,
}

/// <summary>
/// One of the thirteen alphabets of the Mathematical Alphanumeric Symbols block (U+1D400 to U+1D7FF). The upright serif alphabet is
/// not one of them: it is the plain character.
/// </summary>
internal enum MathAlphabet
{
    /// <summary>Bold, upright serif.</summary>
    Bold = 0,

    /// <summary>Italic serif.</summary>
    Italic = 1,

    /// <summary>Bold italic serif.</summary>
    BoldItalic = 2,

    /// <summary>Script (calligraphic).</summary>
    Script = 3,

    /// <summary>Bold script.</summary>
    BoldScript = 4,

    /// <summary>Fraktur.</summary>
    Fraktur = 5,

    /// <summary>Double-struck.</summary>
    DoubleStruck = 6,

    /// <summary>Bold fraktur.</summary>
    BoldFraktur = 7,

    /// <summary>Sans-serif.</summary>
    SansSerif = 8,

    /// <summary>Sans-serif bold.</summary>
    SansSerifBold = 9,

    /// <summary>Sans-serif italic.</summary>
    SansSerifItalic = 10,

    /// <summary>Sans-serif bold italic.</summary>
    SansSerifBoldItalic = 11,

    /// <summary>Monospace.</summary>
    Monospace = 12,
}

/// <summary>
/// The mapping of letters to the Mathematical Alphanumeric Symbols of chapter 19 section 6.6.3 (FR-MTH-184): which alphabet a run's
/// <c>m:scr</c> and <c>m:sty</c> select, the italic convention of runs without <c>m:sty</c>, the Letterlike Symbols that stand where the
/// block has holes, and the way back from a stored alphanumeric character to its base character, alphabet, script and style.
/// </summary>
/// <remarks>
/// <para>
/// The tables follow the layout of the block (the Unicode Standard, section 22.2): each alphabet is a run of code points in the order of
/// the base alphabet (A to Z then a to z; the 58 Greek positions; the ten digits), and the 24 reserved code points of the block, whose
/// characters were encoded earlier in Letterlike Symbols, are replaced by those characters. The Unicode Character Database cannot give
/// either fact (a reserved code point has no properties, and the compatibility decompositions of the <c>&lt;font&gt;</c> characters
/// name the base character but not the alphabet), so the layout is written down here; the tests check every entry against the
/// compatibility decompositions of the database, which is where the base characters come from.
/// </para>
/// <para>
/// Text that is already in these forms is never changed: only base characters map, and an alphanumeric character is not a base character.
/// The class is stateless and thread-safe after its static tables are built.
/// </para>
/// </remarks>
internal static class MathAlphanumerics
{
    private const int LatinCount = 52;
    private const int GreekCount = 58;
    private const int DigitCount = 10;

    // The reserved code points of the block (hole) and the Letterlike Symbols that stand for them (the Unicode Standard, table 22-2).
    private static readonly (int Hole, int Letterlike)[] s_holes =
    [
        (0x1D455, 0x210E), // italic small h: PLANCK CONSTANT
        (0x1D49D, 0x212C), // script capital B
        (0x1D4A0, 0x2130), // script capital E
        (0x1D4A1, 0x2131), // script capital F
        (0x1D4A3, 0x210B), // script capital H
        (0x1D4A4, 0x2110), // script capital I
        (0x1D4A7, 0x2112), // script capital L
        (0x1D4A8, 0x2133), // script capital M
        (0x1D4AD, 0x211B), // script capital R
        (0x1D4BA, 0x212F), // script small e
        (0x1D4BC, 0x210A), // script small g
        (0x1D4C4, 0x2134), // script small o
        (0x1D506, 0x212D), // fraktur capital C
        (0x1D50B, 0x210C), // fraktur capital H
        (0x1D50C, 0x2111), // fraktur capital I
        (0x1D515, 0x211C), // fraktur capital R
        (0x1D51D, 0x2128), // fraktur capital Z
        (0x1D53A, 0x2102), // double-struck capital C
        (0x1D53F, 0x210D), // double-struck capital H
        (0x1D545, 0x2115), // double-struck capital N
        (0x1D547, 0x2119), // double-struck capital P
        (0x1D548, 0x211A), // double-struck capital Q
        (0x1D549, 0x211D), // double-struck capital R
        (0x1D551, 0x2124), // double-struck capital Z
    ];

    private static readonly IReadOnlyList<(int Hole, int Letterlike)> s_holesView = Array.AsReadOnly(s_holes);

    // The first code point of the 52 Latin letters of each alphabet (indexed by MathAlphabet).
    private static readonly int[] s_latinStarts =
    [
        0x1D400, // Bold
        0x1D434, // Italic
        0x1D468, // BoldItalic
        0x1D49C, // Script
        0x1D4D0, // BoldScript
        0x1D504, // Fraktur
        0x1D538, // DoubleStruck
        0x1D56C, // BoldFraktur
        0x1D5A0, // SansSerif
        0x1D5D4, // SansSerifBold
        0x1D608, // SansSerifItalic
        0x1D63C, // SansSerifBoldItalic
        0x1D670, // Monospace
    ];

    // The first code point of the 58 Greek positions of the alphabets that have Greek (-1: none).
    private static readonly int[] s_greekStarts =
    [
        0x1D6A8, // Bold
        0x1D6E2, // Italic
        0x1D71C, // BoldItalic
        -1,
        -1,
        -1,
        -1,
        -1,
        -1,
        0x1D756, // SansSerifBold
        -1,
        0x1D790, // SansSerifBoldItalic
        -1,
    ];

    // The first code point of the ten digits of the alphabets that have digits (-1: none).
    private static readonly int[] s_digitStarts =
    [
        0x1D7CE, // Bold
        -1,
        -1,
        -1,
        -1,
        -1,
        0x1D7D8, // DoubleStruck
        -1,
        0x1D7E2, // SansSerif
        0x1D7EC, // SansSerifBold
        -1,
        -1,
        0x1D7F6, // Monospace
    ];

    // The base characters of the 58 Greek positions of every Greek alphabet, in code point order: capital alpha to rho, capital theta
    // symbol, capital sigma to omega, nabla; small alpha to omega (with the final sigma), partial differential, epsilon, theta, kappa,
    // phi, rho and pi symbols.
    private static readonly int[] s_greekBases = CreateGreekBases();

    private static readonly Lazy<Tables> s_tables = new(static () => new Tables());

    /// <summary>Gets the number of alphabets, <see cref="MathAlphabet.Monospace"/> plus one.</summary>
    public static int AlphabetCount => s_latinStarts.Length;

    /// <summary>Gets the script (<c>m:scr</c>) and style (<c>m:sty</c>) that select an alphabet: the pair that <see cref="Select"/> maps back to it.</summary>
    /// <param name="alphabet">The alphabet.</param>
    /// <returns>The script and style.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="alphabet"/> is not a defined value.</exception>
    public static (MathScript Script, MathStyle Style) GetScriptAndStyle(MathAlphabet alphabet)
    {
        return alphabet switch
        {
            MathAlphabet.Bold => (MathScript.Roman, MathStyle.Bold),
            MathAlphabet.Italic => (MathScript.Roman, MathStyle.Italic),
            MathAlphabet.BoldItalic => (MathScript.Roman, MathStyle.BoldItalic),
            MathAlphabet.Script => (MathScript.Script, MathStyle.Plain),
            MathAlphabet.BoldScript => (MathScript.Script, MathStyle.Bold),
            MathAlphabet.Fraktur => (MathScript.Fraktur, MathStyle.Plain),
            MathAlphabet.BoldFraktur => (MathScript.Fraktur, MathStyle.Bold),
            MathAlphabet.DoubleStruck => (MathScript.DoubleStruck, MathStyle.Plain),
            MathAlphabet.SansSerif => (MathScript.SansSerif, MathStyle.Plain),
            MathAlphabet.SansSerifBold => (MathScript.SansSerif, MathStyle.Bold),
            MathAlphabet.SansSerifItalic => (MathScript.SansSerif, MathStyle.Italic),
            MathAlphabet.SansSerifBoldItalic => (MathScript.SansSerif, MathStyle.BoldItalic),
            MathAlphabet.Monospace => (MathScript.Monospace, MathStyle.Plain),
            _ => throw new ArgumentOutOfRangeException(nameof(alphabet), alphabet, "The alphabet is not defined."),
        };
    }

    /// <summary>Chooses the alphabet that a script and a declared style select (chapter 19 section 6.6.3).</summary>
    /// <param name="script">The alphabet of the run (<c>m:scr</c>); <see cref="MathScript.Unknown"/> reads as <see cref="MathScript.Roman"/>.</param>
    /// <param name="style">The weight and slant (<c>m:sty</c>); <see cref="MathStyle.Unknown"/> reads as plain.</param>
    /// <returns>The alphabet, or <see langword="null"/> for the plain upright characters (Roman and plain).</returns>
    /// <remarks>
    /// The script and fraktur alphabets and the double-struck one have no italic form, so italic selects their regular form and bold italic
    /// their bold form (the double-struck alphabet has no bold form either).
    /// </remarks>
    public static MathAlphabet? Select(MathScript script, MathStyle style)
    {
        bool bold = style is MathStyle.Bold or MathStyle.BoldItalic;
        bool italic = style is MathStyle.Italic or MathStyle.BoldItalic;
        return script switch
        {
            MathScript.Script => bold ? MathAlphabet.BoldScript : MathAlphabet.Script,
            MathScript.Fraktur => bold ? MathAlphabet.BoldFraktur : MathAlphabet.Fraktur,
            MathScript.DoubleStruck => MathAlphabet.DoubleStruck,
            MathScript.Monospace => MathAlphabet.Monospace,
            MathScript.SansSerif => (bold, italic) switch
            {
                (true, true) => MathAlphabet.SansSerifBoldItalic,
                (true, false) => MathAlphabet.SansSerifBold,
                (false, true) => MathAlphabet.SansSerifItalic,
                _ => MathAlphabet.SansSerif,
            },
            _ => (bold, italic) switch
            {
                (true, true) => MathAlphabet.BoldItalic,
                (true, false) => MathAlphabet.Bold,
                (false, true) => MathAlphabet.Italic,
                _ => null,
            },
        };
    }

    /// <summary>Maps a base character into an alphabet.</summary>
    /// <param name="alphabet">The alphabet.</param>
    /// <param name="baseCodePoint">The base character: an ASCII letter or digit, a Greek letter or symbol, a dotless i or j.</param>
    /// <param name="mapped">The character of the alphabet; the Letterlike Symbols character where the block has a hole.</param>
    /// <returns><see langword="true"/> when the alphabet has the character.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="alphabet"/> is not a defined value.</exception>
    public static bool TryMap(MathAlphabet alphabet, int baseCodePoint, out int mapped)
    {
        if ((uint)alphabet >= (uint)s_tables.Value.Forward.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(alphabet), alphabet, "The alphabet is not defined.");
        }

        return s_tables.Value.Forward[(int)alphabet].TryGetValue(baseCodePoint, out mapped);
    }

    /// <summary>Takes a stored alphanumeric character apart.</summary>
    /// <param name="codePoint">A character of the block U+1D400 to U+1D7FF, or one of the 24 Letterlike Symbols that fill its holes.</param>
    /// <param name="baseCodePoint">The base character that the character stands for.</param>
    /// <param name="alphabet">The alphabet of the character.</param>
    /// <returns><see langword="true"/> when the character is a styled letter, digit or symbol.</returns>
    public static bool TryDecode(int codePoint, out int baseCodePoint, out MathAlphabet alphabet)
    {
        if (s_tables.Value.Reverse.TryGetValue(codePoint, out Decoded decoded))
        {
            baseCodePoint = decoded.Base;
            alphabet = decoded.Alphabet;
            return true;
        }

        baseCodePoint = 0;
        alphabet = default;
        return false;
    }

    /// <summary>Tells whether a character is a styled letter, digit or symbol that renders as stored: a character of the block U+1D400 to U+1D7FF that has a base character, or one of the Letterlike Symbols that fill its holes.</summary>
    /// <param name="codePoint">The character.</param>
    /// <returns><see langword="true"/> for a stored alphanumeric character.</returns>
    public static bool IsStyledAlphanumeric(int codePoint)
    {
        return s_tables.Value.Reverse.ContainsKey(codePoint);
    }

    /// <summary>Gets the Letterlike Symbols character that stands for a reserved code point of the block.</summary>
    /// <param name="reservedCodePoint">A reserved code point of the block, such as U+1D455.</param>
    /// <param name="letterlike">The character, such as U+210E.</param>
    /// <returns><see langword="true"/> when the code point is one of the 24 holes.</returns>
    public static bool TryGetLetterlike(int reservedCodePoint, out int letterlike)
    {
        foreach ((int hole, int replacement) in s_holes)
        {
            if (hole == reservedCodePoint)
            {
                letterlike = replacement;
                return true;
            }
        }

        letterlike = 0;
        return false;
    }

    /// <summary>Gets the reserved code points of the block and the Letterlike Symbols that stand for them, in code point order.</summary>
    /// <returns>The 24 pairs.</returns>
    public static IReadOnlyList<(int Hole, int Letterlike)> GetHoles()
    {
        return s_holesView;
    }

    /// <summary>Maps one character the way a run with a script and a style renders it.</summary>
    /// <param name="codePoint">The character. Characters that are not base characters (stored alphanumerics, operators, other letters) map to themselves.</param>
    /// <param name="script">The alphabet of the run; <see langword="null"/> or <see cref="MathScript.Unknown"/> is Roman.</param>
    /// <param name="style">The declared style of the run, or <see langword="null"/> for none (<c>m:sty</c> absent), which follows the italic convention: Latin letters and lower-case Greek letters (and all Greek letters under <see cref="MathItalicConvention.Iso"/>) are italic in the Roman alphabet, and the regular form of another alphabet is used. <see cref="MathStyle.Unknown"/> reads as absent.</param>
    /// <param name="convention">The italic convention.</param>
    /// <returns>The character to draw.</returns>
    public static int Map(int codePoint, MathScript? script, MathStyle? style, MathItalicConvention convention = MathItalicConvention.TeX)
    {
        MathScript effectiveScript = script is null or MathScript.Unknown ? MathScript.Roman : script.Value;
        MathStyle? declared = style is null or MathStyle.Unknown ? null : style;
        if (declared is null)
        {
            if (effectiveScript != MathScript.Roman)
            {
                declared = MathStyle.Plain;
            }
            else
            {
                return IsItalicByDefault(codePoint, convention) && TryMap(MathAlphabet.Italic, codePoint, out int italic) ? italic : codePoint;
            }
        }

        if (Select(effectiveScript, declared.Value) is not { } alphabet)
        {
            return codePoint;
        }

        if (TryMap(alphabet, codePoint, out int mapped))
        {
            return mapped;
        }

        // The digits of an alphabet without an italic form are those of its upright form, and Greek letters have no other forms than these.
        if (codePoint is >= '0' and <= '9' && GetUprightDigitsAlphabet(alphabet) is { } digits && TryMap(digits, codePoint, out mapped))
        {
            return mapped;
        }

        return codePoint;
    }

    /// <summary>Maps the characters of a run text the way a run with a script and a style renders them.</summary>
    /// <param name="text">The text of the run.</param>
    /// <param name="script">The alphabet of the run.</param>
    /// <param name="style">The declared style of the run, or <see langword="null"/>.</param>
    /// <param name="convention">The italic convention.</param>
    /// <returns>The text to draw; <paramref name="text"/> itself when nothing maps.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <seealso cref="Map(int, MathScript?, MathStyle?, MathItalicConvention)"/>
    public static string MapText(string text, MathScript? script, MathStyle? style, MathItalicConvention convention = MathItalicConvention.TeX)
    {
        ArgumentNullException.ThrowIfNull(text);
        StringBuilder? builder = null;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];

            // Only base characters map and all of them are in the Basic Multilingual Plane, so surrogates (stored alphanumerics) are kept as they are.
            int mapped = char.IsSurrogate(c) ? c : Map(c, script, style, convention);
            if (mapped == c)
            {
                builder?.Append(c);
                continue;
            }

            builder ??= new StringBuilder(text, 0, i, text.Length + 8);
            builder.Append(new Rune(mapped));
        }

        return builder is null ? text : builder.ToString();
    }

    // The alphabet whose digits stand in for an alphabet without digits of its own (there are no italic digits).
    private static MathAlphabet? GetUprightDigitsAlphabet(MathAlphabet alphabet)
    {
        return alphabet switch
        {
            MathAlphabet.BoldItalic => MathAlphabet.Bold,
            MathAlphabet.SansSerifItalic => MathAlphabet.SansSerif,
            MathAlphabet.SansSerifBoldItalic => MathAlphabet.SansSerifBold,
            _ => null,
        };
    }

    // Latin letters and lower-case Greek letters are italic without m:sty; upper-case Greek letters only under the ISO convention.
    private static bool IsItalicByDefault(int codePoint, MathItalicConvention convention)
    {
        if (codePoint > char.MaxValue || !char.IsLetter((char)codePoint))
        {
            return false;
        }

        return char.IsLower((char)codePoint) || codePoint is >= 'A' and <= 'Z' || convention == MathItalicConvention.Iso;
    }

    private static int[] CreateGreekBases()
    {
        int[] bases = new int[GreekCount];
        int index = 0;
        for (int c = 0x0391; c <= 0x03A1; c++)
        {
            bases[index++] = c;
        }

        bases[index++] = 0x03F4;
        for (int c = 0x03A3; c <= 0x03A9; c++)
        {
            bases[index++] = c;
        }

        bases[index++] = 0x2207;
        for (int c = 0x03B1; c <= 0x03C9; c++)
        {
            bases[index++] = c;
        }

        foreach (int c in (ReadOnlySpan<int>)[0x2202, 0x03F5, 0x03D1, 0x03F0, 0x03D5, 0x03F1, 0x03D6])
        {
            bases[index++] = c;
        }

        return bases;
    }

    private readonly record struct Decoded(int Base, MathAlphabet Alphabet);

    // The forward table (base to alphabet character) of every alphabet and the reverse table of all of them, built once from the layout.
    private sealed class Tables
    {
        public Tables()
        {
            Dictionary<int, int> letterlike = [];
            foreach ((int hole, int replacement) in s_holes)
            {
                letterlike.Add(hole, replacement);
            }

            Forward = new Dictionary<int, int>[s_latinStarts.Length];
            var reverse = new Dictionary<int, Decoded>();
            for (int a = 0; a < Forward.Length; a++)
            {
                var alphabet = (MathAlphabet)a;
                var forward = new Dictionary<int, int>();
                Forward[a] = forward;
                for (int i = 0; i < LatinCount; i++)
                {
                    int baseCodePoint = i < 26 ? 'A' + i : 'a' + (i - 26);
                    Add(forward, reverse, alphabet, baseCodePoint, s_latinStarts[a] + i, letterlike);
                }

                if (s_greekStarts[a] >= 0)
                {
                    for (int i = 0; i < GreekCount; i++)
                    {
                        Add(forward, reverse, alphabet, s_greekBases[i], s_greekStarts[a] + i, letterlike);
                    }
                }

                if (s_digitStarts[a] >= 0)
                {
                    for (int i = 0; i < DigitCount; i++)
                    {
                        Add(forward, reverse, alphabet, '0' + i, s_digitStarts[a] + i, letterlike);
                    }
                }
            }

            // The dotless i and j exist in the italic alphabet only, the capital and small digamma in the bold one only.
            Add(Forward[(int)MathAlphabet.Italic], reverse, MathAlphabet.Italic, 0x0131, 0x1D6A4, letterlike);
            Add(Forward[(int)MathAlphabet.Italic], reverse, MathAlphabet.Italic, 0x0237, 0x1D6A5, letterlike);
            Add(Forward[(int)MathAlphabet.Bold], reverse, MathAlphabet.Bold, 0x03DC, 0x1D7CA, letterlike);
            Add(Forward[(int)MathAlphabet.Bold], reverse, MathAlphabet.Bold, 0x03DD, 0x1D7CB, letterlike);
            Reverse = reverse;
        }

        public Dictionary<int, int>[] Forward { get; }

        public Dictionary<int, Decoded> Reverse { get; }

        private static void Add(Dictionary<int, int> forward, Dictionary<int, Decoded> reverse, MathAlphabet alphabet, int baseCodePoint, int blockCodePoint, Dictionary<int, int> letterlike)
        {
            int mapped = letterlike.TryGetValue(blockCodePoint, out int replacement) ? replacement : blockCodePoint;
            forward.Add(baseCodePoint, mapped);
            reverse.Add(mapped, new Decoded(baseCodePoint, alphabet));
        }
    }
}
