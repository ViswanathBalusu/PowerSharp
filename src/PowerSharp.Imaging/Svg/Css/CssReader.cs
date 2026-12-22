// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Imaging.Svg.Css;

/// <summary>A declaration after shorthand expansion and value checking: a longhand, its normalized value and its importance.</summary>
/// <param name="Property">The property.</param>
/// <param name="Value">The value, normalized (see <see cref="CssProperties"/>).</param>
/// <param name="Important">Whether the declaration is <c>!important</c>.</param>
internal readonly record struct CssDeclaration(CssProperty Property, string Value, bool Important);

/// <summary>A style rule: a selector list and its declarations, in the order of the style sheet.</summary>
/// <param name="Selectors">The selectors of the list; the rule applies to an element that any of them matches.</param>
/// <param name="Declarations">The valid declarations in source order.</param>
internal sealed record CssRule(CssSelector[] Selectors, CssDeclaration[] Declarations);

/// <summary>
/// Reads the CSS subset of spec 14 section 6.9.2 (FR-IMG-503): style sheets of <c>style</c> elements, declaration lists of
/// <c>style</c> attributes and the values of presentation attributes, following the parsing rules and error recovery of CSS Syntax
/// Module Level 3 section 5.
/// </summary>
/// <remarks>
/// <para>
/// Style sheets: qualified rules whose selector list parses (<see cref="CssSelectorReader"/>) become <see cref="CssRule"/>s; a rule with
/// an unsupported or invalid selector is skipped as a whole (PS1410). <c>@media</c> applies its rules when its media query list is
/// empty or has a query that is exactly <c>all</c> or <c>screen</c>, optionally after <c>only</c>; queries with conditions do not apply.
/// <c>@charset</c> is ignored silently; <c>@import</c>, <c>@font-face</c> and every other at-rule are ignored with PS1410.
/// </para>
/// <para>
/// Declarations: unknown properties are dropped, as CSS requires, and so are values that are invalid for their property
/// (<see cref="CssProperties.TryNormalize"/>); the shorthands <c>font</c> and <c>marker</c> expand into their longhands.
/// </para>
/// <para>
/// The reader works without recursion: blocks are matched with an explicit stack and <c>@media</c> nesting is a counter, so no input can
/// exhaust the call stack. It looks at cancellation through the caller's checkpoint once per token.
/// </para>
/// </remarks>
internal sealed class CssReader
{
    // The characters that an unquoted URL cannot hold: a URL with one of them is written as a string.
    private static readonly SearchValues<char> s_urlQuoting = SearchValues.Create(" \t\n\"'()\\");

    private readonly Action<string>? _ignored;
    private readonly List<CssToken> _prelude = [];
    private readonly List<CssToken> _value = [];
    private readonly List<CssTokenType> _closers = [];
    private readonly List<CssDeclaration> _declarations = [];
    private readonly StringBuilder _builder = new();
    private readonly Func<string, string>? _substitute;

    /// <summary>Initializes a reader.</summary>
    /// <param name="ignored">Receives a key for each ignored feature (an at-rule name, <c>selector</c>), or <see langword="null"/>.</param>
    /// <param name="substitute">Replaces the text of a property value before it is checked, or <see langword="null"/>; the documents of fonts have variables and context paints (FR-LYT-336).</param>
    internal CssReader(Action<string>? ignored, Func<string, string>? substitute = null)
    {
        _ignored = ignored;
        _substitute = substitute;
    }

    /// <summary>Reads a style sheet and appends its rules, in order, to a list.</summary>
    /// <param name="text">The text of the style sheet.</param>
    /// <param name="rules">The list that receives the rules.</param>
    /// <param name="checkpoint">The checkpoint that is ticked once per token.</param>
    internal void ReadStyleSheet(string text, List<CssRule> rules, ref CancellationCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(rules);
        var tokenizer = new CssTokenizer(text);
        int openMediaBlocks = 0;
        while (true)
        {
            checkpoint.Tick();
            CssToken token = tokenizer.Next();
            switch (token.Type)
            {
                case CssTokenType.Eof:
                    return;
                case CssTokenType.Whitespace or CssTokenType.Cdo or CssTokenType.Cdc:
                    continue;
                case CssTokenType.RightBrace when openMediaBlocks > 0:
                    openMediaBlocks--;
                    continue;
                case CssTokenType.AtKeyword:
                    if (ReadAtRule(tokenizer, token.Value, openMediaBlocks > 0, ref checkpoint))
                    {
                        openMediaBlocks++;
                    }

                    continue;
                default:
                    ReadQualifiedRule(tokenizer, token, openMediaBlocks > 0, rules, ref checkpoint);
                    continue;
            }
        }
    }

