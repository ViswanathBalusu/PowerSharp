// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;

namespace PowerSharp.Binding.Expressions;

/// <summary>The kinds of lexical token.</summary>
internal enum BindingTokenKind
{
    /// <summary>Literal text outside tags (text mode only).</summary>
    Text,

    /// <summary>The tag opener <c>{{</c>.</summary>
    OpenBraces,

    /// <summary>The tag closer <c>}}</c>.</summary>
    CloseBraces,

    /// <summary><c>#</c>.</summary>
    Hash,

    /// <summary><c>/</c>.</summary>
    Slash,

    /// <summary><c>|</c>.</summary>
    Pipe,

    /// <summary><c>.</c>.</summary>
    Dot,

    /// <summary>The parent step <c>../</c>.</summary>
    ParentStep,

    /// <summary><c>[</c>.</summary>
    LeftBracket,

    /// <summary><c>]</c>.</summary>
    RightBracket,

    /// <summary><c>(</c>.</summary>
    LeftParen,

    /// <summary><c>)</c>.</summary>
    RightParen,

    /// <summary><c>,</c>.</summary>
    Comma,

    /// <summary>An identifier; <see cref="BindingToken.Text"/> is the name.</summary>
    Identifier,

    /// <summary>A loop variable such as <c>@index</c>; <see cref="BindingToken.Text"/> is the name without the <c>@</c>.</summary>
    LoopVariable,

    /// <summary>A quoted string; <see cref="BindingToken.Text"/> is the unescaped value.</summary>
    String,

    /// <summary>A number; <see cref="BindingToken.Text"/> is the lexeme.</summary>
    Number,

    /// <summary>The end of the input.</summary>
    EndOfInput,

    /// <summary>A character that starts no token; <see cref="BindingToken.Text"/> is its display form.</summary>
    Unknown,
}

/// <summary>A lexical token with its source position.</summary>
internal readonly struct BindingToken
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="kind">The token kind.</param>
    /// <param name="offset">The source offset.</param>
    /// <param name="length">The source length.</param>
    /// <param name="text">The token payload, see <see cref="BindingTokenKind"/>.</param>
    public BindingToken(BindingTokenKind kind, int offset, int length, string text)
    {
        Kind = kind;
        Offset = offset;
        Length = length;
        Text = text;
    }

    /// <summary>Gets the token kind.</summary>
    public BindingTokenKind Kind { get; }

    /// <summary>Gets the source offset.</summary>
    public int Offset { get; }

    /// <summary>Gets the source length in UTF-16 code units.</summary>
    public int Length { get; }

    /// <summary>Gets the offset just after the token.</summary>
    public int End => Offset + Length;

    /// <summary>Gets the payload: the name, the unescaped string, the number lexeme or the display form of an unknown character.</summary>
    public string Text { get; }
}

/// <summary>
/// The lexer of the binding language (T40.06.01). It has two modes that the parser selects: <see cref="ReadText"/>
/// reads literal text up to the next unescaped <c>{{</c>, and <see cref="Next"/> reads the tokens inside a tag.
/// Offsets are zero-based UTF-16 code unit indexes. The lexer throws <see cref="BindingSyntaxException"/> only for
/// malformed strings; everything else it cannot read becomes <see cref="BindingTokenKind.Unknown"/>.
/// </summary>
internal sealed class BindingLexer
{
    private readonly string _text;
    private int _position;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="text">The text to scan.</param>
    public BindingLexer(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _text = text;
    }

    /// <summary>Gets the offset of the next unread character.</summary>
    public int Position => _position;

    /// <summary>Gets a value indicating whether all input was read.</summary>
    public bool AtEnd => _position >= _text.Length;

    /// <summary>Gets a value indicating whether the next characters are an (unescaped) tag opener.</summary>
    public bool AtTagStart => IsOpenBraces(_position);

    /// <summary>Gets a value indicating whether <paramref name="c"/> can start an identifier.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for a letter or an underscore.</returns>
    internal static bool IsIdentifierStart(char c)
    {
        return c == '_' || char.IsLetter(c);
    }

