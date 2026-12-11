// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using PowerSharp.Enhancements;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Binding.Expressions;

/// <summary>
/// Parses binding templates (FR-ENH-040, FR-ENH-042, FR-ENH-043, FR-ENH-047, T40.06.01). The language is
/// the one of <c>docs/binding/grammar.md</c>: text, <c>{{path | filter(arg)}}</c>, <c>{{#each path}}</c>,
/// <c>{{#if path}}</c>, <c>{{else}}</c>, <c>{{/each}}</c>, <c>{{/if}}</c> and the escape <c>\{{</c>. Nothing else is
/// accepted inside braces, so a template can never express code.
/// </summary>
/// <remarks>
/// <see cref="Parse"/> checks that blocks are balanced. <see cref="ParseFragment"/> does not, because a block can
/// span paragraphs while tokens are scanned one paragraph at a time (S40.07). Both return the same flat node list.
/// The parser is iterative and runs in linear time, so hostile input cannot overflow the stack.
/// </remarks>
internal sealed class BindingParser
{
    /// <summary>The default maximum nesting depth of blocks (FR-ENH-400).</summary>
    internal const int DefaultMaxNestingDepth = 16;

    /// <summary>The name of the limit reported by <see cref="ResourceLimitExceededException"/> when blocks nest too deeply.</summary>
    internal const string NestingLimitName = "MaxBindingNestingDepth";

    private const string StartOfTagExpected = "a path, '#', '/' or 'else'";
    private const string BlockKeywordExpected = "'each' or 'if'";
    private const int MaxDisplayLength = 40;

    private readonly string _text;
    private readonly BindingLexer _lexer;
    private readonly List<BindingNode> _nodes = [];
    private readonly List<OpenBlock> _blocks = [];
    private readonly bool _checkBlocks;
    private readonly int _maxDepth;
    private BindingToken _token;
    private int _lastEnd;

    private BindingParser(string text, bool checkBlocks, int maxDepth)
    {
        _text = text;
        _lexer = new BindingLexer(text);
        _checkBlocks = checkBlocks;
        _maxDepth = maxDepth;
    }

