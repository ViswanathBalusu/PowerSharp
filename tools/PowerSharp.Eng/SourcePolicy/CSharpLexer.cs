// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.SourcePolicy;

/// <summary>Kind of a <see cref="Token"/>.</summary>
internal enum TokenKind
{
    /// <summary>An identifier or keyword, including a verbatim identifier such as <c>@class</c>.</summary>
    Identifier,

    /// <summary>One punctuation character.</summary>
    Punctuation,

    /// <summary>A number, string or character literal. The text of strings and characters is not kept.</summary>
    Literal,
}

/// <summary>One token of C# source with its 1-based line.</summary>
internal readonly struct Token
{
    public Token(TokenKind kind, string text, int line)
    {
        Kind = kind;
        Text = text;
        Line = line;
    }

    public TokenKind Kind { get; }

    public string Text { get; }

    public int Line { get; }

    public bool Is(string text)
    {
        return Kind != TokenKind.Literal && string.Equals(Text, text, StringComparison.Ordinal);
    }
}

/// <summary>The tokens of one source file plus the line facts the comment rules need.</summary>
internal sealed class LexedSource
{
    public LexedSource(List<Token> tokens, Dictionary<int, string> lineComments, HashSet<int> codeLines)
    {
        Tokens = tokens;
        LineComments = lineComments;
        CodeLines = codeLines;
    }

    /// <summary>Identifiers, punctuation and literals outside comments and string contents, in source order.</summary>
    public IReadOnlyList<Token> Tokens { get; }

    /// <summary>Text after <c>//</c> of the first line comment on each line (the leading <c>/</c> of a doc comment included).</summary>
    public IReadOnlyDictionary<int, string> LineComments { get; }

    /// <summary>Lines that hold a token or part of a literal; a line without code and with a line comment is a comment-only line.</summary>
    public IReadOnlySet<int> CodeLines { get; }
}

/// <summary>
/// A small C# lexer for the source-policy checks (T02.01.07). It tells code from comments and from the
/// contents of string and character literals: regular, verbatim, interpolated (holes are lexed as code),
/// raw (including interpolated raw with several <c>$</c>) strings, <c>//</c> and block comments, and
/// preprocessor lines. It does not build a syntax tree and never throws on malformed input.
/// </summary>
internal sealed class CSharpLexer
{
    private readonly string _text;
    private readonly List<Token> _tokens = [];
    private readonly Dictionary<int, string> _lineComments = [];
    private readonly HashSet<int> _codeLines = [];
    private int _pos;
    private int _line = 1;

    private CSharpLexer(string text)
    {
        _text = text;
    }

    /// <summary>Lexes <paramref name="text"/>.</summary>
    public static LexedSource Lex(string text)
    {
        CSharpLexer lexer = new(text);
        lexer.LexCode(false);
        return new LexedSource(lexer._tokens, lexer._lineComments, lexer._codeLines);
    }

    private static bool IsIdentifierStart(char c)
    {
        return c == '_' || char.IsLetter(c);
    }

    private static bool IsIdentifierPart(char c)
    {
        return c == '_' || char.IsLetterOrDigit(c);
    }

    private char Peek(int offset)
    {
        int index = _pos + offset;
        return index < _text.Length ? _text[index] : '\0';
    }

    private void Emit(TokenKind kind, string text, int line)
    {
        _tokens.Add(new Token(kind, text, line));
        _codeLines.Add(line);
    }

    private void MarkCodeLines(int firstLine, int lastLine)
    {
        for (int line = firstLine; line <= lastLine; line++)
        {
            _codeLines.Add(line);
        }
    }

    /// <summary>
    /// Lexes code. At top level it runs to the end of the text. In an interpolation hole it returns after
    /// the closing brace, or after the format specifier that precedes it.
    /// </summary>
    private void LexCode(bool inHole)
    {
        int braceDepth = 0;
        int parenDepth = 0;
        bool lineStart = true;

        while (_pos < _text.Length)
        {
            char c = _text[_pos];

            if (c == '\n')
            {
                _line++;
                _pos++;
                lineStart = true;
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                _pos++;
                continue;
            }

            if (c == '/' && Peek(1) == '/')
            {
                LineComment();
                continue;
            }

            if (c == '/' && Peek(1) == '*')
            {
                BlockComment();
                continue;
            }

            if (c == '#' && lineStart && !inHole)
            {
                SkipToEndOfLine();
                continue;
            }

            lineStart = false;

            if (inHole)
            {
                if (c == '{')
                {
                    braceDepth++;
                }
                else if (c == '}')
                {
                    if (braceDepth == 0)
                    {
                        _pos++;
                        return;
                    }

                    braceDepth--;
                }
                else if (c is '(' or '[')
                {
                    parenDepth++;
                }
                else if (c is ')' or ']')
                {
                    parenDepth--;
                }
                else if (c == ':' && braceDepth == 0 && parenDepth <= 0 && Peek(1) != ':' && _text[_pos - 1] != ':')
                {
                    SkipFormatSpecifier();
                    return;
                }
            }

            if (c == '"')
            {
                ReadString(0, false);
                continue;
            }

            if ((c == '$' || c == '@') && TryReadPrefixedString())
            {
                continue;
            }

            if (c == '\'' && TryReadCharLiteral())
            {
                continue;
            }

            if (IsIdentifierStart(c) || (c == '@' && IsIdentifierStart(Peek(1))))
            {
                ReadIdentifier();
                continue;
            }

            if (char.IsDigit(c))
            {
                ReadNumber();
                continue;
            }

            Emit(TokenKind.Punctuation, c.ToString(), _line);
            _pos++;
        }
    }

