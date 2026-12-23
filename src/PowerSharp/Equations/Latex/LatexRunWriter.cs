// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Equations;

/// <summary>The LaTeX text under construction: one line, with a space only where LaTeX needs one (chapter 19 section 6.4).</summary>
internal sealed class LatexOutput
{
    private readonly StringBuilder _text = new();
    private bool _afterWord;
    private bool _afterRowBreak;
    private bool _noBracket;

    public int Length => _text.Length;

    /// <summary>Appends a control word or control symbol, given without its backslash.</summary>
    public void Command(ReadOnlySpan<char> name)
    {
        _text.Append('\\').Append(name);
        _noBracket = false;
        _afterWord = char.IsAsciiLetter(name[^1]);
        _afterRowBreak = false;
    }

    /// <summary>Appends the row break <c>\\</c>, which a following <c>[</c> or <c>*</c> must not join.</summary>
    public void RowBreak()
    {
        _text.Append(@"\\");
        _noBracket = false;
        _afterWord = false;
        _afterRowBreak = true;
    }

    /// <summary>Says that a "[" must not come next.</summary>
    public void NoBracketNext()
    {
        _noBracket = true;
    }

    public void Append(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return;
        }

        if ((_afterWord && char.IsAsciiLetter(text[0])) || (_afterRowBreak && text[0] is '[' or '*'))
        {
            _text.Append(' ');
        }

        if (_noBracket && text[0] == '[')
        {
            // "[" here would be read as the position of the environment.
            _text.Append("{}");
        }

        _noBracket = false;
        _text.Append(text);
        _afterWord = false;
        _afterRowBreak = false;
    }

    public void Append(char c)
    {
        Append(new ReadOnlySpan<char>(in c));
    }

    public override string ToString()
    {
        return _text.ToString();
    }
}

/// <summary>
/// Writes the text of math runs as LaTeX (chapter 19 section 6.4 rules 2, 3 and 5, T19.07.02): mathematical alphanumeric characters
/// as base letters inside font commands, upright and styled runs inside their font commands, normal text inside <c>\text</c> with
/// escapes, symbol characters as their commands unless Unicode is asked for, and spaces as spacing commands.
/// </summary>
internal static class LatexRunWriter
{
    private const int FirstAlphanumeric = 0x1D400;
    private const int LastAlphanumeric = 0x1D7FF;

    // The alphabets of the Mathematical Alphanumeric Symbols block in code point order (Unicode code chart U+1D400): thirteen Latin
    // alphabets of 52 letters, five Greek alphabets of 58 characters and five digit sets.
    private static readonly string?[] s_latinFonts =
        ["mathbf", null, "boldsymbol", "mathcal", string.Empty, "mathfrak", "mathbb", string.Empty, "mathsf", string.Empty, string.Empty, string.Empty, "mathtt"];

    private static readonly string?[] s_greekFonts = ["mathbf", null, "boldsymbol", string.Empty, string.Empty];

    private static readonly string[] s_digitFonts = ["mathbf", "mathbb", "mathsf", string.Empty, "mathtt"];

    // The 58 characters of one Greek alphabet, as their base characters.
    private const string GreekBases =
        "\u0391\u0392\u0393\u0394\u0395\u0396\u0397\u0398\u0399\u039A\u039B\u039C\u039D\u039E\u039F\u03A0\u03A1\u03F4\u03A3\u03A4\u03A5\u03A6\u03A7\u03A8\u03A9\u2207"
        + "\u03B1\u03B2\u03B3\u03B4\u03B5\u03B6\u03B7\u03B8\u03B9\u03BA\u03BB\u03BC\u03BD\u03BE\u03BF\u03C0\u03C1\u03C2\u03C3\u03C4\u03C5\u03C6\u03C7\u03C8\u03C9"
        + "\u2202\u03F5\u03D1\u03F0\u03D5\u03F1\u03D6";

