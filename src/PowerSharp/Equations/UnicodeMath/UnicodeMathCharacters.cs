// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace PowerSharp.Equations;

/// <summary>
/// The characters of UnicodeMath (Unicode Technical Note #28, version 3.3) that the linear writer needs: its operators, the
/// classification of characters as operand characters, the escaping of literal operators and the mapping of styled letters to the
/// mathematical alphanumeric symbols (spec 19 section 6.5.3, FR-MTH-160).
/// </summary>
internal static class UnicodeMathCharacters
{
    /// <summary>The stacked fraction operator, SOLIDUS (UTN #28 section 2.1).</summary>
    internal const char Fraction = '/';

    /// <summary>The stack operator (a fraction without a bar), BROKEN BAR (UTN #28 section 2.1).</summary>
    internal const char Stack = '\u00A6';

    /// <summary>The skewed fraction operator, FRACTION SLASH.</summary>
    internal const char SkewedFraction = '\u2044';

    /// <summary>The linear fraction operator, DIVISION SLASH.</summary>
    internal const char LinearFraction = '\u2215';

    /// <summary>The n-ary operand operator, MEDIUM SHADE (<c>\naryand</c>).</summary>
    internal const char NaryOperand = '\u2592';

    /// <summary>The function application character, FUNCTION APPLICATION (U+2061).</summary>
    internal const char FunctionApply = '\u2061';

    /// <summary>The separator of a delimiter, BOX DRAWINGS LIGHT VERTICAL (<c>\vbar</c>).</summary>
    internal const char Separator = '\u2502';

    /// <summary>The operator that makes the following character a separator, BOX DRAWINGS DOUBLE VERTICAL (<c>\middle</c>).</summary>
    internal const char MiddleSeparator = '\u2551';

    /// <summary>The open delimiter operator, BOX DRAWINGS LIGHT VERTICAL AND RIGHT (<c>\open</c>).</summary>
    internal const char Open = '\u251C';

    /// <summary>The close delimiter operator, BOX DRAWINGS LIGHT VERTICAL AND LEFT (<c>\close</c>).</summary>
    internal const char Close = '\u2524';

    /// <summary>The operator that places the next operand below the base, BOX DRAWINGS LIGHT DOWN AND HORIZONTAL (<c>\below</c>).</summary>
    internal const char Below = '\u252C';

    /// <summary>The operator that places the next operand above the base, BOX DRAWINGS LIGHT UP AND HORIZONTAL (<c>\above</c>).</summary>
    internal const char Above = '\u2534';

    /// <summary>The matrix character, BLACK SQUARE (<c>\matrix</c>).</summary>
    internal const char Matrix = '\u25A0';

    /// <summary>The equation array character, FULL BLOCK (<c>\eqarray</c>).</summary>
    internal const char EquationArray = '\u2588';

    /// <summary>The abstract box operator, WHITE SQUARE (<c>\box</c>).</summary>
    internal const char Box = '\u25A1';

    /// <summary>The rectangle (border box) operator, WHITE RECTANGLE (<c>\rect</c>).</summary>
    internal const char Rectangle = '\u25AD';

    /// <summary>The overbar operator, MACRON (<c>\overbar</c>).</summary>
    internal const char Overbar = '\u00AF';

    /// <summary>The underbar operator, LOWER ONE EIGHTH BLOCK (<c>\underbar</c>).</summary>
    internal const char Underbar = '\u2581';

    /// <summary>The phantom operator, WHITE CONCAVE-SIDED DIAMOND (<c>\phantom</c>).</summary>
    internal const char Phantom = '\u27E1';

    /// <summary>The horizontal phantom operator, LEFT RIGHT WHITE ARROW (<c>\hphantom</c>).</summary>
    internal const char HorizontalPhantom = '\u2B04';

    /// <summary>The vertical phantom operator, UP DOWN WHITE ARROW (<c>\vphantom</c>).</summary>
    internal const char VerticalPhantom = '\u21F3';

    /// <summary>The smash operator, UP DOWN BLACK ARROW (<c>\smash</c>).</summary>
    internal const char Smash = '\u2B0D';

    /// <summary>The ascent smash operator, UPWARDS BLACK ARROW (<c>\asmash</c>).</summary>
    internal const char AscentSmash = '\u2B06';

    /// <summary>The descent smash operator, DOWNWARDS BLACK ARROW (<c>\dsmash</c>).</summary>
    internal const char DescentSmash = '\u2B07';

    /// <summary>The horizontal smash operator, LEFT RIGHT BLACK ARROW (<c>\hsmash</c>).</summary>
    internal const char HorizontalSmash = '\u2B0C';

    /// <summary>The square root operator.</summary>
    internal const char SquareRoot = '\u221A';

