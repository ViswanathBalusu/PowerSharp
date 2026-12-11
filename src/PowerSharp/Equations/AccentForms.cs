// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>Whether an accent sits above or below its base.</summary>
internal enum AccentPosition : byte
{
    /// <summary>Above the base (<c>m:acc</c>, <c>mover</c>).</summary>
    Over,

    /// <summary>Below the base (<c>munder</c>).</summary>
    Under,
}

/// <summary>An accent: its combining character, its spacing form, and how layout and MathML treat it.</summary>
/// <param name="Combining">The combining character stored in <c>m:chr</c> (U+0302 for the hat).</param>
/// <param name="Spacing">The spacing form written as the content of <c>&lt;mo&gt;</c> in MathML and drawn by the degraded layout. It is the Unicode spacing clone of the combining mark where <c>UnicodeData.txt</c> names one (a compatibility decomposition of U+0020 followed by the mark), else the character the W3C MathML entity set uses. A mark without a spacing character stands for itself.</param>
/// <param name="Position">Above or below the base.</param>
/// <param name="IsStretchy">Whether the spacing form is a stretchy operator in the MathML Core operator dictionary, so layout widens it over a wide base with the <c>MATH</c> glyph variants.</param>
/// <param name="AllowsFlattened">Whether an accent over a base taller than <c>FlattenedAccentBaseHeight</c> uses the flattened glyph (<c>flac</c>; FR-MTH-187).</param>
/// <param name="Command">The LaTeX command for the non-stretching accent (<c>hat</c>), or <see langword="null"/>.</param>
/// <param name="WideCommand">The LaTeX command for the accent stretched over its base (<c>widehat</c>), or <see langword="null"/>.</param>
internal readonly record struct AccentForm(
    int Combining,
    int Spacing,
    AccentPosition Position,
    bool IsStretchy,
    bool AllowsFlattened,
    string? Command,
    string? WideCommand);

/// <summary>
/// The accent table of chapter 19 section 6.3 and section 6.6.4 (FR-MTH-187, T19.08.03): combining accents to their
/// spacing forms, stretchiness and LaTeX commands.
/// </summary>
internal static class AccentForms
{
    private static readonly AccentForm[] s_all =
    [
        // Over accents. Spacing forms: UnicodeData.txt compatibility decompositions (U+0020 + mark) for 0301, 0303, 0304,
        // 0305 (through U+203E), 0306, 0307, 0308, 030A and 030B; U+0060, U+02C6 and U+02C7 are the spacing clones that carry no
        // decomposition. Stretchiness: the postfix stretchy entries of the MathML Core operator dictionary.
        new(0x0300, 0x0060, AccentPosition.Over, false, true, "grave", null),
        new(0x0301, 0x00B4, AccentPosition.Over, false, true, "acute", null),
        new(0x0302, 0x02C6, AccentPosition.Over, true, true, "hat", "widehat"),
        new(0x0303, 0x02DC, AccentPosition.Over, true, true, "tilde", "widetilde"),
        new(0x0304, 0x00AF, AccentPosition.Over, true, true, null, null),
        new(0x0305, 0x203E, AccentPosition.Over, true, false, "bar", null),
        new(0x0306, 0x02D8, AccentPosition.Over, false, true, "breve", null),
        new(0x0307, 0x02D9, AccentPosition.Over, false, true, "dot", null),
        new(0x0308, 0x00A8, AccentPosition.Over, false, true, "ddot", null),
        new(0x030A, 0x02DA, AccentPosition.Over, false, true, "mathring", null),
        new(0x030B, 0x02DD, AccentPosition.Over, false, true, null, null),
        new(0x030C, 0x02C7, AccentPosition.Over, true, true, "check", "widecheck"),
        new(0x20D6, 0x2190, AccentPosition.Over, true, false, null, "overleftarrow"),
        new(0x20D7, 0x2192, AccentPosition.Over, true, false, "vec", "overrightarrow"),
        new(0x20DB, 0x20DB, AccentPosition.Over, false, false, "dddot", null),
        new(0x20DC, 0x20DC, AccentPosition.Over, false, false, "ddddot", null),
        new(0x20E1, 0x2194, AccentPosition.Over, true, false, null, "overleftrightarrow"),

        // Under accents.
        new(0x0327, 0x00B8, AccentPosition.Under, false, false, null, null),
        new(0x0328, 0x02DB, AccentPosition.Under, false, false, null, null),
        new(0x0330, 0x02F7, AccentPosition.Under, true, false, null, null),
        new(0x0331, 0x02CD, AccentPosition.Under, true, false, null, null),
        new(0x0332, 0x005F, AccentPosition.Under, true, false, null, null),
        new(0x034D, 0x2194, AccentPosition.Under, true, false, null, "underleftrightarrow"),
        new(0x20EE, 0x2190, AccentPosition.Under, true, false, null, "underleftarrow"),
        new(0x20EF, 0x2192, AccentPosition.Under, true, false, null, "underrightarrow"),
    ];

