// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace PowerSharp.Testing.Corpus;

/// <summary>
/// A tag query (FR-TST-043): the only way, besides named subsets, in which a harness selects corpus files, for
/// example <c>format:pptx and feature:table and not malformed</c>.
/// </summary>
/// <remarks>
/// <para>
/// Grammar, with <c>not</c> binding tighter than <c>and</c> and <c>and</c> tighter than <c>or</c>:
/// </para>
/// <code>
/// query   = or
/// or      = and { "or" and }
/// and     = not { "and" not }
/// not     = "not" not | primary
/// primary = "(" or ")" | tag
/// </code>
/// <para>
/// A tag is a run of characters without white space and without parentheses, exactly the tags the manifest schema
/// allows (<c>corpus/manifest.schema.json</c>): a bare word such as <c>malformed</c> or <c>kind:value</c> such as
/// <c>format:pptx</c>. The value may contain further colons (<c>el:p:sp</c>) and slashes
/// (<c>ns:http://schemas.openxmlformats.org/presentationml/2006/main</c>); characters the scanner percent-encodes
/// are written percent-encoded. A tag matches a file when the file has exactly that tag (ordinal comparison).
/// The words <c>and</c>, <c>or</c> and <c>not</c> are operators in any letter case and so cannot be bare tags.
/// </para>
/// <para>
/// The text before the first colon of a tag is its prefix. A query is rejected when a prefix is not known
/// (<see cref="DefaultPrefixes"/>, or the set passed to <see cref="Parse"/>), because a mistyped prefix would
/// otherwise select nothing and let a test pass without testing anything. Syntax errors and unknown prefixes throw a
/// <see cref="TagQueryException"/> that names the position.
/// </para>
/// </remarks>
public sealed class TagQuery
{
    /// <summary>The largest nesting depth of parentheses and <c>not</c> operators; deeper queries are rejected.</summary>
    public const int MaxDepth = 64;

    // The prefixes of the scanner (tools/corpus/Scanner, FR-TST-044) plus the manual tag prefixes of the corpus
    // chapter. This list is kept in step with the scanner by hand, because the test utilities must not reference
    // the corpus tool. CorpusCatalog adds every prefix that occurs in the manifests it loads, so a new manual tag
    // kind needs no change here.
    private static readonly FrozenSet<string> s_defaultPrefixes = new[]
    {
        "cfb",
        "conformance",
        "container",
        "ct",
        "el",
        "embedded",
        "encrypted",
        "encryption",
        "feature",
        "format",
        "macro",
        "mimetype",
        "ns",
        "part",
        "rel",
        "rel-external",
        "scan",
    }.ToFrozenSet(StringComparer.Ordinal);

    private readonly Node _root;

    private TagQuery(string text, Node root, IReadOnlyList<string> terms)
    {
        Text = text;
        _root = root;
        Terms = terms;
    }

    /// <summary>Gets the prefixes that are accepted when no other set is given: those of the scanner and of the manual tags of the corpus chapter.</summary>
    public static IReadOnlySet<string> DefaultPrefixes => s_defaultPrefixes;

    /// <summary>Gets the text the query was parsed from.</summary>
    public string Text { get; }

    /// <summary>Gets the distinct tags the query mentions, in order of first appearance.</summary>
    public IReadOnlyList<string> Terms { get; }

    /// <summary>Parses a tag query.</summary>
    /// <param name="text">The query text.</param>
    /// <param name="knownPrefixes">The accepted tag prefixes, or <see langword="null"/> for <see cref="DefaultPrefixes"/>.</param>
    /// <returns>The query.</returns>
    /// <exception cref="TagQueryException">The text is not a valid query or uses an unknown tag prefix.</exception>
    public static TagQuery Parse(string text, IReadOnlySet<string>? knownPrefixes = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new Parser(text, knownPrefixes ?? s_defaultPrefixes).Parse();
    }

