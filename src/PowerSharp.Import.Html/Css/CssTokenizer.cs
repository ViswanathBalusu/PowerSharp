// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Formats;

namespace PowerSharp.Import.Html;

/// <summary>The kinds of tokens that <see cref="CssTokenizer"/> emits (CSS Syntax Module Level 3, section 4).</summary>
internal enum CssTokenKind
{
    /// <summary>An identifier: <see cref="CssToken.Value"/> is its name with the escapes resolved.</summary>
    Ident = 0,

    /// <summary>A function name followed by <c>(</c>: <see cref="CssToken.Value"/> is the name; the <c>(</c> is part of the token.</summary>
    Function = 1,

    /// <summary>An at-keyword (<c>@media</c>): <see cref="CssToken.Value"/> is the name without the <c>@</c>.</summary>
    AtKeyword = 2,

    /// <summary>A hash (<c>#fff</c>): <see cref="CssToken.Value"/> is the text after the <c>#</c> and <see cref="CssToken.IsIdHash"/> the type flag.</summary>
    Hash = 3,

    /// <summary>A quoted string: <see cref="CssToken.Value"/> is its content with the escapes resolved.</summary>
    String = 4,

    /// <summary>A string that a newline ended.</summary>
    BadString = 5,

    /// <summary>An unquoted <c>url(...)</c>: <see cref="CssToken.Value"/> is the address.</summary>
    Url = 6,

    /// <summary>An unquoted <c>url(...)</c> that is not valid.</summary>
    BadUrl = 7,

    /// <summary>A single code point that no other token takes: <see cref="CssToken.Delimiter"/>.</summary>
    Delim = 8,

    /// <summary>A number: <see cref="CssToken.Number"/>, <see cref="CssToken.IsInteger"/> and <see cref="CssToken.HasSign"/>.</summary>
    Number = 9,

    /// <summary>A number followed by <c>%</c>: <see cref="CssToken.Number"/> is the number before the sign.</summary>
    Percentage = 10,

    /// <summary>A number followed by a unit: <see cref="CssToken.Number"/> and <see cref="CssToken.Value"/> (the unit, as written).</summary>
    Dimension = 11,

    /// <summary>A run of white space.</summary>
    Whitespace = 12,

    /// <summary><c>&lt;!--</c>.</summary>
    Cdo = 13,

    /// <summary><c>--&gt;</c>.</summary>
    Cdc = 14,

    /// <summary><c>:</c>.</summary>
    Colon = 15,

    /// <summary><c>;</c>.</summary>
    Semicolon = 16,

    /// <summary><c>,</c>.</summary>
    Comma = 17,

    /// <summary><c>[</c>.</summary>
    LeftBracket = 18,

    /// <summary><c>]</c>.</summary>
    RightBracket = 19,

    /// <summary><c>(</c>.</summary>
    LeftParenthesis = 20,

    /// <summary><c>)</c>.</summary>
    RightParenthesis = 21,

    /// <summary><c>{</c>.</summary>
    LeftBrace = 22,

    /// <summary><c>}</c>.</summary>
    RightBrace = 23,

    /// <summary>The end of the input. Every later call of <see cref="CssTokenizer.Next"/> returns it again.</summary>
    EndOfFile = 24,
}

