// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.Equations;

/// <summary>One MathML token element of a run: its element name, its text and at most one attribute.</summary>
/// <param name="Element">The element name: <c>mn</c>, <c>mi</c>, <c>mo</c>, <c>mtext</c> or <c>mspace</c>.</param>
/// <param name="Text">The text content; empty for <c>mspace</c>.</param>
/// <param name="AttributeName">The name of the attribute, or <see langword="null"/> for none.</param>
/// <param name="AttributeValue">The value of the attribute; <see langword="null"/> exactly when there is no attribute.</param>
internal readonly record struct MathMLToken(string Element, string Text, string? AttributeName = null, string? AttributeValue = null);

/// <summary>
/// Splits the text of a math run into MathML Core token elements (chapter 19 section 6.5.2, FR-MTH-140, T19.09.02).
/// </summary>
/// <remarks>
/// <para>
/// The rules, in the order the tokenizer applies them to each character of a run that is not normal text:
/// </para>
/// <list type="number">
/// <item><description>A maximal sequence of decimal digits (Unicode category Nd, so also the mathematical digits), with a single
/// full stop between two digits as the decimal point, is one <c>mn</c>.</description></item>
/// <item><description>A letter is one <c>mi</c>, with the combining marks and invisible format characters that follow it. The
/// letters of a maximal letter sequence are one <c>mi</c> instead when the run is upright (<c>m:sty</c> is <c>p</c>), when the
/// run is inside the name of a function (<c>m:fName</c>), or when the sequence is the name of a standard function and the run is
/// not literal (<c>m:lit</c>).</description></item>
/// <item><description>A space character is one <c>mspace</c> with its width in em.</description></item>
/// <item><description>A character whose Unicode math class is B, R, L, O, C, F, P, V or U is one <c>mo</c>, and so is the
/// hyphen-minus (class N, but the minus sign of a typed formula); every other character (the classes N, A, D, G, S, X and the
/// unlisted) is one <c>mi</c>.</description></item>
/// </list>
/// <para>
/// A run of normal text (<c>m:nor</c>) is one <c>mtext</c> with its text unchanged, except that a run of spaces only is one
/// <c>mspace</c> per space, because MathML collapses the white space of a token. The letters and digits of a token are written as
/// mathematical alphanumeric characters from the alphabet and the style of the run (<c>m:scr</c>, <c>m:sty</c>), because MathML Core
/// has no <c>mathvariant</c> but <c>normal</c>. A single letter that MathML Core would set in math italic by itself (<c>mi</c> of one
/// Latin or Greek letter) but that the run sets upright gets <c>mathvariant="normal"</c>: a letter of an upright run, and an
/// upper-case Greek letter of a run without a style (the TeX convention of section 6.6.3).
/// </para>
/// </remarks>
internal static class MathMLTokens
{
    /// <summary>The name of the attribute that keeps a single letter upright.</summary>
    internal const string VariantAttribute = "mathvariant";

    /// <summary>The value of <c>mathvariant</c> that keeps a single letter upright.</summary>
    internal const string UprightVariant = "normal";

    /// <summary>The name of the attribute that gives the width of an <c>mspace</c>.</summary>
    internal const string WidthAttribute = "width";

    private const string DefaultSpaceWidth = "0.25em";

    /// <summary>Splits the text of a run into tokens.</summary>
    /// <param name="run">The run.</param>
    /// <param name="tokens">Receives the tokens in document order; cleared first. Empty when the run holds no text.</param>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> or <paramref name="tokens"/> is <see langword="null"/>.</exception>
    internal static void Tokenize(MathRun run, List<MathMLToken> tokens)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(tokens);
        tokens.Clear();
        string text = MathMLWriter.Clean(run.Text);
        if (text.Length == 0)
        {
            return;
        }

        MathRunProperties properties = run.DeclaredProperties;
        if (properties.EffectiveNormalText)
        {
            TokenizeNormalText(text, tokens);
            return;
        }