    /// <summary>Tells whether a file with the given tags is selected.</summary>
    /// <param name="tags">The tags of the file (scanner tags and manual tags).</param>
    /// <returns><see langword="true"/> when the query holds for the tags.</returns>
    public bool Matches(IReadOnlySet<string> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        return _root.Evaluate(tags);
    }

    /// <summary>Tells whether a file with the given tags is selected.</summary>
    /// <param name="tags">The tags of the file.</param>
    /// <returns><see langword="true"/> when the query holds for the tags.</returns>
    public bool Matches(IEnumerable<string> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        return _root.Evaluate(new HashSet<string>(tags, StringComparer.Ordinal));
    }

    /// <summary>Gets the query in canonical form: single spaces, lower-case operators, and parentheses only where the precedence needs them.</summary>
    /// <returns>For example <c>(a or b) and not c</c> for <c>( A OR b ) AND NOT c</c>; <c>a or b and c</c> stays as it is, because <c>and</c> binds tighter.</returns>
    public override string ToString()
    {
        StringBuilder builder = new(Text.Length + 8);
        _root.Write(builder);
        return builder.ToString();
    }

    private abstract class Node
    {
        public const int OrPrecedence = 1;
        public const int AndPrecedence = 2;
        public const int NotPrecedence = 3;
        public const int TermPrecedence = 4;

        public abstract int Precedence { get; }

        public abstract bool Evaluate(IReadOnlySet<string> tags);

        public abstract void Write(StringBuilder builder);

        protected static void WriteChild(StringBuilder builder, Node child, int minimumPrecedence)
        {
            if (child.Precedence < minimumPrecedence)
            {
                builder.Append('(');
                child.Write(builder);
                builder.Append(')');
            }
            else
            {
                child.Write(builder);
            }
        }
    }

    private sealed class TermNode(string tag) : Node
    {
        public override int Precedence => TermPrecedence;

        public override bool Evaluate(IReadOnlySet<string> tags)
        {
            return tags.Contains(tag);
        }

        public override void Write(StringBuilder builder)
        {
            builder.Append(tag);
        }
    }

    private sealed class NotNode(Node operand) : Node
    {
        public override int Precedence => NotPrecedence;

        public override bool Evaluate(IReadOnlySet<string> tags)
        {
            return !operand.Evaluate(tags);
        }

        public override void Write(StringBuilder builder)
        {
            builder.Append("not ");
            WriteChild(builder, operand, NotPrecedence);
        }
    }

    private sealed class AndNode(List<Node> operands) : Node
    {
        public override int Precedence => AndPrecedence;

        public override bool Evaluate(IReadOnlySet<string> tags)
        {
            foreach (Node operand in operands)
            {
                if (!operand.Evaluate(tags))
                {
                    return false;
                }
            }

            return true;
        }

