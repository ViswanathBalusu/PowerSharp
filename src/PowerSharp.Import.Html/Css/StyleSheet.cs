// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Html;

/// <summary>A style rule: selectors and the longhand assignments of its declaration block.</summary>
internal sealed class StyleRule
{
    internal StyleRule(CssSelector[] selectors, StyleDeclaration[] declarations, StyleOrigin origin, int order)
    {
        Selectors = selectors;
        Declarations = declarations;
        Origin = origin;
        Order = order;
    }

    /// <summary>Gets the selectors of the rule; the declarations apply when any of them matches, with the specificity of the one that matches (the highest, when several do).</summary>
    public IReadOnlyList<CssSelector> Selectors { get; }

    /// <summary>Gets the assignments in source order.</summary>
    public IReadOnlyList<StyleDeclaration> Declarations { get; }

    /// <summary>Gets the origin of the rule: <see cref="StyleOrigin.UserAgent"/> or <see cref="StyleOrigin.UserAgentSemantic"/> for the UA style sheet, else <see cref="StyleOrigin.Author"/>.</summary>
    public StyleOrigin Origin { get; }

    /// <summary>Gets the position of the rule in its style sheet, from 1; a later rule wins when everything else is equal.</summary>
    public int Order { get; }
}

/// <summary>
/// Evaluates the media query lists of <c>@media</c> rules and of the <c>media</c> attribute of <c>&lt;style&gt;</c> (FR-IMP-352): a query applies when its media type
/// is <c>all</c> or <c>screen</c> and it has no media feature, an empty list applies, and <c>not</c> and <c>only</c> are honoured.
/// </summary>
/// <remarks>
/// The importer has no viewport, so a query with a media feature such as <c>(min-width: 600px)</c> cannot be decided and does not apply; it is reported as
/// <c>PS3131</c> with the name <c>@media (min-width)</c>, once per name. The other media types (<c>print</c>, <c>speech</c> and the deprecated ones) are valid and do
/// not apply; an unknown type or a malformed query is not valid and does not apply either (Media Queries Level 4, section 3.1: <c>not all</c>).
/// </remarks>
internal static class MediaQueries
{
    private static readonly FrozenSet<string> s_types = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "all",
        "screen",
        "print",
        "speech",
        "tty",
        "tv",
        "projection",
        "handheld",
        "braille",
        "embossed",
        "aural");

    /// <summary>Tells whether a media query list applies.</summary>
    /// <param name="tokens">The tokens of the list, white space included.</param>
    /// <param name="diagnostics">The reporter of unsupported media features, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the list is empty or one of its queries applies.</returns>
    public static bool Matches(IReadOnlyList<CssToken> tokens, CssValueDiagnostics? diagnostics)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        bool empty = true;
        foreach (CssToken token in tokens)
        {
            if (token.Kind != CssTokenKind.Whitespace)
            {
                empty = false;
                break;
            }
        }

        if (empty)
        {
            return true;
        }

        bool applies = false;
        int start = 0;
        int depth = 0;
        for (int i = 0; i <= tokens.Count; i++)
        {
            if (i < tokens.Count)
            {
                CssTokenKind kind = tokens[i].Kind;
                if (kind is CssTokenKind.Function or CssTokenKind.LeftParenthesis)
                {
                    depth++;
                }
                else if (kind == CssTokenKind.RightParenthesis)
                {
                    depth--;
                }

                if (kind != CssTokenKind.Comma || depth > 0)
                {
                    continue;
                }
            }

            // Every query is evaluated, so that the diagnostics do not depend on the order.
            if (Evaluate(tokens, start, i, diagnostics))
            {
                applies = true;
            }

            start = i + 1;
        }

        return applies;
    }

    private static bool Evaluate(IReadOnlyList<CssToken> tokens, int start, int end, CssValueDiagnostics? diagnostics)
    {
        int i = Skip(tokens, start, end);
        while (end > i && tokens[end - 1].Kind == CssTokenKind.Whitespace)
        {
            end--;
        }

        if (i >= end)
        {
            return false;
        }

        bool not = false;
        if (tokens[i].Kind == CssTokenKind.Ident && tokens[i].Value.Equals("not", StringComparison.OrdinalIgnoreCase))
        {
            not = true;
            i = Skip(tokens, i + 1, end);
        }
        else if (tokens[i].Kind == CssTokenKind.Ident && tokens[i].Value.Equals("only", StringComparison.OrdinalIgnoreCase))
        {
            i = Skip(tokens, i + 1, end);
        }

        if (i >= end)
        {
            return false;
        }

        CssToken head = tokens[i];
        if (head.Kind is CssTokenKind.LeftParenthesis or CssTokenKind.Function)
        {
            ReportFeatures(tokens, i, end, diagnostics);
            return false;
        }

        if (head.Kind != CssTokenKind.Ident || !s_types.Contains(head.Value))
        {
            return false;
        }

        bool typeApplies = head.Value.Equals("all", StringComparison.OrdinalIgnoreCase) || head.Value.Equals("screen", StringComparison.OrdinalIgnoreCase);
        i = Skip(tokens, i + 1, end);
        if (i >= end)
        {
            return not ? !typeApplies : typeApplies;
        }

        if (tokens[i].Kind == CssTokenKind.Ident && tokens[i].Value.Equals("and", StringComparison.OrdinalIgnoreCase))
        {
            ReportFeatures(tokens, i + 1, end, diagnostics);
        }

        return false;
    }

    private static int Skip(IReadOnlyList<CssToken> tokens, int index, int end)
    {
        while (index < end && tokens[index].Kind == CssTokenKind.Whitespace)
        {
            index++;
        }

        return index;
    }

    private static void ReportFeatures(IReadOnlyList<CssToken> tokens, int from, int end, CssValueDiagnostics? diagnostics)
    {
        if (diagnostics is null)
        {
            return;
        }

        bool named = false;
        for (int i = from; i < end; i++)
        {
            if (tokens[i].Kind is CssTokenKind.LeftParenthesis or CssTokenKind.Function)
            {
                int next = Skip(tokens, i + 1, end);
                if (tokens[i].Kind == CssTokenKind.Function)
                {
                    _ = diagnostics.Report("@media " + tokens[i].Value.ToLowerInvariant() + "()", CssValueStatus.Unsupported);
                    named = true;
                }
                else if (next < end && tokens[next].Kind == CssTokenKind.Ident)
                {
                    _ = diagnostics.Report("@media (" + tokens[next].Value.ToLowerInvariant() + ")", CssValueStatus.Unsupported);
                    named = true;
                }
            }
        }

        if (!named)
        {
            _ = diagnostics.Report("@media", CssValueStatus.Unsupported);
        }
    }
}