    private static readonly FrozenDictionary<int, AccentForm> s_byCombining = BuildByCombining();

    private static readonly FrozenDictionary<(int Spacing, AccentPosition Position), AccentForm> s_bySpacing = BuildBySpacing();

    private static readonly FrozenDictionary<string, AccentForm> s_byCommand = BuildByCommand();

    private static readonly FrozenDictionary<string, AccentForm>.AlternateLookup<ReadOnlySpan<char>> s_byCommandLookup = s_byCommand.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>Gets every accent, over accents first, in code point order.</summary>
    public static IReadOnlyList<AccentForm> All => s_all;

    /// <summary>Gets an accent by its combining character, or by its spacing form.</summary>
    /// <param name="codePoint">A combining character (U+0302) or a spacing form (U+02C6).</param>
    /// <param name="form">The accent.</param>
    /// <param name="position">Which accent to take when a spacing form is shared by an over and an under accent (the arrows); combining characters are unique.</param>
    /// <returns><see langword="true"/> when the table has the accent.</returns>
    public static bool TryGet(int codePoint, out AccentForm form, AccentPosition position = AccentPosition.Over)
    {
        return s_byCombining.TryGetValue(codePoint, out form) || s_bySpacing.TryGetValue((codePoint, position), out form);
    }

    /// <summary>Gets an accent by the name of its LaTeX command, narrow or wide (<c>hat</c>, <c>widehat</c>).</summary>
    /// <param name="command">The command name without the backslash.</param>
    /// <param name="form">The accent.</param>
    /// <returns><see langword="true"/> when the table has the command.</returns>
    public static bool TryGetByCommand(ReadOnlySpan<char> command, out AccentForm form)
    {
        return s_byCommandLookup.TryGetValue(command, out form);
    }

    /// <summary>Gets the spacing form of an accent character, for MathML and for the degraded layout.</summary>
    /// <param name="accent">A combining accent, or already a spacing character.</param>
    /// <returns>The spacing form; <paramref name="accent"/> itself when the table does not know the character.</returns>
    public static int GetSpacingForm(int accent)
    {
        return TryGet(accent, out AccentForm form) ? form.Spacing : accent;
    }

    /// <summary>Gets whether an accent stretches over a wide base.</summary>
    /// <param name="accent">A combining accent or a spacing form.</param>
    /// <returns><see langword="true"/> for a stretchy accent; <see langword="false"/> for a fixed-size or unknown one.</returns>
    public static bool IsStretchy(int accent)
    {
        return TryGet(accent, out AccentForm form) && form.IsStretchy;
    }

    private static FrozenDictionary<int, AccentForm> BuildByCombining()
    {
        var map = new Dictionary<int, AccentForm>();
        foreach (AccentForm form in s_all)
        {
            map.Add(form.Combining, form);
        }

        return map.ToFrozenDictionary();
    }

    private static FrozenDictionary<(int Spacing, AccentPosition Position), AccentForm> BuildBySpacing()
    {
        var map = new Dictionary<(int Spacing, AccentPosition Position), AccentForm>();
        foreach (AccentForm form in s_all)
        {
            map.TryAdd((form.Spacing, form.Position), form);
        }

        return map.ToFrozenDictionary();
    }

    private static FrozenDictionary<string, AccentForm> BuildByCommand()
    {
        var map = new Dictionary<string, AccentForm>(StringComparer.Ordinal);
        foreach (AccentForm form in s_all)
        {
            if (form.Command is not null)
            {
                map.Add(form.Command, form);
            }

            if (form.WideCommand is not null)
            {
                map.Add(form.WideCommand, form);
            }
        }

        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }
}