    /// <summary>The cube root operator.</summary>
    internal const char CubeRoot = '\u221B';

    /// <summary>The fourth root operator.</summary>
    internal const char FourthRoot = '\u221C';

    /// <summary>The left white lenticular bracket, which opens an invisible grouping (UTN #28 section 3.18).</summary>
    internal const char GroupOpen = '\u3016';

    /// <summary>The right white lenticular bracket, which closes an invisible grouping.</summary>
    internal const char GroupClose = '\u3017';

    // The operators that start an operand of a larger construct: radicals, boxes, bars, matrices, phantoms, horizontal brackets,
    // the quotation mark of ordinary text and the invisible grouping. The characters of the bracket class and of the n-ary class are
    // found through MathClass.
    private const string OperandStartOperators =
        "\u221A\u221B\u221C\u25A1\u25AD\u00AF\u2581\u25A0\u2588\u27E1\u2B04\u21F3\u2B0D\u2B06\u2B07\u2B0C\u23DC\u23DD\u23DE\u23DF\u23E0\u23E1\u23B4\u23B5\"\u3016";

    // The characters that have a role in UnicodeMath and therefore need the literal operator when they are text of a run. The
    // brackets and the n-ary characters of other blocks are recognised by their math class.
    private const string EscapedAscii = "\\/_^()[]{}|&@#\"";

    private const string EscapedOperators =
        "\u00A6\u2044\u2215\u2592\u252C\u2534\u2502\u251C\u2524\u2551\u25A0\u2588\u221A\u221B\u221C\u25A1\u25AD\u00AF\u2581\u27E1\u2B04\u21F3\u2B0D\u2B06\u2B07\u2B0C\u2061\u3016\u3017"
        + "\u23DC\u23DD\u23DE\u23DF\u23E0\u23E1\u23B4\u23B5\u2045\u2046\u249E\u24B8\u249C\u24A8\u24E2\u24B1\u24C8\u24A9\u270E\u2601\u2132";

    private static readonly FrozenSet<string> s_functionNames = new[]
    {
        "arccos", "arccosh", "arccot", "arccoth", "arccsc", "arccsch", "arcsec", "arcsech", "arcsin", "arcsinh", "arctan",
        "arctanh", "arg", "cos", "cosh", "cot", "coth", "csc", "csch", "deg", "det", "dim", "exp", "gcd", "hom", "inf", "ker",
        "lg", "lim", "liminf", "limsup", "lim\u00A0inf", "lim\u00A0sup", "ln", "log", "max", "min", "Pr", "sec", "sech", "sin",
        "sinh", "sup", "tan", "tanh",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Gets whether the text is one operand made only of letters, decimal digits, combining marks and the infinity sign, or numbers
    /// with a decimal separator between digits: the simple operand of UTN #28 section 2.1.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> for a non-empty simple operand.</returns>
    internal static bool IsAtomText(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return false;
        }

        int index = 0;
        bool previousIsDigit = false;
        while (index < text.Length)
        {
            Rune.DecodeFromUtf16(text[index..], out Rune rune, out int length);
            if (rune.Value is '.' or ',')
            {
                int next = index + length;
                if (!previousIsDigit || next >= text.Length)
                {
                    return false;
                }

                Rune.DecodeFromUtf16(text[next..], out Rune following, out _);
                if (!Rune.IsDigit(following))
                {
                    return false;
                }

                previousIsDigit = false;
            }
            else if (Rune.IsLetterOrDigit(rune) || IsMark(rune) || rune.Value == 0x221E)
            {
                previousIsDigit = Rune.IsDigit(rune);
            }
            else
            {
                return false;
            }

            index += length;
        }

        return true;
    }

    /// <summary>Gets whether the text is one letter, digit or infinity sign with the combining marks that follow it.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when the text is a single base character with marks.</returns>
    internal static bool IsSingleCluster(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return false;
        }

        int index = 0;
        bool first = true;
        while (index < text.Length)
        {
            Rune.DecodeFromUtf16(text[index..], out Rune rune, out int length);
            if (first)
            {
                if (!(Rune.IsLetterOrDigit(rune) || rune.Value == 0x221E))
                {
                    return false;
                }

                first = false;
            }
            else if (!IsMark(rune))
            {
                return false;
            }

            index += length;
        }

