// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Equations;

/// <summary>
/// Parses LaTeX math input into a <see cref="LatexSyntax"/> tree by the grammar of spec 19 section 6.3 (FR-MTH-110, FR-MTH-112, FR-MTH-231):
/// groups, commands with optional and required arguments, scripts and primes, environments with rows and cells, <c>\left … \middle …
/// \right</c>, and text arguments with math inside.
/// </summary>
/// <remarks>
/// <para>
/// The parser is recursive descent with an explicit depth counter: every construct that nests (a group, an argument, a script, an environment, a
/// delimited group, a text argument, math inside text) counts one level, and a level beyond <c>Math.MaxNestingDepth</c> fails with PSA1906 before
/// the stack grows any further, however deep the input asks to go. Every token is read once, with a look-ahead of one token that the tokenizer
/// remembers, so the time is linear in the input (FR-MTH-231). Input longer than <see cref="DefaultMaxLength"/> characters
/// (<c>Math.MaxLatexLength</c>, spec 19 section 8.2) or the length the caller sets is refused before it is read.
/// </para>
/// <para>
/// A command is read by the signature of <see cref="LatexCommands"/>; a command that is not there but in <see cref="LatexSymbols"/> is a symbol
/// without arguments. Any other command is unknown: it fails with PSA1902 and up to three similar supported commands within edit distance 2
/// (<see cref="LatexDiagnostics"/>), or, when the caller allows unknown commands as text, it is kept as a
/// <see cref="LatexCommandKind.Unknown"/> command without arguments, which the mappers turn into a normal-text run (FR-MTH-112). Macro definitions
/// (<c>\def</c>, <c>\newcommand</c>, <c>\renewcommand</c>, <c>\let</c> and their relatives) always fail with PSA1902 (FR-MTH-231), in math and inside text, and so does an
/// environment that chapter 19 section 6.3 does not list.
/// </para>
/// <para>
/// The only exception the parser throws for bad input is <see cref="MathParseException"/>; it reports the diagnostic through the caller's
/// reporter first (FR-DIA-112). The parser is the entry point for fuzzing the LaTeX reader (TR-MTH-009, FR-MTH-233).
/// </para>
/// </remarks>
internal sealed class LatexParser
{
    /// <summary>The longest input accepted by default, <c>Math.MaxLatexLength</c> (spec 19 section 8.2): 65,536 UTF-16 code units.</summary>
    internal const int DefaultMaxLength = 65_536;

    private static readonly IReadOnlyList<LatexSyntax> s_noItems = [];

    private readonly LatexTokenizer _tokens;
    private readonly string _text;
    private readonly bool _allowUnknownCommands;
    private readonly DiagnosticsReporter? _reporter;
    private int _depth;
    private int _lastEnd;

    private LatexParser(string text, bool allowUnknownCommands, DiagnosticsReporter? reporter)
    {
        _text = text;
        _allowUnknownCommands = allowUnknownCommands;
        _reporter = reporter;
        _tokens = new LatexTokenizer(text, reporter);
    }

    /// <summary>
    /// Parses LaTeX math input. The input is the formula itself, without <c>$</c> or <c>\[</c> delimiters; white space separates tokens and is
    /// otherwise ignored, and <c>%</c> starts a comment that runs to the end of the line.
    /// </summary>
    /// <param name="latex">The input.</param>
    /// <param name="allowUnknownCommandsAsText">
    /// Whether an unknown command is kept as a <see cref="LatexCommandKind.Unknown"/> command (to become normal text) instead of failing with
    /// PSA1902 (FR-MTH-112, <c>LatexReadOptions.AllowUnknownCommandsAsText</c>).
    /// </param>
    /// <param name="maxLength">The longest input accepted, in UTF-16 code units; <see cref="DefaultMaxLength"/> by default.</param>
    /// <param name="reporter">The reporter of the operation, which receives the diagnostic of a failure before the exception is thrown, or <see langword="null"/>.</param>
    /// <returns>The tree: a <see cref="LatexGroup"/> of kind <see cref="LatexGroupKind.Formula"/> that covers the whole input.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="latex"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxLength"/> is not positive.</exception>
    /// <exception cref="MathParseException">
    /// The input is not valid LaTeX math (PSA1901), uses an unknown command or environment or defines a macro (PSA1902), or is longer than
    /// <paramref name="maxLength"/> or nested deeper than <c>Math.MaxNestingDepth</c> (PSA1906).
    /// </exception>
    internal static LatexGroup Parse(
        string latex,
        bool allowUnknownCommandsAsText = false,
        int maxLength = DefaultMaxLength,
        DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(latex);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLength);
        if (latex.Length > maxLength)
        {
            MathParseException.Throw(
                reporter,
                LatexErrorCodes.Limit,
                latex,
                maxLength,
                latex.Length - maxLength,
                MessageText.Invariant(latex.Length) + " characters",
                null,
                "the input is longer than " + MessageText.Invariant(maxLength) + " characters (Math.MaxLatexLength)");
        }