    /// <summary>Reads the declaration list of a <c>style</c> attribute.</summary>
    /// <param name="text">The attribute value.</param>
    /// <param name="declarations">The list that receives the valid declarations in source order.</param>
    internal void ReadDeclarationList(string text, List<CssDeclaration> declarations)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(declarations);
        var tokenizer = new CssTokenizer(text);
        CancellationCheckpoint checkpoint = default;
        ReadDeclarations(tokenizer, inBlock: false, declarations, ref checkpoint);
    }

    /// <summary>
    /// Reads the value of a presentation attribute (SVG 1.1 section 6.4, SVG 2 section 6.6): the property's grammar plus
    /// <c>inherit</c>; neither <c>!important</c> nor the other CSS-wide keywords are allowed.
    /// </summary>
    /// <param name="property">The property of the attribute.</param>
    /// <param name="text">The attribute value.</param>
    /// <param name="value">The normalized value.</param>
    /// <returns><see langword="true"/> when the value is valid.</returns>
    internal bool TryReadPresentationAttribute(CssProperty property, string text, out string value)
    {
        ArgumentNullException.ThrowIfNull(text);
        value = string.Empty;
        var tokenizer = new CssTokenizer(text);
        _value.Clear();
        while (true)
        {
            CssToken token = tokenizer.Next();
            if (token.Type == CssTokenType.Eof)
            {
                break;
            }

            if (token.Type is CssTokenType.BadString or CssTokenType.BadUrl or CssTokenType.Semicolon or CssTokenType.LeftBrace or CssTokenType.RightBrace)
            {
                return false;
            }

            _value.Add(token);
        }

        if (StripImportant(_value))
        {
            return false;
        }

        string serialized = Substitute(Serialize(_value, tokenizer.Text));
        if (serialized.Length == 0
            || (CssProperties.TryGetWideKeyword(serialized, out string keyword) && !string.Equals(keyword, CssKeywords.Inherit, StringComparison.Ordinal)))
        {
            return false;
        }

        return CssProperties.TryNormalize(property, serialized, out value);
    }

    /// <summary>Tells whether a media query list applies to the rendering of SVG images (spec 14 section 6.9.2).</summary>
    /// <param name="text">The media query list, for example the <c>media</c> attribute of a <c>style</c> element.</param>
    /// <returns><see langword="true"/> when the list is empty or has a query that is <c>all</c> or <c>screen</c>.</returns>
    internal static bool MediaListApplies(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var tokenizer = new CssTokenizer(text);
        List<CssToken> tokens = [];
        for (CssToken token = tokenizer.Next(); token.Type != CssTokenType.Eof; token = tokenizer.Next())
        {
            tokens.Add(token);
        }

        return MediaListApplies(tokens);
    }

    private static bool MediaListApplies(List<CssToken> tokens)
    {
        bool empty = true;
        int start = 0;
        for (int i = 0; i <= tokens.Count; i++)
        {
            if (i < tokens.Count && tokens[i].Type != CssTokenType.Comma)
            {
                empty &= tokens[i].Type == CssTokenType.Whitespace;
                continue;
            }

            if (QueryApplies(tokens, start, i))
            {
                return true;
            }

            start = i + 1;
        }

        return empty;
    }

    private static bool QueryApplies(List<CssToken> tokens, int start, int end)
    {
        // A query applies when it is 'all' or 'screen', optionally after 'only'; anything else (conditions, 'not', other types) does not.
        int count = 0;
        Span<int> idents = stackalloc int[2];
        for (int i = start; i < end; i++)
        {
            CssToken token = tokens[i];
            if (token.Type == CssTokenType.Whitespace)
            {
                continue;
            }

            if (token.Type != CssTokenType.Ident || count == 2)
            {
                return false;
            }

            idents[count++] = i;
        }

        return count switch
        {
            1 => IsRenderingMedia(tokens[idents[0]]),
            2 => tokens[idents[0]].IsIdent("only") && IsRenderingMedia(tokens[idents[1]]),
            _ => false,
        };

        static bool IsRenderingMedia(CssToken token)
        {
            return token.IsIdent("all") || token.IsIdent("screen");
        }
    }

    /// <summary>Removes a trailing <c>! important</c> and the whitespace around it.</summary>
    /// <returns><see langword="true"/> when the value was important.</returns>
    private static bool StripImportant(List<CssToken> tokens)
    {
        TrimEnd(tokens);
        int last = tokens.Count - 1;
        if (last < 1 || !tokens[last].IsIdent("important"))
        {
            return false;
        }

        int bang = last - 1;
        while (bang >= 0 && tokens[bang].Type == CssTokenType.Whitespace)
        {
            bang--;
        }

        if (bang < 0 || !tokens[bang].IsDelim('!'))
        {
            return false;
        }

        tokens.RemoveRange(bang, tokens.Count - bang);
        TrimEnd(tokens);
        return true;
    }

    private static void TrimEnd(List<CssToken> tokens)
    {
        while (tokens.Count > 0 && tokens[^1].Type == CssTokenType.Whitespace)
        {
            tokens.RemoveAt(tokens.Count - 1);
        }
    }

    /// <summary>
    /// Writes tokens back as text: whitespace collapsed to one space, trimmed, and dropped after an opening parenthesis and before a
    /// closing one; strings in double quotes; escapes resolved.
    /// </summary>
    private string Serialize(List<CssToken> tokens, string source)
    {
        StringBuilder builder = _builder.Clear();
        bool pendingSpace = false;
        bool afterOpening = false;
        foreach (CssToken token in tokens)
        {
            if (token.Type == CssTokenType.Whitespace)
            {
                pendingSpace = builder.Length > 0 && !afterOpening;
                continue;
            }

            if (pendingSpace && token.Type != CssTokenType.RightParen)
            {
                builder.Append(' ');
            }

            pendingSpace = false;
            afterOpening = token.Type is CssTokenType.Function or CssTokenType.LeftParen;
            AppendToken(builder, token, source);
        }

        return builder.ToString();
    }

    private static void AppendToken(StringBuilder builder, CssToken token, string source)
    {
        switch (token.Type)
        {
            case CssTokenType.Ident:
                builder.Append(token.Value);
                break;
            case CssTokenType.Function:
                builder.Append(token.Value).Append('(');
                break;
            case CssTokenType.AtKeyword:
                builder.Append('@').Append(token.Value);
                break;
            case CssTokenType.Hash:
                builder.Append('#').Append(token.Value);
                break;
            case CssTokenType.String:
                AppendString(builder, token.Value);
                break;
            case CssTokenType.Url:
                if (token.Value.AsSpan().IndexOfAny(s_urlQuoting) < 0)
                {
                    builder.Append("url(").Append(token.Value).Append(')');
                }
                else
                {
                    builder.Append("url(");
                    AppendString(builder, token.Value);
                    builder.Append(')');
                }

                break;
            case CssTokenType.Delim:
                builder.Append(token.Delim);
                break;
            case CssTokenType.Number:
                builder.Append(source, token.Start, token.NumberEnd - token.Start);
                break;
            case CssTokenType.Percentage:
                builder.Append(source, token.Start, token.NumberEnd - token.Start).Append('%');
                break;
            case CssTokenType.Dimension:
                builder.Append(source, token.Start, token.NumberEnd - token.Start).Append(token.Value);
                break;
            case CssTokenType.Cdo:
                builder.Append("<!--");
                break;
            case CssTokenType.Cdc:
                builder.Append("-->");
                break;
            default:
                builder.Append(token.Type switch
                {
                    CssTokenType.Colon => ':',
                    CssTokenType.Semicolon => ';',
                    CssTokenType.Comma => ',',
                    CssTokenType.LeftBracket => '[',
                    CssTokenType.RightBracket => ']',
                    CssTokenType.LeftParen => '(',
                    CssTokenType.RightParen => ')',
                    CssTokenType.LeftBrace => '{',
                    _ => '}',
                });
                break;
        }
    }

    private static void AppendString(StringBuilder builder, string value)
    {
        builder.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"' or '\\':
                    builder.Append('\\').Append(c);
                    break;
                case '\n':
                    builder.Append("\\a ");
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        builder.Append('"');
    }

    private static CssTokenType? CloserOf(CssTokenType type)
    {
        return type switch
        {
            CssTokenType.LeftParen or CssTokenType.Function => CssTokenType.RightParen,
            CssTokenType.LeftBracket => CssTokenType.RightBracket,
            CssTokenType.LeftBrace => CssTokenType.RightBrace,
            _ => null,
        };
    }

    private void Ignore(string key)
    {
        _ignored?.Invoke(key);
    }

    /// <summary>Tracks the nesting of blocks and functions; returns the depth after the token.</summary>
    private int Track(CssToken token)
    {
        if (_closers.Count > 0 && token.Type == _closers[^1])
        {
            _closers.RemoveAt(_closers.Count - 1);
        }
        else if (CloserOf(token.Type) is { } closer)
        {
            _closers.Add(closer);
        }

        return _closers.Count;
    }

    /// <summary>Skips the rest of a block whose opening brace was consumed, up to and including its closing brace.</summary>
    private void SkipBlock(CssTokenizer tokenizer, ref CancellationCheckpoint checkpoint)
    {
        _closers.Clear();
        _closers.Add(CssTokenType.RightBrace);
        while (_closers.Count > 0)
        {
            checkpoint.Tick();
            CssToken token = tokenizer.Next();
            if (token.Type == CssTokenType.Eof)
            {
                return;
            }

            Track(token);
        }
    }

    /// <summary>Reads an at-rule after its keyword.</summary>
    /// <returns><see langword="true"/> when it is an <c>@media</c> rule that applies and whose block is open: its rules follow.</returns>
    private bool ReadAtRule(CssTokenizer tokenizer, string name, bool nested, ref CancellationCheckpoint checkpoint)
    {
        _prelude.Clear();
        _closers.Clear();
        while (true)
        {
            checkpoint.Tick();
            CssToken token = tokenizer.Next();
            if (token.Type == CssTokenType.Eof)
            {
                return false;
            }

            if (_closers.Count == 0)
            {
                if (token.Type == CssTokenType.Semicolon)
                {
                    break;
                }

                if (nested && token.Type == CssTokenType.RightBrace)
                {
                    // The '}' closes the enclosing block; the at-rule so far is dropped.
                    tokenizer.PushBack(token);
                    break;
                }

                if (token.Type == CssTokenType.LeftBrace)
                {
                    if (string.Equals(name, "media", StringComparison.OrdinalIgnoreCase))
                    {
                        if (MediaListApplies(_prelude))
                        {
                            return true;
                        }
                    }
                    else
                    {
                        ReportAtRule(name);
                    }

                    SkipBlock(tokenizer, ref checkpoint);
                    return false;
                }
            }

            Track(token);
            _prelude.Add(token);
        }

        if (!string.Equals(name, "media", StringComparison.OrdinalIgnoreCase))
        {
            ReportAtRule(name);
        }

        return false;
    }

    private void ReportAtRule(string name)
    {
        if (!string.Equals(name, "charset", StringComparison.OrdinalIgnoreCase))
        {
            Ignore("@" + CssKeywords.ToAsciiLowerCase(name));
        }
    }

    private void ReadQualifiedRule(CssTokenizer tokenizer, CssToken first, bool nested, List<CssRule> rules, ref CancellationCheckpoint checkpoint)
    {
        _prelude.Clear();
        _closers.Clear();
        CssToken token = first;
        while (true)
        {
            if (token.Type == CssTokenType.Eof)
            {
                return;
            }

            if (_closers.Count == 0)
            {
                if (token.Type == CssTokenType.LeftBrace)
                {
                    break;
                }

                if (nested && token.Type == CssTokenType.RightBrace)
                {
                    // The '}' closes the enclosing @media block; the rule so far is dropped.
                    tokenizer.PushBack(token);
                    return;
                }
            }

            Track(token);
            _prelude.Add(token);
            checkpoint.Tick();
            token = tokenizer.Next();
        }

        CssSelector[]? selectors = CssSelectorReader.ReadSelectorList(_prelude);
        _declarations.Clear();
        ReadDeclarations(tokenizer, inBlock: true, _declarations, ref checkpoint);
        if (selectors is null)
        {
            Ignore("selector");
            return;
        }

        if (_declarations.Count > 0)
        {
            rules.Add(new CssRule(selectors, [.. _declarations]));
        }
    }

    /// <summary>Reads a declaration list (CSS Syntax 3 section 5.4.5), up to the closing brace of the block or the end of the input.</summary>
    private void ReadDeclarations(CssTokenizer tokenizer, bool inBlock, List<CssDeclaration> declarations, ref CancellationCheckpoint checkpoint)
    {
        while (true)
        {
            checkpoint.Tick();
            CssToken token = tokenizer.Next();
            switch (token.Type)
            {
                case CssTokenType.Eof:
                    return;
                case CssTokenType.RightBrace when inBlock:
                    return;
                case CssTokenType.Whitespace or CssTokenType.Semicolon:
                    continue;
                case CssTokenType.AtKeyword:
                    ReadAtRule(tokenizer, token.Value, inBlock, ref checkpoint);
                    continue;
                case CssTokenType.Ident:
                    if (CollectValue(tokenizer, inBlock, ref checkpoint))
                    {
                        AddDeclaration(token.Value, tokenizer.Text, declarations);
                    }

                    continue;
                default:
                    // Not a declaration: skip to the next ';' (or the end of the block).
                    tokenizer.PushBack(token);
                    CollectValue(tokenizer, inBlock, ref checkpoint);
                    continue;
            }
        }
    }

    /// <summary>
    /// Collects the component values of a declaration into <see cref="_value"/>, up to a ';' or the block's '}' at depth 0 (the '}' is
    /// given back). Returns whether the tokens are a well-formed <c>name : value</c> tail: whitespace, a colon and the value.
    /// </summary>
    private bool CollectValue(CssTokenizer tokenizer, bool inBlock, ref CancellationCheckpoint checkpoint)
    {
        _value.Clear();
        _closers.Clear();
        int colon = -1;
        bool valid = true;
        while (true)
        {
            checkpoint.Tick();
            CssToken token = tokenizer.Next();
            if (token.Type == CssTokenType.Eof)
            {
                break;
            }

            if (_closers.Count == 0)
            {
                if (token.Type == CssTokenType.Semicolon)
                {
                    break;
                }

                if (inBlock && token.Type == CssTokenType.RightBrace)
                {
                    tokenizer.PushBack(token);
                    break;
                }

                if (colon < 0)
                {
                    if (token.Type == CssTokenType.Colon)
                    {
                        colon = _value.Count;
                        continue;
                    }

                    valid &= token.Type == CssTokenType.Whitespace;
                }
            }

            valid &= token.Type is not (CssTokenType.BadString or CssTokenType.BadUrl);
            Track(token);
            if (colon >= 0)
            {
                _value.Add(token);
            }
        }

        return valid && colon >= 0;
    }

    private void AddDeclaration(string name, string source, List<CssDeclaration> declarations)
    {
        bool important = StripImportant(_value);
        foreach (CssToken token in _value)
        {
            if (token.Type is CssTokenType.LeftBrace or CssTokenType.RightBrace)
            {
                // A '{}' block is not part of any SVG property's grammar.
                return;
            }
        }

        string value = Serialize(_value, source);
        if (value.Length == 0)
        {
            return;
        }

        if (string.Equals(name, "marker", StringComparison.OrdinalIgnoreCase))
        {
            AddMarkerShorthand(value, important, declarations);
            return;
        }

        if (string.Equals(name, "font", StringComparison.OrdinalIgnoreCase))
        {
            AddFontShorthand(value, source, important, declarations);
            return;
        }

        if (CssProperties.TryGetProperty(name, out CssProperty property) && CssProperties.TryNormalize(property, Substitute(value), out string normalized))
        {
            declarations.Add(new CssDeclaration(property, normalized, important));
        }
    }

    private string Substitute(string value)
    {
        return _substitute is null ? value : _substitute(value);
    }

    /// <summary>
    /// Expands the <c>font</c> shorthand (CSS Fonts 3 section 3.7): optional style, variant, weight and stretch in any order, a size, an
    /// optional <c>/ line-height</c> (ignored: SVG has no line height) and a family list. The longhands that are not given take their
    /// initial values; the system font keywords are not supported and drop the declaration. The tokens are those of <see cref="_value"/>.
    /// </summary>
    private void AddFontShorthand(string value, string source, bool important, List<CssDeclaration> declarations)
    {
        if (CssProperties.TryGetWideKeyword(value, out string keyword))
        {
            foreach (CssProperty longhand in (ReadOnlySpan<CssProperty>)[CssProperty.FontStyle, CssProperty.FontVariant, CssProperty.FontWeight, CssProperty.FontStretch, CssProperty.FontSize, CssProperty.FontSizeAdjust, CssProperty.FontFamily])
            {
                declarations.Add(new CssDeclaration(longhand, keyword, important));
            }

            return;
        }

        List<CssToken> tokens = _value;
        int i = 0;
        string? style = null;
        string? variant = null;
        string? weight = null;
        string? stretch = null;
        for (int count = 0; count < 4; count++)
        {
            i = SkipWhitespace(tokens, i);
            if (i >= tokens.Count)
            {
                return;
            }

            CssToken token = tokens[i];
            string? word = token.Type == CssTokenType.Ident ? CssKeywords.ToAsciiLowerCase(token.Value) : null;
            if (word == "normal")
            {
                i++;
            }
            else if (word is "italic" or "oblique" && style is null)
            {
                style = word;
                i++;
            }
            else if (word == "small-caps" && variant is null)
            {
                variant = word;
                i++;
            }
            else if (word is "bold" or "bolder" or "lighter" && weight is null)
            {
                weight = word;
                i++;
            }
            else if (word is "ultra-condensed" or "extra-condensed" or "condensed" or "semi-condensed" or "semi-expanded" or "expanded" or "extra-expanded" or "ultra-expanded" && stretch is null)
            {
                stretch = word;
                i++;
            }
            else if (token.Type == CssTokenType.Number && weight is null && token.Number is >= 1 and <= 1000 && CountNonWhitespace(tokens, i + 1) >= 2)
            {
                weight = source.Substring(token.Start, token.NumberEnd - token.Start);
                i++;
            }
            else
            {
                break;
            }
        }

        i = SkipWhitespace(tokens, i);
        if (i >= tokens.Count || !IsFontSize(tokens[i]))
        {
            return;
        }

        _prelude.Clear();
        _prelude.Add(tokens[i]);
        string size = Serialize(_prelude, source);
        i = SkipWhitespace(tokens, i + 1);
        if (i < tokens.Count && tokens[i].IsDelim('/'))
        {
            i = SkipWhitespace(tokens, i + 1);
            if (i >= tokens.Count)
            {
                return;
            }

            i++;
        }

        _prelude.Clear();
        for (int j = i; j < tokens.Count; j++)
        {
            _prelude.Add(tokens[j]);
        }

        string family = Serialize(_prelude, source);
        if (family.Length == 0)
        {
            return;
        }

        Span<(CssProperty Property, string Value)> longhands =
        [
            (CssProperty.FontStyle, style ?? "normal"),
            (CssProperty.FontVariant, variant ?? "normal"),
            (CssProperty.FontWeight, weight ?? "normal"),
            (CssProperty.FontStretch, stretch ?? "normal"),
            (CssProperty.FontSize, size),
            (CssProperty.FontSizeAdjust, "none"),
            (CssProperty.FontFamily, family),
        ];
        foreach ((CssProperty property, string text) in longhands)
        {
            if (!CssProperties.TryNormalize(property, text, out _))
            {
                return;
            }
        }

        foreach ((CssProperty property, string text) in longhands)
        {
            CssProperties.TryNormalize(property, text, out string normalized);
            declarations.Add(new CssDeclaration(property, normalized, important));
        }

        static bool IsFontSize(CssToken token)
        {
            return token.Type is CssTokenType.Dimension or CssTokenType.Percentage or CssTokenType.Number
                || (token.Type == CssTokenType.Ident && CssKeywords.ToAsciiLowerCase(token.Value) is "xx-small" or "x-small" or "small" or "medium" or "large" or "x-large" or "xx-large" or "xxx-large" or "larger" or "smaller");
        }
    }

    private static int SkipWhitespace(List<CssToken> tokens, int index)
    {
        while (index < tokens.Count && tokens[index].Type == CssTokenType.Whitespace)
        {
            index++;
        }

        return index;
    }

    private static int CountNonWhitespace(List<CssToken> tokens, int start)
    {
        int count = 0;
        for (int i = start; i < tokens.Count; i++)
        {
            if (tokens[i].Type != CssTokenType.Whitespace)
            {
                count++;
            }
        }

        return count;
    }

    private static void AddMarkerShorthand(string value, bool important, List<CssDeclaration> declarations)
    {
        // SVG 1.1 section 11.6.2: 'marker' sets marker-start, marker-mid and marker-end to the same value.
        if (!CssProperties.TryNormalize(CssProperty.MarkerStart, value, out string normalized))
        {
            return;
        }

        declarations.Add(new CssDeclaration(CssProperty.MarkerStart, normalized, important));
        declarations.Add(new CssDeclaration(CssProperty.MarkerMid, normalized, important));
        declarations.Add(new CssDeclaration(CssProperty.MarkerEnd, normalized, important));
    }
}