    /// <summary>Writes a run, with its style, normal-text flag and colour.</summary>
    /// <param name="run">The run.</param>
    /// <param name="output">Receives the LaTeX.</param>
    /// <param name="useUnicodeSymbols">Whether symbol characters stay as they are.</param>
    /// <param name="losses">Receives what LaTeX cannot say.</param>
    /// <param name="colors">Whether the colour is written; accessible text leaves it out.</param>
    public static void Write(MathRun run, LatexOutput output, bool useUnicodeSymbols, LatexLosses losses, bool colors = true)
    {
        string text = run.Text;
        MathRunProperties properties = run.Properties;
        if (properties.Literal == true)
        {
            losses.Add("literal flag", "the literal flag of a run was dropped");
        }

        if (properties.Break is not null)
        {
            losses.Add("manual break", "a manual line break was dropped");
        }

        if (text.Length == 0)
        {
            return;
        }

        ColorSpec? fill = colors ? LatexRunMapper.FillOf(run) : null;
        bool colored = fill is { Kind: ColorKind.Srgb };
        if (colored)
        {
            output.Command("textcolor");
            Rgb24 rgb = fill!.Srgb;
            output.Append(string.Create(CultureInfo.InvariantCulture, $"[HTML]{{{rgb.R:X2}{rgb.G:X2}{rgb.B:X2}}}{{"));
        }

        if (properties.EffectiveNormalText)
        {
            WriteNormalText(text, properties, output, losses);
        }
        else
        {
            WriteMathText(text, properties, output, useUnicodeSymbols, losses);
        }

        if (colored)
        {
            output.Append('}');
        }
    }

    /// <summary>Tells whether the run writes exactly one LaTeX atom, so that it needs no braces as a script base.</summary>
    public static bool IsAtom(MathRun run)
    {
        string text = run.Text;
        if (text.Length == 0)
        {
            return false;
        }

        MathRunProperties properties = run.Properties;
        bool single = Rune.DecodeFromUtf16(text, out Rune rune, out int length) == System.Buffers.OperationStatus.Done && length == text.Length;
        if (properties.EffectiveNormalText)
        {
            return true;
        }

        if (properties.Style is not null || properties.Script is not null)
        {
            if (FontCommand(properties.Script, properties.Style) is not null)
            {
                return true;
            }
        }

        if (!single)
        {
            return false;
        }

        // A large operator written as its character stays one; an alphanumeric character becomes one font command.
        return rune.Value is not ('\'' or '^' or '~');
    }

    /// <summary>The font command of a script and style, or <see langword="null"/> when LaTeX writes the letters plainly or has none.</summary>
    internal static string? FontCommand(MathScript? script, MathStyle? style)
    {
        MathScript alphabet = script ?? MathScript.Roman;
        if (alphabet == MathScript.Roman)
        {
            return style switch
            {
                MathStyle.Plain => "mathrm",
                MathStyle.Bold => "mathbf",
                MathStyle.Italic => "mathit",
                MathStyle.BoldItalic => "boldsymbol",
                _ => null,
            };
        }

        if (style is not (null or MathStyle.Plain))
        {
            return null;
        }

        return alphabet switch
        {
            MathScript.Script => "mathcal",
            MathScript.Fraktur => "mathfrak",
            MathScript.DoubleStruck => "mathbb",
            MathScript.SansSerif => "mathsf",
            MathScript.Monospace => "mathtt",
            _ => null,
        };
    }

    /// <summary>Writes one character of math mode that is not part of a font decomposition.</summary>
    public static void WriteCharacter(int codePoint, LatexOutput output, bool useUnicodeSymbols, LatexLosses losses)
    {
        switch (codePoint)
        {
            case ' ':
                output.Command(" ");
                return;
            case 0x00A0:
                output.Append('~');
                return;
            case 0x2009:
                output.Command(",");
                return;
            case 0x205F:
                output.Command(":");
                return;
            case 0x2004:
                output.Command(";");
                return;
            case 0x2003:
                output.Command("quad");
                return;
            case '{' or '}' or '$' or '#' or '%' or '&' or '_':
                char escaped = (char)codePoint;
                output.Command(new ReadOnlySpan<char>(in escaped));
                return;
            case '\\':
                output.Command("backslash");
                return;
            case '\'':
                losses.Add("apostrophe", "an apostrophe was written as the prime symbol");
                output.Command("prime");
                return;
            case '^' or '~':
                losses.Add("character without a math command", "a circumflex or tilde was written as normal text");
                output.Command("text");
                output.Append('{');
                output.Command(codePoint == '^' ? "textasciicircum" : "textasciitilde");
                output.Append("{}}");
                return;
            default:
                break;
        }

        Rune rune = Rune.IsValid(codePoint) ? new Rune(codePoint) : Rune.ReplacementChar;
        if (Rune.IsWhiteSpace(rune) || Rune.IsControl(rune))
        {
            // A line break or an unusual space would be read as nothing.
            if (codePoint is < 0x80 or 0x2028 or 0x2029 or 0x85)
            {
                losses.Add("white space character", "a control or white space character was written as a space");
                output.Command(" ");
                return;
            }
        }

        if (!useUnicodeSymbols && codePoint >= 0x80 && TryGetCommand(codePoint, out string? command))
        {
            output.Command(command);
            return;
        }

        Span<char> buffer = stackalloc char[2];
        int written = rune.EncodeToUtf16(buffer);
        output.Append(buffer[..written]);
    }