        var parser = new LatexParser(latex, allowUnknownCommandsAsText, reporter);
        return parser.ParseInput();
    }

    private static bool IsCommand(LatexToken token, ReadOnlySpan<char> name, LatexTokenizer tokens)
    {
        return token.Kind == LatexTokenKind.ControlWord && tokens.NameOf(token).SequenceEqual(name);
    }

    private static LatexGroup ImplicitGroup(List<LatexSyntax> items, int emptyAt)
    {
        return items.Count == 0
            ? new LatexGroup(emptyAt, 0, LatexGroupKind.Implicit, s_noItems)
            : new LatexGroup(items[0].Start, items[^1].End - items[0].Start, LatexGroupKind.Implicit, items);
    }

    // ------------------------------------------------------------------ formulas and terms

    private LatexGroup ParseInput()
    {
        (List<LatexSyntax> items, LatexToken stop) = ParseFormula(inOptional: false);
        if (stop.Kind != LatexTokenKind.EndOfInput)
        {
            ThrowStray(stop);
        }

        return new LatexGroup(0, _text.Length, LatexGroupKind.Formula, items);
    }

    // formula = { term }. Stops, without consuming it, at a token that closes something: the end of the input, '}', '&', '\\', \end, \middle,
    // \right, '$', and ']' inside an optional argument. The caller decides whether that token is the one it expects.
    private (List<LatexSyntax> Items, LatexToken Stop) ParseFormula(bool inOptional)
    {
        var items = new List<LatexSyntax>();
        while (true)
        {
            LatexToken token = _tokens.PeekMath();
            if (IsStop(token, inOptional))
            {
                return (items, token);
            }

            items.Add(ParseTerm());
        }
    }

    private bool IsStop(LatexToken token, bool inOptional)
    {
        switch (token.Kind)
        {
            case LatexTokenKind.EndOfInput:
            case LatexTokenKind.EndGroup:
            case LatexTokenKind.AlignmentTab:
            case LatexTokenKind.MathShift:
                return true;
            case LatexTokenKind.Character:
                return inOptional && token.CodePoint == ']';
            case LatexTokenKind.ControlSymbol:
                return token.CodePoint == '\\';
            case LatexTokenKind.ControlWord:
                ReadOnlySpan<char> name = _tokens.NameOf(token);
                return name.SequenceEqual("end") || name.SequenceEqual("right") || name.SequenceEqual("middle");
            default:
                return false;
        }
    }

    // term = atom [ limits modifier ] [ scripts ]; scripts = "^" arg [ "_" arg ] | "_" arg [ "^" arg ] | primes [ scripts ].
    private LatexSyntax ParseTerm()
    {
        LatexToken first = _tokens.PeekMath();
        LatexSyntax? atom = TryParseAtom();
        LatexLimitsModifier limits = LatexLimitsModifier.None;
        while (_tokens.PeekMath() is { Kind: LatexTokenKind.ControlWord } next && TryGetLimitsModifier(next, out LatexLimitsModifier modifier))
        {
            if (atom is null)
            {
                Fail(LatexErrorCodes.Syntax, next, null, "a limits modifier must follow an operator");
            }

            _ = Next();
            limits = modifier;
        }

        LatexGroup? subscript = null;
        LatexGroup? superscript = null;
        int primes = 0;
        bool primesClosed = false;
        while (true)
        {
            LatexToken token = _tokens.PeekMath();
            if (token.IsCharacter('\''))
            {
                if (superscript is not null || primesClosed)
                {
                    Fail(LatexErrorCodes.Syntax, token, null, "double superscript: the primes follow a superscript");
                }

                while (_tokens.PeekMath().IsCharacter('\''))
                {
                    _ = Next();
                    primes++;
                }
            }
            else if (token.Kind == LatexTokenKind.Superscript)
            {
                if (superscript is not null)
                {
                    Fail(LatexErrorCodes.Syntax, token, null, "double superscript; put one of them in braces");
                }

                _ = Next();
                superscript = ParseScriptArgument(token);
                primesClosed |= primes > 0;
            }
            else if (token.Kind == LatexTokenKind.Subscript)
            {
                if (subscript is not null)
                {
                    Fail(LatexErrorCodes.Syntax, token, null, "double subscript; put one of them in braces");
                }

                _ = Next();
                subscript = ParseScriptArgument(token);
                primesClosed |= primes > 0;
            }
            else
            {
                break;
            }
        }

        if (subscript is null && superscript is null && primes == 0 && limits == LatexLimitsModifier.None)
        {
            // TryParseAtom returns null only before '^', '_' or a prime, and a limits modifier without an atom failed above.
            return atom!;
        }

        int start = atom?.Start ?? first.Start;
        return new LatexScripts(start, _lastEnd - start, atom, subscript, superscript, primes, limits);
    }

    private bool TryGetLimitsModifier(LatexToken token, out LatexLimitsModifier modifier)
    {
        ReadOnlySpan<char> name = _tokens.NameOf(token);
        modifier = name switch
        {
            "limits" => LatexLimitsModifier.Limits,
            "nolimits" => LatexLimitsModifier.NoLimits,
            "displaylimits" => LatexLimitsModifier.DisplayLimits,
            _ => LatexLimitsModifier.None,
        };
        return modifier != LatexLimitsModifier.None;
    }

    // atom = "{" formula "}" | command | environment | character. Returns null before '^', '_' and a prime, which start scripts without a base.
    private LatexSyntax? TryParseAtom()
    {
        LatexToken token = _tokens.PeekMath();
        switch (token.Kind)
        {
            case LatexTokenKind.Character:
                if (token.CodePoint == '\'')
                {
                    return null;
                }

                _ = Next();
                return new LatexCharacter(token.Start, token.Length, token.CodePoint);
            case LatexTokenKind.BeginGroup:
                _ = Next();
                return ParseBracedGroup(token, inOptional: false);
            case LatexTokenKind.Superscript:
            case LatexTokenKind.Subscript:
                return null;
            case LatexTokenKind.ControlWord when TryGetLimitsModifier(token, out _):
                return null;
            case LatexTokenKind.ControlWord:
            case LatexTokenKind.ControlSymbol:
                _ = Next();
                return ParseCommand(token);
            case LatexTokenKind.Parameter:
                Fail(LatexErrorCodes.Syntax, token, null, "'#' is a macro parameter, and macro definitions are not supported");
                return null;
            default:
                // The stop tokens never reach here: ParseFormula stops at them and single-token arguments check them first.
                ThrowStray(token);
                return null;
        }
    }

    private LatexGroup ParseBracedGroup(LatexToken open, bool inOptional)
    {
        Enter(open);
        (List<LatexSyntax> items, LatexToken stop) = ParseFormula(inOptional);
        if (stop.Kind != LatexTokenKind.EndGroup)
        {
            Fail(LatexErrorCodes.Syntax, stop, "'}'", "the group opened at offset " + MessageText.Invariant(open.Start) + " is not closed");
        }

        _ = Next();
        Leave();
        return new LatexGroup(open.Start, stop.End - open.Start, LatexGroupKind.Braced, items);
    }

    // arg = "{" formula "}" | token, after '^' or '_'.
    private LatexGroup ParseScriptArgument(LatexToken script)
    {
        return ParseMathArgument(script.Kind == LatexTokenKind.Superscript ? "a superscript after '^'" : "a subscript after '_'");
    }

    // ------------------------------------------------------------------ commands and their arguments

    private LatexSyntax ParseCommand(LatexToken token)
    {
        ReadOnlySpan<char> name = _tokens.NameOf(token);
        if (token.IsControlSymbol('\\'))
        {
            ThrowStray(token);
        }

        if (LatexCommands.TryGet(name, out LatexCommandInfo info))
        {
            switch (info.Role)
            {
                case LatexCommandRole.Begin:
                    return ParseEnvironment(token);
                case LatexCommandRole.Left:
                    return ParseDelimited(token);
                case LatexCommandRole.MacroDefinition:
                    Fail(LatexErrorCodes.Unsupported, token, null, LatexDiagnostics.MacroDefinitionReason);
                    break;
                case LatexCommandRole.Ordinary:
                    return ParseArguments(token, info);
                default:
                    // \end, \middle, \right and the limits modifiers only stop formulas or follow atoms; anywhere else they are stray.
                    ThrowStray(token);
                    break;
            }
        }

        if (LatexSymbols.TryGetSymbol(name, out LatexSymbol symbol))
        {
            return new LatexCommand(token.Start, token.Length, name.ToString(), LatexCommandKind.Symbol, isStarred: false, [], symbol.CodePoint);
        }

        return UnknownCommand(token);
    }

    private LatexCommand UnknownCommand(LatexToken token)
    {
        if (!_allowUnknownCommands)
        {
            Fail(
                LatexErrorCodes.Unsupported,
                token.Start,
                token.Length,
                _tokens.Describe(token),
                null,
                "the command is not supported",
                LatexDiagnostics.SuggestCommands(_tokens.NameOf(token), inText: false));
        }

        return new LatexCommand(token.Start, token.Length, _tokens.NameOf(token).ToString(), LatexCommandKind.Unknown, isStarred: false, []);
    }

    private LatexCommand ParseArguments(LatexToken token, LatexCommandInfo info)
    {
        string display = "\\" + info.Name;
        bool starred = false;
        if (info.AllowsStar && _tokens.PeekMath().IsCharacter('*'))
        {
            _ = Next();
            starred = true;
        }

        var arguments = new LatexSyntax?[info.Signature.Length];
        for (int i = 0; i < arguments.Length; i++)
        {
            arguments[i] = info.Signature[i] switch
            {
                'm' => ParseMathArgument("an argument of " + display),
                'o' => TryParseOptionalMath(),
                'O' => TryParseOptionalRaw(),
                'r' => ParseRawArgument(display),
                't' => ParseTextArgument(display),
                _ => ParseDelimiter(display),
            };
        }

        return new LatexCommand(token.Start, _lastEnd - token.Start, info.Name, LatexCommandKind.Command, starred, arguments);
    }

    // A required math argument: a braced group, or one token (a character or a command with its own arguments).
    private LatexGroup ParseMathArgument(string expected)
    {
        LatexToken token = _tokens.PeekMath();
        if (token.Kind == LatexTokenKind.BeginGroup)
        {
            _ = Next();
            return ParseBracedGroup(token, inOptional: false);
        }

        bool single = token.Kind switch
        {
            LatexTokenKind.Character => token.CodePoint != '\'',
            LatexTokenKind.ControlWord => !IsStop(token, inOptional: false) && !TryGetLimitsModifier(token, out _),
            LatexTokenKind.ControlSymbol => !IsStop(token, inOptional: false),
            _ => false,
        };
        if (!single)
        {
            Fail(LatexErrorCodes.Syntax, token, expected, null);
        }

        Enter(token);
        LatexSyntax atom = TryParseAtom()!;
        Leave();
        return new LatexGroup(atom.Start, atom.Length, LatexGroupKind.Implicit, [atom]);
    }

    private LatexGroup? TryParseOptionalMath()
    {
        LatexToken open = _tokens.PeekMath();
        if (!open.IsCharacter('['))
        {
            return null;
        }

        _ = Next();
        Enter(open);
        (List<LatexSyntax> items, LatexToken stop) = ParseFormula(inOptional: true);
        if (!stop.IsCharacter(']'))
        {
            Fail(LatexErrorCodes.Syntax, stop, "']'", "the optional argument opened at offset " + MessageText.Invariant(open.Start) + " is not closed");
        }

        _ = Next();
        Leave();
        return new LatexGroup(open.Start, stop.End - open.Start, LatexGroupKind.Optional, items);
    }

    private LatexRaw? TryParseOptionalRaw()
    {
        if (!_tokens.PeekMath().IsCharacter('['))
        {
            return null;
        }

        _ = Next();
        return ReadRaw(']');
    }

    private LatexRaw ParseRawArgument(string command)
    {
        LatexToken open = _tokens.PeekMath();
        if (open.Kind != LatexTokenKind.BeginGroup)
        {
            Fail(LatexErrorCodes.Syntax, open, "'{' after " + command, null);
        }

        _ = Next();
        return ReadRaw('}');
    }

    private LatexRaw ReadRaw(char close)
    {
        (int start, string value) = _tokens.ReadRaw(close);
        _lastEnd = _tokens.Position;
        return new LatexRaw(start, value.Length, value);
    }

    // One delimiter token after \left, \middle, \right, \big… or \not: a character or a symbol command.
    private LatexSyntax ParseDelimiter(string command)
    {
        LatexToken token = Next();
        if (token.Kind == LatexTokenKind.Character)
        {
            return new LatexCharacter(token.Start, token.Length, token.CodePoint);
        }

        if (token.Kind is LatexTokenKind.ControlWord or LatexTokenKind.ControlSymbol)
        {
            ReadOnlySpan<char> name = _tokens.NameOf(token);
            if (LatexSymbols.TryGetSymbol(name, out LatexSymbol symbol))
            {
                return new LatexCommand(token.Start, token.Length, name.ToString(), LatexCommandKind.Symbol, isStarred: false, [], symbol.CodePoint);
            }
        }

        Fail(LatexErrorCodes.Syntax, token, "a delimiter or symbol after " + command, null);
        throw new UnreachableException();
    }

    // ------------------------------------------------------------------ \left … \right

    private LatexDelimited ParseDelimited(LatexToken left)
    {
        Enter(left);
        LatexSyntax open = ParseDelimiter(@"\left");
        var parts = new List<LatexGroup>();
        var middles = new List<LatexSyntax>();
        while (true)
        {
            int partStart = _lastEnd;
            (List<LatexSyntax> items, LatexToken stop) = ParseFormula(inOptional: false);
            parts.Add(ImplicitGroup(items, partStart));
            if (IsCommand(stop, "middle", _tokens))
            {
                _ = Next();
                middles.Add(ParseDelimiter(@"\middle"));
                continue;
            }

            if (IsCommand(stop, "right", _tokens))
            {
                _ = Next();
                LatexSyntax close = ParseDelimiter(@"\right");
                Leave();
                return new LatexDelimited(left.Start, close.End - left.Start, open, parts, middles, close);
            }

            Fail(LatexErrorCodes.Syntax, stop, @"\right", @"the \left at offset " + MessageText.Invariant(left.Start) + " is not closed");
        }
    }

    // ------------------------------------------------------------------ environments

    // environment = "\begin{" name "}" [ "[" position "]" ] [ "{" column-spec "}" ] row { "\\" row } "\end{" name "}"; row = formula { "&" formula }.
    private LatexEnvironment ParseEnvironment(LatexToken begin)
    {
        LatexRaw name = ParseEnvironmentName(@"\begin");
        if (!LatexCommands.TryGetEnvironment(name.Value, out LatexEnvironmentInfo info))
        {
            Fail(LatexErrorCodes.Unsupported, name.Start, name.Length, MessageText.Sanitize(name.Value), null, "the environment is not supported");
        }

        Enter(begin);
        LatexRaw? position = info.AllowsPosition ? TryParseOptionalRaw() : null;
        LatexRaw? columns = info.HasColumns ? ParseRawArgument(@"\begin{" + info.Name + "}") : null;
        var rows = new List<IReadOnlyList<LatexGroup>>();
        var cells = new List<LatexGroup>();
        while (true)
        {
            int cellStart = _lastEnd;
            (List<LatexSyntax> items, LatexToken stop) = ParseFormula(inOptional: false);
            cells.Add(ImplicitGroup(items, cellStart));
            if (stop.Kind == LatexTokenKind.AlignmentTab)
            {
                _ = Next();
                continue;
            }

            if (stop.IsControlSymbol('\\'))
            {
                _ = Next();

                // The vertical space of "\\[2pt]" is skipped; only a bracket right after the "\\" counts, so that a row may start with '['.
                if (_tokens.Position < _text.Length && _text[_tokens.Position] == '[')
                {
                    _ = _tokens.ReadMath();
                    _ = ReadRaw(']');
                }

                rows.Add(cells);
                cells = [];
                continue;
            }

            if (IsCommand(stop, "end", _tokens))
            {
                _ = Next();
                LatexRaw endName = ParseEnvironmentName(@"\end");
                if (!string.Equals(endName.Value, info.Name, StringComparison.Ordinal))
                {
                    Fail(
                        LatexErrorCodes.Syntax,
                        stop.Start,
                        _lastEnd - stop.Start,
                        MessageText.Sanitize(@"\end{" + endName.Value + "}"),
                        MessageText.Sanitize(@"\end{" + info.Name + "}"),
                        @"the environment opened at offset " + MessageText.Invariant(begin.Start) + " ends with another name");
                }

                // A row break right before \end does not start a row, as in LaTeX.
                if (rows.Count == 0 || cells.Count > 1 || cells[0].Items.Count > 0)
                {
                    rows.Add(cells);
                }

                Leave();
                return new LatexEnvironment(begin.Start, _lastEnd - begin.Start, info.Name, position, columns, rows);
            }

            Fail(
                LatexErrorCodes.Syntax,
                stop,
                MessageText.Sanitize(@"\end{" + info.Name + "}"),
                "the environment opened at offset " + MessageText.Invariant(begin.Start) + " is not closed");
        }
    }

    private LatexRaw ParseEnvironmentName(string command)
    {
        LatexRaw name = ParseRawArgument(command);
        string value = name.Value;
        bool valid = value.Length > 0;
        for (int i = 0; i < value.Length && valid; i++)
        {
            valid = char.IsAsciiLetter(value[i]) || (value[i] == '*' && i == value.Length - 1 && i > 0);
        }

        if (!valid)
        {
            Fail(LatexErrorCodes.Syntax, name.Start, name.Length, "'" + MessageText.Sanitize(value) + "'", "an environment name after " + command, null);
        }

        return name;
    }

    // ------------------------------------------------------------------ text

    // A text argument: a braced group read in text mode, or one character.
    private LatexText ParseTextArgument(string command)
    {
        LatexToken open = _tokens.PeekMath();
        if (open.Kind == LatexTokenKind.Character && open.CodePoint != '\'')
        {
            _ = Next();
            return new LatexText(open.Start, open.Length, [new LatexTextSpan(open.Start, open.Length, char.ConvertFromUtf32(open.CodePoint))]);
        }

        if (open.Kind != LatexTokenKind.BeginGroup)
        {
            Fail(LatexErrorCodes.Syntax, open, "'{' after " + command, null);
        }

        _ = Next();
        return ParseTextGroup(open);
    }

    // The content of a text group after its '{', through the matching '}'.
    private LatexText ParseTextGroup(LatexToken open)
    {
        Enter(open);
        var parts = new List<LatexSyntax>();
        ReadTextContent(open, parts);
        Leave();
        return new LatexText(open.Start, _lastEnd - open.Start, parts);
    }

    private void ReadTextContent(LatexToken open, List<LatexSyntax> parts)
    {
        var span = new TextSpanBuilder(parts);
        while (true)
        {
            LatexToken token = _tokens.ReadText();
            _lastEnd = _tokens.Position;
            switch (token.Kind)
            {
                case LatexTokenKind.EndOfInput:
                    Fail(LatexErrorCodes.Syntax, token, "'}'", "the text opened at offset " + MessageText.Invariant(open.Start) + " is not closed");
                    return;
                case LatexTokenKind.EndGroup:
                    _lastEnd = token.End;
                    span.Flush();
                    return;
                case LatexTokenKind.BeginGroup:
                    // Braces inside text only group; their content joins the surrounding text.
                    span.Flush();
                    Enter(token);
                    ReadTextContent(token, parts);
                    Leave();
                    break;
                case LatexTokenKind.Whitespace:
                    span.Append(token, " ");
                    break;
                case LatexTokenKind.Character:
                    span.Append(token, token.CodePoint == '~' ? " " : char.ConvertFromUtf32(token.CodePoint));
                    break;
                case LatexTokenKind.MathShift:
                    span.Flush();
                    parts.Add(ParseInlineMath(token));
                    break;
                case LatexTokenKind.ControlSymbol:
                    ReadTextControlSymbol(token, span);
                    break;
                case LatexTokenKind.ControlWord:
                    ReadTextControlWord(token, span, parts);
                    break;
                default:
                    Fail(LatexErrorCodes.Syntax, token, null, "the character is only allowed in math mode; escape it with a backslash");
                    return;
            }
        }
    }

    private void ReadTextControlSymbol(LatexToken token, TextSpanBuilder span)
    {
        switch (token.CodePoint)
        {
            case '{' or '}' or '$' or '&' or '#' or '_' or '%':
                span.Append(token, char.ConvertFromUtf32(token.CodePoint));
                return;
            case ' ':
                span.Append(token, " ");
                return;
            case ',':
                span.Append(token, " ");
                return;
            case '^' or '~':
                // \^{} and \~{} are the characters themselves; an accent over a letter is not supported in text.
                int saved = _tokens.Position;
                if (_tokens.ReadText() is { Kind: LatexTokenKind.BeginGroup } && _tokens.ReadText() is { Kind: LatexTokenKind.EndGroup } close)
                {
                    _lastEnd = close.End;
                    span.Append(token, token.CodePoint == '^' ? "^" : "~", close.End);
                    return;
                }

                _tokens.Position = saved;
                break;
            default:
                break;
        }

        UnknownTextCommand(token, span);
    }

    private void ReadTextControlWord(LatexToken token, TextSpanBuilder span, List<LatexSyntax> parts)
    {
        ReadOnlySpan<char> name = _tokens.NameOf(token);
        if (!LatexCommands.TryGetText(name, out LatexCommandInfo info))
        {
            // A macro definition is refused with or without the option for unknown commands.
            if (LatexCommands.IsMacroDefinition(name))
            {
                Fail(LatexErrorCodes.Unsupported, token, null, LatexDiagnostics.MacroDefinitionReason);
            }

            UnknownTextCommand(token, span);
            return;
        }

        if (info.Signature.Length == 0)
        {
            // An escape, optionally followed by an empty group: \textbackslash{}.
            string text = info.Name switch
            {
                "textbackslash" => "\\",
                "textasciicircum" => "^",
                _ => "~",
            };
            int end = token.End;
            int saved = _tokens.Position;
            if (_tokens.ReadText() is { Kind: LatexTokenKind.BeginGroup } && _tokens.ReadText() is { Kind: LatexTokenKind.EndGroup } close)
            {
                end = close.End;
            }
            else
            {
                _tokens.Position = saved;
            }

            _lastEnd = _tokens.Position;
            span.Append(token, text, end);
            return;
        }

        // A nested text command: its argument must be braced.
        span.Flush();
        LatexToken open = _tokens.ReadText();
        while (open.Kind == LatexTokenKind.Whitespace)
        {
            open = _tokens.ReadText();
        }

        if (open.Kind != LatexTokenKind.BeginGroup)
        {
            Fail(LatexErrorCodes.Syntax, open, "'{' after \\" + info.Name, null);
        }

        LatexText argument = ParseTextGroup(open);
        parts.Add(new LatexCommand(token.Start, argument.End - token.Start, info.Name, LatexCommandKind.Command, isStarred: false, [argument]));
    }

    private void UnknownTextCommand(LatexToken token, TextSpanBuilder span)
    {
        if (!_allowUnknownCommands)
        {
            Fail(
                LatexErrorCodes.Unsupported,
                token.Start,
                token.Length,
                _tokens.Describe(token),
                null,
                "the command is not supported in text",
                LatexDiagnostics.SuggestCommands(_tokens.NameOf(token), inText: true));
        }

        // The command stays as written; the white space it swallowed stays as one space.
        span.Append(token, _text.Substring(token.Start, token.Length));
        if (_tokens.Position > token.End)
        {
            span.Append(new LatexToken(LatexTokenKind.Whitespace, token.End, _tokens.Position - token.End), " ");
        }
    }

    // Math inside text, "$…$", after the opening '$'.
    private LatexGroup ParseInlineMath(LatexToken open)
    {
        Enter(open);
        (List<LatexSyntax> items, LatexToken stop) = ParseFormula(inOptional: false);
        if (stop.Kind != LatexTokenKind.MathShift)
        {
            Fail(LatexErrorCodes.Syntax, stop, "'$'", "the math opened at offset " + MessageText.Invariant(open.Start) + " is not closed");
        }

        _ = Next();
        Leave();
        return new LatexGroup(open.Start, stop.End - open.Start, LatexGroupKind.Implicit, items);
    }

    // ------------------------------------------------------------------ helpers

    private LatexToken Next()
    {
        LatexToken token = _tokens.ReadMath();
        _lastEnd = token.End;
        return token;
    }

    // One more level of nesting; fails with PSA1906 past Math.MaxNestingDepth, before the parser recurses any deeper.
    private void Enter(LatexToken token)
    {
        if (++_depth > MathLimits.MaxNestingDepth)
        {
            Fail(
                LatexErrorCodes.Limit,
                token,
                null,
                "the formula nests deeper than " + MessageText.Invariant(MathLimits.MaxNestingDepth) + " levels (Math.MaxNestingDepth)");
        }
    }

    private void Leave()
    {
        _depth--;
    }

    // A token that closes something that is not open, or that may only appear somewhere else.
    [DoesNotReturn]
    private void ThrowStray(LatexToken token)
    {
        string reason = token.Kind switch
        {
            LatexTokenKind.EndGroup => "there is no '{' for this '}'",
            LatexTokenKind.AlignmentTab => "'&' separates cells and is only allowed in an environment",
            LatexTokenKind.MathShift => "'$' is only allowed inside text, around math; give the formula without '$'",
            LatexTokenKind.ControlSymbol when token.CodePoint == '\\' => @"'\\' starts a row and is only allowed in an environment",
            LatexTokenKind.ControlWord when IsCommand(token, "end", _tokens) => @"there is no \begin for this \end",
            LatexTokenKind.ControlWord when IsCommand(token, "right", _tokens) => @"there is no \left for this \right",
            LatexTokenKind.ControlWord when IsCommand(token, "middle", _tokens) => @"\middle is only allowed between \left and \right",
            LatexTokenKind.ControlWord when TryGetLimitsModifier(token, out _) => "a limits modifier must follow an operator",
            _ => "the token is not allowed here",
        };
        Fail(LatexErrorCodes.Syntax, token, null, reason);
    }

    [DoesNotReturn]
    private void Fail(DiagnosticCode code, LatexToken token, string? expected, string? reason)
    {
        Fail(code, token.Start, token.Length, _tokens.Describe(token), expected, reason);
    }

    [DoesNotReturn]
    private void Fail(
        DiagnosticCode code,
        int position,
        int length,
        string found,
        string? expected,
        string? reason,
        IReadOnlyList<string>? suggestions = null)
    {
        MathParseException.Throw(_reporter, code, _text, position, length, found, expected, reason, suggestions);
    }

    // Collects consecutive text into one span, remembering where in the input it came from.
    private sealed class TextSpanBuilder
    {
        private readonly List<LatexSyntax> _parts;
        private readonly StringBuilder _text = new();
        private int _start = -1;
        private int _end;

        internal TextSpanBuilder(List<LatexSyntax> parts)
        {
            _parts = parts;
        }

        internal void Append(LatexToken token, string text, int end = -1)
        {
            if (_start < 0)
            {
                _start = token.Start;
            }

            // White space collapses to one space, also across a comment or an escape that produced a space.
            if (text == " " && _text.Length > 0 && _text[^1] == ' ')
            {
                _end = Math.Max(_end, token.End);
                return;
            }

            _text.Append(text);
            _end = end < 0 ? token.End : end;
        }

        internal void Flush()
        {
            if (_start < 0)
            {
                return;
            }

            _parts.Add(new LatexTextSpan(_start, _end - _start, _text.ToString()));
            _text.Clear();
            _start = -1;
        }
    }
}
