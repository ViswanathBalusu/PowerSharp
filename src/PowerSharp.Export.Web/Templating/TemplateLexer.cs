// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Globalization;

namespace PowerSharp.Export.Web.Templating;

/// <summary>The kinds of token of the template language.</summary>
internal enum TemplateTokenKind
{
    /// <summary>Literal text between tags; <see cref="TemplateToken.Text"/> is the text.</summary>
    Text = 0,

    /// <summary>A comment <c>{{! ... }}</c>; <see cref="TemplateToken.Text"/> is the text after the <c>!</c>.</summary>
    Comment = 1,

    /// <summary><c>{{path}}</c> or <c>{{helper path}}</c>; <see cref="TemplateToken.Path"/> and <see cref="TemplateToken.Helper"/> are set.</summary>
    Value = 2,

    /// <summary><c>{{{path}}}</c>; <see cref="TemplateToken.Path"/> is set.</summary>
    RawValue = 3,

    /// <summary><c>{{#each path}}</c>, <c>{{#if path}}</c>, <c>{{#with path}}</c> or <c>{{^path}}</c>; <see cref="TemplateToken.SectionKind"/> and <see cref="TemplateToken.Path"/> are set.</summary>
    SectionOpen = 4,

    /// <summary><c>{{else}}</c>.</summary>
    Else = 5,

    /// <summary><c>{{/each}}</c>, <c>{{/if}}</c> or <c>{{/with}}</c>; <see cref="TemplateToken.SectionKind"/> is <see cref="TemplateSectionKind.Each"/>, <see cref="TemplateSectionKind.If"/> or <see cref="TemplateSectionKind.With"/>.</summary>
    SectionClose = 6,

    /// <summary><c>{{&gt; name}}</c>; <see cref="TemplateToken.Text"/> is the name.</summary>
    Partial = 7,
}

/// <summary>One token of a template: a run of text or one whole tag.</summary>
/// <param name="Kind">The kind of token.</param>
/// <param name="Position">Where the token starts: the first character of the text, or the opening <c>{{</c> of the tag.</param>
/// <param name="Text">The text of a text or comment token, or the name of a partial; otherwise <see cref="string.Empty"/>.</param>
/// <param name="Path">The path of a value, raw value or section-open token; otherwise <see langword="null"/>.</param>
/// <param name="Helper">The helper of a value token.</param>
/// <param name="SectionKind">The section of a section-open or section-close token.</param>
internal readonly record struct TemplateToken(
    TemplateTokenKind Kind,
    TemplatePosition Position,
    string Text,
    TemplatePath? Path,
    TemplateHelper Helper,
    TemplateSectionKind SectionKind);

/// <summary>What <see cref="TemplateLexer.Next"/> found.</summary>
internal enum TemplateLexStatus
{
    /// <summary>A token was read.</summary>
    Token = 0,

    /// <summary>The end of the template.</summary>
    End = 1,

    /// <summary>The template is malformed; the error says where and why. The lexer cannot go on.</summary>
    Error = 2,
}

/// <summary>
/// The lexer of the template language (spec 30 section 6.9): it reads a template as runs of text and tags, one token per call, and checks the
/// grammar of each tag, so that a token is always well formed. It never recurses, never reads past the end of the text, takes time linear in
/// the length of the text and stops at the first error.
/// </summary>
/// <remarks>
/// <para>
/// Choices where the EBNF of the spec is silent: <c>ws</c> is space, tab, CR and LF (a tag can span lines); names and the keywords of tags
/// use ASCII letters and digits only; the keyword of <c>#</c>, <c>/</c> is read as a whole word, so <c>{{#eachitems}}</c> is an unknown section;
/// a helper name followed by <c>.</c>, or alone in a tag, is a path that starts with that name (<c>{{json.x}}</c>, <c>{{url}}</c>); <c>^</c> and
/// <c>/</c> take no white space before the path or keyword; the tag ends at the first <c>}}</c> after its content (a comment ends at the first
/// <c>}}</c> after <c>!</c>), and a <c>{{{</c> tag ends with <c>}}}</c>; the text <c>{{</c> cannot be written literally.
/// </para>
/// <para>Lines end with LF, CR LF or a lone CR; the column counts UTF-16 code units from 1.</para>
/// </remarks>
internal sealed class TemplateLexer
{
    private const string Open = "{{";

