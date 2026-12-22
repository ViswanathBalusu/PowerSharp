// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.RichText.Markdown;

/// <summary>
/// The inline phase of <see cref="MarkdownSubsetParser"/> (CommonMark 0.31.2 chapter 6 and the appendix "A parsing strategy"). The text becomes a list of
/// tokens; emphasis and links are ranges of it, which are laid over the tokens at the end, so nothing recurses and the time is linear in the
/// length of the text.
/// </summary>
internal sealed class MarkdownInlineReader
{
    private const int MaxDestinationParentheses = 32;

    // The kinds of closer whose failed searches are remembered: '_' and '*' by "can also open" and the length modulo 3, and '~'.
    private const int CloserKinds = 13;

    private static readonly SearchValues<char> s_special = SearchValues.Create("\n\\`*_~[]!<&");

    private readonly string _text;
    private readonly int _end;
    private readonly int _line;
    private readonly List<MarkdownWarning> _warnings;
    private readonly List<Token> _tokens = [];
    private readonly List<(int Opener, int Closer, MarkdownStyles Style)> _ranges = [];
    private readonly List<Bracket> _brackets = [];
    private readonly Delimiter?[] _bottoms = new Delimiter?[CloserKinds];
    private readonly Dictionary<string, int> _searches = new(StringComparer.Ordinal);
    private readonly Dictionary<int, int> _lastBackticks = [];
    private bool _backticksScanned;
    private Delimiter? _top;
    private int _inactiveBrackets;
    private int _pos;
    private int _countedTo;
    private int _countedLines;

    private MarkdownInlineReader(string text, int line, List<MarkdownWarning> warnings)
    {
        _text = text;
        _end = text.Length;
        _line = line;
        _warnings = warnings;
    }

    /// <summary>Reads the inline content of a paragraph.</summary>
    /// <param name="text">The lines of the paragraph, joined by line feeds.</param>
    /// <param name="line">The number of its first line.</param>
    /// <param name="warnings">Receives the constructs that stay text.</param>
    /// <returns>The content.</returns>
    public static IReadOnlyList<MarkdownInline> Read(string text, int line, List<MarkdownWarning> warnings)
    {
        string trimmed = text.TrimEnd(' ', '\t', '\n');
        var reader = new MarkdownInlineReader(trimmed, line, warnings);
        reader.Tokenize();
        reader.ProcessEmphasis(null);
        return reader.Build();
    }

    private static bool IsWhitespace(Rune rune)
    {
        return rune.Value is '\t' or '\n' or '\f' or '\r' || Rune.GetUnicodeCategory(rune) == UnicodeCategory.SpaceSeparator;
    }

    private static int KindOf(Delimiter closer)
    {
        int index = (closer.CanOpen ? 3 : 0) + (closer.OriginalCount % 3);
        return closer.Character switch
        {
            '_' => index,
            '*' => 6 + index,
            _ => CloserKinds - 1,
        };
    }

    private static bool Matches(Delimiter opener, Delimiter closer)
    {
        if (opener.Character != closer.Character || !opener.CanOpen)
        {
            return false;
        }

        // The rule of 3: a run that can open and close matches only when the lengths do not add up to a multiple of 3, or both are one.
        return closer.Character == '~'
            || !(closer.CanOpen || opener.CanClose)
            || closer.OriginalCount % 3 == 0
            || (opener.OriginalCount + closer.OriginalCount) % 3 != 0;
    }

    private void Tokenize()
    {
        while (_pos < _end)
        {
            switch (_text[_pos])
            {
                case '\n':
                    ReadLineEnd();
                    break;
                case '\\':
                    ReadBackslash();
                    break;
                case '`':
                    ReadBackticks();
                    break;
                case '*' or '_' or '~':
                    ReadDelimiters(_text[_pos]);
                    break;
                case '[':
                    OpenBracket(isImage: false);
                    break;
                case '!' when _pos + 1 < _end && _text[_pos + 1] == '[':
                    OpenBracket(isImage: true);
                    break;
                case ']':
                    CloseBracket();
                    break;
                case '<':
                    ReadAngleBracket();
                    break;
                case '&' when MarkdownEscapes.TryReadReference(_text.AsSpan(_pos), out string resolved, out int length):
                    Add(resolved);
                    _pos += length;
                    break;
                default:
                    ReadText();
                    break;
            }
        }
    }