        MathStyle? style = properties.Style;
        MathScript? script = properties.Script;
        bool upright = style == MathStyle.Plain;
        bool grouped = upright || IsFunctionName(run);
        bool literal = properties.EffectiveLiteral;

        int i = 0;
        while (i < text.Length)
        {
            Rune.DecodeFromUtf16(text.AsSpan(i), out Rune rune, out int length);
            if (Rune.IsDigit(rune))
            {
                int end = ScanNumber(text, i + length);
                tokens.Add(new MathMLToken("mn", text.Substring(i, end - i)));
                i = end;
            }
            else if (Rune.IsLetter(rune))
            {
                int end = ScanLetters(text, i + length);
                string sequence = text.Substring(i, end - i);
                if (grouped || (!literal && UnicodeMathCharacters.IsFunctionName(sequence)))
                {
                    tokens.Add(new MathMLToken("mi", sequence));
                    i = end;
                }
                else
                {
                    tokens.Add(new MathMLToken("mi", text.Substring(i, length)));
                    i += length;
                }
            }
            else if (Rune.IsWhiteSpace(rune))
            {
                tokens.Add(Space(rune.Value));
                i += length;
            }
            else if (tokens.Count > 0 && Attaches(rune) && CanTakeSuffix(tokens[^1]))
            {
                MathMLToken last = tokens[^1];
                tokens[^1] = last with { Text = last.Text + rune.ToString() };
                i += length;
            }
            else
            {
                tokens.Add(new MathMLToken(IsOperator(rune.Value) ? "mo" : "mi", text.Substring(i, length)));
                i += length;
            }
        }

