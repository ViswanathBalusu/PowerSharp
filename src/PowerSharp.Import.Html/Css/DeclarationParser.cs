// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formats;
using PowerSharp.Import.Html.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Html;

/// <summary>One declaration of a declaration list (CSS Syntax Module Level 3, section 5.4.5): a supported property with a well-formed value.</summary>
internal sealed class CssDeclaration
{
    internal CssDeclaration(string name, IReadOnlyList<CssToken> value, bool isImportant)
    {
        Name = name;
        Value = value;
        IsImportant = isImportant;
    }

    /// <summary>Gets the property name, ASCII-lowercased.</summary>
    public string Name { get; }

    /// <summary>
    /// Gets the value as a flat list of tokens: without the white space at its ends and without <c>!important</c>, with adjacent white-space tokens (those that a
    /// comment separated) merged, and with every function and block closed, so a consumer can follow the nesting with a counter. Never empty.
    /// </summary>
    public IReadOnlyList<CssToken> Value { get; }

    /// <summary>Gets a value indicating whether the declaration ended in <c>!important</c>.</summary>
    public bool IsImportant { get; }
}

/// <summary>The declarations that <see cref="DeclarationParser"/> read from one text.</summary>
internal sealed class CssDeclarationList
{
    internal CssDeclarationList(IReadOnlyList<CssDeclaration> declarations)
    {
        Declarations = declarations;
        Effective = ResolveImportance(declarations);
    }

    /// <summary>Gets every kept declaration in source order, including those that a later declaration of the same property overrides.</summary>
    public IReadOnlyList<CssDeclaration> Declarations { get; }

    /// <summary>
    /// Gets the declaration that wins for each property name, in the source order of the winners: the last <c>!important</c> declaration of the name when there is
    /// one, else the last one (CSS Cascading and Inheritance Level 4, section 6.3, within one declaration block).
    /// </summary>
    public IReadOnlyList<CssDeclaration> Effective { get; }

    private static List<CssDeclaration> ResolveImportance(IReadOnlyList<CssDeclaration> declarations)
    {
        var winners = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < declarations.Count; i++)
        {
            CssDeclaration declaration = declarations[i];
            if (!winners.TryGetValue(declaration.Name, out int current) || declaration.IsImportant || !declarations[current].IsImportant)
            {
                winners[declaration.Name] = i;
            }
        }

        var result = new List<CssDeclaration>(winners.Count);
        for (int i = 0; i < declarations.Count; i++)
        {
            if (winners[declarations[i].Name] == i)
            {
                result.Add(declarations[i]);
            }
        }

        return result;
    }
}

/// <summary>
/// Parses declaration lists (<c>style</c> attributes and the content of a rule block) with the tokenizer of CSS Syntax Module Level 3 (FR-IMP-351,
/// FR-IMP-353): each declaration is read, checked and kept or dropped on its own, so an invalid declaration never harms its neighbours.
/// </summary>
/// <remarks>
/// <para>
/// The algorithm is "consume a list of declarations" (section 5.4.5) with its recovery: white space and semicolons between declarations are skipped; a declaration
/// starts with an identifier, a colon and component values up to the next semicolon outside any <c>()</c>, <c>[]</c> or <c>{}</c> block; anything else is
/// skipped up to the next such semicolon. The value is kept as a flat list of tokens (<see cref="CssDeclaration.Value"/>); the last two tokens <c>!</c> and
/// <c>important</c> (any case, white space allowed between them) set <see cref="CssDeclaration.IsImportant"/>. An at-rule is skipped with its prelude and block.
/// Nothing recurses: the nesting of blocks is a stack of at most <see cref="HtmlImportLimits.MaxNestingDepth"/> entries.
/// </para>
/// <para>
/// Diagnostics, each reported once per name per parser through the aggregator (FR-IMP-353): <c>PS3131</c> for a property that is not supported (its value is not
/// read) and for an at-rule; <c>PS3132</c> for a declaration that is not valid in itself: no colon after the name, an empty value, a bad string or bad URL token, a
/// closing bracket without its opening one, or a start other than an identifier (reported under the name of the property when there is one, else under the empty
/// name). Whether a value is valid for its property is for the value parsers (T31.24.06). A declaration whose blocks nest deeper than
/// <see cref="HtmlImportLimits.MaxNestingDepth"/> is dropped and <c>PS3137</c> is reported through the <see cref="LimitGuard"/>.
/// </para>
/// <para>
/// Bounds beyond the limits record, which spec 31 section 8.2 does not list: a value keeps at most <see cref="MaxValueTokens"/> tokens and a list at most
/// <see cref="MaxDeclarations"/> declarations (the rest is dropped and <c>PS3131</c> reported), and at most <see cref="MaxRememberedNames"/> names are remembered for
/// the once-per-name rule. The input is bounded by <see cref="HtmlImportLimits.MaxInputChars"/>. The parser keeps the names that it has reported, so one parser
/// serves one import; it is not thread-safe.
/// </para>
/// </remarks>
internal sealed class DeclarationParser
{
    /// <summary>The most tokens that the value of one declaration keeps.</summary>
    internal const int MaxValueTokens = 65_536;

