// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;

namespace PowerSharp.Graphics.Debug;

/// <summary>The kinds of token of the PSDL text format (docs/formats/psdl-text.md section 2).</summary>
internal enum PsdlTokenKind : byte
{
    /// <summary>A run of word characters: a keyword, a name, a number, a digest, a byte string or a hex color.</summary>
    Word,

    /// <summary>A string in double quotes, escapes already checked.</summary>
    String,

    /// <summary>One of <c>( ) [ ] { }</c> and <c>=</c>.</summary>
    Punct,

    /// <summary>The line break that ends a line (comments and white space before it are skipped).</summary>
    EndOfLine,

    /// <summary>The end of the text.</summary>
    EndOfText,
}

/// <summary>One token with its place in the text. Line and column are 1-based; the column counts UTF-16 code units and a tab counts as one.</summary>
internal readonly struct PsdlToken
{
    internal PsdlToken(PsdlTokenKind kind, int start, int length, int line, int column)
    {
        Kind = kind;
        Start = start;
        Length = length;
        Line = line;
        Column = column;
    }

    internal PsdlTokenKind Kind { get; }

    internal int Start { get; }

    internal int Length { get; }

    internal int Line { get; }

    internal int Column { get; }

    internal bool EndsStatement => Kind is PsdlTokenKind.EndOfLine or PsdlTokenKind.EndOfText;
}

/// <summary>
/// Splits the text of a display list into tokens, one at a time, with one token of look-ahead (docs/formats/psdl-text.md section 2). The
/// lexer skips white space (spaces and tabs) and <c>//</c> comments, tells a line break from white space, and checks the escapes of
/// strings, so a token that it returns is well formed; it reports a bad character, an unterminated string or a bad escape by its
/// position. It reads the text through indexes only and never past its end.
/// </summary>
internal sealed class PsdlLexer
{
    private readonly string _text;
    private int _position;
    private int _line = 1;
    private int _lineStart;
    private PsdlToken _peeked;
    private bool _hasPeeked;

    internal PsdlLexer(string text)
    {
        _text = text;
        if (text.Length > 0 && text[0] == '﻿')
        {
            // A byte order mark is not part of the text; the first token still has column 1.
            _position = 1;
            _lineStart = 1;
        }
    }

    /// <summary>Returns the next token and moves on.</summary>
    /// <returns>The token; <see cref="PsdlTokenKind.EndOfText"/> forever once the text is used up.</returns>
    internal PsdlToken Next()
    {
        if (_hasPeeked)
        {
            _hasPeeked = false;
            return _peeked;
        }

        return Scan();
    }

    /// <summary>Returns the next token without moving on.</summary>
    /// <returns>The token that <see cref="Next"/> returns next.</returns>
    internal PsdlToken Peek()
    {
        if (!_hasPeeked)
        {
            _peeked = Scan();
            _hasPeeked = true;
        }

        return _peeked;
    }

    /// <summary>Gets the characters of a token.</summary>
    /// <param name="token">A token of this lexer.</param>
    /// <returns>The characters of the token as they stand in the text (for a string, with the quotes and escapes).</returns>
    internal ReadOnlySpan<char> Span(PsdlToken token)
    {
        return _text.AsSpan(token.Start, token.Length);
    }