/// <summary>
/// Reads the rules of a style sheet (CSS Syntax Level 3, section 5, "parse a stylesheet") without recursion: qualified rules with their selector list and
/// declaration block, and <c>@media</c> blocks, whose rules are read when the query applies (FR-IMP-352). Every other at-rule is skipped with its block and
/// reported as <c>PS3131</c> under its name, and a rule whose selectors are not supported is skipped and reported under the name of the construct.
/// </summary>
/// <remarks>
/// <para>
/// A qualified rule is read in two passes so that the declaration block is parsed by <see cref="DeclarationParser"/> (which owns the once-per-name diagnostics and
/// the limits of declarations): the first pass finds the matching <c>}</c>, the second parses the text in between. The text is normalized first, as the
/// tokenizer would (section 3.3), so the positions of the passes agree. Rules inside an <c>@media</c> block that does not apply are not parsed at all, so they report
/// nothing.
/// </para>
/// <para>
/// Bounds: <c>@media</c> blocks nest at most <see cref="HtmlImportLimits.MaxNestingDepth"/> deep (a deeper block is skipped), a prelude keeps at most
/// <see cref="MaxPreludeTokens"/> tokens (a longer rule is skipped), and a reader accepts at most <see cref="MaxRules"/> rules and <see cref="MaxSelectors"/> selectors
/// per import (the rest is dropped and <c>PS3131</c> reported once), which spec 31 section 8.2 does not list. The reader is not thread-safe.
/// </para>
/// </remarks>
internal sealed class StyleSheetReader
{
    /// <summary>The most rules that the importer keeps from all style sheets together.</summary>
    internal const int MaxRules = 250_000;

    /// <summary>The most selectors that the importer keeps from all style sheets together.</summary>
    internal const int MaxSelectors = 1_000_000;

    /// <summary>The most tokens in the prelude of a rule.</summary>
    internal const int MaxPreludeTokens = 65_536;

    private static readonly DiagnosticCode s_ps3131 = DiagnosticCode.Parse("PS3131", CultureInfo.InvariantCulture);
    private static readonly ImportLimit s_ruleLimit = new(new LimitId("HtmlImportLimits.CssRules"), MaxRules, LimitAction.Clamp, s_ps3131);
    private static readonly ImportLimit s_selectorLimit = new(new LimitId("HtmlImportLimits.CssSelectors"), MaxSelectors, LimitAction.Clamp, s_ps3131);

    private readonly HtmlImportLimits _limits;
    private readonly LimitGuard _guard;
    private readonly DeclarationParser _declarations;
    private readonly DeclarationExpander _expander;
    private readonly CssValueDiagnostics _diagnostics;
    private readonly List<CssTokenKind> _closers = [];
    private readonly List<CssToken> _prelude = [];
    private readonly List<StyleDeclaration> _assignments = [];
    private int _ruleCount;
    private int _selectorCount;
    private bool _ruleLimited;
    private bool _selectorLimited;