        StyleTokens(tokens, script, style);
    }

    /// <summary>Gets the width of a space character in em, as the <c>width</c> of an <c>mspace</c>.</summary>
    /// <param name="codePoint">The code point of a space character.</param>
    /// <returns>The width, such as <c>0.25em</c>; one mu of 1/18 em is written with four decimal places.</returns>
    internal static string GetSpaceWidth(int codePoint)
    {
        return codePoint switch
        {
            0x2009 or 0x2006 or 0x202F => "0.1667em",
            0x205F => "0.2222em",
            0x2004 => "0.2778em",
            0x2003 or 0x2001 or 0x3000 => "1em",
            0x2002 or 0x2000 or 0x2007 or 0x1680 => "0.5em",
            0x200A => "0.0556em",
            _ => DefaultSpaceWidth,
        };
    }

    /// <summary>
    /// Gets whether a character is classed as an operator (<c>mo</c>): its math class is B, R, L, O, C, F, P, V or U, or it is the
    /// hyphen-minus, which Unicode classes as N (a hyphen) but which a formula uses as the minus sign.
    /// </summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns><see langword="true"/> for an operator character.</returns>
    internal static bool IsOperator(int codePoint)
    {
        return codePoint == '-' || MathClass.Get(codePoint) is UnicodeMathClass.Binary or UnicodeMathClass.Relation or UnicodeMathClass.Large
            or UnicodeMathClass.Opening or UnicodeMathClass.Closing or UnicodeMathClass.Fence or UnicodeMathClass.Punctuation
            or UnicodeMathClass.Vary or UnicodeMathClass.Unary;
    }

    /// <summary>Gets whether MathML Core sets an <c>mi</c> of this single character in math italic by itself (<c>text-transform: math-auto</c>).</summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns><see langword="true"/> for the Latin and Greek letters, the dotless i and j, and the italic Greek symbols.</returns>
    internal static bool IsAutoItalic(int codePoint)
    {
        return codePoint switch
        {
            >= 'A' and <= 'Z' or >= 'a' and <= 'z' => true,
            >= 0x391 and <= 0x3A1 or >= 0x3A3 and <= 0x3A9 or >= 0x3B1 and <= 0x3C9 => true,
            0x131 or 0x237 or 0x3F4 or 0x2207 or 0x2202 or 0x3F5 or 0x3D1 or 0x3F0 or 0x3D5 or 0x3F1 or 0x3D6 => true,
            _ => false,
        };
    }

    private static void TokenizeNormalText(string text, List<MathMLToken> tokens)
    {
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (!Rune.IsWhiteSpace(rune))
            {
                tokens.Add(new MathMLToken("mtext", text));
                return;
            }
        }

        foreach (Rune rune in text.EnumerateRunes())
        {
            tokens.Add(Space(rune.Value));
        }
    }

    private static MathMLToken Space(int codePoint)
    {
        return new MathMLToken("mspace", string.Empty, WidthAttribute, GetSpaceWidth(codePoint));
    }

    // The name argument of a function: its letters are one identifier, set upright by MathML Core because it has several letters.
    private static bool IsFunctionName(MathRun run)
    {
        return run.Parent is MathArgument argument && argument.Parent is MathFunction function && ReferenceEquals(function.Name, argument);
    }

    // After a digit: digits, and a full stop that a digit follows. Returns the index after the number.
    private static int ScanNumber(string text, int index)
    {
        int i = index;
        while (i < text.Length)
        {
            Rune.DecodeFromUtf16(text.AsSpan(i), out Rune rune, out int length);
            if (Rune.IsDigit(rune))
            {
                i += length;
            }
            else if (rune.Value == '.' && DigitAt(text, i + 1))
            {
                i += 1;
            }
            else
            {
                break;
            }
        }

        return i;
    }

    private static bool DigitAt(string text, int index)
    {
        if (index >= text.Length)
        {
            return false;
        }

        Rune.DecodeFromUtf16(text.AsSpan(index), out Rune rune, out _);
        return Rune.IsDigit(rune);
    }

    // After a letter: more letters, each with the marks that follow it. Returns the index after the sequence.
    private static int ScanLetters(string text, int index)
    {
        int i = index;
        while (i < text.Length)
        {
            Rune.DecodeFromUtf16(text.AsSpan(i), out Rune rune, out int length);
            if (!Rune.IsLetter(rune) && !Attaches(rune))
            {
                break;
            }

            i += length;
        }

        return i;
    }

    // A combining mark, or an invisible format character that is not an operator, belongs to the character before it. The format
    // characters that are operators (function application and the other invisible operators, U+2061 to U+2064) stand alone.
    private static bool Attaches(Rune rune)
    {
        if (UnicodeMathCharacters.IsMark(rune))
        {
            return true;
        }

        return Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format && !IsOperator(rune.Value);
    }

    private static bool CanTakeSuffix(MathMLToken token)
    {
        return token.Element is "mi" or "mn" or "mo";
    }

    // Writes letters and digits as mathematical alphanumeric characters, and keeps a lone upright letter upright.
    private static void StyleTokens(List<MathMLToken> tokens, MathScript? script, MathStyle? style)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            MathMLToken token = tokens[i];
            if (token.Element is not ("mi" or "mn"))
            {
                continue;
            }

            string mapped = UnicodeMathCharacters.MapStyledLetters(token.Text, script, style);
            bool keepUpright = token.Element == "mi" && string.Equals(mapped, token.Text, StringComparison.Ordinal) && NeedsUpright(token.Text, style);
            tokens[i] = keepUpright
                ? new MathMLToken("mi", mapped, VariantAttribute, UprightVariant)
                : token with { Text = mapped };
        }
    }

    private static bool NeedsUpright(string text, MathStyle? style)
    {
        Rune.DecodeFromUtf16(text, out Rune rune, out int length);
        if (length != text.Length || !IsAutoItalic(rune.Value))
        {
            return false;
        }

        return style == MathStyle.Plain || (style is null && IsUpperCaseGreek(rune.Value));
    }

    private static bool IsUpperCaseGreek(int codePoint)
    {
        return codePoint is >= 0x391 and <= 0x3A9 or 0x3F4;
    }
}