    private void LineComment()
    {
        int start = _pos + 2;
        int end = start;
        while (end < _text.Length && _text[end] != '\n')
        {
            end++;
        }

        _lineComments.TryAdd(_line, _text.Substring(start, end - start).TrimEnd('\r'));
        _pos = end;
    }

    private void BlockComment()
    {
        _pos += 2;
        while (_pos < _text.Length)
        {
            if (_text[_pos] == '*' && Peek(1) == '/')
            {
                _pos += 2;
                return;
            }

            if (_text[_pos] == '\n')
            {
                _line++;
            }

            _pos++;
        }
    }

    private void SkipToEndOfLine()
    {
        while (_pos < _text.Length && _text[_pos] != '\n')
        {
            _pos++;
        }
    }

    private void SkipFormatSpecifier()
    {
        while (_pos < _text.Length)
        {
            char c = _text[_pos];
            _pos++;
            if (c == '}')
            {
                return;
            }

            if (c == '\n')
            {
                _line++;
            }
        }
    }

    private void ReadIdentifier()
    {
        int start = _pos;
        if (_text[_pos] == '@')
        {
            _pos++;
        }

        while (_pos < _text.Length && IsIdentifierPart(_text[_pos]))
        {
            _pos++;
        }

        Emit(TokenKind.Identifier, _text.Substring(start, _pos - start), _line);
    }

    private void ReadNumber()
    {
        while (_pos < _text.Length && (IsIdentifierPart(_text[_pos]) || (_text[_pos] == '.' && char.IsDigit(Peek(1)))))
        {
            _pos++;
        }

        Emit(TokenKind.Literal, "0", _line);
    }

    private bool TryReadCharLiteral()
    {
        int p = _pos + 1;
        if (p >= _text.Length)
        {
            return false;
        }

        if (_text[p] == '\\')
        {
            p += 2;
            while (p < _text.Length && _text[p] != '\'' && _text[p] != '\n' && p - _pos < 12)
            {
                p++;
            }
        }
        else if (_text[p] != '\n')
        {
            p++;
            if (p < _text.Length && char.IsLowSurrogate(_text[p]))
            {
                p++;
            }
        }

        if (p < _text.Length && _text[p] == '\'')
        {
            Emit(TokenKind.Literal, "'", _line);
            _pos = p + 1;
            return true;
        }

        return false;
    }

    /// <summary>Reads a string whose prefix is a run of <c>$</c> and <c>@</c> characters; false when the run is not followed by a quote.</summary>
    private bool TryReadPrefixedString()
    {
        int p = _pos;
        int dollars = 0;
        bool verbatim = false;
        while (p < _text.Length && (_text[p] == '$' || _text[p] == '@'))
        {
            if (_text[p] == '$')
            {
                dollars++;
            }
            else
            {
                verbatim = true;
            }

            p++;
        }

        if (p >= _text.Length || _text[p] != '"')
        {
            return false;
        }

        _pos = p;
        ReadString(dollars, verbatim);
        return true;
    }

    /// <summary>Reads a string literal; <see cref="_pos"/> is at the opening quote and <paramref name="dollars"/> counts the leading <c>$</c>.</summary>
    private void ReadString(int dollars, bool verbatim)
    {
        int firstLine = _line;
        int quotes = CountRun('"');

        if (!verbatim && quotes == 2)
        {
            _pos += 2;
        }
        else if (!verbatim && quotes >= 3)
        {
            ReadRawString(quotes, dollars);
        }
        else
        {
            ReadQuotedString(dollars > 0, verbatim);
        }

        MarkCodeLines(firstLine, _line);
        Emit(TokenKind.Literal, "\"", firstLine);
    }

    private void ReadQuotedString(bool interpolated, bool verbatim)
    {
        _pos++;
        while (_pos < _text.Length)
        {
            char c = _text[_pos];
            if (c == '"')
            {
                if (verbatim && Peek(1) == '"')
                {
                    _pos += 2;
                    continue;
                }

                _pos++;
                return;
            }

            if (c == '\\' && !verbatim)
            {
                if (Peek(1) == '\n')
                {
                    _line++;
                }

                _pos += 2;
                continue;
            }

            if (c == '\n')
            {
                _line++;
                _pos++;
                if (!verbatim)
                {
                    return;
                }

                continue;
            }

            if (interpolated && c == '{')
            {
                if (Peek(1) == '{')
                {
                    _pos += 2;
                    continue;
                }

                _pos++;
                LexCode(true);
                continue;
            }

            _pos++;
        }
    }

    private void ReadRawString(int openQuotes, int dollars)
    {
        _pos += openQuotes;
        while (_pos < _text.Length)
        {
            char c = _text[_pos];
            if (c == '"')
            {
                int run = CountRun('"');
                _pos += run;
                if (run >= openQuotes)
                {
                    return;
                }

                continue;
            }

            if (c == '\n')
            {
                _line++;
                _pos++;
                continue;
            }

            if (dollars > 0 && c == '{')
            {
                int run = CountRun('{');
                _pos += run;
                if (run >= dollars)
                {
                    LexCode(true);
                    for (int i = 1; i < dollars && Peek(0) == '}'; i++)
                    {
                        _pos++;
                    }
                }

                continue;
            }

            _pos++;
        }
    }

    private int CountRun(char c)
    {
        int run = 0;
        while (Peek(run) == c)
        {
            run++;
        }

        return run;
    }
}