    /// <summary>The symbol command that the reader turns back into the character as a run; none for large operators.</summary>
    internal static bool TryGetCommand(int codePoint, out string command)
    {
        if (LatexSymbols.TryGetCommand(codePoint, out ReadOnlySpan<char> name)
            && LatexSymbols.TryGetSymbol(name, out LatexSymbol symbol)
            && symbol.CodePoint == codePoint
            && symbol.Kind != LatexSymbolKind.LargeOperator
            && !LatexCommands.TryGet(name, out _))
        {
            command = name.ToString();
            return true;
        }

        command = string.Empty;
        return false;
    }

    private static void WriteMathText(string text, MathRunProperties properties, LatexOutput output, bool unicode, LatexLosses losses)
    {
        MathStyle? style = properties.Style;
        MathScript? script = properties.Script;
        if (style is not null || script is not null)
        {
            string? font = FontCommand(script, style);
            if (font is not null)
            {
                output.Command(font);
                output.Append('{');
                foreach (Rune rune in text.EnumerateRunes())
                {
                    WriteCharacter(rune.Value, output, unicode, losses);
                }

                output.Append('}');
                return;
            }

            if ((script ?? MathScript.Roman) != MathScript.Roman || style is not null)
            {
                // No command for the combination: the letters are written as mathematical alphanumeric characters.
                losses.Add("style switch", "a combination of script and style without a LaTeX command was written as Unicode letters");
                foreach (Rune rune in UnicodeMathCharacters.MapStyledLetters(text, script, style).EnumerateRunes())
                {
                    WriteCharacter(rune.Value, output, unicode, losses);
                }

                return;
            }
        }

        string? open = null;
        foreach (Rune rune in text.EnumerateRunes())
        {
            int codePoint = rune.Value;
            string? font = null;
            if (TryDecompose(codePoint, out int baseCodePoint, out string? decomposed) && (decomposed is null || decomposed.Length > 0))
            {
                codePoint = baseCodePoint;
                font = decomposed;
            }

            if (!string.Equals(font, open, StringComparison.Ordinal))
            {
                if (open is not null)
                {
                    output.Append('}');
                }

                if (font is not null)
                {
                    output.Command(font);
                    output.Append('{');
                }

                open = font;
            }

            WriteCharacter(codePoint, output, unicode, losses);
        }

        if (open is not null)
        {
            output.Append('}');
        }
    }