    /// <summary>Initializes a reader.</summary>
    /// <param name="limits">The limits of the import.</param>
    /// <param name="guard">The guard that checks the limits and looks at the cancellation signals.</param>
    /// <param name="declarations">The parser of declaration blocks; it must accept <see cref="DeclarationExpander.SupportedProperties"/>.</param>
    /// <param name="expander">The expander that checks the declarations and turns them into longhand assignments.</param>
    /// <param name="diagnostics">The reporter of unsupported at-rules, selectors and media features.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public StyleSheetReader(HtmlImportLimits limits, LimitGuard guard, DeclarationParser declarations, DeclarationExpander expander, CssValueDiagnostics diagnostics)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(declarations);
        ArgumentNullException.ThrowIfNull(expander);
        ArgumentNullException.ThrowIfNull(diagnostics);
        _limits = limits;
        _guard = guard;
        _declarations = declarations;
        _expander = expander;
        _diagnostics = diagnostics;
    }

    /// <summary>Reads a style sheet.</summary>
    /// <param name="text">The text of the sheet.</param>
    /// <param name="origin">The origin of its rules.</param>
    /// <param name="truncated">Whether the text was cut by <c>MaxStyleBytes</c>; a rule that the cut left open is then dropped, as its last declaration could be a part of one.</param>
    /// <param name="rules">The list that receives the rules; a rule's <see cref="StyleRule.Order"/> is its number in this list.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The text has more characters than <c>MaxInputChars</c>.</exception>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled.</exception>
    public void Read(string text, StyleOrigin origin, bool truncated, List<StyleRule> rules)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(rules);
        string source = Normalize(text);
        ReadOnlySpan<char> span = source;
        var tokenizer = new CssTokenizer(span, _limits, _guard);
        List<bool> media = [];
        int inactive = 0;
        while (true)
        {
            CssToken token = tokenizer.Next();
            switch (token.Kind)
            {
                case CssTokenKind.EndOfFile:
                    return;
                case CssTokenKind.Whitespace or CssTokenKind.Cdo or CssTokenKind.Cdc:
                    break;
                case CssTokenKind.RightBrace:
                    if (media.Count > 0)
                    {
                        if (!media[^1])
                        {
                            inactive--;
                        }

                        media.RemoveAt(media.Count - 1);
                    }

                    break;
                case CssTokenKind.AtKeyword:
                    ReadAtRule(ref tokenizer, token, media, ref inactive);
                    break;
                default:
                    ReadQualifiedRule(ref tokenizer, token, span, origin, truncated, inactive == 0, rules);
                    break;
            }

            if (_ruleLimited)
            {
                return;
            }
        }
    }

    private static string Normalize(string text)
    {
        ReadOnlySpan<char> input = text;
        if (input.IndexOfAny('\r', '\f', '\0') < 0 && input.IndexOfAnyInRange('\uD800', '\uDFFF') < 0)
        {
            return text;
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

        return new string(output, 0, length);
    }

    private static string ToLowerAscii(string value)
    {
        return string.Create(value.Length, value, static (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                char c = source[i];
                span[i] = c is >= 'A' and <= 'Z' ? (char)(c | 0x20) : c;
            }
        });
    }

    private static bool IsOpening(CssTokenKind kind, out CssTokenKind closer)
    {
        switch (kind)
        {
            case CssTokenKind.Function or CssTokenKind.LeftParenthesis:
                closer = CssTokenKind.RightParenthesis;
                return true;
            case CssTokenKind.LeftBracket:
                closer = CssTokenKind.RightBracket;
                return true;
            case CssTokenKind.LeftBrace:
                closer = CssTokenKind.RightBrace;
                return true;
            default:
                closer = default;
                return false;
        }
    }

    private static bool IsClosing(CssTokenKind kind)
    {
        return kind is CssTokenKind.RightParenthesis or CssTokenKind.RightBracket or CssTokenKind.RightBrace;
    }

    // The prelude of a rule: the tokens after those already read, up to a { (not consumed into the prelude) or, for an at-rule, a ; that is outside any block.
    // Returns the token that ended it: LeftBrace, Semicolon or EndOfFile.
    private CssTokenKind ReadPrelude(ref CssTokenizer tokenizer, CssToken first, bool semicolonEnds, out bool tooLong)
    {
        _prelude.Clear();
        tooLong = false;
        int depth = 0;
        CssToken token = first;
        while (true)
        {
            switch (token.Kind)
            {
                case CssTokenKind.EndOfFile:
                    return CssTokenKind.EndOfFile;
                case CssTokenKind.LeftBrace when depth == 0:
                    return CssTokenKind.LeftBrace;
                case CssTokenKind.Semicolon when semicolonEnds && depth == 0:
                    return CssTokenKind.Semicolon;
                case CssTokenKind.Function or CssTokenKind.LeftParenthesis or CssTokenKind.LeftBracket:
                    depth++;
                    break;
                case CssTokenKind.RightParenthesis or CssTokenKind.RightBracket:
                    if (depth > 0)
                    {
                        depth--;
                    }

                    break;
                default:
                    break;
            }

            if (_prelude.Count >= MaxPreludeTokens)
            {
                tooLong = true;
            }
            else
            {
                _prelude.Add(token);
            }

            token = tokenizer.Next();
        }
    }

    // Skips the content of a block whose { was consumed, up to its matching }. Returns the index of that } in the text, or the length of the text when the block is not closed.
    private int SkipBlock(ref CssTokenizer tokenizer, int length, out bool closed)
    {
        _closers.Clear();
        _closers.Add(CssTokenKind.RightBrace);
        int overflow = 0;
        while (true)
        {
            CssToken token = tokenizer.Next();
            if (token.Kind == CssTokenKind.EndOfFile)
            {
                closed = false;
                return length;
            }

            if (IsOpening(token.Kind, out CssTokenKind closer))
            {
                if (_closers.Count + overflow >= _limits.MaxNestingDepth)
                {
                    overflow++;
                }
                else
                {
                    _closers.Add(closer);
                }
            }
            else if (IsClosing(token.Kind))
            {
                if (overflow > 0)
                {
                    overflow--;
                }
                else if (_closers[^1] == token.Kind)
                {
                    _closers.RemoveAt(_closers.Count - 1);
                    if (_closers.Count == 0)
                    {
                        closed = true;
                        return tokenizer.Position - 1;
                    }
                }
            }
        }
    }

    private void ReadAtRule(ref CssTokenizer tokenizer, CssToken keyword, List<bool> media, ref int inactive)
    {
        string name = ToLowerAscii(keyword.Value);
        CssTokenKind end = ReadPrelude(ref tokenizer, tokenizer.Next(), semicolonEnds: true, out bool tooLong);
        bool active = inactive == 0;
        if (name == "media")
        {
            if (end != CssTokenKind.LeftBrace)
            {
                return;
            }

            if (media.Count >= _limits.MaxNestingDepth)
            {
                _ = SkipBlock(ref tokenizer, 0, out _);
                return;
            }

            bool applies = active && !tooLong && MediaQueries.Matches(_prelude, _diagnostics);
            media.Add(applies);
            if (!applies)
            {
                inactive++;
            }

            return;
        }

        if (active)
        {
            _ = _diagnostics.Report("@" + name, CssValueStatus.Unsupported);
        }

        if (end == CssTokenKind.LeftBrace)
        {
            _ = SkipBlock(ref tokenizer, 0, out _);
        }
    }

    private void ReadQualifiedRule(ref CssTokenizer tokenizer, CssToken first, ReadOnlySpan<char> text, StyleOrigin origin, bool truncated, bool active, List<StyleRule> rules)
    {
        CssTokenKind end = ReadPrelude(ref tokenizer, first, semicolonEnds: false, out bool tooLong);
        if (end != CssTokenKind.LeftBrace)
        {
            return;
        }

        int blockStart = tokenizer.Position;
        int blockEnd = SkipBlock(ref tokenizer, text.Length, out bool closed);
        if (!active || tooLong || (truncated && !closed))
        {
            return;
        }

        SelectorReadStatus status = SelectorReader.TryRead(_prelude, out CssSelector[] selectors, out string unsupported);
        if (status == SelectorReadStatus.Unsupported)
        {
            _ = _diagnostics.Report(unsupported, CssValueStatus.Unsupported);
            return;
        }

        if (status != SelectorReadStatus.Valid)
        {
            return;
        }

        CssDeclarationList list = _declarations.Parse(text[blockStart..blockEnd]);
        _assignments.Clear();
        _expander.ExpandAll(list, _assignments);
        if (_assignments.Count == 0)
        {
            return;
        }

        if (_guard.Check(s_ruleLimit, (long)_ruleCount + 1) == LimitDecision.Clamp)
        {
            _ruleLimited = true;
            return;
        }

        if (!_selectorLimited && _guard.Check(s_selectorLimit, (long)_selectorCount + selectors.Length) == LimitDecision.Clamp)
        {
            _selectorLimited = true;
        }

        if (_selectorLimited)
        {
            _ruleLimited = true;
            return;
        }

        _ruleCount++;
        _selectorCount += selectors.Length;
        rules.Add(new StyleRule(selectors, [.. _assignments], origin, rules.Count + 1));
    }
}