/// <summary>What a delimiter does in a <c>\left … \right</c> pair.</summary>
internal enum DelimiterRole : byte
{
    /// <summary>An opening delimiter.</summary>
    Open,

    /// <summary>A closing delimiter.</summary>
    Close,

    /// <summary>An unpaired delimiter that serves as either, such as a vertical bar or an arrow.</summary>
    Fence,
}

/// <summary>A character that <c>\left</c>, <c>\middle</c> and <c>\right</c> accept as a delimiter, and how LaTeX writes it.</summary>
/// <param name="CodePoint">The delimiter character as stored in <c>m:begChr</c>, <c>m:sepChr</c> or <c>m:endChr</c>.</param>
/// <param name="LatexName">How LaTeX writes the delimiter after <c>\left</c>: the character itself (<c>(</c>) or a command with its backslash (<c>\langle</c>, <c>\{</c>).</param>
/// <param name="Role">Open, close or fence.</param>
/// <param name="Counterpart">The mirrored delimiter (<c>)</c> for <c>(</c>); the delimiter itself for a fence.</param>
/// <param name="IsStretchy">Whether the character is a stretchy fence or arrow in the MathML Core operator dictionary. Every delimiter of a growing <c>m:d</c> is stretched by layout regardless; this flag is what MathML output marks without being asked.</param>
internal readonly record struct DelimiterForm(int CodePoint, string LatexName, DelimiterRole Role, int Counterpart, bool IsStretchy);

/// <summary>The delimiter table (FR-MTH-114, T19.08.03): delimiter characters and the names LaTeX gives them.</summary>
internal static class DelimiterForms
{
    /// <summary>What <c>\left.</c>, <c>\middle.</c> and <c>\right.</c> write for "no delimiter" (FR-MTH-114).</summary>
    public const string NullDelimiter = ".";

    private static readonly DelimiterForm[] s_all =
    [
        new('(', "(", DelimiterRole.Open, ')', true),
        new(')', ")", DelimiterRole.Close, '(', true),
        new('[', "[", DelimiterRole.Open, ']', true),
        new(']', "]", DelimiterRole.Close, '[', true),
        new('{', "\\{", DelimiterRole.Open, '}', true),
        new('}', "\\}", DelimiterRole.Close, '{', true),
        new('<', "<", DelimiterRole.Open, '>', false),
        new('>', ">", DelimiterRole.Close, '<', false),
        new(0x27E8, "\\langle", DelimiterRole.Open, 0x27E9, true),
        new(0x27E9, "\\rangle", DelimiterRole.Close, 0x27E8, true),
        new(0x230A, "\\lfloor", DelimiterRole.Open, 0x230B, true),
        new(0x230B, "\\rfloor", DelimiterRole.Close, 0x230A, true),
        new(0x2308, "\\lceil", DelimiterRole.Open, 0x2309, true),
        new(0x2309, "\\rceil", DelimiterRole.Close, 0x2308, true),
        new(0x27E6, "\\llbracket", DelimiterRole.Open, 0x27E7, true),
        new(0x27E7, "\\rrbracket", DelimiterRole.Close, 0x27E6, true),
        new(0x27EA, "\\lAngle", DelimiterRole.Open, 0x27EB, true),
        new(0x27EB, "\\rAngle", DelimiterRole.Close, 0x27EA, true),
        new(0x27EE, "\\lgroup", DelimiterRole.Open, 0x27EF, true),
        new(0x27EF, "\\rgroup", DelimiterRole.Close, 0x27EE, true),
        new(0x2987, "\\llparenthesis", DelimiterRole.Open, 0x2988, true),
        new(0x2988, "\\rrparenthesis", DelimiterRole.Close, 0x2987, true),
        new(0x23B0, "\\lmoustache", DelimiterRole.Open, 0x23B1, false),
        new(0x23B1, "\\rmoustache", DelimiterRole.Close, 0x23B0, false),
        new(0x231C, "\\ulcorner", DelimiterRole.Open, 0x231D, false),
        new(0x231D, "\\urcorner", DelimiterRole.Close, 0x231C, false),
        new(0x231E, "\\llcorner", DelimiterRole.Open, 0x231F, false),
        new(0x231F, "\\lrcorner", DelimiterRole.Close, 0x231E, false),
        new('|', "|", DelimiterRole.Fence, '|', true),
        new(0x2016, "\\|", DelimiterRole.Fence, 0x2016, true),
        new('/', "/", DelimiterRole.Fence, '/', false),
        new('\\', "\\backslash", DelimiterRole.Fence, '\\', false),
        new(0x2191, "\\uparrow", DelimiterRole.Fence, 0x2191, true),
        new(0x2193, "\\downarrow", DelimiterRole.Fence, 0x2193, true),
        new(0x2195, "\\updownarrow", DelimiterRole.Fence, 0x2195, true),
        new(0x21D1, "\\Uparrow", DelimiterRole.Fence, 0x21D1, true),
        new(0x21D3, "\\Downarrow", DelimiterRole.Fence, 0x21D3, true),
        new(0x21D5, "\\Updownarrow", DelimiterRole.Fence, 0x21D5, true),
    ];