    /// <summary>Gets the value of a string token: the characters between the quotes with the escapes resolved.</summary>
    /// <param name="token">A string token of this lexer.</param>
    /// <returns>The string.</returns>
    internal string StringValue(PsdlToken token)
    {
        ReadOnlySpan<char> body = _text.AsSpan(token.Start + 1, token.Length - 2);
        if (body.IndexOf('\\') < 0)
        {
            return new string(body);
        }

        var result = new StringBuilder(body.Length);
        for (int i = 0; i < body.Length; i++)
        {
            char c = body[i];
            if (c != '\\')
            {
                result.Append(c);
                continue;
            }

            // The scan has checked every escape, so the characters after a backslash are as the scan accepted them.
            i++;
            switch (body[i])
            {
                case 'n':
                    result.Append('\n');
                    break;
                case 'r':
                    result.Append('\r');
                    break;
                case 't':
                    result.Append('\t');
                    break;
                case 'u':
                    {
                        int close = body[(i + 2)..].IndexOf('}') + i + 2;
                        int scalar = int.Parse(body[(i + 2)..close], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
                        AppendCodePoint(result, scalar);
                        i = close;
                        break;
                    }

                default:
                    result.Append(body[i]);
                    break;
            }
        }

        return result.ToString();
    }

    private static void AppendCodePoint(StringBuilder result, int value)
    {
        if (value <= 0xFFFF)
        {
            result.Append((char)value);
            return;
        }

        int offset = value - 0x10000;
        result.Append((char)(0xD800 + (offset >> 10)));
        result.Append((char)(0xDC00 + (offset & 0x3FF)));
    }

    /// <summary>Gets the value of a hexadecimal digit.</summary>
    /// <param name="digit">A character for which <see cref="char.IsAsciiHexDigit(char)"/> is true.</param>
    /// <returns>0 to 15.</returns>
    internal static int HexValue(char digit)
    {
        return digit <= '9' ? digit - '0' : (digit | 0x20) - 'a' + 10;
    }

    private static bool IsWordChar(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '+' or '-' or ':' or '@' or '#';
    }

    private static bool IsPunct(char c)
    {
        return c is '(' or ')' or '[' or ']' or '{' or '}' or '=';
    }

    private PsdlToken Scan()
    {
        while (_position < _text.Length)
        {
            char c = _text[_position];
            if (c is ' ' or '\t')
            {
                _position++;
            }
            else if (c == '/')
            {
                if (_position + 1 >= _text.Length || _text[_position + 1] != '/')
                {
                    throw Error(_position, "unexpected character '/'; a comment starts with '//'");
                }

                while (_position < _text.Length && _text[_position] != '\n')
                {
                    _position++;
                }
            }
            else
            {
                break;
            }
        }

        if (_position >= _text.Length)
        {
            return new PsdlToken(PsdlTokenKind.EndOfText, _position, 0, _line, _position - _lineStart + 1);
        }

        char first = _text[_position];
        int start = _position;
        if (first == '\n' || (first == '\r' && _position + 1 < _text.Length && _text[_position + 1] == '\n'))
        {
            var lineEnd = new PsdlToken(PsdlTokenKind.EndOfLine, start, first == '\n' ? 1 : 2, _line, start - _lineStart + 1);
            _position += lineEnd.Length;
            _line++;
            _lineStart = _position;
            return lineEnd;
        }

        if (IsPunct(first))
        {
            _position++;
            return new PsdlToken(PsdlTokenKind.Punct, start, 1, _line, start - _lineStart + 1);
        }

        if (IsWordChar(first))
        {
            while (_position < _text.Length && IsWordChar(_text[_position]))
            {
                _position++;
            }

            return new PsdlToken(PsdlTokenKind.Word, start, _position - start, _line, start - _lineStart + 1);
        }

        if (first == '"')
        {
            return ScanString();
        }

        throw Error(start, "unexpected character " + DescribeCharacter(first));
    }

    private PsdlToken ScanString()
    {
        int start = _position;
        int i = start + 1;
        while (true)
        {
            if (i >= _text.Length)
            {
                throw Error(start, "unterminated string");
            }

            char c = _text[i];
            if (c == '"')
            {
                break;
            }

            if (c is '\n' or '\r')
            {
                throw Error(start, "unterminated string: a string cannot contain a line break");
            }

            if (c != '\\')
            {
                i++;
                continue;
            }

            if (i + 1 >= _text.Length)
            {
                throw Error(start, "unterminated string");
            }

            char escape = _text[i + 1];
            if (escape is '"' or '\\' or 'n' or 'r' or 't')
            {
                i += 2;
            }
            else if (escape == 'u')
            {
                i = ScanUnicodeEscape(i);
            }
            else
            {
                throw Error(i, "invalid escape sequence '\\" + (char.IsControl(escape) ? "?" : escape.ToString()) + "'");
            }
        }

        _position = i + 1;
        return new PsdlToken(PsdlTokenKind.String, start, _position - start, _line, start - _lineStart + 1);
    }

    // The escape \u{X}: one to six hexadecimal digits, a value up to U+10FFFF. Returns the index after the closing brace.
    private int ScanUnicodeEscape(int backslash)
    {
        int i = backslash + 2;
        if (i >= _text.Length || _text[i] != '{')
        {
            throw Error(backslash, "invalid escape sequence '\\u'; write \\u{XXXX}");
        }

        i++;
        int digits = 0;
        int value = 0;
        while (i < _text.Length && char.IsAsciiHexDigit(_text[i]))
        {
            if (++digits > 6)
            {
                throw Error(backslash, "invalid escape sequence: \\u{...} holds at most six hexadecimal digits");
            }

            value = (value << 4) | HexValue(_text[i]);
            i++;
        }

        if (digits == 0 || i >= _text.Length || _text[i] != '}')
        {
            throw Error(backslash, "invalid escape sequence; write \\u{ followed by one to six hexadecimal digits and }");
        }

        if (value > 0x10FFFF)
        {
            throw Error(backslash, "invalid escape sequence: the value is above U+10FFFF");
        }

        return i + 1;
    }

    private DisplayListTextException Error(int offset, string message)
    {
        return new DisplayListTextException(message, _line, offset - _lineStart + 1);
    }

    private static string DescribeCharacter(char c)
    {
        if (char.IsControl(c) || char.IsSurrogate(c) || char.IsWhiteSpace(c))
        {
            return string.Create(CultureInfo.InvariantCulture, $"U+{(int)c:X4}");
        }

        return "'" + c + "'";
    }
}

/// <summary>The number and integer forms of the PSDL text format (docs/formats/psdl-text.md section 3), read by the rules of section 3 "Reading".</summary>
internal static class PsdlNumberReader
{
    // Floats whose magnitude is at least this are not rounded to 1/4096 (2^31).
    private const double RoundingLimit = 2147483648.0;