        public override void Write(StringBuilder builder)
        {
            for (int i = 0; i < operands.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(" and ");
                }

                WriteChild(builder, operands[i], NotPrecedence);
            }
        }
    }

    private sealed class OrNode(List<Node> operands) : Node
    {
        public override int Precedence => OrPrecedence;

        public override bool Evaluate(IReadOnlySet<string> tags)
        {
            foreach (Node operand in operands)
            {
                if (operand.Evaluate(tags))
                {
                    return true;
                }
            }

            return false;
        }

        public override void Write(StringBuilder builder)
        {
            for (int i = 0; i < operands.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(" or ");
                }

                WriteChild(builder, operands[i], AndPrecedence);
            }
        }
    }

    private enum TokenKind
    {
        Word,
        Open,
        Close,
        End,
    }

    private readonly record struct Token(TokenKind Kind, int Start, int Length, string Text);

    private sealed class Parser(string text, IReadOnlySet<string> prefixes)
    {
        private readonly List<string> _terms = [];
        private int _index;
        private int _depth;
        private Token _current;

        public TagQuery Parse()
        {
            Advance();
            if (_current.Kind == TokenKind.End)
            {
                throw Error("the query is empty; write at least one tag, for example format:pptx", 0, Math.Max(text.Length, 1));
            }

            Node root = ParseOr();
            switch (_current.Kind)
            {
                case TokenKind.End:
                    return new TagQuery(text, root, _terms);
                case TokenKind.Close:
                    throw Error("')' has no matching '('", _current.Start, 1);
                default:
                    throw Error(
                        FormattableString.Invariant($"expected 'and', 'or' or the end of the query, but found '{_current.Text}' (a missing operator?)"),
                        _current.Start,
                        _current.Length);
            }
        }

        private static bool IsOperator(Token token, string name)
        {
            return token.Kind == TokenKind.Word && string.Equals(token.Text, name, StringComparison.OrdinalIgnoreCase);
        }

        private static int Distance(string a, string b)
        {
            int[] previous = new int[b.Length + 1];
            int[] current = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++)
            {
                previous[j] = j;
            }

            for (int i = 1; i <= a.Length; i++)
            {
                current[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int substitution = previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1);
                    current[j] = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), substitution);
                }

                (previous, current) = (current, previous);
            }

            return previous[b.Length];
        }

        private Node ParseOr()
        {
            Node first = ParseAnd();
            if (!IsOperator(_current, "or"))
            {
                return first;
            }

            List<Node> operands = [first];
            while (IsOperator(_current, "or"))
            {
                Advance();
                operands.Add(ParseAnd());
            }

            return new OrNode(operands);
        }

        private Node ParseAnd()
        {
            Node first = ParseNot();
            if (!IsOperator(_current, "and"))
            {
                return first;
            }

            List<Node> operands = [first];
            while (IsOperator(_current, "and"))
            {
                Advance();
                operands.Add(ParseNot());
            }

            return new AndNode(operands);
        }

        private Node ParseNot()
        {
            if (!IsOperator(_current, "not"))
            {
                return ParsePrimary();
            }

            Token not = _current;
            Enter(not);
            Advance();
            Node operand = ParseNot();
            _depth--;
            return new NotNode(operand);
        }

        private Node ParsePrimary()
        {
            Token token = _current;
            switch (token.Kind)
            {
                case TokenKind.Open:
                    return ParseGroup(token);
                case TokenKind.Close:
                    throw Error("expected a tag, 'not' or '(' but found ')'", token.Start, 1);
                case TokenKind.End:
                    throw Error("the query ends where a tag, 'not' or '(' is expected", text.Length, 1);
                default:
                    if (IsOperator(token, "and") || IsOperator(token, "or"))
                    {
                        throw Error(
                            FormattableString.Invariant($"expected a tag, 'not' or '(' but found the operator '{token.Text}'"),
                            token.Start,
                            token.Length);
                    }

                    Node term = ParseTag(token);
                    Advance();
                    return term;
            }
        }

        private Node ParseGroup(Token open)
        {
            Enter(open);
            Advance();
            if (_current.Kind == TokenKind.Close)
            {
                throw Error("empty parentheses; put a query between '(' and ')'", open.Start, _current.Start + 1 - open.Start);
            }

            Node inner = ParseOr();
            if (_current.Kind != TokenKind.Close)
            {
                throw Error("'(' has no matching ')'", open.Start, 1);
            }

            Advance();
            _depth--;
            return inner;
        }

        private void Enter(Token token)
        {
            if (++_depth > MaxDepth)
            {
                throw Error(FormattableString.Invariant($"the query is nested deeper than {MaxDepth} levels"), token.Start, token.Length);
            }
        }

        private TermNode ParseTag(Token token)
        {
            string tag = token.Text;
            int colon = tag.IndexOf(':', StringComparison.Ordinal);
            if (colon >= 0)
            {
                string prefix = tag[..colon];
                if (prefix.Length == 0)
                {
                    throw Error(FormattableString.Invariant($"the tag '{tag}' has an empty prefix before the colon"), token.Start, token.Length);
                }

                if (colon == tag.Length - 1)
                {
                    throw Error(FormattableString.Invariant($"the tag '{tag}' has no value after the colon"), token.Start, token.Length);
                }

                if (!prefixes.Contains(prefix))
                {
                    throw Error(UnknownPrefixMessage(prefix), token.Start, prefix.Length);
                }
            }

            if (!_terms.Contains(tag, StringComparer.Ordinal))
            {
                _terms.Add(tag);
            }

            return new TermNode(tag);
        }

        private string UnknownPrefixMessage(string prefix)
        {
            string? closest = null;
            int best = Math.Max(1, prefix.Length / 3) + 1;
            foreach (string known in prefixes.Order(StringComparer.Ordinal))
            {
                int distance = Distance(prefix, known);
                if (distance < best)
                {
                    best = distance;
                    closest = known;
                }
            }

            string hint = closest is null ? string.Empty : FormattableString.Invariant($" Did you mean '{closest}'?");
            string list = string.Join(", ", prefixes.Order(StringComparer.Ordinal));
            return FormattableString.Invariant($"unknown tag prefix '{prefix}'.{hint} Known prefixes: {list}");
        }

        private void Advance()
        {
            while (_index < text.Length && char.IsWhiteSpace(text[_index]))
            {
                _index++;
            }

            if (_index >= text.Length)
            {
                _current = new Token(TokenKind.End, text.Length, 0, string.Empty);
                return;
            }

            int start = _index;
            char c = text[_index];
            if (c is '(' or ')')
            {
                _index++;
                _current = new Token(c == '(' ? TokenKind.Open : TokenKind.Close, start, 1, c.ToString());
                return;
            }

            while (_index < text.Length && !char.IsWhiteSpace(text[_index]) && text[_index] is not ('(' or ')'))
            {
                _index++;
            }

            _current = new Token(TokenKind.Word, start, _index - start, text[start.._index]);
        }

        private TagQueryException Error(string problem, int position, int length)
        {
            return new TagQueryException(problem, text, position, length);
        }
    }
}