    private Token Add(string text, bool isCode = false)
    {
        var token = new Token { Text = text, IsCode = isCode };
        _tokens.Add(token);
        return token;
    }

    private void Warn(MarkdownConstruct construct, int offset)
    {
        // Offsets of warnings can go back only within an image, whose start is then counted from its own text again.
        if (offset < _countedTo)
        {
            _countedLines -= _text.AsSpan(offset, _countedTo - offset).Count('\n');
        }
        else
        {
            _countedLines += _text.AsSpan(_countedTo, offset - _countedTo).Count('\n');
        }

        _countedTo = offset;
        _warnings.Add(new MarkdownWarning(construct, _line + _countedLines));
    }

    private void ReadText()
    {
        int next = _text.AsSpan(_pos + 1).IndexOfAny(s_special);
        int stop = next < 0 ? _end : _pos + 1 + next;
        string text = _text[_pos..stop];
        if (stop < _end && _text[stop] == '\n')
        {
            text = text.TrimEnd(' ', '\t');
        }

        _pos = stop;
        if (text.Length > 0)
        {
            _ = Add(text);
        }
    }

    private void ReadLineEnd()
    {
        if (_pos >= 2 && _text[_pos - 1] == ' ' && _text[_pos - 2] == ' ')
        {
            _tokens.Add(new Token { IsBreak = true });
        }
        else
        {
            _ = Add(" ");
        }

        _pos++;
        SkipSpaces();
    }

    private void ReadBackslash()
    {
        _pos++;
        if (_pos < _end && _text[_pos] == '\n')
        {
            _tokens.Add(new Token { IsBreak = true });
            _pos++;
            SkipSpaces();
        }
        else if (_pos < _end && MarkdownEscapes.IsEscapable(_text[_pos]))
        {
            _ = Add(_text[_pos].ToString());
            _pos++;
        }
        else
        {
            _ = Add("\\");
        }
    }

    private void ReadBackticks()
    {
        int start = _pos;
        int open = start;
        while (open < _end && _text[open] == '`')
        {
            open++;
        }

        int length = open - start;
        _pos = open;

        // Once a search has reached the end, the last run of every length is known.
        if (!_backticksScanned || (_lastBackticks.TryGetValue(length, out int last) && last >= open))
        {
            for (int i = open; ;)
            {
                int found = _text.AsSpan(i).IndexOf('`');
                if (found < 0)
                {
                    _backticksScanned = true;
                    break;
                }

                int run = i + found;
                i = run;
                while (i < _end && _text[i] == '`')
                {
                    i++;
                }

                _lastBackticks[i - run] = run;
                if (i - run == length)
                {
                    string code = _text[open..run].Replace('\n', ' ');
                    if (code.Length >= 2 && code[0] == ' ' && code[^1] == ' ' && code.AsSpan().ContainsAnyExcept(' '))
                    {
                        code = code[1..^1];
                    }

                    _ = Add(code, isCode: true);
                    _pos = i;
                    return;
                }
            }
        }

        _ = Add(_text[start..open]);
    }