    /// <summary>The most declarations that one list keeps.</summary>
    internal const int MaxDeclarations = 65_536;

    /// <summary>The most names of each kind (unsupported, invalid) that the parser remembers for the once-per-name rule.</summary>
    internal const int MaxRememberedNames = 4_096;

    private static readonly DiagnosticCode s_ps3131 = DiagnosticCode.Parse("PS3131", CultureInfo.InvariantCulture);

    private static readonly ImportLimit s_valueTokenLimit = new(new LimitId("HtmlImportLimits.CssValueTokens"), MaxValueTokens, LimitAction.Clamp, s_ps3131);
    private static readonly ImportLimit s_declarationLimit = new(new LimitId("HtmlImportLimits.CssDeclarations"), MaxDeclarations, LimitAction.Clamp, s_ps3131);

    private readonly HtmlImportLimits _limits;
    private readonly LimitGuard _guard;
    private readonly ImportDiagnosticAggregator? _diagnostics;
    private readonly IReadOnlySet<string> _supported;
    private readonly HashSet<string> _unsupportedReported = new(StringComparer.Ordinal);
    private readonly HashSet<string> _invalidReported = new(StringComparer.Ordinal);
    private readonly List<CssTokenKind> _closers = [];
    private int _overflow;
    private bool _declarationsLimited;