    private const double StepsPerUnit = 4096.0;

    /// <summary>Tells whether a word has the form of a number: <c>[-] digits [. digits] [(e|E) [+|-] digits]</c>.</summary>
    /// <param name="word">The characters of the word.</param>
    /// <returns><see langword="true"/> when the whole word is a number.</returns>
    internal static bool IsNumberForm(ReadOnlySpan<char> word)
    {
        int i = 0;
        if (i < word.Length && word[i] == '-')
        {
            i++;
        }

        int digits = SkipDigits(word, ref i);
        if (digits == 0)
        {
            return false;
        }

        if (i < word.Length && word[i] == '.')
        {
            i++;
            if (SkipDigits(word, ref i) == 0)
            {
                return false;
            }
        }

        if (i < word.Length && word[i] is 'e' or 'E')
        {
            i++;
            if (i < word.Length && word[i] is '+' or '-')
            {
                i++;
            }

            if (SkipDigits(word, ref i) == 0)
            {
                return false;
            }
        }

        return i == word.Length;
    }

    /// <summary>Reads a number the way section 3 says: to the nearest double, rounded to a multiple of 1/4096 below 2^31, then to a float.</summary>
    /// <param name="word">The characters of the word.</param>
    /// <param name="value">The float.</param>
    /// <param name="problem">What is wrong with the word when this returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the word is a finite number.</returns>
    internal static bool TryReadNumber(ReadOnlySpan<char> word, out float value, out string? problem)
    {
        value = 0f;
        if (!IsNumberForm(word))
        {
            problem = "'" + new string(word) + "' is not a number";
            return false;
        }

        if (!double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) || !double.IsFinite(parsed))
        {
            problem = "the number '" + new string(word) + "' is too large";
            return false;
        }

        value = Quantize(parsed);
        if (!float.IsFinite(value))
        {
            problem = "the number '" + new string(word) + "' is too large for a float";
            return false;
        }

        problem = null;
        return true;
    }

    /// <summary>Rounds a double the way a number of the text is rounded.</summary>
    /// <param name="value">A finite double.</param>
    /// <returns>The float: a multiple of 1/4096 for a magnitude below 2^31, otherwise the nearest float.</returns>
    internal static float Quantize(double value)
    {
        if (Math.Abs(value) < RoundingLimit)
        {
            long steps = (long)Math.Round(value * StepsPerUnit, MidpointRounding.ToEven);
            return (float)(steps / StepsPerUnit);
        }

        return (float)value;
    }

    /// <summary>Reads an integer: an optional minus sign and decimal digits.</summary>
    /// <param name="word">The characters of the word.</param>
    /// <param name="value">The integer.</param>
    /// <param name="problem">What is wrong with the word when this returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the word is an integer that fits in a <see cref="long"/>.</returns>
    internal static bool TryReadInteger(ReadOnlySpan<char> word, out long value, out string? problem)
    {
        value = 0;
        int i = 0;
        bool negative = false;
        if (i < word.Length && word[i] == '-')
        {
            negative = true;
            i++;
        }

        if (i >= word.Length)
        {
            problem = "'" + new string(word) + "' is not an integer";
            return false;
        }

        ulong magnitude = 0;
        for (; i < word.Length; i++)
        {
            char c = word[i];
            if (!char.IsAsciiDigit(c))
            {
                problem = "'" + new string(word) + "' is not an integer";
                return false;
            }

            ulong digit = (ulong)(c - '0');
            if (magnitude > (ulong.MaxValue - digit) / 10UL)
            {
                problem = "the integer '" + new string(word) + "' is too large";
                return false;
            }

            magnitude = (magnitude * 10UL) + digit;
        }

        if (negative ? magnitude > (ulong)long.MaxValue + 1UL : magnitude > long.MaxValue)
        {
            problem = "the integer '" + new string(word) + "' is too large";
            return false;
        }

        value = negative ? (long)(0UL - magnitude) : (long)magnitude;
        problem = null;
        return true;
    }

    private static int SkipDigits(ReadOnlySpan<char> word, ref int index)
    {
        int count = 0;
        while (index < word.Length && char.IsAsciiDigit(word[index]))
        {
            index++;
            count++;
        }

        return count;
    }
}