/// <summary>A token of the CSS tokenizer (CSS Syntax Module Level 3, section 4). Tokens are immutable.</summary>
internal readonly struct CssToken
{
    internal CssToken(CssTokenKind kind, string? value = null, double number = 0, bool isInteger = false, bool hasSign = false, bool isIdHash = false, char delimiter = '\0')
    {
        Kind = kind;
        Value = value ?? string.Empty;
        Number = number;
        IsInteger = isInteger;
        HasSign = hasSign;
        IsIdHash = isIdHash;
        Delimiter = delimiter;
    }

    /// <summary>Gets the kind of the token.</summary>
    public CssTokenKind Kind { get; }

    /// <summary>
    /// Gets the text of an identifier, function, at-keyword, hash, string, URL (the address) or dimension (the unit), with the escapes resolved;
    /// empty for the other kinds.
    /// </summary>
    public string Value { get; }

    /// <summary>Gets the value of a number, percentage or dimension, clamped to the range of a finite <see cref="double"/>.</summary>
    public double Number { get; }

    /// <summary>Gets a value indicating whether a number, percentage or dimension was written without a fraction or an exponent (the type flag "integer").</summary>
    public bool IsInteger { get; }

    /// <summary>Gets a value indicating whether a number, percentage or dimension was written with a leading <c>+</c> or <c>-</c>.</summary>
    public bool HasSign { get; }

    /// <summary>Gets a value indicating whether a hash would start an identifier (the type flag "id").</summary>
    public bool IsIdHash { get; }

    /// <summary>Gets the code point of a <see cref="CssTokenKind.Delim"/> token (always an ASCII character, because every other code point starts a name).</summary>
    public char Delimiter { get; }

    /// <summary>Gets a value indicating whether the token is of the kind <paramref name="kind"/>.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool Is(CssTokenKind kind)
    {
        return Kind == kind;
    }

    /// <summary>Gets a value indicating whether the token is a <see cref="CssTokenKind.Delim"/> token of one character.</summary>
    /// <param name="delimiter">The character.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool IsDelimiter(char delimiter)
    {
        return Kind == CssTokenKind.Delim && Delimiter == delimiter;
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return Kind switch
        {
            CssTokenKind.Delim => "Delim(" + Delimiter + ")",
            CssTokenKind.Number or CssTokenKind.Percentage => Kind + "(" + Number.ToString("R", CultureInfo.InvariantCulture) + ")",
            CssTokenKind.Dimension => Kind + "(" + Number.ToString("R", CultureInfo.InvariantCulture) + Value + ")",
            CssTokenKind.Ident or CssTokenKind.Function or CssTokenKind.AtKeyword or CssTokenKind.Hash or CssTokenKind.String or CssTokenKind.Url => Kind + "(" + Value + ")",
            _ => Kind.ToString(),
        };
    }
}