    private readonly string _key;
    private readonly string _text;
    private int _offset;
    private int _line = 1;
    private int _column = 1;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="key">The template key, which the errors carry.</param>
    /// <param name="text">The template text.</param>
    public TemplateLexer(string key, string text)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(text);
        _key = key;
        _text = text;
    }

    /// <summary>Reads the next token.</summary>
    /// <param name="token">The token, when the result is <see cref="TemplateLexStatus.Token"/>.</param>
    /// <param name="error">The error, when the result is <see cref="TemplateLexStatus.Error"/>.</param>
    /// <returns>What was found.</returns>
    public TemplateLexStatus Next(out TemplateToken token, out TemplateSyntaxError? error)
    {
        token = default;
        error = null;
        if (_offset >= _text.Length)
        {
            return TemplateLexStatus.End;
        }

        TemplatePosition start = Here();
        if (_text.AsSpan(_offset).StartsWith(Open, StringComparison.Ordinal))
        {
            return ReadTag(start, out token, out error);
        }

        int next = _text.IndexOf(Open, _offset, StringComparison.Ordinal);
        int end = next < 0 ? _text.Length : next;
        string run = _text[_offset..end];
        Advance(end - _offset);
        token = new TemplateToken(TemplateTokenKind.Text, start, run, null, TemplateHelper.None, TemplateSectionKind.Each);
        return TemplateLexStatus.Token;
    }

    // ------------------------------------------------------------------ tags

    private TemplateLexStatus ReadTag(TemplatePosition start, out TemplateToken token, out TemplateSyntaxError? error)
    {
        token = default;
        Advance(2);
        bool raw = Peek() == '{';
        if (raw)
        {
            Advance(1);
        }

        SkipWhiteSpace();
        if (raw)
        {
            return ReadRawValue(start, out token, out error);
        }

        char c = Peek();
        switch (c)
        {
            case '!':
                return ReadComment(start, out token, out error);
            case '#':
                Advance(1);
                return ReadSectionOpen(start, out token, out error);
            case '^':
                Advance(1);
                return ReadInverted(start, out token, out error);
            case '/':
                Advance(1);
                return ReadSectionClose(start, out token, out error);
            case '>':
                Advance(1);
                return ReadPartial(start, out token, out error);
            default:
                return ReadValueOrElse(start, out token, out error);
        }
    }

    private TemplateLexStatus ReadComment(TemplatePosition start, out TemplateToken token, out TemplateSyntaxError? error)
    {
        token = default;
        Advance(1);
        int close = _text.IndexOf("}}", _offset, StringComparison.Ordinal);
        if (close < 0)
        {
            error = Fail(start, "The comment is not closed: expected '}}' after the comment text.");
            return TemplateLexStatus.Error;
        }

        string text = _text[_offset..close];
        Advance(close - _offset);
        Advance(2);
        token = new TemplateToken(TemplateTokenKind.Comment, start, text, null, TemplateHelper.None, TemplateSectionKind.Each);
        error = null;
        return TemplateLexStatus.Token;
    }

    private TemplateLexStatus ReadRawValue(TemplatePosition start, out TemplateToken token, out TemplateSyntaxError? error)
    {
        token = default;
        TemplatePath? path = ReadPath(out error);
        if (path is null)
        {
            return TemplateLexStatus.Error;
        }

        SkipWhiteSpace();
        if (!_text.AsSpan(_offset).StartsWith("}}}", StringComparison.Ordinal))
        {
            error = FailHere("Expected '}}}' to end the tag but found " + DescribeHere() + ".");
            return TemplateLexStatus.Error;
        }

        Advance(3);
        token = new TemplateToken(TemplateTokenKind.RawValue, start, string.Empty, path, TemplateHelper.None, TemplateSectionKind.Each);
        return TemplateLexStatus.Token;
    }

    private TemplateLexStatus ReadSectionOpen(TemplatePosition start, out TemplateToken token, out TemplateSyntaxError? error)
    {
        token = default;
        TemplatePosition wordStart = Here();
        string word = ReadWord();
        TemplateSectionKind kind;
        if (string.Equals(word, "each", StringComparison.Ordinal))
        {
            kind = TemplateSectionKind.Each;
        }
        else if (string.Equals(word, "if", StringComparison.Ordinal))
        {
            kind = TemplateSectionKind.If;
        }
        else if (string.Equals(word, "with", StringComparison.Ordinal))
        {
            kind = TemplateSectionKind.With;
        }
        else
        {
            error = Fail(wordStart, "Expected 'each', 'if' or 'with' after '#' but found " + Quote(word, DescribeHere()) + ".");
            return TemplateLexStatus.Error;
        }

        SkipWhiteSpace();
        TemplatePath? path = ReadPath(out error);
        if (path is null)
        {
            return TemplateLexStatus.Error;
        }

        if (!ReadClose(out error))
        {
            return TemplateLexStatus.Error;
        }

        token = new TemplateToken(TemplateTokenKind.SectionOpen, start, string.Empty, path, TemplateHelper.None, kind);
        return TemplateLexStatus.Token;
    }

    private TemplateLexStatus ReadInverted(TemplatePosition start, out TemplateToken token, out TemplateSyntaxError? error)
    {
        token = default;
        TemplatePath? path = ReadPath(out error);
        if (path is null)
        {
            return TemplateLexStatus.Error;
        }

        if (!ReadClose(out error))
        {
            return TemplateLexStatus.Error;
        }

        token = new TemplateToken(TemplateTokenKind.SectionOpen, start, string.Empty, path, TemplateHelper.None, TemplateSectionKind.Inverted);
        return TemplateLexStatus.Token;
    }

    private TemplateLexStatus ReadSectionClose(TemplatePosition start, out TemplateToken token, out TemplateSyntaxError? error)
    {
        token = default;
        TemplatePosition wordStart = Here();
        string word = ReadWord();
        TemplateSectionKind kind;
        if (string.Equals(word, "each", StringComparison.Ordinal))
        {
            kind = TemplateSectionKind.Each;
        }
        else if (string.Equals(word, "if", StringComparison.Ordinal))
        {
            kind = TemplateSectionKind.If;
        }
        else if (string.Equals(word, "with", StringComparison.Ordinal))
        {
            kind = TemplateSectionKind.With;
        }
        else
        {
            error = Fail(wordStart, "Expected 'each', 'if' or 'with' after '/' but found " + Quote(word, DescribeHere()) + ".");
            return TemplateLexStatus.Error;
        }

        if (!ReadClose(out error))
        {
            return TemplateLexStatus.Error;
        }

        token = new TemplateToken(TemplateTokenKind.SectionClose, start, string.Empty, null, TemplateHelper.None, kind);
        return TemplateLexStatus.Token;
    }

    private TemplateLexStatus ReadPartial(TemplatePosition start, out TemplateToken token, out TemplateSyntaxError? error)
    {
        token = default;
        SkipWhiteSpace();
        TemplatePosition nameStart = Here();
        string? name = ReadName();
        if (name is null)
        {
            error = Fail(nameStart, "Expected the name of a partial after '>' but found " + DescribeHere() + ".");
            return TemplateLexStatus.Error;
        }

        if (!ReadClose(out error))
        {
            return TemplateLexStatus.Error;
        }

        token = new TemplateToken(TemplateTokenKind.Partial, start, name, null, TemplateHelper.None, TemplateSectionKind.Each);
        return TemplateLexStatus.Token;
    }

    // {{path}}, {{helper path}} and {{else}}: all start with a path or a word, so the three are told apart after the first word.
    private TemplateLexStatus ReadValueOrElse(TemplatePosition start, out TemplateToken token, out TemplateSyntaxError? error)
    {
        token = default;
        char c = Peek();
        if (c is '@' or '.' || IsLetter(c))
        {
            State saved = Save();
            string word = c is '@' or '.' ? string.Empty : ReadName() ?? string.Empty;
            TemplateHelper helper = HelperOf(word);
            if (string.Equals(word, "else", StringComparison.Ordinal) && Peek() != '.')
            {
                SkipWhiteSpace();
                if (_text.AsSpan(_offset).StartsWith("}}", StringComparison.Ordinal))
                {
                    Advance(2);
                    token = new TemplateToken(TemplateTokenKind.Else, start, string.Empty, null, TemplateHelper.None, TemplateSectionKind.Each);
                    error = null;
                    return TemplateLexStatus.Token;
                }

                error = FailHere("Expected '}}' after 'else' but found " + DescribeHere() + ".");
                return TemplateLexStatus.Error;
            }

            if (helper != TemplateHelper.None && Peek() != '.')
            {
                SkipWhiteSpace();
                if (!_text.AsSpan(_offset).StartsWith("}}", StringComparison.Ordinal))
                {
                    return ReadHelperCall(start, helper, out token, out error);
                }
            }

            Restore(saved);
        }

        TemplatePath? path = ReadPath(out error);
        if (path is null)
        {
            return TemplateLexStatus.Error;
        }

        if (!ReadClose(out error))
        {
            return TemplateLexStatus.Error;
        }

        token = new TemplateToken(TemplateTokenKind.Value, start, string.Empty, path, TemplateHelper.None, TemplateSectionKind.Each);
        return TemplateLexStatus.Token;
    }

    private TemplateLexStatus ReadHelperCall(TemplatePosition start, TemplateHelper helper, out TemplateToken token, out TemplateSyntaxError? error)
    {
        token = default;
        TemplatePath? path = ReadPath(out error);
        if (path is null)
        {
            return TemplateLexStatus.Error;
        }

        if (!ReadClose(out error))
        {
            return TemplateLexStatus.Error;
        }

        token = new TemplateToken(TemplateTokenKind.Value, start, string.Empty, path, helper, TemplateSectionKind.Each);
        return TemplateLexStatus.Token;
    }

    private static TemplateHelper HelperOf(string word)
    {
        return word switch
        {
            "json" => TemplateHelper.Json,
            "url" => TemplateHelper.Url,
            "css" => TemplateHelper.Css,
            "resource" => TemplateHelper.Resource,
            _ => TemplateHelper.None,
        };
    }

    // ------------------------------------------------------------------ paths and names

    // path = "this" | "@index" | "@first" | "@last" | "@global." name | "@local." name | [ "../" ] name { "." name } ;
    private TemplatePath? ReadPath(out TemplateSyntaxError? error)
    {
        error = null;
        TemplatePosition start = Here();
        char c = Peek();
        if (c == '@')
        {
            return ReadSpecialPath(start, out error);
        }

        TemplatePathRoot root = TemplatePathRoot.Current;
        if (c == '.')
        {
            if (!_text.AsSpan(_offset).StartsWith("../", StringComparison.Ordinal))
            {
                error = Fail(start, "Expected a path but found '.'; a parent path starts with '../'.");
                return null;
            }

            Advance(3);
            root = TemplatePathRoot.Parent;
        }

        ImmutableArray<string>.Builder segments = ImmutableArray.CreateBuilder<string>();
        bool first = true;
        while (true)
        {
            TemplatePosition nameStart = Here();
            string? name = ReadName();
            if (name is null)
            {
                error = Fail(nameStart, (first ? "Expected a path but found " : "Expected a name after '.' but found ") + DescribeHere() + ".");
                return null;
            }

            // "this" is the current value: a leading one adds no step. A later one is an ordinary name.
            if (!(first && string.Equals(name, "this", StringComparison.Ordinal)))
            {
                segments.Add(name);
            }

            first = false;
            if (Peek() != '.')
            {
                break;
            }

            Advance(1);
        }

        return new TemplatePath(root, segments.ToImmutable(), start);
    }

    private TemplatePath? ReadSpecialPath(TemplatePosition start, out TemplateSyntaxError? error)
    {
        error = null;
        Advance(1);
        string word = ReadWord();
        switch (word)
        {
            case "index":
                return new TemplatePath(TemplatePathRoot.Index, [], start);
            case "first":
                return new TemplatePath(TemplatePathRoot.First, [], start);
            case "last":
                return new TemplatePath(TemplatePathRoot.Last, [], start);
            case "global":
            case "local":
                if (Peek() != '.')
                {
                    error = FailHere("Expected '.' and a name after '@" + word + "' but found " + DescribeHere() + ".");
                    return null;
                }

                Advance(1);
                TemplatePosition nameStart = Here();
                string? name = ReadName();
                if (name is null)
                {
                    error = Fail(nameStart, "Expected a name after '@" + word + ".' but found " + DescribeHere() + ".");
                    return null;
                }

                return new TemplatePath(string.Equals(word, "global", StringComparison.Ordinal) ? TemplatePathRoot.Global : TemplatePathRoot.Local, [name], start);
            default:
                error = Fail(start, "Expected @index, @first, @last, @global.name or @local.name but found '@" + Shorten(word) + "'.");
                return null;
        }
    }

    // name = letter { letter | digit | "_" | "-" } ; (ASCII)
    private string? ReadName()
    {
        if (!IsLetter(Peek()))
        {
            return null;
        }

        return ReadWord();
    }

    // The longest run of name characters; empty when there is none.
    private string ReadWord()
    {
        int start = _offset;
        int end = start;
        while (end < _text.Length && IsNameCharacter(_text[end]))
        {
            end++;
        }

        Advance(end - start);
        return _text[start..end];
    }

    private static bool IsLetter(char c)
    {
        return c is >= 'a' and <= 'z' or >= 'A' and <= 'Z';
    }

    private static bool IsNameCharacter(char c)
    {
        return IsLetter(c) || c is >= '0' and <= '9' or '_' or '-';
    }

    // ------------------------------------------------------------------ cursor

    private readonly record struct State(int Offset, int Line, int Column);

    private State Save()
    {
        return new State(_offset, _line, _column);
    }

    private void Restore(State state)
    {
        _offset = state.Offset;
        _line = state.Line;
        _column = state.Column;
    }

    private TemplatePosition Here()
    {
        return new TemplatePosition(_offset, _line, _column);
    }

    private char Peek()
    {
        return _offset < _text.Length ? _text[_offset] : '\0';
    }

    private bool AtEnd => _offset >= _text.Length;

    private void SkipWhiteSpace()
    {
        while (_offset < _text.Length && _text[_offset] is ' ' or '\t' or '\r' or '\n')
        {
            Advance(1);
        }
    }

    // Moves forward by count characters (never past the end) and keeps the line and column. CR LF is one line break; a lone CR is one too.
    private void Advance(int count)
    {
        int stop = Math.Min(_text.Length, _offset + count);
        while (_offset < stop)
        {
            char c = _text[_offset];
            _offset++;
            if (c == '\n' || (c == '\r' && !(_offset < _text.Length && _text[_offset] == '\n')))
            {
                _line++;
                _column = 1;
            }
            else
            {
                _column++;
            }
        }
    }

    // After the content of a tag: optional white space and "}}".
    private bool ReadClose(out TemplateSyntaxError? error)
    {
        SkipWhiteSpace();
        if (_text.AsSpan(_offset).StartsWith("}}", StringComparison.Ordinal))
        {
            Advance(2);
            error = null;
            return true;
        }

        error = FailHere("Expected '}}' to end the tag but found " + DescribeHere() + ".");
        return false;
    }

    // ------------------------------------------------------------------ errors

    private TemplateSyntaxError Fail(TemplatePosition position, string message)
    {
        return new TemplateSyntaxError(_key, position, message);
    }

    private TemplateSyntaxError FailHere(string message)
    {
        return new TemplateSyntaxError(_key, Here(), message);
    }

    private string DescribeHere()
    {
        if (AtEnd)
        {
            return "the end of the template";
        }

        char c = _text[_offset];
        if (c == '}' && _text.AsSpan(_offset).StartsWith("}}", StringComparison.Ordinal))
        {
            return "'}}'";
        }

        return DescribeCharacter(c);
    }

    private static string DescribeCharacter(char c)
    {
        return c switch
        {
            '\n' or '\r' => "a line break",
            ' ' => "a space",
            '\t' => "a tab",
            > ' ' and < '\u007F' => "'" + c + "'",
            _ => string.Create(CultureInfo.InvariantCulture, $"the character U+{(int)c:X4}"),
        };
    }

    private static string Quote(string word, string whenEmpty)
    {
        return word.Length == 0 ? whenEmpty : "'" + Shorten(word) + "'";
    }

    private static string Shorten(string word)
    {
        return word.Length <= 24 ? word : string.Concat(word.AsSpan(0, 24), "...");
    }
}