    private void ReadDelimiters(char c)
    {
        int start = _pos;
        while (_pos < _end && _text[_pos] == c)
        {
            _pos++;
        }

        Token token = Add(_text[start.._pos]);
        if (c == '~' && _pos - start != 2)
        {
            return;
        }

        Rune before = start > 0 ? RuneBefore(start) : new Rune('\n');
        Rune after = _pos < _end ? RuneAt(_pos) : new Rune('\n');
        bool isAfterSpace = IsWhitespace(before);
        bool isAfterPunctuation = Rune.IsPunctuation(before) || Rune.IsSymbol(before);
        bool isBeforeSpace = IsWhitespace(after);
        bool isBeforePunctuation = Rune.IsPunctuation(after) || Rune.IsSymbol(after);
        bool isLeftFlanking = !isBeforeSpace && (!isBeforePunctuation || isAfterSpace || isAfterPunctuation);
        bool isRightFlanking = !isAfterSpace && (!isAfterPunctuation || isBeforeSpace || isBeforePunctuation);
        bool canOpen = isLeftFlanking && (c != '_' || !isRightFlanking || isAfterPunctuation);
        bool canClose = isRightFlanking && (c != '_' || !isLeftFlanking || isBeforePunctuation);
        if (!canOpen && !canClose)
        {
            return;
        }

        var delimiter = new Delimiter(c, _pos - start, canOpen, canClose, _tokens.Count - 1, token) { Previous = _top };
        if (_top is not null)
        {
            _top.Next = delimiter;
        }

        _top = delimiter;
    }

    private Rune RuneBefore(int index)
    {
        return Rune.DecodeLastFromUtf16(_text.AsSpan(0, index), out Rune rune, out _) == OperationStatus.Done ? rune : Rune.ReplacementChar;
    }

    private Rune RuneAt(int index)
    {
        return Rune.DecodeFromUtf16(_text.AsSpan(index), out Rune rune, out _) == OperationStatus.Done ? rune : Rune.ReplacementChar;
    }

    private void ReadAngleBracket()
    {
        int stop = MarkdownHtml.ScanAutolink(_text, _pos, _end);
        MarkdownConstruct construct = MarkdownConstruct.Autolink;
        if (stop < 0)
        {
            stop = MarkdownHtml.ScanInline(_text, _pos, _end, _searches);
            construct = MarkdownConstruct.Html;
        }

        if (stop < 0)
        {
            _ = Add("<");
            _pos++;
            return;
        }

        Warn(construct, _pos);
        _ = Add(_text[_pos..stop].Replace('\n', ' '));
        _pos = stop;
    }

    private void OpenBracket(bool isImage)
    {
        _brackets.Add(new Bracket(_tokens.Count, _pos, isImage, _top));
        _ = Add(isImage ? "![" : "[");
        _pos += isImage ? 2 : 1;
    }

    // A closing bracket: with a target behind it, it makes a link of the text since the opening one.
    private void CloseBracket()
    {
        _pos++;
        if (_brackets.Count == 0)
        {
            _ = Add("]");
            return;
        }

        int depth = _brackets.Count - 1;
        Bracket opener = _brackets[depth];
        bool isActive = opener.IsImage || depth >= _inactiveBrackets;
        _brackets.RemoveAt(depth);
        _inactiveBrackets = Math.Min(_inactiveBrackets, depth);
        if (!isActive || !TryReadTarget(out string destination, out string? title))
        {
            _ = Add("]");
            return;
        }

        if (opener.IsImage)
        {
            // An image stays as it was written; what was read of its text goes.
            CutDelimiters(opener.Top);
            _tokens.RemoveRange(opener.Token, _tokens.Count - opener.Token);
            while (_ranges.Count > 0 && _ranges[^1].Opener >= opener.Token)
            {
                _ranges.RemoveAt(_ranges.Count - 1);
            }

            Warn(MarkdownConstruct.Image, opener.Start);
            _ = Add(_text[opener.Start.._pos].Replace('\n', ' '));
            return;
        }

        ProcessEmphasis(opener.Top);
        var link = new MarkdownLink(destination, title);
        _tokens[opener.Token].Text = string.Empty;
        for (int i = opener.Token + 1; i < _tokens.Count; i++)
        {
            _tokens[i].Link = link;
        }

        // A link cannot hold a link: the openers in front of this one are plain text.
        _inactiveBrackets = _brackets.Count;
    }

    private bool TryReadTarget(out string destination, out string? title)
    {
        destination = string.Empty;
        title = null;
        int start = _pos;
        if (_pos < _end && _text[_pos] == '(')
        {
            _pos++;
            SkipSpacesAndLineEnd();
            if (TryReadDestination(out destination))
            {
                int behind = _pos;
                SkipSpacesAndLineEnd();
                if (_pos > behind && TryReadTitle(out title))
                {
                    SkipSpacesAndLineEnd();
                }

                if (_pos < _end && _text[_pos] == ')')
                {
                    _pos++;
                    return true;
                }
            }
        }

        _pos = start;
        return false;
    }