/// <summary>
/// The tokenizer of CSS Syntax Module Level 3 (section 4, "Tokenization"), which parses <c>style</c> attributes and <c>&lt;style&gt;</c> content
/// (FR-IMP-351): it turns text into <see cref="CssToken"/>s without recursion and without a lookahead of more than three code points.
/// </summary>
/// <remarks>
/// <para>
/// The input is preprocessed as section 3.3 says (CR, CR LF and form feed become LF; U+0000 and lone surrogates become U+FFFD); a text without those
/// characters is read in place, and any other is copied once, at most as long as the input. Comments are consumed and produce no token. Escapes are resolved
/// as section 4.3.7 says (up to six hexadecimal digits and one white-space character; 0, surrogates and values above U+10FFFF become U+FFFD). Numbers are read
/// by section 4.3.12 and converted with the invariant culture; a value beyond the range of a <see cref="double"/> is clamped to it.
/// </para>
/// <para>
/// Limits: the input may have at most <see cref="HtmlImportLimits.MaxInputChars"/> characters (else
/// <see cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"/> before anything is read). Every token and buffer is built from the input, so
/// none is longer than the input. The <see cref="LimitGuard"/> looks at the cancellation signals as the input is read. Parse errors do not stop the tokenizer
/// (section 4 recovers from each) and are not reported.
/// </para>
/// </remarks>
internal ref struct CssTokenizer
{
    private const int Eof = -1;
    private const int ReplacementCharacter = 0xFFFD;
    private const int MaxCodePoint = 0x10FFFF;

    private readonly ReadOnlySpan<char> _input;
    private readonly LimitGuard _guard;
    private readonly CharBuffer _buffer;
    private int _position;

    /// <summary>Initializes a tokenizer at the start of a text.</summary>
    /// <param name="input">The CSS text.</param>
    /// <param name="limits">The limits of the import; <c>MaxInputChars</c> applies here.</param>
    /// <param name="guard">The guard that checks the limits and looks at the cancellation signals.</param>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> or <paramref name="guard"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The input has more characters than <c>MaxInputChars</c>.</exception>
    public CssTokenizer(ReadOnlySpan<char> input, HtmlImportLimits limits, LimitGuard guard)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(guard);
        _ = guard.Check(limits[HtmlLimitKind.MaxInputChars], input.Length);
        _guard = guard;
        _buffer = new CharBuffer();
        _input = Preprocess(input);
        _position = 0;
    }

    /// <summary>Gets the index in the preprocessed text of the next character that the tokenizer reads.</summary>
    public readonly int Position => _position;

    /// <summary>Reads the next token.</summary>
    /// <returns>The token; <see cref="CssTokenKind.EndOfFile"/> at the end of the input and on every later call.</returns>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled.</exception>
    public CssToken Next()
    {
        _guard.Tick();
        ConsumeComments();
        int c = Peek(0);
        switch (c)
        {
            case Eof:
                return new CssToken(CssTokenKind.EndOfFile);
            case '\n' or '\t' or ' ':
                SkipWhitespace();
                return new CssToken(CssTokenKind.Whitespace);
            case '"':
                return ConsumeString('"');
            case '\'':
                return ConsumeString('\'');
            case '#':
                return ConsumeHash();
            case '(':
                _position++;
                return new CssToken(CssTokenKind.LeftParenthesis);
            case ')':
                _position++;
                return new CssToken(CssTokenKind.RightParenthesis);
            case '+':
                return WouldStartNumber(0) ? ConsumeNumeric() : Delimiter();
            case ',':
                _position++;
                return new CssToken(CssTokenKind.Comma);
            case '-':
                if (WouldStartNumber(0))
                {
                    return ConsumeNumeric();
                }

                if (Peek(1) == '-' && Peek(2) == '>')
                {
                    _position += 3;
                    return new CssToken(CssTokenKind.Cdc);
                }

                return WouldStartIdentifier(0) ? ConsumeIdentLike() : Delimiter();
            case '.':
                return WouldStartNumber(0) ? ConsumeNumeric() : Delimiter();
            case ':':
                _position++;
                return new CssToken(CssTokenKind.Colon);
            case ';':
                _position++;
                return new CssToken(CssTokenKind.Semicolon);
            case '<':
                if (Peek(1) == '!' && Peek(2) == '-' && Peek(3) == '-')
                {
                    _position += 4;
                    return new CssToken(CssTokenKind.Cdo);
                }

                return Delimiter();
            case '@':
                if (WouldStartIdentifier(1))
                {
                    _position++;
                    return new CssToken(CssTokenKind.AtKeyword, ConsumeName());
                }

                return Delimiter();
            case '[':
                _position++;
                return new CssToken(CssTokenKind.LeftBracket);
            case '\\':
                return IsValidEscape(Peek(0), Peek(1)) ? ConsumeIdentLike() : Delimiter();
            case ']':
                _position++;
                return new CssToken(CssTokenKind.RightBracket);
            case '{':
                _position++;
                return new CssToken(CssTokenKind.LeftBrace);
            case '}':
                _position++;
                return new CssToken(CssTokenKind.RightBrace);
            default:
                if (IsDigit(c))
                {
                    return ConsumeNumeric();
                }

                if (IsIdentStart(c))
                {
                    return ConsumeIdentLike();
                }

                return Delimiter();
        }
    }

    private static bool IsDigit(int c)
    {
        return c is >= '0' and <= '9';
    }

    private static bool IsHexDigit(int c)
    {
        return c is (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F');
    }

    private static bool IsIdentStart(int c)
    {
        return c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or '_' or >= 0x80;
    }

    private static bool IsIdentChar(int c)
    {
        return IsIdentStart(c) || IsDigit(c) || c == '-';
    }

    private static bool IsWhitespace(int c)
    {
        return c is '\n' or '\t' or ' ';
    }

    private static bool IsNonPrintable(int c)
    {
        return c is (>= 0 and <= 8) or 0x0B or (>= 0x0E and <= 0x1F) or 0x7F;
    }

    // Two code points are a valid escape when the first is a backslash and the second is not a newline; the end of the input is a valid second (4.3.8).
    private static bool IsValidEscape(int first, int second)
    {
        return first == '\\' && second != '\n';
    }

    private static int HexValue(int c)
    {
        return c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;
    }

    // Section 3.3: the text with CR, CR LF and FF as LF, U+0000 and lone surrogates as U+FFFD. The input itself when nothing changes.
    private static ReadOnlySpan<char> Preprocess(ReadOnlySpan<char> input)
    {
        if (input.IndexOfAny('\r', '\f', '\0') < 0 && input.IndexOfAnyInRange('\uD800', '\uDFFF') < 0)
        {
            return input;
        }

        char[] output = new char[input.Length];
        int length = 0;
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (c == '\r')
            {
                output[length++] = '\n';
                if (i + 1 < input.Length && input[i + 1] == '\n')
                {
                    i++;
                }
            }
            else if (c == '\f')
            {
                output[length++] = '\n';
            }
            else if (c == '\0')
            {
                output[length++] = '\uFFFD';
            }
            else if (char.IsHighSurrogate(c) && i + 1 < input.Length && char.IsLowSurrogate(input[i + 1]))
            {
                output[length++] = c;
                output[length++] = input[++i];
            }
            else if (char.IsSurrogate(c))
            {
                output[length++] = '\uFFFD';
            }
            else
            {
                output[length++] = c;
            }
        }

        return output.AsSpan(0, length);
    }

    private readonly int Peek(int ahead)
    {
        int index = _position + ahead;
        return index < _input.Length ? _input[index] : Eof;
    }

    private CssToken Delimiter()
    {
        char c = _input[_position++];
        return new CssToken(CssTokenKind.Delim, delimiter: c);
    }

    private void SkipWhitespace()
    {
        while (_position < _input.Length && IsWhitespace(_input[_position]))
        {
            _position++;
        }
    }

    // 4.3.2: comments are consumed and produce no token; an unterminated one ends at the end of the input.
    private void ConsumeComments()
    {
        while (Peek(0) == '/' && Peek(1) == '*')
        {
            int end = _input[(_position + 2)..].IndexOf("*/", StringComparison.Ordinal);
            if (end < 0)
            {
                _position = _input.Length;
                return;
            }

            _position += 2 + end + 2;
        }
    }

    // 4.3.10: do the three code points from the offset start an identifier?
    private readonly bool WouldStartIdentifier(int offset)
    {
        int first = Peek(offset);
        if (first == '-')
        {
            int second = Peek(offset + 1);
            return IsIdentStart(second) || second == '-' || IsValidEscape(second, Peek(offset + 2));
        }

        if (IsIdentStart(first))
        {
            return true;
        }

        return IsValidEscape(first, Peek(offset + 1));
    }

    // 4.3.11: do the three code points from the offset start a number?
    private readonly bool WouldStartNumber(int offset)
    {
        int first = Peek(offset);
        if (first is '+' or '-')
        {
            int second = Peek(offset + 1);
            return IsDigit(second) || (second == '.' && IsDigit(Peek(offset + 2)));
        }

        if (first == '.')
        {
            return IsDigit(Peek(offset + 1));
        }

        return IsDigit(first);
    }

    // Appends a code point that ConsumeEscape returned.
    private readonly void Append(int codePoint)
    {
        if (codePoint > 0xFFFF)
        {
            int offset = codePoint - 0x10000;
            _buffer.Append((char)(0xD800 + (offset >> 10)));
            _buffer.Append((char)(0xDC00 + (offset & 0x3FF)));
        }
        else
        {
            _buffer.Append((char)codePoint);
        }
    }

    // 4.3.7: after the backslash. Hexadecimal digits (up to six) and one white-space character after them, else the next code point.
    private int ConsumeEscape()
    {
        int c = Peek(0);
        if (c == Eof)
        {
            return ReplacementCharacter;
        }

        if (IsHexDigit(c))
        {
            int value = 0;
            int digits = 0;
            while (digits < 6 && IsHexDigit(Peek(0)))
            {
                value = (value << 4) | HexValue(Peek(0));
                _position++;
                digits++;
            }

            if (IsWhitespace(Peek(0)))
            {
                _position++;
            }

            return value == 0 || value > MaxCodePoint || value is >= 0xD800 and <= 0xDFFF ? ReplacementCharacter : value;
        }

        _position++;
        if (char.IsHighSurrogate((char)c) && Peek(0) != Eof && char.IsLowSurrogate((char)Peek(0)))
        {
            int low = Peek(0);
            _position++;
            return char.ConvertToUtf32((char)c, (char)low);
        }

        return c;
    }

    // 4.3.11: the name at the position, with its escapes resolved.
    private string ConsumeName()
    {
        int start = _position;
        while (_position < _input.Length && IsIdentChar(_input[_position]))
        {
            _position++;
        }

        if (!IsValidEscape(Peek(0), Peek(1)))
        {
            return new string(_input[start.._position]);
        }

        _buffer.Clear();
        _buffer.Append(_input[start.._position]);
        while (true)
        {
            int c = Peek(0);
            if (IsIdentChar(c))
            {
                _buffer.Append((char)c);
                _position++;
            }
            else if (IsValidEscape(c, Peek(1)))
            {
                _position++;
                Append(ConsumeEscape());
            }
            else
            {
                return _buffer.ToString();
            }
        }
    }

    // 4.3.1 for "#": a hash when an identifier code point or a valid escape follows, else a delimiter.
    private CssToken ConsumeHash()
    {
        int next = Peek(1);
        if (IsIdentChar(next) || IsValidEscape(next, Peek(2)))
        {
            bool isId = WouldStartIdentifier(1);
            _position++;
            return new CssToken(CssTokenKind.Hash, ConsumeName(), isIdHash: isId);
        }

        return Delimiter();
    }

    // 4.3.3
    private CssToken ConsumeNumeric()
    {
        double number = ConsumeNumber(out bool isInteger, out bool hasSign);
        if (WouldStartIdentifier(0))
        {
            return new CssToken(CssTokenKind.Dimension, ConsumeName(), number, isInteger, hasSign);
        }

        if (Peek(0) == '%')
        {
            _position++;
            return new CssToken(CssTokenKind.Percentage, null, number, isInteger, hasSign);
        }

        return new CssToken(CssTokenKind.Number, null, number, isInteger, hasSign);
    }

    // 4.3.12: the representation is a slice of the input, which the invariant culture converts; a value beyond a double is clamped.
    private double ConsumeNumber(out bool isInteger, out bool hasSign)
    {
        int start = _position;
        isInteger = true;
        hasSign = false;
        if (Peek(0) is '+' or '-')
        {
            hasSign = true;
            _position++;
        }

        SkipDigits();
        if (Peek(0) == '.' && IsDigit(Peek(1)))
        {
            _position += 2;
            isInteger = false;
            SkipDigits();
        }

        if (Peek(0) is 'e' or 'E')
        {
            int sign = Peek(1);
            if (IsDigit(sign))
            {
                _position += 2;
                isInteger = false;
                SkipDigits();
            }
            else if (sign is '+' or '-' && IsDigit(Peek(2)))
            {
                _position += 3;
                isInteger = false;
                SkipDigits();
            }
        }

        if (!double.TryParse(_input[start.._position], NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
        {
            return 0;
        }

        if (double.IsPositiveInfinity(value))
        {
            return double.MaxValue;
        }

        return double.IsNegativeInfinity(value) ? -double.MaxValue : value;
    }

    private void SkipDigits()
    {
        while (_position < _input.Length && IsDigit(_input[_position]))
        {
            _position++;
        }
    }

    // 4.3.4
    private CssToken ConsumeIdentLike()
    {
        string name = ConsumeName();
        if (Peek(0) != '(')
        {
            return new CssToken(CssTokenKind.Ident, name);
        }

        _position++;
        if (!name.Equals("url", StringComparison.OrdinalIgnoreCase))
        {
            return new CssToken(CssTokenKind.Function, name);
        }

        while (IsWhitespace(Peek(0)) && IsWhitespace(Peek(1)))
        {
            _position++;
        }

        int first = Peek(0);
        if (first is '"' or '\'' || (IsWhitespace(first) && Peek(1) is '"' or '\''))
        {
            return new CssToken(CssTokenKind.Function, name);
        }

        return ConsumeUrl();
    }

    // 4.3.5: from the opening quote. A newline ends the token as a bad string and is left for the next one; the end of the input ends it as a string.
    private CssToken ConsumeString(char ending)
    {
        _position++;
        _buffer.Clear();
        while (true)
        {
            int c = Peek(0);
            if (c == ending)
            {
                _position++;
                return new CssToken(CssTokenKind.String, _buffer.ToString());
            }

            if (c == Eof)
            {
                return new CssToken(CssTokenKind.String, _buffer.ToString());
            }

            if (c == '\n')
            {
                return new CssToken(CssTokenKind.BadString, _buffer.ToString());
            }

            if (c == '\\')
            {
                int next = Peek(1);
                if (next == Eof)
                {
                    _position++;
                }
                else if (next == '\n')
                {
                    _position += 2;
                }
                else
                {
                    _position++;
                    Append(ConsumeEscape());
                }

                continue;
            }

            _buffer.Append((char)c);
            _position++;
        }
    }

    // 4.3.6: after "url(" and white space, when no quote follows.
    private CssToken ConsumeUrl()
    {
        SkipWhitespace();
        _buffer.Clear();
        while (true)
        {
            int c = Peek(0);
            if (c == ')')
            {
                _position++;
                return new CssToken(CssTokenKind.Url, _buffer.ToString());
            }

            if (c == Eof)
            {
                return new CssToken(CssTokenKind.Url, _buffer.ToString());
            }

            if (IsWhitespace(c))
            {
                SkipWhitespace();
                int next = Peek(0);
                if (next == ')')
                {
                    _position++;
                    return new CssToken(CssTokenKind.Url, _buffer.ToString());
                }

                if (next == Eof)
                {
                    return new CssToken(CssTokenKind.Url, _buffer.ToString());
                }

                ConsumeBadUrlRemnants();
                return new CssToken(CssTokenKind.BadUrl);
            }

            if (c is '"' or '\'' or '(' || IsNonPrintable(c))
            {
                _position++;
                ConsumeBadUrlRemnants();
                return new CssToken(CssTokenKind.BadUrl);
            }

            if (c == '\\')
            {
                if (!IsValidEscape(c, Peek(1)))
                {
                    _position++;
                    ConsumeBadUrlRemnants();
                    return new CssToken(CssTokenKind.BadUrl);
                }

                _position++;
                Append(ConsumeEscape());
                continue;
            }

            _buffer.Append((char)c);
            _position++;
        }
    }

    // 4.3.14: up to and including the closing parenthesis, or the end of the input.
    private void ConsumeBadUrlRemnants()
    {
        while (true)
        {
            int c = Peek(0);
            if (c == ')')
            {
                _position++;
                return;
            }

            if (c == Eof)
            {
                return;
            }

            if (IsValidEscape(c, Peek(1)))
            {
                _position++;
                _ = ConsumeEscape();
            }
            else
            {
                _position++;
            }
        }
    }
}