    /// <summary>Initializes a parser.</summary>
    /// <param name="limits">The limits of the import: <c>MaxInputChars</c> and <c>MaxNestingDepth</c> apply here.</param>
    /// <param name="guard">The guard that checks the limits, reports <c>PS3137</c> and looks at the cancellation signals.</param>
    /// <param name="diagnostics">The aggregator of the import that receives <c>PS3131</c> and <c>PS3132</c>, or <see langword="null"/> to report nothing.</param>
    /// <param name="supportedProperties">The lowercase names of the properties that the importer supports, or <see langword="null"/> for <see cref="DefaultSupportedProperties"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> or <paramref name="guard"/> is <see langword="null"/>.</exception>
    public DeclarationParser(HtmlImportLimits limits, LimitGuard guard, ImportDiagnosticAggregator? diagnostics = null, IReadOnlySet<string>? supportedProperties = null)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(guard);
        _limits = limits;
        _guard = guard;
        _diagnostics = diagnostics;
        _supported = supportedProperties ?? DefaultSupportedProperties;
    }

    /// <summary>
    /// Gets the properties that the importer reads (FR-IMP-354, SR-IMP-060 to SR-IMP-081, FR-IMP-361, FR-IMP-366, FR-IMP-367, FR-IMP-385 and FR-IMP-386 name them);
    /// any other property is ignored with <c>PS3131</c>. The cascade (T31.24.07) and the converter extend the list with the properties they implement.
    /// </summary>
    public static FrozenSet<string> DefaultSupportedProperties { get; } = FrozenSet.Create(
        StringComparer.Ordinal,
        "background-color",
        "border",
        "border-bottom",
        "border-color",
        "border-left",
        "border-right",
        "border-style",
        "border-top",
        "border-width",
        "color",
        "direction",
        "display",
        "font-family",
        "font-size",
        "font-style",
        "font-variant",
        "font-variant-caps",
        "font-weight",
        "height",
        "letter-spacing",
        "line-height",
        "list-style-type",
        "margin",
        "margin-bottom",
        "margin-left",
        "margin-right",
        "margin-top",
        "padding",
        "padding-bottom",
        "padding-left",
        "padding-right",
        "padding-top",
        "text-align",
        "text-decoration",
        "text-decoration-line",
        "text-decoration-style",
        "text-decoration-thickness",
        "text-indent",
        "text-transform",
        "vertical-align",
        "visibility",
        "white-space",
        "width");

    /// <summary>Parses a declaration list.</summary>
    /// <param name="text">The text, for example the value of a <c>style</c> attribute.</param>
    /// <returns>The declarations that were kept.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The text has more characters than <c>MaxInputChars</c>.</exception>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled.</exception>
    public CssDeclarationList Parse(ReadOnlySpan<char> text)
    {
        var reader = new TokenReader(new CssTokenizer(text, _limits, _guard));
        List<CssDeclaration> declarations = [];
        _declarationsLimited = false;
        while (true)
        {
            CssToken token = reader.Peek();
            switch (token.Kind)
            {
                case CssTokenKind.EndOfFile:
                    return new CssDeclarationList(declarations);
                case CssTokenKind.Whitespace or CssTokenKind.Semicolon:
                    reader.Take();
                    break;
                case CssTokenKind.AtKeyword:
                    reader.Take();
                    ReportUnsupported("@" + token.Value.ToLowerInvariant());
                    SkipAtRule(ref reader);
                    break;
                case CssTokenKind.Ident:
                    ParseDeclaration(ref reader, declarations);
                    break;
                default:
                    ReportInvalid(string.Empty);
                    SkipDeclaration(ref reader);
                    break;
            }
        }
    }

    private static string ToLowerAscii(string value)
    {
        foreach (char c in value)
        {
            if (c is >= 'A' and <= 'Z')
            {
                return string.Create(value.Length, value, static (span, source) =>
                {
                    for (int i = 0; i < span.Length; i++)
                    {
                        char ch = source[i];
                        span[i] = ch is >= 'A' and <= 'Z' ? (char)(ch | 0x20) : ch;
                    }
                });
            }
        }

        return value;
    }

    private static CssToken CloserOf(CssTokenKind closer)
    {
        return new CssToken(closer);
    }

    private static bool Remember(HashSet<string> names, string key)
    {
        return names.Count < MaxRememberedNames && names.Add(key);
    }

    private void ReportUnsupported(string name)
    {
        if (Remember(_unsupportedReported, MessageText.Sanitize(name)))
        {
            _diagnostics?.Report(DiagnosticDescriptors.HtmlCssIgnored, [new KeyValuePair<string, string>("property", MessageText.Sanitize(name))]);
        }
    }

    private void ReportInvalid(string name)
    {
        if (Remember(_invalidReported, MessageText.Sanitize(name)))
        {
            _diagnostics?.Report(DiagnosticDescriptors.HtmlCssValueInvalid, [new KeyValuePair<string, string>("property", MessageText.Sanitize(name))]);
        }
    }

    // The nesting of the blocks that the declaration being read has opened: the closers expected, innermost last, at most MaxNestingDepth of them; deeper levels
    // are only counted, and any closing token ends one of them.
    private bool IsAtTopLevel => _closers.Count == 0 && _overflow == 0;

    private void ResetNesting()
    {
        _closers.Clear();
        _overflow = 0;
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

    private enum Nesting
    {
        None,
        Opened,
        Closed,
        Stray,
        TooDeep,
    }

    // Follows one token through the blocks. A closing token that does not close the innermost block is stray (at the top level it is a plain token).
    private Nesting Track(CssTokenKind kind)
    {
        if (IsOpening(kind, out CssTokenKind closer))
        {
            int depth = _closers.Count + _overflow;
            if (depth >= _limits.MaxNestingDepth)
            {
                if (_overflow == 0)
                {
                    // Once per declaration, however deep it goes.
                    _ = _guard.Check(_limits[HtmlLimitKind.MaxNestingDepth], (long)depth + 1);
                }

                _overflow++;
                return Nesting.TooDeep;
            }

            _closers.Add(closer);
            return Nesting.Opened;
        }

        if (!IsClosing(kind))
        {
            return Nesting.None;
        }

        if (_overflow > 0)
        {
            _overflow--;
            return Nesting.Closed;
        }

        if (_closers.Count > 0 && _closers[^1] == kind)
        {
            _closers.RemoveAt(_closers.Count - 1);
            return Nesting.Closed;
        }

        return Nesting.Stray;
    }

    // Skips the rest of a declaration: up to the next semicolon outside any block (not consumed), or the end of the input.
    private void SkipDeclaration(ref TokenReader reader)
    {
        ResetNesting();
        while (true)
        {
            CssToken token = reader.Peek();
            if (token.Kind == CssTokenKind.EndOfFile || (token.Kind == CssTokenKind.Semicolon && IsAtTopLevel))
            {
                return;
            }

            reader.Take();
            _ = Track(token.Kind);
        }
    }

    // 5.4.2: the prelude up to a semicolon (consumed) or a block, which is consumed with its content; the end of the input ends it too.
    private void SkipAtRule(ref TokenReader reader)
    {
        ResetNesting();
        while (true)
        {
            CssToken token = reader.Take();
            if (token.Kind == CssTokenKind.EndOfFile)
            {
                return;
            }

            bool atTop = IsAtTopLevel;
            if (token.Kind == CssTokenKind.Semicolon && atTop)
            {
                return;
            }

            Nesting nesting = Track(token.Kind);
            if (atTop && token.Kind == CssTokenKind.LeftBrace && nesting != Nesting.None)
            {
                // The block of the rule: consume it to its end and finish.
                while (!IsAtTopLevel)
                {
                    CssToken inner = reader.Take();
                    if (inner.Kind == CssTokenKind.EndOfFile)
                    {
                        return;
                    }

                    _ = Track(inner.Kind);
                }

                return;
            }
        }
    }

    // 5.4.6: the first token is an identifier.
    private void ParseDeclaration(ref TokenReader reader, List<CssDeclaration> declarations)
    {
        CssToken nameToken = reader.Take();
        string name = ToLowerAscii(nameToken.Value);
        while (reader.Peek().Kind == CssTokenKind.Whitespace)
        {
            reader.Take();
        }

        if (reader.Peek().Kind != CssTokenKind.Colon)
        {
            ReportInvalid(name);
            SkipDeclaration(ref reader);
            return;
        }

        reader.Take();
        if (!_supported.Contains(name))
        {
            ReportUnsupported(name);
            SkipDeclaration(ref reader);
            return;
        }

        if (declarations.Count >= MaxDeclarations)
        {
            if (!_declarationsLimited)
            {
                // Once per list, at the first declaration beyond the limit.
                _declarationsLimited = true;
                _ = _guard.Check(s_declarationLimit, (long)declarations.Count + 1);
            }

            SkipDeclaration(ref reader);
            return;
        }

        ResetNesting();
        List<CssToken> value = [];
        bool invalid = false;
        bool tooDeep = false;
        bool tooLong = false;
        while (true)
        {
            CssToken token = reader.Peek();
            if (token.Kind == CssTokenKind.EndOfFile || (token.Kind == CssTokenKind.Semicolon && IsAtTopLevel))
            {
                break;
            }

            reader.Take();
            Nesting nesting = Track(token.Kind);
            tooDeep |= nesting == Nesting.TooDeep;
            invalid |= nesting == Nesting.Stray;
            if (token.Kind is CssTokenKind.BadString or CssTokenKind.BadUrl)
            {
                invalid = true;
            }

            if (tooDeep || tooLong)
            {
                continue;
            }

            if (token.Kind == CssTokenKind.Whitespace && (value.Count == 0 || value[^1].Kind == CssTokenKind.Whitespace))
            {
                continue;
            }

            if (value.Count >= MaxValueTokens)
            {
                _ = _guard.Check(s_valueTokenLimit, (long)value.Count + 1);
                tooLong = true;
                continue;
            }

            value.Add(token);
        }

        if (tooDeep)
        {
            return;
        }

        if (tooLong)
        {
            return;
        }

        // The blocks that the end of the input left open are closed, so that the value is balanced.
        for (int i = _closers.Count - 1; i >= 0; i--)
        {
            value.Add(CloserOf(_closers[i]));
        }

        bool important = TrimImportant(value);
        if (invalid || value.Count == 0)
        {
            ReportInvalid(name);
            return;
        }

        declarations.Add(new CssDeclaration(name, value, important));
    }

    // Removes trailing white space and, when the last two tokens are "!" and "important", those tokens and the white space before them.
    private static bool TrimImportant(List<CssToken> value)
    {
        TrimTrailingWhitespace(value);
        int last = value.Count - 1;
        if (last < 1 || value[last].Kind != CssTokenKind.Ident || !value[last].Value.Equals("important", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        int bang = last - 1;
        if (value[bang].Kind == CssTokenKind.Whitespace)
        {
            bang--;
        }

        if (bang < 0 || !value[bang].IsDelimiter('!'))
        {
            return false;
        }

        value.RemoveRange(bang, value.Count - bang);
        TrimTrailingWhitespace(value);
        return true;
    }

    private static void TrimTrailingWhitespace(List<CssToken> value)
    {
        while (value.Count > 0 && value[^1].Kind == CssTokenKind.Whitespace)
        {
            value.RemoveAt(value.Count - 1);
        }
    }

    // A tokenizer with a lookahead of one token.
    private ref struct TokenReader
    {
        private CssTokenizer _tokenizer;
        private CssToken _next;
        private bool _hasNext;

        public TokenReader(CssTokenizer tokenizer)
        {
            _tokenizer = tokenizer;
            _next = default;
            _hasNext = false;
        }

        public CssToken Peek()
        {
            if (!_hasNext)
            {
                _next = _tokenizer.Next();
                _hasNext = true;
            }

            return _next;
        }

        public CssToken Take()
        {
            CssToken token = Peek();
            if (token.Kind != CssTokenKind.EndOfFile)
            {
                _hasNext = false;
            }

            return token;
        }
    }
}