    // A mathematical alphanumeric character or Letterlike exception as its base and font command (null: written plainly, the default
    // math italic; empty: no command, the character stays).
    private static bool TryDecompose(int codePoint, out int baseCodePoint, out string? font)
    {
        baseCodePoint = 0;
        font = null;
        if (codePoint is >= FirstAlphanumeric and <= LastAlphanumeric)
        {
            int offset = codePoint - FirstAlphanumeric;
            if (offset < 13 * 52)
            {
                int letter = offset % 52;
                baseCodePoint = letter < 26 ? 'A' + letter : 'a' + letter - 26;
                font = s_latinFonts[offset / 52];
                return true;
            }

            if (codePoint >= 0x1D6A8 && codePoint < 0x1D6A8 + (5 * 58))
            {
                int greek = codePoint - 0x1D6A8;
                baseCodePoint = GreekBases[greek % 58];
                font = s_greekFonts[greek / 58];
                return true;
            }

            if (codePoint >= 0x1D7CE)
            {
                int digit = codePoint - 0x1D7CE;
                baseCodePoint = '0' + (digit % 10);
                font = s_digitFonts[digit / 10];
                return true;
            }

            return false;
        }

        if (codePoint is < 0x2100 or > 0x214F || TryGetCommand(codePoint, out _))
        {
            return false;
        }

        (int Base, string? Font) letterlike = codePoint switch
        {
            0x210E => ('h', null),
            0x212C => ('B', "mathcal"),
            0x2130 => ('E', "mathcal"),
            0x2131 => ('F', "mathcal"),
            0x210B => ('H', "mathcal"),
            0x2110 => ('I', "mathcal"),
            0x2112 => ('L', "mathcal"),
            0x2133 => ('M', "mathcal"),
            0x211B => ('R', "mathcal"),
            0x212F => ('e', "mathcal"),
            0x210A => ('g', "mathcal"),
            0x2134 => ('o', "mathcal"),
            0x212D => ('C', "mathfrak"),
            0x210C => ('H', "mathfrak"),
            0x2111 => ('I', "mathfrak"),
            0x211C => ('R', "mathfrak"),
            0x2128 => ('Z', "mathfrak"),
            0x2102 => ('C', "mathbb"),
            0x210D => ('H', "mathbb"),
            0x2115 => ('N', "mathbb"),
            0x2119 => ('P', "mathbb"),
            0x211A => ('Q', "mathbb"),
            0x211D => ('R', "mathbb"),
            0x2124 => ('Z', "mathbb"),
            _ => (0, null),
        };
        baseCodePoint = letterlike.Base;
        font = letterlike.Font;
        return letterlike.Base != 0;
    }

    // \text, \textbf, \textit: the reader collapses white space, so a second space in a row stands in its own group.
    private static void WriteNormalText(string text, MathRunProperties properties, LatexOutput output, LatexLosses losses)
    {
        if (properties.Script is not null)
        {
            losses.Add("style switch", "the script of a normal-text run was dropped");
        }

        MathStyle? style = properties.Style;
        output.Command(style switch
        {
            MathStyle.Bold or MathStyle.BoldItalic => "textbf",
            MathStyle.Italic => "textit",
            _ => "text",
        });
        output.Append('{');
        if (style == MathStyle.BoldItalic)
        {
            output.Command("textit");
            output.Append('{');
        }

        Span<char> buffer = stackalloc char[2];
        bool space = false;
        foreach (Rune rune in text.EnumerateRunes())
        {
            bool isSpace = false;
            switch (rune.Value)
            {
                case ' ':
                    output.Append(space ? "{ }" : " ");
                    isSpace = !space;
                    break;
                case '\\':
                    output.Command("textbackslash");
                    output.Append("{}");
                    break;
                case '^':
                    output.Command("textasciicircum");
                    output.Append("{}");
                    break;
                case '~':
                    output.Command("textasciitilde");
                    output.Append("{}");
                    break;
                case '{' or '}' or '$' or '&' or '#' or '_' or '%':
                    char escaped = (char)rune.Value;
                    output.Command(new ReadOnlySpan<char>(in escaped));
                    break;
                case 0x00A0:
                    output.Append('~');
                    break;
                case 0x2009:
                    output.Command(",");
                    break;
                default:
                    if (Rune.IsControl(rune) || rune.Value is 0x2028 or 0x2029)
                    {
                        losses.Add("white space character", "a control or line break character of normal text was written as a space");
                        output.Append(space ? "{ }" : " ");
                        isSpace = !space;
                    }
                    else
                    {
                        int written = rune.EncodeToUtf16(buffer);
                        output.Append(buffer[..written]);
                    }

                    break;
            }

            space = isSpace;
        }

        output.Append(style == MathStyle.BoldItalic ? "}}" : "}");
    }
}

/// <summary>What LaTeX could not say, gathered by feature with a count.</summary>
internal sealed class LatexLosses
{
    private readonly List<(string Feature, string Action, int Count)> _items = [];

    public IReadOnlyList<(string Feature, string Action, int Count)> Items => _items;

    public void Add(string feature, string action)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Feature, feature, StringComparison.Ordinal) && string.Equals(_items[i].Action, action, StringComparison.Ordinal))
            {
                _items[i] = (feature, action, _items[i].Count + 1);
                return;
            }
        }

        _items.Add((feature, action, 1));
    }
}