    private static readonly FrozenDictionary<int, DelimiterForm> s_byCodePoint = BuildByCodePoint();

    /// <summary>Gets every delimiter, in the order of the table.</summary>
    public static IReadOnlyList<DelimiterForm> All => s_all;

    /// <summary>Gets the form of a delimiter character.</summary>
    /// <param name="codePoint">The delimiter character.</param>
    /// <param name="form">The delimiter.</param>
    /// <returns><see langword="true"/> when LaTeX accepts the character as a delimiter.</returns>
    public static bool TryGet(int codePoint, out DelimiterForm form)
    {
        return s_byCodePoint.TryGetValue(codePoint, out form);
    }

    /// <summary>Gets the name LaTeX writes after <c>\left</c> for a delimiter character.</summary>
    /// <param name="codePoint">The delimiter character.</param>
    /// <param name="latexName">The name, with its backslash for a command.</param>
    /// <returns><see langword="true"/> when LaTeX accepts the character as a delimiter.</returns>
    public static bool TryGetLatexName(int codePoint, out string latexName)
    {
        bool found = s_byCodePoint.TryGetValue(codePoint, out DelimiterForm form);
        latexName = found ? form.LatexName : string.Empty;
        return found;
    }

    /// <summary>
    /// Gets the delimiter a LaTeX token names: the character itself (<c>(</c>), or a command with its backslash that
    /// the symbol table knows (<c>\langle</c>, <c>\lbrace</c>, <c>\{</c>, <c>\|</c>, <c>\vert</c>, <c>\lVert</c>).
    /// </summary>
    /// <param name="name">The token after <c>\left</c>, <c>\middle</c> or <c>\right</c>.</param>
    /// <param name="form">The delimiter.</param>
    /// <returns><see langword="true"/> when the token names a delimiter; <see langword="false"/> for <c>.</c> (see <see cref="IsNullDelimiter"/>) and for tokens that are no delimiter.</returns>
    public static bool TryGetByLatexName(ReadOnlySpan<char> name, out DelimiterForm form)
    {
        form = default;
        if (name.IsEmpty)
        {
            return false;
        }

        if (name[0] != '\\')
        {
            return name.Length == 1 && s_byCodePoint.TryGetValue(name[0], out form);
        }

        return LatexSymbols.TryGetCodePoint(name[1..], out int codePoint) && s_byCodePoint.TryGetValue(codePoint, out form);
    }

    /// <summary>Gets whether a token after <c>\left</c>, <c>\middle</c> or <c>\right</c> means "no delimiter".</summary>
    /// <param name="name">The token.</param>
    /// <returns><see langword="true"/> for <c>.</c>.</returns>
    public static bool IsNullDelimiter(ReadOnlySpan<char> name)
    {
        return name.SequenceEqual(NullDelimiter);
    }

    private static FrozenDictionary<int, DelimiterForm> BuildByCodePoint()
    {
        var map = new Dictionary<int, DelimiterForm>();
        foreach (DelimiterForm form in s_all)
        {
            map.Add(form.CodePoint, form);
        }

        return map.ToFrozenDictionary();
    }
}