        return true;
    }

    /// <summary>Gets whether the text is a number: decimal digits with an optional decimal separator between digits.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> for a number.</returns>
    internal static bool IsNumber(ReadOnlySpan<char> text)
    {
        if (!IsAtomText(text))
        {
            return false;
        }

        int index = 0;
        while (index < text.Length)
        {
            Rune.DecodeFromUtf16(text[index..], out Rune rune, out int length);
            if (!Rune.IsDigit(rune) && rune.Value is not ('.' or ','))
            {
                return false;
            }

            index += length;
        }

        return true;
    }

    /// <summary>Gets whether the text is the name of a standard function, which is a valid script base whatever its length.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> for a function name such as <c>sin</c> or <c>lim</c>.</returns>
    internal static bool IsFunctionName(string text)
    {
        return s_functionNames.Contains(text);
    }

    /// <summary>Gets whether the text is made only of primes (U+2032 to U+2034 and U+2057), which UnicodeMath writes after the base.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> for one or more primes.</returns>
    internal static bool IsPrimes(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return false;
        }

        foreach (char c in text)
        {
            if (c is not ('\u2032' or '\u2033' or '\u2034' or '\u2057'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets whether a character can end an operand that a following operand character would continue.</summary>
    /// <param name="rune">The last character of the text before.</param>
    /// <returns><see langword="true"/> for letters, digits, marks, closing brackets and the infinity sign.</returns>
    internal static bool ContinuesOperand(Rune rune)
    {
        if (Rune.IsLetterOrDigit(rune) || IsMark(rune))
        {
            return true;
        }

        int value = rune.Value;
        return value is 0x221E or 0x2032 or 0x2033 or 0x2034 or 0x2057 or 0x3017 or 0x2524 or '"'
            || MathClass.Get(value) == UnicodeMathClass.Closing;
    }

    /// <summary>Gets whether a character can begin an operand: a letter, a digit, an opening bracket or a prefix operator.</summary>
    /// <param name="rune">The first character of the text after.</param>
    /// <returns><see langword="true"/> when the character starts an operand.</returns>
    internal static bool StartsOperand(Rune rune)
    {
        if (Rune.IsLetterOrDigit(rune))
        {
            return true;
        }

        int value = rune.Value;
        if (value < 0x80)
        {
            return value is '(' or '[' or '{' or '"';
        }

        if (value <= 0xFFFF && OperandStartOperators.Contains((char)value, StringComparison.Ordinal))
        {
            return true;
        }

        UnicodeMathClass mathClass = MathClass.Get(value);
        return mathClass is UnicodeMathClass.Opening or UnicodeMathClass.Large or UnicodeMathClass.Unary;
    }

    /// <summary>Gets whether a character is an ASCII letter or digit.</summary>
    /// <param name="rune">The character.</param>
    /// <returns><see langword="true"/> for <c>A-Z</c>, <c>a-z</c> and <c>0-9</c>.</returns>
    internal static bool IsAsciiAlphanumeric(Rune rune)
    {
        return rune.IsAscii && char.IsAsciiLetterOrDigit((char)rune.Value);
    }

    /// <summary>Gets whether a character is a combining mark.</summary>
    /// <param name="rune">The character.</param>
    /// <returns><see langword="true"/> for non-spacing, spacing combining and enclosing marks.</returns>
    internal static bool IsMark(Rune rune)
    {
        UnicodeCategory category = Rune.GetUnicodeCategory(rune);
        return category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
    }

    /// <summary>Gets the first character of a non-empty text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The first character.</returns>
    internal static Rune FirstRune(string text)
    {
        Rune.DecodeFromUtf16(text, out Rune rune, out _);
        return rune;
    }

    /// <summary>Gets the last character of a non-empty text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The last character.</returns>
    internal static Rune LastRune(string text)
    {
        Rune.DecodeLastFromUtf16(text, out Rune rune, out _);
        return rune;
    }

    /// <summary>
    /// Appends the text of a math run: a character that has a role in UnicodeMath is preceded by the literal operator, the backslash
    /// (UTN #28 section 3.2).
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="text">The run text.</param>
    internal static void AppendLiteral(StringBuilder builder, string text)
    {
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (NeedsLiteralOperator(rune))
            {
                builder.Append('\\');
            }

            builder.Append(rune.ToString());
        }
    }

    /// <summary>
    /// Appends a character that is itself the operand of an operator, such as the stretchy character after the below operator: only an
    /// ASCII character that has a role in UnicodeMath is preceded by the literal operator.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="character">The character.</param>
    internal static void AppendOperandCharacter(StringBuilder builder, string character)
    {
        foreach (char c in character)
        {
            if (c < 0x80 && EscapedAscii.Contains(c, StringComparison.Ordinal))
            {
                builder.Append('\\');
            }

            builder.Append(c);
        }
    }

    /// <summary>
    /// Appends ordinary text inside a math zone, enclosed in ASCII double quotes: the quotation mark and the backslash are preceded by
    /// the backslash (UTN #28 section 3.15).
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="text">The text.</param>
    internal static void AppendQuoted(StringBuilder builder, string text)
    {
        builder.Append('"');
        foreach (char c in text)
        {
            if (c is '"' or '\\')
            {
                builder.Append('\\');
            }

            builder.Append(c);
        }

        builder.Append('"');
    }

    /// <summary>
    /// Maps the ASCII letters and digits of a run with a declared script or style to the mathematical alphanumeric symbols (spec 19
    /// section 6.6.3), using the Letterlike Symbols where the block has holes.
    /// </summary>
    /// <param name="text">The run text.</param>
    /// <param name="script">The declared alphabet, or <see langword="null"/>.</param>
    /// <param name="style">The declared weight and slant, or <see langword="null"/>.</param>
    /// <returns>The mapped text, or <paramref name="text"/> itself when nothing maps.</returns>
    internal static string MapStyledLetters(string text, MathScript? script, MathStyle? style)
    {
        MathScript alphabet = script ?? MathScript.Roman;
        if (alphabet == MathScript.Unknown || style == MathStyle.Unknown)
        {
            return text;
        }

        if (alphabet == MathScript.Roman && (style is null or MathStyle.Plain))
        {
            return text;
        }

        bool bold = style is MathStyle.Bold or MathStyle.BoldItalic;
        bool italic = style is MathStyle.Italic or MathStyle.BoldItalic;
        (int letters, int digits) = AlphabetBases(alphabet, bold, italic);
        if (letters < 0 && digits < 0)
        {
            return text;
        }

        StringBuilder? builder = null;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            int mapped = -1;
            if (letters >= 0 && c is >= 'A' and <= 'Z')
            {
                mapped = LetterlikeException(letters + (c - 'A'));
            }
            else if (letters >= 0 && c is >= 'a' and <= 'z')
            {
                mapped = LetterlikeException(letters + 26 + (c - 'a'));
            }
            else if (digits >= 0 && c is >= '0' and <= '9')
            {
                mapped = digits + (c - '0');
            }

            if (mapped >= 0)
            {
                builder ??= new StringBuilder(text, 0, i, text.Length + 8);
                builder.Append(char.ConvertFromUtf32(mapped));
            }
            else
            {
                builder?.Append(c);
            }
        }

        return builder is null ? text : builder.ToString();
    }

    private static (int Letters, int Digits) AlphabetBases(MathScript alphabet, bool bold, bool italic)
    {
        return alphabet switch
        {
            MathScript.Roman => bold ? (italic ? 0x1D468 : 0x1D400, 0x1D7CE) : (0x1D434, -1),
            MathScript.Script => (bold ? 0x1D4D0 : 0x1D49C, -1),
            MathScript.Fraktur => (bold ? 0x1D56C : 0x1D504, -1),
            MathScript.DoubleStruck => (0x1D538, 0x1D7D8),
            MathScript.SansSerif => bold
                ? (italic ? 0x1D63C : 0x1D5D4, 0x1D7EC)
                : (italic ? 0x1D608 : 0x1D5A0, 0x1D7E2),
            MathScript.Monospace => (0x1D670, 0x1D7F6),
            _ => (-1, -1),
        };
    }

    // The reserved code points of the Mathematical Alphanumeric Symbols block, whose letters live in the Letterlike Symbols block.
    private static int LetterlikeException(int codePoint)
    {
        return codePoint switch
        {
            0x1D455 => 0x210E,
            0x1D49D => 0x212C,
            0x1D4A0 => 0x2130,
            0x1D4A1 => 0x2131,
            0x1D4A3 => 0x210B,
            0x1D4A4 => 0x2110,
            0x1D4A7 => 0x2112,
            0x1D4A8 => 0x2133,
            0x1D4AD => 0x211B,
            0x1D4BA => 0x212F,
            0x1D4BC => 0x210A,
            0x1D4C4 => 0x2134,
            0x1D506 => 0x212D,
            0x1D50B => 0x210C,
            0x1D50C => 0x2111,
            0x1D515 => 0x211C,
            0x1D51D => 0x2128,
            0x1D53A => 0x2102,
            0x1D53F => 0x210D,
            0x1D545 => 0x2115,
            0x1D547 => 0x2119,
            0x1D548 => 0x211A,
            0x1D549 => 0x211D,
            0x1D551 => 0x2124,
            _ => codePoint,
        };
    }

    private static bool NeedsLiteralOperator(Rune rune)
    {
        int value = rune.Value;
        if (value < 0x80)
        {
            return EscapedAscii.Contains((char)value, StringComparison.Ordinal);
        }

        if (value <= 0xFFFF && EscapedOperators.Contains((char)value, StringComparison.Ordinal))
        {
            return true;
        }

        UnicodeMathClass mathClass = MathClass.Get(value);
        return mathClass is UnicodeMathClass.Opening or UnicodeMathClass.Closing or UnicodeMathClass.Large;
    }
}