/// <summary>A tag query that is not valid: a syntax error or a tag prefix that is not known.</summary>
public sealed class TagQueryException : FormatException
{
    /// <summary>Initializes a new instance.</summary>
    public TagQueryException()
        : base("The tag query is not valid.")
    {
        Query = string.Empty;
        Problem = Message;
    }

    /// <summary>Initializes a new instance.</summary>
    /// <param name="message">The message.</param>
    public TagQueryException(string message)
        : base(message)
    {
        Query = string.Empty;
        Problem = message;
    }

    /// <summary>Initializes a new instance.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public TagQueryException(string message, Exception? innerException)
        : base(message, innerException)
    {
        Query = string.Empty;
        Problem = message;
    }

    /// <summary>Initializes a new instance that points at a place in the query.</summary>
    /// <param name="problem">What is wrong.</param>
    /// <param name="query">The query text.</param>
    /// <param name="position">The zero-based index of the first character at fault; the length of the query for an unexpected end.</param>
    /// <param name="length">The number of characters at fault, at least 1.</param>
    public TagQueryException(string problem, string query, int position, int length)
        : base(Format(problem, query, position, length))
    {
        Problem = problem;
        Query = query;
        Position = position;
        Length = Math.Max(length, 1);
    }

    /// <summary>Gets what is wrong, without the position and the copy of the query.</summary>
    public string Problem { get; }

    /// <summary>Gets the query text.</summary>
    public string Query { get; }

    /// <summary>Gets the zero-based index of the first character at fault.</summary>
    public int Position { get; }

    /// <summary>Gets the number of characters at fault.</summary>
    public int Length { get; }

    private static string Format(string problem, string query, int position, int length)
    {
        StringBuilder builder = new();
        builder.Append("Invalid tag query: ")
            .Append(problem)
            .Append(" (at position ")
            .Append(position.ToString(CultureInfo.InvariantCulture))
            .Append(").\n  ")
            .Append(query)
            .Append("\n  ")
            .Append(' ', Math.Max(position, 0))
            .Append('^', Math.Max(length, 1));
        return builder.ToString();
    }
}
