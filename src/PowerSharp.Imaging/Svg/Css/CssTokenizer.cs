// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;

namespace PowerSharp.Imaging.Svg.Css;

/// <summary>The kinds of token of CSS Syntax Module Level 3, section 4.</summary>
internal enum CssTokenType : byte
{
    /// <summary>The end of the input.</summary>
    Eof,

    /// <summary>An identifier; <see cref="CssToken.Value"/> is the name with escapes resolved.</summary>
    Ident,

    /// <summary>A function name with its opening parenthesis; <see cref="CssToken.Value"/> is the name.</summary>
    Function,

    /// <summary>An at-keyword; <see cref="CssToken.Value"/> is the name without <c>@</c>.</summary>
    AtKeyword,

    /// <summary>A hash; <see cref="CssToken.Value"/> is the name without <c>#</c>, <see cref="CssToken.Flag"/> tells whether it is an identifier ("id" type).</summary>
    Hash,

    /// <summary>A string; <see cref="CssToken.Value"/> is the content with escapes resolved.</summary>
    String,

    /// <summary>A string cut by a newline.</summary>
    BadString,

    /// <summary>An unquoted <c>url(…)</c>; <see cref="CssToken.Value"/> is the content.</summary>
    Url,

    /// <summary>A malformed unquoted <c>url(…)</c>.</summary>
    BadUrl,

    /// <summary>A single character that starts no other token; <see cref="CssToken.Delim"/> is the character.</summary>
    Delim,

    /// <summary>A number; <see cref="CssToken.Number"/> is the value, <see cref="CssToken.Flag"/> tells whether it is an integer.</summary>
    Number,

    /// <summary>A number followed by <c>%</c>.</summary>
    Percentage,

    /// <summary>A number followed by a unit; <see cref="CssToken.Value"/> is the unit.</summary>
    Dimension,

    /// <summary>A run of whitespace.</summary>
    Whitespace,

    /// <summary><c>&lt;!--</c>.</summary>
    Cdo,

    /// <summary><c>--&gt;</c>.</summary>
    Cdc,

    /// <summary><c>:</c>.</summary>
    Colon,

    /// <summary><c>;</c>.</summary>
    Semicolon,

    /// <summary><c>,</c>.</summary>
    Comma,

    /// <summary><c>[</c>.</summary>
    LeftBracket,

    /// <summary><c>]</c>.</summary>
    RightBracket,

    /// <summary><c>(</c>.</summary>
    LeftParen,

    /// <summary><c>)</c>.</summary>
    RightParen,

    /// <summary><c>{</c>.</summary>
    LeftBrace,

    /// <summary><c>}</c>.</summary>
    RightBrace,
}