    /// <summary>Gets a value indicating whether <paramref name="c"/> can continue an identifier.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for a letter, a decimal digit or an underscore.</returns>
    internal static bool IsIdentifierPart(char c)
    {
        return c == '_' || char.IsLetterOrDigit(c);
    }

    /// <summary>Gets a value indicating whether <paramref name="value"/> is spelled like an identifier.</summary>
    /// <param name="value">The text to test.</param>
    /// <returns><see langword="true"/> when the text lexes as one identifier.</returns>
    internal static bool IsIdentifier(string value)
    {
        if (value.Length == 0 || !IsIdentifierStart(value[0]))
        {
            return false;
        }

        for (int i = 1; i < value.Length; i++)
        {
            if (!IsIdentifierPart(value[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Reads literal text up to the next unescaped <c>{{</c> or the end of the input. <c>\{{</c> becomes <c>{{</c>;
    /// a backslash anywhere else is literal. Must not be called when <see cref="AtTagStart"/> is true.
    /// </summary>
    /// <returns>A <see cref="BindingTokenKind.Text"/> token with the unescaped text.</returns>
    public BindingToken ReadText()
    {
        int start = _position;
        int literalStart = start;
        int i = start;
        StringBuilder? builder = null;
        while (i < _text.Length)
        {
            char c = _text[i];
            if (c == '\\' && IsOpenBraces(i + 1))
            {
                builder ??= new StringBuilder();
                builder.Append(_text, literalStart, i - literalStart).Append("{{");
                i += 3;
                literalStart = i;
            }
            else if (c == '{' && IsOpenBraces(i))
            {
                break;
            }
            else
            {
                i++;
            }
        }

        string value = builder is null
            ? _text.Substring(start, i - start)
            : builder.Append(_text, literalStart, i - literalStart).ToString();
        _position = i;
        return new BindingToken(BindingTokenKind.Text, start, i - start, value);
    }

    /// <summary>Reads the next token inside a tag, skipping white space.</summary>
    /// <returns>The token; <see cref="BindingTokenKind.EndOfInput"/> at the end.</returns>
    /// <exception cref="BindingSyntaxException">A string is unterminated or has an unknown escape.</exception>
    public BindingToken Next()
    {
        while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
        {
            _position++;
        }

        if (_position >= _text.Length)
        {
            return new BindingToken(BindingTokenKind.EndOfInput, _text.Length, 0, string.Empty);
        }

        int start = _position;
        char c = _text[start];
        switch (c)
        {
            case '{' when IsOpenBraces(start):
                return Single(BindingTokenKind.OpenBraces, 2);
            case '}' when start + 1 < _text.Length && _text[start + 1] == '}':
                return Single(BindingTokenKind.CloseBraces, 2);
            case '#':
                return Single(BindingTokenKind.Hash, 1);
            case '/':
                return Single(BindingTokenKind.Slash, 1);
            case '|':
                return Single(BindingTokenKind.Pipe, 1);
            case '[':
                return Single(BindingTokenKind.LeftBracket, 1);
            case ']':
                return Single(BindingTokenKind.RightBracket, 1);
            case '(':
                return Single(BindingTokenKind.LeftParen, 1);
            case ')':
                return Single(BindingTokenKind.RightParen, 1);
            case ',':
                return Single(BindingTokenKind.Comma, 1);
            case '.':
                return ReadDot(start);
            case '@':
                return ReadLoopVariable(start);
            case '"':
            case '\'':
                return ReadString(start, c);
        }

        if (IsAsciiDigit(c) || (c == '-' && start + 1 < _text.Length && IsAsciiDigit(_text[start + 1])))
        {
            return ReadNumber(start);
        }

        if (IsIdentifierStart(c))
        {
            int end = start + 1;
            while (end < _text.Length && IsIdentifierPart(_text[end]))
            {
                end++;
            }

            _position = end;
            return new BindingToken(BindingTokenKind.Identifier, start, end - start, _text.Substring(start, end - start));
        }

        return ReadUnknown(start);
    }

    private static bool IsAsciiDigit(char c)
    {
        return c is >= '0' and <= '9';
    }

    private bool IsOpenBraces(int index)
    {
        return index >= 0 && index + 1 < _text.Length && _text[index] == '{' && _text[index + 1] == '{';
    }

    private BindingToken Single(BindingTokenKind kind, int length)
    {
        int start = _position;
        _position += length;
        return new BindingToken(kind, start, length, string.Empty);
    }

    private BindingToken ReadDot(int start)
    {
        if (start + 1 < _text.Length && _text[start + 1] == '.')
        {
            if (start + 2 < _text.Length && _text[start + 2] == '/')
            {
                _position = start + 3;
                return new BindingToken(BindingTokenKind.ParentStep, start, 3, string.Empty);
            }

            _position = start + 2;
            return new BindingToken(BindingTokenKind.Unknown, start, 2, "'..'");
        }

        return Single(BindingTokenKind.Dot, 1);
    }

    private BindingToken ReadLoopVariable(int start)
    {
        int end = start + 1;
        while (end < _text.Length && IsIdentifierPart(_text[end]))
        {
            end++;
        }

        if (end == start + 1)
        {
            _position = end;
            return new BindingToken(BindingTokenKind.Unknown, start, 1, "'@'");
        }

        _position = end;
        return new BindingToken(BindingTokenKind.LoopVariable, start, end - start, _text.Substring(start + 1, end - start - 1));
    }

    private BindingToken ReadNumber(int start)
    {
        int end = start;
        if (_text[end] == '-')
        {
            end++;
        }

        while (end < _text.Length && IsAsciiDigit(_text[end]))
        {
            end++;
        }

        if (end + 1 < _text.Length && _text[end] == '.' && IsAsciiDigit(_text[end + 1]))
        {
            end++;
            while (end < _text.Length && IsAsciiDigit(_text[end]))
            {
                end++;
            }
        }

        _position = end;
        return new BindingToken(BindingTokenKind.Number, start, end - start, _text.Substring(start, end - start));
    }

    private BindingToken ReadString(int start, char quote)
    {
        var builder = new StringBuilder();
        int i = start + 1;
        while (true)
        {
            if (i >= _text.Length)
            {
                throw new BindingSyntaxException(_text.Length, "the closing quote " + (quote == '"' ? "'\"'" : "\"'\""), "end of input", start);
            }

            char c = _text[i];
            if (c == quote)
            {
                i++;
                break;
            }

            if (c == '\\')
            {
                if (i + 1 >= _text.Length)
                {
                    throw new BindingSyntaxException(_text.Length, "the closing quote " + (quote == '"' ? "'\"'" : "\"'\""), "end of input", start);
                }

                char escaped = _text[i + 1];
                if (escaped is not ('\\' or '"' or '\''))
                {
                    throw new BindingSyntaxException(i, "an escape sequence (\\\\, \\\" or \\')", "the escape " + DescribeEscape(escaped), start);
                }

                builder.Append(escaped);
                i += 2;
            }
            else
            {
                builder.Append(c);
                i++;
            }
        }

        _position = i;
        return new BindingToken(BindingTokenKind.String, start, i - start, builder.ToString());
    }

    private BindingToken ReadUnknown(int start)
    {
        char c = _text[start];
        int length = 1;
        string display;
        if (char.IsHighSurrogate(c) && start + 1 < _text.Length && char.IsLowSurrogate(_text[start + 1]))
        {
            length = 2;
            display = string.Concat("'", _text.AsSpan(start, 2), "'");
        }
        else if (char.IsSurrogate(c) || char.IsControl(c))
        {
            display = string.Create(CultureInfo.InvariantCulture, $"U+{(int)c:X4}");
        }
        else
        {
            display = "'" + c + "'";
        }

        _position = start + length;
        return new BindingToken(BindingTokenKind.Unknown, start, length, display);
    }

    private static string DescribeEscape(char escaped)
    {
        if (char.IsSurrogate(escaped) || char.IsControl(escaped))
        {
            return string.Create(CultureInfo.InvariantCulture, $"'\\' followed by U+{(int)escaped:X4}");
        }

        return "'\\" + escaped + "'";
    }
}