    /// <summary>Parses a complete template and checks that its blocks are balanced and nest at most <paramref name="maxNestingDepth"/> deep.</summary>
    /// <param name="text">The template text.</param>
    /// <param name="maxNestingDepth">The deepest allowed block nesting (default 16, FR-ENH-400).</param>
    /// <returns>The nodes in source order; they tile <paramref name="text"/> without gaps.</returns>
    /// <exception cref="BindingSyntaxException">The template is malformed or its blocks are unbalanced.</exception>
    /// <exception cref="ResourceLimitExceededException">Blocks nest deeper than <paramref name="maxNestingDepth"/>.</exception>
    public static IReadOnlyList<BindingNode> Parse(string text, int maxNestingDepth = DefaultMaxNestingDepth)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(maxNestingDepth);
        return new BindingParser(text, checkBlocks: true, maxNestingDepth).Run();
    }

    /// <summary>Parses a complete template with the nesting limit of <paramref name="limits"/> (<see cref="EnhancementLimits.MaxBindingNestingDepth"/>).</summary>
    /// <param name="text">The template text.</param>
    /// <param name="limits">The enhancement limits to read the nesting limit from.</param>
    /// <returns>The nodes in source order; they tile <paramref name="text"/> without gaps.</returns>
    /// <exception cref="BindingSyntaxException">The template is malformed or its blocks are unbalanced.</exception>
    /// <exception cref="ResourceLimitExceededException">Blocks nest deeper than the limit.</exception>
    public static IReadOnlyList<BindingNode> ParseWithLimits(string text, EnhancementLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return Parse(text, limits.MaxBindingNestingDepth);
    }

    /// <summary>
    /// Parses a fragment of a template, such as the text of one paragraph. Tag syntax is checked, but block
    /// balance is not: an open, <c>else</c> or close tag may be matched by another fragment.
    /// </summary>
    /// <param name="text">The fragment text.</param>
    /// <returns>The nodes in source order; they tile <paramref name="text"/> without gaps.</returns>
    /// <exception cref="BindingSyntaxException">A tag is malformed.</exception>
    public static IReadOnlyList<BindingNode> ParseFragment(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new BindingParser(text, checkBlocks: false, DefaultMaxNestingDepth).Run();
    }

    /// <summary>Returns the canonical source text of <paramref name="nodes"/>, which parses back to equivalent nodes.</summary>
    /// <param name="nodes">The nodes.</param>
    /// <returns>The canonical text.</returns>
    public static string Format(IEnumerable<BindingNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        var builder = new StringBuilder();
        foreach (BindingNode node in nodes)
        {
            node.AppendTo(builder);
        }

        return builder.ToString();
    }

    private static string Quote(string text)
    {
        return "'" + text + "'";
    }

    private static string CloseTag(BindingBlockKind block)
    {
        return "'{{/" + BindingNode.KeywordOf(block) + "}}'";
    }

    private static string Truncate(string text)
    {
        if (text.Length <= MaxDisplayLength)
        {
            return text;
        }

        int length = MaxDisplayLength;
        if (char.IsHighSurrogate(text[length - 1]))
        {
            length--;
        }

        return string.Concat(text.AsSpan(0, length), "...");
    }

    private static string Describe(BindingToken token)
    {
        return token.Kind switch
        {
            BindingTokenKind.EndOfInput => "end of input",
            BindingTokenKind.OpenBraces => "'{{'",
            BindingTokenKind.CloseBraces => "'}}'",
            BindingTokenKind.Hash => "'#'",
            BindingTokenKind.Slash => "'/'",
            BindingTokenKind.Pipe => "'|'",
            BindingTokenKind.Dot => "'.'",
            BindingTokenKind.ParentStep => "'../'",
            BindingTokenKind.LeftBracket => "'['",
            BindingTokenKind.RightBracket => "']'",
            BindingTokenKind.LeftParen => "'('",
            BindingTokenKind.RightParen => "')'",
            BindingTokenKind.Comma => "','",
            BindingTokenKind.Identifier => "identifier " + Quote(Truncate(token.Text)),
            BindingTokenKind.LoopVariable => Quote("@" + Truncate(token.Text)),
            BindingTokenKind.String => "a string",
            BindingTokenKind.Number => "number " + Quote(Truncate(token.Text)),
            BindingTokenKind.Unknown => "character " + token.Text,
            _ => "text",
        };
    }

    private static string ExpectedAfterPath(BindingPath path, bool filtersAllowed)
    {
        if (path.Variable != BindingLoopVariable.None)
        {
            return filtersAllowed ? "'|' or '}}'" : "'}}'";
        }

        return filtersAllowed ? "'.', '[', '|' or '}}'" : "'.', '[' or '}}'";
    }

    private ReadOnlyCollection<BindingNode> Run()
    {
        while (!_lexer.AtEnd)
        {
            if (_lexer.AtTagStart)
            {
                ParseTag();
            }
            else
            {
                BindingToken text = _lexer.ReadText();
                _nodes.Add(new BindingTextNode(text.Offset, text.Length, text.Text));
            }
        }

        if (_checkBlocks && _blocks.Count > 0)
        {
            OpenBlock open = _blocks[^1];
            throw new BindingSyntaxException(_text.Length, CloseTag(open.Kind), "end of input", open.Offset);
        }

        return _nodes.AsReadOnly();
    }

    private void Advance()
    {
        _lastEnd = _token.End;
        _token = _lexer.Next();
    }

    private BindingSyntaxException Error(string expected)
    {
        return new BindingSyntaxException(_token.Offset, expected, Describe(_token));
    }

    private void ParseTag()
    {
        int start = _lexer.Position;
        Advance();

        // The first token is the "{{" that the lexer already saw; read the token after it.
        Advance();
        BindingNode node;
        switch (_token.Kind)
        {
            case BindingTokenKind.Hash:
                node = ParseBlockOpen(start);
                break;
            case BindingTokenKind.Slash:
                node = ParseBlockClose(start);
                break;
            case BindingTokenKind.Identifier when _token.Text == "else":
                Advance();
                ExpectCloseBraces("'}}'");
                node = new BindingElseNode(start, _token.End - start);
                RegisterElse(start);
                break;
            case BindingTokenKind.Identifier:
            case BindingTokenKind.LeftBracket:
            case BindingTokenKind.ParentStep:
            case BindingTokenKind.LoopVariable:
                node = ParseValue(start);
                break;
            default:
                throw Error(StartOfTagExpected);
        }

        _nodes.Add(node);
    }

    private BindingBlockOpenNode ParseBlockOpen(int start)
    {
        Advance();
        BindingBlockKind block = ParseKeyword();
        Advance();
        BindingPath path = ParsePath();
        ExpectCloseBraces(ExpectedAfterPath(path, filtersAllowed: false));
        RegisterOpen(block, start);
        return new BindingBlockOpenNode(start, _token.End - start, block, path);
    }

    private BindingCloseNode ParseBlockClose(int start)
    {
        Advance();
        BindingBlockKind block = ParseKeyword();
        Advance();
        ExpectCloseBraces("'}}'");
        RegisterClose(block, start);
        return new BindingCloseNode(start, _token.End - start, block);
    }

    private BindingValueNode ParseValue(int start)
    {
        BindingPath path = ParsePath();
        List<BindingFilterCall> filters = [];
        while (_token.Kind == BindingTokenKind.Pipe)
        {
            filters.Add(ParseFilter());
        }

        ExpectCloseBraces(filters.Count == 0 ? ExpectedAfterPath(path, filtersAllowed: true) : "'|' or '}}'");
        return new BindingValueNode(start, _token.End - start, path, filters.AsReadOnly());
    }

    private BindingBlockKind ParseKeyword()
    {
        if (_token.Kind == BindingTokenKind.Identifier)
        {
            if (_token.Text == "each")
            {
                return BindingBlockKind.Each;
            }

            if (_token.Text == "if")
            {
                return BindingBlockKind.If;
            }
        }

        throw Error(BlockKeywordExpected);
    }

    private void ExpectCloseBraces(string expected)
    {
        if (_token.Kind != BindingTokenKind.CloseBraces)
        {
            throw Error(expected);
        }
    }

    private BindingPath ParsePath()
    {
        int start = _token.Offset;
        int parents = 0;
        while (_token.Kind == BindingTokenKind.ParentStep)
        {
            parents++;
            Advance();
        }

        if (_token.Kind == BindingTokenKind.LoopVariable)
        {
            BindingLoopVariable variable = _token.Text switch
            {
                "index" => BindingLoopVariable.Index,
                "first" => BindingLoopVariable.First,
                "last" => BindingLoopVariable.Last,
                _ => BindingLoopVariable.None,
            };
            if (variable == BindingLoopVariable.None)
            {
                throw Error("'@index', '@first' or '@last'");
            }

            Advance();
            return new BindingPath(start, _lastEnd - start, parents, variable, []);
        }

        List<BindingPathSegment> segments = [];
        if (_token.Kind == BindingTokenKind.Identifier)
        {
            segments.Add(BindingPathSegment.FromKey(_token.Text));
            Advance();
        }
        else if (_token.Kind == BindingTokenKind.LeftBracket)
        {
            segments.Add(ParseBracket());
        }
        else
        {
            throw Error(parents == 0
                ? "a path (an identifier, '[', '../' or '@index', '@first', '@last')"
                : "a path segment (an identifier, '[' or '@index', '@first', '@last')");
        }

        while (true)
        {
            if (_token.Kind == BindingTokenKind.Dot)
            {
                Advance();
                if (_token.Kind != BindingTokenKind.Identifier)
                {
                    throw Error("an identifier after '.'");
                }

                segments.Add(BindingPathSegment.FromKey(_token.Text));
                Advance();
            }
            else if (_token.Kind == BindingTokenKind.LeftBracket)
            {
                segments.Add(ParseBracket());
            }
            else
            {
                break;
            }
        }

        return new BindingPath(start, _lastEnd - start, parents, BindingLoopVariable.None, segments.AsReadOnly());
    }

    private BindingPathSegment ParseBracket()
    {
        Advance();
        BindingPathSegment segment;
        if (_token.Kind == BindingTokenKind.Number)
        {
            // An index is a plain decimal integer: no sign, no fraction.
            if (!int.TryParse(_token.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int index))
            {
                bool plainDigits = _token.Text.Length > 0 && _token.Text[0] != '-' && _token.Text.IndexOf('.', StringComparison.Ordinal) < 0;
                throw Error(plainDigits ? "an index of at most 2147483647" : "a non-negative integer index or a quoted key");
            }

            segment = BindingPathSegment.FromIndex(index);
        }
        else if (_token.Kind == BindingTokenKind.String)
        {
            segment = BindingPathSegment.FromKey(_token.Text);
        }
        else
        {
            throw Error("a non-negative integer index or a quoted key");
        }

        Advance();
        if (_token.Kind != BindingTokenKind.RightBracket)
        {
            throw Error("']'");
        }

        Advance();
        return segment;
    }

    private BindingFilterCall ParseFilter()
    {
        // The current token is the pipe.
        Advance();
        if (_token.Kind != BindingTokenKind.Identifier)
        {
            throw Error("a filter name");
        }

        int start = _token.Offset;
        string name = _token.Text;
        Advance();
        List<BindingArgument> arguments = [];
        if (_token.Kind == BindingTokenKind.LeftParen)
        {
            Advance();
            while (true)
            {
                arguments.Add(ParseArgument());
                if (_token.Kind == BindingTokenKind.Comma)
                {
                    Advance();
                    continue;
                }

                break;
            }

            if (_token.Kind != BindingTokenKind.RightParen)
            {
                throw Error("',' or ')'");
            }

            Advance();
        }
        else if (_token.Kind != BindingTokenKind.Pipe && _token.Kind != BindingTokenKind.CloseBraces)
        {
            throw Error("'(', '|' or '}}'");
        }

        return new BindingFilterCall(start, _lastEnd - start, name, arguments.AsReadOnly());
    }

    private BindingArgument ParseArgument()
    {
        BindingArgument argument;
        if (_token.Kind == BindingTokenKind.String)
        {
            argument = BindingArgument.FromString(_token.Text, _token.Offset, _token.Length);
        }
        else if (_token.Kind == BindingTokenKind.Number)
        {
            if (!decimal.TryParse(_token.Text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal number))
            {
                throw Error("a number within the range of a decimal");
            }

            argument = BindingArgument.FromNumber(number, _token.Offset, _token.Length);
        }
        else
        {
            throw Error("a string or number argument");
        }

        Advance();
        return argument;
    }

    private void RegisterOpen(BindingBlockKind block, int offset)
    {
        if (!_checkBlocks)
        {
            return;
        }

        if (_blocks.Count >= _maxDepth)
        {
            throw new ResourceLimitExceededException(new LimitId(NestingLimitName), _maxDepth, (long)_blocks.Count + 1);
        }

        _blocks.Add(new OpenBlock(block, offset, hasElse: false));
    }

    private void RegisterElse(int offset)
    {
        if (!_checkBlocks)
        {
            return;
        }

        if (_blocks.Count == 0)
        {
            throw new BindingSyntaxException(offset, "an enclosing '{{#if}}' block", "'{{else}}'");
        }

        OpenBlock open = _blocks[^1];
        if (open.Kind != BindingBlockKind.If)
        {
            throw new BindingSyntaxException(offset, "an enclosing '{{#if}}' block", "'{{else}}' inside '{{#each}}'", open.Offset);
        }

        if (open.HasElse)
        {
            throw new BindingSyntaxException(offset, CloseTag(BindingBlockKind.If), "a second '{{else}}'", open.Offset);
        }

        _blocks[^1] = new OpenBlock(open.Kind, open.Offset, hasElse: true);
    }

    private void RegisterClose(BindingBlockKind block, int offset)
    {
        if (!_checkBlocks)
        {
            return;
        }

        if (_blocks.Count == 0)
        {
            throw new BindingSyntaxException(offset, "an open " + Quote("{{#" + BindingNode.KeywordOf(block) + "}}") + " block", CloseTag(block));
        }

        OpenBlock open = _blocks[^1];
        if (open.Kind != block)
        {
            throw new BindingSyntaxException(offset, CloseTag(open.Kind), CloseTag(block), open.Offset);
        }

        _blocks.RemoveAt(_blocks.Count - 1);
    }

    private readonly struct OpenBlock
    {
        public OpenBlock(BindingBlockKind kind, int offset, bool hasElse)
        {
            Kind = kind;
            Offset = offset;
            HasElse = hasElse;
        }

        public BindingBlockKind Kind { get; }

        public int Offset { get; }

        public bool HasElse { get; }
    }
}