    private bool TryReadDestination(out string destination)
    {
        destination = string.Empty;
        int i = _pos;
        if (i < _end && _text[i] == '<')
        {
            for (i++; i < _end && _text[i] is not ('<' or '\n'); i++)
            {
                if (_text[i] == '>')
                {
                    destination = MarkdownEscapes.Resolve(_text[(_pos + 1)..i]);
                    _pos = i + 1;
                    return true;
                }

                if (_text[i] == '\\' && i + 1 < _end && _text[i + 1] != '\n')
                {
                    i++;
                }
            }

            return false;
        }

        int depth = 0;
        for (; i < _end && _text[i] > ' ' && _text[i] != '\u007F'; i++)
        {
            if (_text[i] == '\\' && i + 1 < _end && MarkdownEscapes.IsEscapable(_text[i + 1]))
            {
                i++;
            }
            else if (_text[i] == '(')
            {
                if (++depth > MaxDestinationParentheses)
                {
                    return false;
                }
            }
            else if (_text[i] == ')' && --depth < 0)
            {
                depth = 0;
                break;
            }
        }

        if (depth != 0 || i >= _end)
        {
            return false;
        }

        destination = MarkdownEscapes.Resolve(_text[_pos..i]);
        _pos = i;
        return true;
    }

    private bool TryReadTitle(out string? title)
    {
        title = null;
        if (_pos >= _end || _text[_pos] is not ('"' or '\'' or '('))
        {
            return false;
        }

        char open = _text[_pos];
        char close = open == '(' ? ')' : open;
        for (int i = _pos + 1; i < _end; i++)
        {
            if (_text[i] == close)
            {
                title = MarkdownEscapes.Resolve(_text[(_pos + 1)..i]);
                _pos = i + 1;
                return true;
            }

            if (_text[i] == '(' && open == '(')
            {
                return false;
            }

            if (_text[i] == '\\')
            {
                i++;
            }
        }

        return false;
    }

    private void SkipSpaces()
    {
        while (_pos < _end && _text[_pos] is ' ' or '\t')
        {
            _pos++;
        }
    }

    private void SkipSpacesAndLineEnd()
    {
        SkipSpaces();
        if (_pos < _end && _text[_pos] == '\n')
        {
            _pos++;
            SkipSpaces();
        }
    }

    // The procedure "process emphasis" for the delimiters above the bottom, which it removes.
    private void ProcessEmphasis(Delimiter? bottom)
    {
        Array.Fill(_bottoms, bottom);
        Delimiter? closer = _top;
        while (closer is not null && !ReferenceEquals(closer, bottom) && !ReferenceEquals(closer.Previous, bottom))
        {
            closer = closer.Previous;
        }

        if (ReferenceEquals(closer, bottom))
        {
            return;
        }

        while (closer is not null)
        {
            if (!closer.CanClose)
            {
                closer = closer.Next;
                continue;
            }

            int kind = KindOf(closer);
            Delimiter? opener = closer.Previous;
            while (opener is not null && !ReferenceEquals(opener, bottom) && !ReferenceEquals(opener, _bottoms[kind]) && !Matches(opener, closer))
            {
                opener = opener.Previous;
            }

            if (opener is null || ReferenceEquals(opener, bottom) || ReferenceEquals(opener, _bottoms[kind]))
            {
                Delimiter failed = closer;
                closer = closer.Next;
                _bottoms[kind] = failed.Previous;
                if (!failed.CanOpen)
                {
                    Remove(failed);
                }

                continue;
            }

            int used = closer.Character == '~' || (closer.Count >= 2 && opener.Count >= 2) ? 2 : 1;
            _ranges.Add((opener.Token, closer.Token, closer.Character == '~' ? MarkdownStyles.Strikethrough : used == 2 ? MarkdownStyles.Strong : MarkdownStyles.Emphasis));
            opener.Use(used);
            closer.Use(used);

            // What lies between them can no longer match.
            opener.Next = closer;
            closer.Previous = opener;
            if (opener.Count == 0)
            {
                Remove(opener);
            }

            if (closer.Count == 0)
            {
                Delimiter spent = closer;
                closer = closer.Next;
                Remove(spent);
            }
        }

        CutDelimiters(bottom);
    }