/// <summary>A token of CSS Syntax Module Level 3.</summary>
/// <param name="Type">The kind.</param>
/// <param name="Value">The name, string content or unit; empty for kinds that have none.</param>
/// <param name="Number">The numeric value of a number, percentage or dimension (finite).</param>
/// <param name="Delim">The character of a delimiter.</param>
/// <param name="Flag">For a hash, whether it is an identifier; for a number, whether it is written as an integer.</param>
/// <param name="Start">The offset of the first character in the preprocessed input.</param>
/// <param name="NumberEnd">For numeric tokens, the offset just after the number (before the unit or <c>%</c>).</param>
internal readonly record struct CssToken(CssTokenType Type, string Value, double Number, char Delim, bool Flag, int Start, int NumberEnd)
{
    /// <summary>Tells whether the token is a delimiter with a given character.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for that delimiter.</returns>
    internal bool IsDelim(char c)
    {
        return Type == CssTokenType.Delim && Delim == c;
    }

    /// <summary>Tells whether the token is an identifier equal to a keyword, ignoring ASCII case.</summary>
    /// <param name="keyword">The keyword in lowercase.</param>
    /// <returns><see langword="true"/> for a matching identifier.</returns>
    internal bool IsIdent(string keyword)
    {
        return Type == CssTokenType.Ident && string.Equals(Value, keyword, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// The tokenizer of CSS Syntax Module Level 3 (section 4): it preprocesses the input (newlines, NUL) and produces one token at a time,
/// skipping comments. It never fails: malformed input becomes bad-string, bad-url or delimiter tokens, as the standard says.
/// </summary>
/// <remarks>
/// The tokenizer works in one pass without recursion and allocates only the strings of names, strings and URLs, so its work and memory
/// are linear in the input, which the SVG document size limit bounds.
/// </remarks>
internal sealed class CssTokenizer
{
    private const char Eof = '\uFFFF';
    private const char Replacement = '\uFFFD';

    private readonly string _text;
    private readonly StringBuilder _builder = new();
    private int _position;
    private CssToken? _pushedBack;

    /// <summary>Initializes a tokenizer.</summary>
    /// <param name="text">The input.</param>
    internal CssTokenizer(string text)
    {
        _text = Preprocess(text);
    }

    /// <summary>Gets the preprocessed input, which the offsets of the tokens refer to.</summary>
    internal string Text => _text;

    /// <summary>Gives back the token that <see cref="Next"/> returned last, so that the next call returns it again ("reconsume").</summary>
    /// <param name="token">The token.</param>
    internal void PushBack(CssToken token)
    {
        _pushedBack = token;
    }

    /// <summary>Returns the next token (section 4.3.1); <see cref="CssTokenType.Eof"/> at the end and after it.</summary>
    /// <returns>The token.</returns>
    internal CssToken Next()
    {
        if (_pushedBack is { } pushed)
        {
            _pushedBack = null;
            return pushed;
        }

        SkipComments();
        int start = _position;
        char c = Consume();
        switch (c)
        {
            case Eof:
                _position = _text.Length;
                return Simple(CssTokenType.Eof, start);
            case ' ' or '\t' or '\n':
                while (IsWhitespace(Peek(0)))
                {
                    _position++;
                }

                return Simple(CssTokenType.Whitespace, start);
            case '"' or '\'':
                return ConsumeString(c, start);
            case '#':
                if (IsNameChar(Peek(0)) || IsValidEscape(Peek(0), Peek(1)))
                {
                    bool isId = StartsIdentifier(Peek(0), Peek(1), Peek(2));
                    string name = ConsumeName();
                    return new CssToken(CssTokenType.Hash, name, 0, '\0', isId, start, 0);
                }

                return Delimiter(c, start);
            case '(':
                return Simple(CssTokenType.LeftParen, start);
            case ')':
                return Simple(CssTokenType.RightParen, start);
            case '[':
                return Simple(CssTokenType.LeftBracket, start);
            case ']':
                return Simple(CssTokenType.RightBracket, start);
            case '{':
                return Simple(CssTokenType.LeftBrace, start);
            case '}':
                return Simple(CssTokenType.RightBrace, start);
            case ',':
                return Simple(CssTokenType.Comma, start);
            case ':':
                return Simple(CssTokenType.Colon, start);
            case ';':
                return Simple(CssTokenType.Semicolon, start);
            case '+':
                if (StartsNumber(c, Peek(0), Peek(1)))
                {
                    _position--;
                    return ConsumeNumeric(start);
                }

                return Delimiter(c, start);
            case '-':
                if (StartsNumber(c, Peek(0), Peek(1)))
                {
                    _position--;
                    return ConsumeNumeric(start);
                }

                if (Peek(0) == '-' && Peek(1) == '>')
                {
                    _position += 2;
                    return Simple(CssTokenType.Cdc, start);
                }

                if (StartsIdentifier(c, Peek(0), Peek(1)))
                {
                    _position--;
                    return ConsumeIdentLike(start);
                }

                return Delimiter(c, start);
            case '.':
                if (StartsNumber(c, Peek(0), Peek(1)))
                {
                    _position--;
                    return ConsumeNumeric(start);
                }

                return Delimiter(c, start);
            case '<':
                if (Peek(0) == '!' && Peek(1) == '-' && Peek(2) == '-')
                {
                    _position += 3;
                    return Simple(CssTokenType.Cdo, start);
                }

                return Delimiter(c, start);
            case '@':
                if (StartsIdentifier(Peek(0), Peek(1), Peek(2)))
                {
                    return new CssToken(CssTokenType.AtKeyword, ConsumeName(), 0, '\0', false, start, 0);
                }

                return Delimiter(c, start);
            case '\\':
                if (IsValidEscape(c, Peek(0)))
                {
                    _position--;
                    return ConsumeIdentLike(start);
                }

                return Delimiter(c, start);
            default:
                if (char.IsAsciiDigit(c))
                {
                    _position--;
                    return ConsumeNumeric(start);
                }

                if (IsNameStart(c))
                {
                    _position--;
                    return ConsumeIdentLike(start);
                }

                return Delimiter(c, start);
        }
    }

    /// <summary>Tells whether a character is CSS whitespace after preprocessing.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for space, tab and newline.</returns>
    internal static bool IsWhitespace(char c)
    {
        return c is ' ' or '\t' or '\n';
    }

    private static string Preprocess(string text)
    {
        // Section 3.3: CR LF, CR and FF become LF; NUL becomes U+FFFD.
        if (text.AsSpan().IndexOfAny("\r\f\0") < 0)
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            switch (c)
            {
                case '\r':
                    builder.Append('\n');
                    if (i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }

                    break;
                case '\f':
                    builder.Append('\n');
                    break;
                case '\0':
                    builder.Append(Replacement);
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        return builder.ToString();
    }

    private static bool IsNameStart(char c)
    {
        return char.IsAsciiLetter(c) || c == '_' || (c >= '\u0080' && c != Eof);
    }

    private static bool IsNameChar(char c)
    {
        return IsNameStart(c) || char.IsAsciiDigit(c) || c == '-';
    }

    private static bool IsValidEscape(char first, char second)
    {
        return first == '\\' && second != '\n' && second != Eof;
    }

    private static bool StartsIdentifier(char first, char second, char third)
    {
        return first switch
        {
            '-' => IsNameStart(second) || second == '-' || IsValidEscape(second, third),
            '\\' => IsValidEscape(first, second),
            _ => IsNameStart(first),
        };
    }

    private static bool StartsNumber(char first, char second, char third)
    {
        return first switch
        {
            '+' or '-' => char.IsAsciiDigit(second) || (second == '.' && char.IsAsciiDigit(third)),
            '.' => char.IsAsciiDigit(second),
            _ => char.IsAsciiDigit(first),
        };
    }

    private static CssToken Simple(CssTokenType type, int start)
    {
        return new CssToken(type, string.Empty, 0, '\0', false, start, 0);
    }

    private static CssToken Delimiter(char c, int start)
    {
        return new CssToken(CssTokenType.Delim, string.Empty, 0, c, false, start, 0);
    }

    private char Peek(int offset)
    {
        int index = _position + offset;
        return index < _text.Length ? _text[index] : Eof;
    }

    private char Consume()
    {
        return _position < _text.Length ? _text[_position++] : Eof;
    }

    private void SkipComments()
    {
        while (Peek(0) == '/' && Peek(1) == '*')
        {
            int end = _text.IndexOf("*/", _position + 2, StringComparison.Ordinal);
            _position = end < 0 ? _text.Length : end + 2;
        }
    }

    /// <summary>Consumes an escaped code point after the backslash (section 4.3.7) and appends it.</summary>
    private void ConsumeEscape(StringBuilder builder)
    {
        char c = Consume();
        if (c == Eof)
        {
            builder.Append(Replacement);
            return;
        }

        if (!char.IsAsciiHexDigit(c))
        {
            builder.Append(c);
            return;
        }

        int value = HexValue(c);
        for (int i = 0; i < 5 && char.IsAsciiHexDigit(Peek(0)); i++)
        {
            value = (value << 4) | HexValue(Consume());
        }

        if (IsWhitespace(Peek(0)))
        {
            _position++;
        }

        if (value == 0 || (value >= 0xD800 && value <= 0xDFFF) || value > 0x10FFFF)
        {
            builder.Append(Replacement);
        }
        else
        {
            builder.Append(char.ConvertFromUtf32(value));
        }
    }

    private static int HexValue(char c)
    {
        return c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;
    }

    /// <summary>Consumes a name (section 4.3.12).</summary>
    private string ConsumeName()
    {
        int start = _position;
        while (IsNameChar(Peek(0)))
        {
            _position++;
        }

        if (Peek(0) != '\\' || !IsValidEscape(Peek(0), Peek(1)))
        {
            return _text.Substring(start, _position - start);
        }

        _builder.Clear();
        _builder.Append(_text, start, _position - start);
        while (true)
        {
            char c = Peek(0);
            if (IsNameChar(c))
            {
                _builder.Append(c);
                _position++;
            }
            else if (IsValidEscape(c, Peek(1)))
            {
                _position++;
                ConsumeEscape(_builder);
            }
            else
            {
                return _builder.ToString();
            }
        }
    }

    /// <summary>Consumes a numeric token (section 4.3.3).</summary>
    private CssToken ConsumeNumeric(int start)
    {
        bool isInteger = true;
        if (Peek(0) is '+' or '-')
        {
            _position++;
        }

        while (char.IsAsciiDigit(Peek(0)))
        {
            _position++;
        }

        if (Peek(0) == '.' && char.IsAsciiDigit(Peek(1)))
        {
            isInteger = false;
            _position += 2;
            while (char.IsAsciiDigit(Peek(0)))
            {
                _position++;
            }
        }

        if (Peek(0) is 'e' or 'E')
        {
            int skip = Peek(1) is '+' or '-' ? 2 : 1;
            if (char.IsAsciiDigit(Peek(skip)))
            {
                isInteger = false;
                _position += skip + 1;
                while (char.IsAsciiDigit(Peek(0)))
                {
                    _position++;
                }
            }
        }

        int numberEnd = _position;
        double value = double.Parse(_text.AsSpan(start, numberEnd - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        if (double.IsInfinity(value))
        {
            value = double.IsPositiveInfinity(value) ? double.MaxValue : double.MinValue;
        }

        if (StartsIdentifier(Peek(0), Peek(1), Peek(2)))
        {
            string unit = ConsumeName();
            return new CssToken(CssTokenType.Dimension, unit, value, '\0', isInteger, start, numberEnd);
        }

        if (Peek(0) == '%')
        {
            _position++;
            return new CssToken(CssTokenType.Percentage, string.Empty, value, '\0', isInteger, start, numberEnd);
        }

        return new CssToken(CssTokenType.Number, string.Empty, value, '\0', isInteger, start, numberEnd);
    }

    /// <summary>Consumes an ident-like token: identifier, function or URL (section 4.3.4).</summary>
    private CssToken ConsumeIdentLike(int start)
    {
        string name = ConsumeName();
        if (Peek(0) != '(')
        {
            return new CssToken(CssTokenType.Ident, name, 0, '\0', false, start, 0);
        }

        _position++;
        if (!string.Equals(name, "url", StringComparison.OrdinalIgnoreCase))
        {
            return new CssToken(CssTokenType.Function, name, 0, '\0', false, start, 0);
        }

        while (IsWhitespace(Peek(0)) && IsWhitespace(Peek(1)))
        {
            _position++;
        }

        char next = IsWhitespace(Peek(0)) ? Peek(1) : Peek(0);
        if (next is '"' or '\'')
        {
            return new CssToken(CssTokenType.Function, name, 0, '\0', false, start, 0);
        }

        return ConsumeUrl(start);
    }

    /// <summary>Consumes an unquoted URL after <c>url(</c> (section 4.3.6).</summary>
    private CssToken ConsumeUrl(int start)
    {
        _builder.Clear();
        while (IsWhitespace(Peek(0)))
        {
            _position++;
        }

        while (true)
        {
            char c = Consume();
            switch (c)
            {
                case ')' or Eof:
                    return new CssToken(CssTokenType.Url, _builder.ToString(), 0, '\0', false, start, 0);
                case ' ' or '\t' or '\n':
                    while (IsWhitespace(Peek(0)))
                    {
                        _position++;
                    }

                    if (Peek(0) is ')' or Eof)
                    {
                        _position = Math.Min(_position + 1, _text.Length);
                        return new CssToken(CssTokenType.Url, _builder.ToString(), 0, '\0', false, start, 0);
                    }

                    return ConsumeBadUrl(start);
                case '"' or '\'' or '(' or '\u007F' or (>= '\0' and <= '\u0008') or '\u000B' or (>= '\u000E' and <= '\u001F'):
                    return ConsumeBadUrl(start);
                case '\\':
                    if (IsValidEscape(c, Peek(0)))
                    {
                        ConsumeEscape(_builder);
                        break;
                    }

                    return ConsumeBadUrl(start);
                default:
                    _builder.Append(c);
                    break;
            }
        }
    }

    /// <summary>Consumes the remnants of a bad URL (section 4.3.14).</summary>
    private CssToken ConsumeBadUrl(int start)
    {
        while (true)
        {
            char c = Consume();
            if (c is ')' or Eof)
            {
                return Simple(CssTokenType.BadUrl, start);
            }

            if (IsValidEscape(c, Peek(0)))
            {
                // The escaped character is skipped, so that an escaped ')' does not end the URL.
                _position++;
            }
        }
    }

    /// <summary>Consumes a string after its opening quote (section 4.3.5).</summary>
    private CssToken ConsumeString(char quote, int start)
    {
        _builder.Clear();
        while (true)
        {
            char c = Consume();
            if (c == quote || c == Eof)
            {
                return new CssToken(CssTokenType.String, _builder.ToString(), 0, '\0', false, start, 0);
            }

            if (c == '\n')
            {
                _position--;
                return Simple(CssTokenType.BadString, start);
            }

            if (c == '\\')
            {
                char next = Peek(0);
                if (next == Eof)
                {
                    continue;
                }

                if (next == '\n')
                {
                    _position++;
                    continue;
                }

                ConsumeEscape(_builder);
                continue;
            }

            _builder.Append(c);
        }
    }
}
