// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Equations;

/// <summary>The kinds of LaTeX token (spec 19 section 6.3).</summary>
internal enum LatexTokenKind : byte
{
    /// <summary>The end of the input.</summary>
    EndOfInput,

    /// <summary>A character that has no special meaning: a letter, a digit, an operator, a prime, a tilde, a bracket or any other code point.</summary>
    Character,

    /// <summary>A backslash followed by one or more ASCII letters, such as <c>\frac</c>.</summary>
    ControlWord,

    /// <summary>A backslash followed by one character that is not an ASCII letter, such as <c>\,</c>, <c>\{</c> or <c>\\</c>.</summary>
    ControlSymbol,

    /// <summary><c>{</c>.</summary>
    BeginGroup,

    /// <summary><c>}</c>.</summary>
    EndGroup,

    /// <summary><c>^</c>.</summary>
    Superscript,

    /// <summary><c>_</c>.</summary>
    Subscript,

    /// <summary><c>&amp;</c>, which separates the cells of an environment row.</summary>
    AlignmentTab,

    /// <summary><c>$</c>, which opens and closes math inside text.</summary>
    MathShift,

    /// <summary><c>#</c>, the parameter character of macro definitions, which are not supported.</summary>
    Parameter,

    /// <summary>A run of white space in text mode; math mode skips white space.</summary>
    Whitespace,
}

/// <summary>A token of LaTeX input with its place in the source.</summary>
/// <param name="Kind">The kind of token.</param>
/// <param name="Start">The zero-based UTF-16 offset of the first code unit of the token.</param>
/// <param name="Length">The number of UTF-16 code units of the token, 0 for <see cref="LatexTokenKind.EndOfInput"/>; white space that follows a control word is not part of it.</param>
/// <param name="CodePoint">The code point of a <see cref="LatexTokenKind.Character"/>, or the character after the backslash of a <see cref="LatexTokenKind.ControlSymbol"/> (U+0020 for a backslash followed by any white space); 0 otherwise.</param>
internal readonly record struct LatexToken(LatexTokenKind Kind, int Start, int Length, int CodePoint = 0)
{
    /// <summary>Gets the offset just after the token.</summary>
    public int End => Start + Length;

    /// <summary>Tells whether the token is the character <paramref name="c"/>.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for a <see cref="LatexTokenKind.Character"/> token of that character.</returns>
    public bool IsCharacter(char c)
    {
        return Kind == LatexTokenKind.Character && CodePoint == c;
    }

    /// <summary>Tells whether the token is the control symbol <c>\</c> followed by <paramref name="c"/>.</summary>
    /// <param name="c">The character after the backslash.</param>
    /// <returns><see langword="true"/> for a <see cref="LatexTokenKind.ControlSymbol"/> token of that character.</returns>
    public bool IsControlSymbol(char c)
    {
        return Kind == LatexTokenKind.ControlSymbol && CodePoint == c;
    }
}

/// <summary>
/// Splits LaTeX math input into tokens (spec 19 section 6.3, FR-MTH-110, FR-MTH-121, FR-MTH-231): control words and control symbols, group
/// braces, script characters, the alignment tab, the math shift, the parameter character and single code points; comments run from <c>%</c> to
/// the end of the line.
/// </summary>
/// <remarks>
/// <para>
/// The tokenizer has two modes. <see cref="ReadMath"/> skips white space and comments, as math mode does. <see cref="ReadText"/> returns a run of
/// white space as one <see cref="LatexTokenKind.Whitespace"/> token and skips the white space after a control word, as text mode does; a
/// comment there also swallows the line break and the indentation of the next line. Both read the same characters otherwise.
/// </para>
/// <para>
/// Every character is looked at a bounded number of times: a token is read once, a <see cref="PeekMath"/> remembers the token it found, so that
/// the parser's look-ahead costs nothing more, and <see cref="ReadRaw(char)"/> scans forward only. The time is therefore linear in the input
/// (FR-MTH-231). Code points are whole: a surrogate pair is one character, and an unpaired surrogate or a control character other than white
/// space is a syntax error (PSA1901).
/// </para>
/// </remarks>
internal sealed class LatexTokenizer
{
    private readonly string _text;
    private readonly DiagnosticsReporter? _reporter;
    private int _position;
    private int _peekPosition = -1;
    private LatexToken _peekToken;

    /// <summary>Initializes a tokenizer at the start of <paramref name="text"/>.</summary>
    /// <param name="text">The LaTeX input.</param>
    /// <param name="reporter">The reporter that receives the diagnostic of a failure before the exception is thrown, or <see langword="null"/>.</param>
    internal LatexTokenizer(string text, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        _text = text;
        _reporter = reporter;
    }

    /// <summary>Gets the input.</summary>
    internal string Text => _text;