    private void CutDelimiters(Delimiter? bottom)
    {
        _top = bottom;
        if (bottom is not null)
        {
            bottom.Next = null;
        }
    }

    private void Remove(Delimiter delimiter)
    {
        if (delimiter.Previous is not null)
        {
            delimiter.Previous.Next = delimiter.Next;
        }

        if (delimiter.Next is not null)
        {
            delimiter.Next.Previous = delimiter.Previous;
        }
        else
        {
            _top = delimiter.Previous;
        }
    }

    // Lays the ranges over the tokens and joins neighbours of the same look.
    private List<MarkdownInline> Build()
    {
        int[] strong = new int[_tokens.Count + 1];
        int[] emphasis = new int[_tokens.Count + 1];
        int[] strikethrough = new int[_tokens.Count + 1];
        foreach ((int opener, int closer, MarkdownStyles style) in _ranges)
        {
            int[] changes = style switch
            {
                MarkdownStyles.Strong => strong,
                MarkdownStyles.Emphasis => emphasis,
                _ => strikethrough,
            };
            changes[opener + 1]++;
            changes[closer]--;
        }

        var result = new List<MarkdownInline>();
        var text = new StringBuilder();
        MarkdownStyles styles = MarkdownStyles.None;
        MarkdownLink? link = null;
        (int Strong, int Emphasis, int Strikethrough) depth = default;
        for (int i = 0; i < _tokens.Count; i++)
        {
            depth = (depth.Strong + strong[i], depth.Emphasis + emphasis[i], depth.Strikethrough + strikethrough[i]);
            Token token = _tokens[i];
            if (token.Text.Length == 0 && !token.IsBreak)
            {
                continue;
            }

            MarkdownStyles own = (depth.Strong > 0 ? MarkdownStyles.Strong : 0)
                | (depth.Emphasis > 0 ? MarkdownStyles.Emphasis : 0)
                | (depth.Strikethrough > 0 ? MarkdownStyles.Strikethrough : 0)
                | (token.IsCode ? MarkdownStyles.Code : 0);
            if (token.IsBreak || own != styles || !ReferenceEquals(token.Link, link))
            {
                Flush();
            }

            styles = own;
            link = token.Link;
            if (token.IsBreak)
            {
                result.Add(new MarkdownInline(MarkdownInlineKind.HardBreak, string.Empty, own, link));
            }
            else
            {
                _ = text.Append(token.Text);
            }
        }

        Flush();
        return result;

        void Flush()
        {
            if (text.Length > 0)
            {
                result.Add(new MarkdownInline(MarkdownInlineKind.Text, text.ToString(), styles, link));
                _ = text.Clear();
            }
        }
    }

    private sealed class Token
    {
        public string Text { get; set; } = string.Empty;

        public bool IsCode { get; init; }

        public bool IsBreak { get; init; }

        public MarkdownLink? Link { get; set; }
    }

    private readonly record struct Bracket(int Token, int Start, bool IsImage, Delimiter? Top);

    private sealed class Delimiter(char character, int count, bool canOpen, bool canClose, int token, Token text)
    {
        public char Character { get; } = character;

        public int Count { get; private set; } = count;

        public int OriginalCount { get; } = count;

        public bool CanOpen { get; } = canOpen;

        public bool CanClose { get; } = canClose;

        public int Token { get; } = token;

        public Delimiter? Previous { get; set; }

        public Delimiter? Next { get; set; }

        // The delimiters that are left over stay in the text.
        public void Use(int used)
        {
            Count -= used;
            text.Text = new string(Character, Count);
        }
    }
}
