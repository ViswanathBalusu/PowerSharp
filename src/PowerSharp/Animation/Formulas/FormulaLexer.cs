// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Animation.Formulas;

/// <summary>The kind of a token of the formula language.</summary>
internal enum FormulaTokenKind
{
    /// <summary>The end of the text.</summary>
    End,

    /// <summary>A number; <see cref="FormulaToken.Value"/> has its value.</summary>
    Number,

    /// <summary>A name: a letter or underscore followed by letters, digits and underscores.</summary>
    Identifier,

    /// <summary><c>$</c>.</summary>
    Dollar,

    /// <summary><c>#</c>.</summary>
    Hash,

    /// <summary><c>+</c>.</summary>
    Plus,

    /// <summary><c>-</c>.</summary>
    Minus,

    /// <summary><c>*</c>.</summary>
    Star,

    /// <summary><c>/</c>.</summary>
    Slash,

    /// <summary><c>%</c>.</summary>
    Percent,

    /// <summary><c>^</c>.</summary>
    Caret,

    /// <summary><c>(</c>.</summary>
    OpenParenthesis,

    /// <summary><c>)</c>.</summary>
    CloseParenthesis,

    /// <summary><c>,</c>.</summary>
    Comma,

    /// <summary>Text that is no token; <see cref="FormulaToken.Problem"/> says why.</summary>
    Invalid,
}

/// <summary>A token of the formula language with its place in the text.</summary>
/// <param name="Kind">What the token is.</param>
/// <param name="Start">The zero-based offset of its first character.</param>
/// <param name="Length">The number of characters.</param>
/// <param name="Value">The value of a <see cref="FormulaTokenKind.Number"/>, otherwise 0.</param>
/// <param name="Problem">What is wrong with an <see cref="FormulaTokenKind.Invalid"/> token, otherwise <see langword="null"/>.</param>
internal readonly record struct FormulaToken(FormulaTokenKind Kind, int Start, int Length, double Value, string? Problem);

/// <summary>
/// The lexer of the formula grammar of spec 20 section 6.6. White space (space, tab, carriage return, line feed) may separate any two
/// tokens. A number is <c>1*DIGIT [ "." *DIGIT ] [ ( "e" / "E" ) [ "+" / "-" ] 1*DIGIT ]</c> or <c>"." 1*DIGIT</c>, and an exponent
/// is only part of the number when digits follow it, so that <c>2e</c> is the number 2 and the variable <c>e</c>. The lexer reads each
/// character once and never backtracks over more than the characters of one token.
/// </summary>
internal struct FormulaLexer
{
    private readonly string _text;
    private int _position;

    /// <summary>Initializes a lexer at the start of <paramref name="text"/>.</summary>
    /// <param name="text">The formula text.</param>
    internal FormulaLexer(string text)
    {
        _text = text;
        _position = 0;
    }

    /// <summary>Reads the next token.</summary>
    /// <returns>The token; an <see cref="FormulaTokenKind.End"/> token at the end of the text, again on every call.</returns>
    internal FormulaToken Next()
    {
        while (_position < _text.Length && _text[_position] is ' ' or '\t' or '\r' or '\n')
        {
            _position++;
        }

        if (_position >= _text.Length)
        {
            return new FormulaToken(FormulaTokenKind.End, _text.Length, 0, 0, null);
        }

        int start = _position;
        char c = _text[start];
        FormulaTokenKind single = c switch
        {
            '$' => FormulaTokenKind.Dollar,
            '#' => FormulaTokenKind.Hash,
            '+' => FormulaTokenKind.Plus,
            '-' => FormulaTokenKind.Minus,
            '*' => FormulaTokenKind.Star,
            '/' => FormulaTokenKind.Slash,
            '%' => FormulaTokenKind.Percent,
            '^' => FormulaTokenKind.Caret,
            '(' => FormulaTokenKind.OpenParenthesis,
            ')' => FormulaTokenKind.CloseParenthesis,
            ',' => FormulaTokenKind.Comma,
            _ => FormulaTokenKind.Invalid,
        };

        if (single != FormulaTokenKind.Invalid)
        {
            _position++;
            return new FormulaToken(single, start, 1, 0, null);
        }

        if (IsDigit(c) || (c == '.' && start + 1 < _text.Length && IsDigit(_text[start + 1])))
        {
            return ReadNumber(start);
        }

        if (IsIdentifierStart(c))
        {
            int end = start + 1;
            while (end < _text.Length && (IsIdentifierStart(_text[end]) || IsDigit(_text[end])))
            {
                end++;
            }

            _position = end;
            return new FormulaToken(FormulaTokenKind.Identifier, start, end - start, 0, null);
        }

        _position++;
        return new FormulaToken(FormulaTokenKind.Invalid, start, 1, 0, "Unexpected character " + Describe(c) + ".");
    }

    private static bool IsDigit(char c)
    {
        return c is >= '0' and <= '9';
    }

    private static bool IsIdentifierStart(char c)
    {
        return c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_';
    }

    // A character for a message: printable ASCII as itself, anything else as its code point.
    private static string Describe(char c)
    {
        return c is >= ' ' and <= '~'
            ? "'" + c + "'"
            : string.Create(CultureInfo.InvariantCulture, $"U+{(int)c:X4}");
    }

    private FormulaToken ReadNumber(int start)
    {
        int i = start;
        while (i < _text.Length && IsDigit(_text[i]))
        {
            i++;
        }

        if (i < _text.Length && _text[i] == '.')
        {
            i++;
            while (i < _text.Length && IsDigit(_text[i]))
            {
                i++;
            }
        }

        if (i < _text.Length && _text[i] is 'e' or 'E')
        {
            int j = i + 1;
            if (j < _text.Length && _text[j] is '+' or '-')
            {
                j++;
            }

            if (j < _text.Length && IsDigit(_text[j]))
            {
                while (j < _text.Length && IsDigit(_text[j]))
                {
                    j++;
                }

                i = j;
            }
        }

        _position = i;
        ValueParseResult<double> parsed = OoxmlValues.ParseDouble(_text.AsSpan(start, i - start));
        if (!parsed.HasValue || !double.IsFinite(parsed.Value))
        {
            return new FormulaToken(FormulaTokenKind.Invalid, start, i - start, 0, "The number is too long or outside the range of a double.");
        }

        return new FormulaToken(FormulaTokenKind.Number, start, i - start, parsed.Value, null);
    }
}