    /// <summary>Gets or sets the offset of the next character to read.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or beyond the end of the input.</exception>
    internal int Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, _text.Length);
            _position = value;
        }
    }

    /// <summary>Gets the name of a control word without its backslash, or the character of a control symbol.</summary>
    /// <param name="token">A control word or control symbol read from this input.</param>
    /// <returns>The name.</returns>
    internal ReadOnlySpan<char> NameOf(LatexToken token)
    {
        return token.Kind switch
        {
            LatexTokenKind.ControlWord => _text.AsSpan(token.Start + 1, token.Length - 1),
            LatexTokenKind.ControlSymbol when token.CodePoint == ' ' => " ",
            LatexTokenKind.ControlSymbol => _text.AsSpan(token.Start + 1, token.Length - 1),
            _ => [],
        };
    }

    /// <summary>Reads the next math-mode token, skipping white space and comments.</summary>
    /// <returns>The token; <see cref="LatexTokenKind.EndOfInput"/> at the end, as often as it is asked for.</returns>
    /// <exception cref="MathParseException">A backslash ends the input, or the input holds an unpaired surrogate or a control character (PSA1901).</exception>
    internal LatexToken ReadMath()
    {
        LatexToken token = PeekMath();
        _position = token.Kind == LatexTokenKind.EndOfInput ? _text.Length : token.End;
        return token;
    }

    /// <summary>Returns the next math-mode token without consuming it.</summary>
    /// <returns>The token that <see cref="ReadMath"/> would return.</returns>
    /// <exception cref="MathParseException">As for <see cref="ReadMath"/>.</exception>
    internal LatexToken PeekMath()
    {
        if (_peekPosition == _position)
        {
            return _peekToken;
        }

        int i = SkipMathSpace(_position);
        LatexToken token = Scan(i);
        _peekPosition = _position;
        _peekToken = token;
        return token;
    }

    /// <summary>
    /// Reads the next text-mode token: a run of white space is one <see cref="LatexTokenKind.Whitespace"/> token, comments are skipped with the
    /// line break that ends them and the indentation of the next line, and the white space after a control word is consumed with it.
    /// </summary>
    /// <returns>The token.</returns>
    /// <exception cref="MathParseException">As for <see cref="ReadMath"/>.</exception>
    internal LatexToken ReadText()
    {
        int i = _position;
        while (i < _text.Length && _text[i] == '%')
        {
            i = SkipComment(i);
            while (i < _text.Length && _text[i] is ' ' or '\t')
            {
                i++;
            }
        }

        if (i < _text.Length && IsSpace(_text[i]))
        {
            int start = i;
            while (i < _text.Length && IsSpace(_text[i]))
            {
                i++;
            }

            _position = i;
            return new LatexToken(LatexTokenKind.Whitespace, start, i - start);
        }

        LatexToken token = Scan(i);
        _position = token.Kind == LatexTokenKind.EndOfInput ? _text.Length : token.End;
        if (token.Kind == LatexTokenKind.ControlWord)
        {
            while (_position < _text.Length && IsSpace(_text[_position]))
            {
                _position++;
            }
        }

        return token;
    }

    /// <summary>
    /// Reads raw text up to the first <paramref name="close"/> that is outside braces, and consumes that character. A backslash escapes the
    /// character after it. Used for names, colours, column specifications and labels, which are not formulas.
    /// </summary>
    /// <param name="close">The closing character, <c>}</c> or <c>]</c>; the opening one was consumed.</param>
    /// <returns>The offset of the first raw character and the raw text between the opening and the closing character.</returns>
    /// <exception cref="MathParseException">The input ends before <paramref name="close"/>, or a <c>}</c> closes a brace that was not opened inside (PSA1901).</exception>
    internal (int Start, string Value) ReadRaw(char close)
    {
        int start = _position;
        int level = 0;
        int i = start;
        while (true)
        {
            if (i >= _text.Length)
            {
                Fail(_text.Length, 0, "end of input", Quote(close), null);
            }

            char c = _text[i];
            if (c == close && level == 0)
            {
                _position = i + 1;
                return (start, _text[start..i]);
            }

            switch (c)
            {
                case '\\':
                    i += i + 1 < _text.Length ? 2 : 1;
                    continue;
                case '{':
                    level++;
                    break;
                case '}':
                    if (level == 0)
                    {
                        Fail(i, 1, "'}'", Quote(close), null);
                    }

                    level--;
                    break;
                default:
                    break;
            }

            i++;
        }
    }

    /// <summary>Describes a token for an error message, quoting the input safely (FR-DIA-007).</summary>
    /// <param name="token">The token.</param>
    /// <returns>For example <c>'x'</c>, <c>\frac</c>, <c>'}'</c> or <c>end of input</c>.</returns>
    internal string Describe(LatexToken token)
    {
        return token.Kind switch
        {
            LatexTokenKind.EndOfInput => "end of input",
            LatexTokenKind.Character => DescribeCodePoint(token.CodePoint),
            LatexTokenKind.ControlSymbol when token.CodePoint == ' ' => "'\\ '",
            LatexTokenKind.ControlWord or LatexTokenKind.ControlSymbol => MessageText.Sanitize(_text.AsSpan(token.Start, token.Length)),
            LatexTokenKind.BeginGroup => "'{'",
            LatexTokenKind.EndGroup => "'}'",
            LatexTokenKind.Superscript => "'^'",
            LatexTokenKind.Subscript => "'_'",
            LatexTokenKind.AlignmentTab => "'&'",
            LatexTokenKind.MathShift => "'$'",
            LatexTokenKind.Parameter => "'#'",
            _ => "white space",
        };
    }

    /// <summary>Describes a code point for an error message: the character in quotes when it is visible, otherwise its <c>U+XXXX</c> form.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns>The description.</returns>
    internal static string DescribeCodePoint(int codePoint)
    {
        if (codePoint is < 0x21 or (>= 0x7F and <= 0xA0) || (codePoint <= 0xFFFF && char.IsWhiteSpace((char)codePoint)))
        {
            return "U+" + codePoint.ToString("X4", CultureInfo.InvariantCulture);
        }

        UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(codePoint);
        if (category is UnicodeCategory.Format or UnicodeCategory.Control or UnicodeCategory.Surrogate or UnicodeCategory.OtherNotAssigned
            or UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
        {
            return "U+" + codePoint.ToString("X4", CultureInfo.InvariantCulture);
        }

        return "'" + char.ConvertFromUtf32(codePoint) + "'";
    }

    private static string Quote(char c)
    {
        return "'" + c + "'";
    }

    private static bool IsSpace(char c)
    {
        return c is ' ' or '\t' or '\n' or '\r' or '\f';
    }

    private int SkipMathSpace(int i)
    {
        while (i < _text.Length)
        {
            char c = _text[i];
            if (IsSpace(c))
            {
                i++;
            }
            else if (c == '%')
            {
                i = SkipComment(i);
            }
            else
            {
                break;
            }
        }

        return i;
    }

    // Skips a comment that starts at i, through the line break that ends it (CR LF counts as one break).
    private int SkipComment(int i)
    {
        while (i < _text.Length && _text[i] is not ('\n' or '\r'))
        {
            i++;
        }

        if (i < _text.Length && _text[i] == '\r')
        {
            i++;
        }

        if (i < _text.Length && _text[i] == '\n')
        {
            i++;
        }

        return i;
    }

    // Reads the token that starts at i, which is not white space or a comment.
    private LatexToken Scan(int i)
    {
        if (i >= _text.Length)
        {
            return new LatexToken(LatexTokenKind.EndOfInput, _text.Length, 0);
        }

        char c = _text[i];
        switch (c)
        {
            case '{':
                return new LatexToken(LatexTokenKind.BeginGroup, i, 1);
            case '}':
                return new LatexToken(LatexTokenKind.EndGroup, i, 1);
            case '^':
                return new LatexToken(LatexTokenKind.Superscript, i, 1);
            case '_':
                return new LatexToken(LatexTokenKind.Subscript, i, 1);
            case '&':
                return new LatexToken(LatexTokenKind.AlignmentTab, i, 1);
            case '$':
                return new LatexToken(LatexTokenKind.MathShift, i, 1);
            case '#':
                return new LatexToken(LatexTokenKind.Parameter, i, 1);
            case '\\':
                return ScanControlSequence(i);
            default:
                (int codePoint, int length) = ReadCodePoint(i);
                return new LatexToken(LatexTokenKind.Character, i, length, codePoint);
        }
    }

    private LatexToken ScanControlSequence(int start)
    {
        int i = start + 1;
        if (i >= _text.Length)
        {
            Fail(start, 1, "'\\' at the end of the input", "a command name after '\\'", null);
        }

        if (char.IsAsciiLetter(_text[i]))
        {
            while (i < _text.Length && char.IsAsciiLetter(_text[i]))
            {
                i++;
            }

            return new LatexToken(LatexTokenKind.ControlWord, start, i - start);
        }

        if (IsSpace(_text[i]))
        {
            return new LatexToken(LatexTokenKind.ControlSymbol, start, 2, ' ');
        }

        (int codePoint, int length) = ReadCodePoint(i);
        return new LatexToken(LatexTokenKind.ControlSymbol, start, 1 + length, codePoint);
    }

    // Reads the code point at i: a surrogate pair is one, an unpaired surrogate or a control character fails.
    private (int CodePoint, int Length) ReadCodePoint(int i)
    {
        char c = _text[i];
        if (char.IsHighSurrogate(c))
        {
            if (i + 1 < _text.Length && char.IsLowSurrogate(_text[i + 1]))
            {
                return (char.ConvertToUtf32(c, _text[i + 1]), 2);
            }

            Fail(i, 1, DescribeUnit(c), null, "the input holds an unpaired surrogate");
        }

        if (char.IsLowSurrogate(c))
        {
            Fail(i, 1, DescribeUnit(c), null, "the input holds an unpaired surrogate");
        }

        if (c < ' ' || c == '\u007F')
        {
            Fail(i, 1, DescribeUnit(c), null, "the input holds a control character");
        }

        return (c, 1);
    }

    private static string DescribeUnit(char c)
    {
        return "U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture);
    }

    [DoesNotReturn]
    private void Fail(int position, int length, string found, string? expected, string? reason)
    {
        MathParseException.Throw(_reporter, LatexErrorCodes.Syntax, _text, position, length, found, expected, reason);
    }
}
