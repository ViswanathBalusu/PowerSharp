// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.Eng.Dependencies;

/// <summary>
/// A parsed SPDX license expression (SPDX specification, annex D): license identifiers with an optional
/// <c>+</c>, <c>LicenseRef-</c> references, <c>WITH</c> exceptions, <c>AND</c>, <c>OR</c> and parentheses.
/// <c>WITH</c> binds tighter than <c>AND</c>, which binds tighter than <c>OR</c>. Operators and identifiers are
/// matched without regard to case.
/// </summary>
internal abstract partial class SpdxExpression
{
    private SpdxExpression()
    {
    }

    /// <summary>Parses <paramref name="text"/> and throws <see cref="FormatException"/> when it is not an SPDX expression.</summary>
    public static SpdxExpression Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new Parser(Tokenize(text)).ParseAll();
    }

    /// <summary>Parses <paramref name="text"/>; <paramref name="error"/> describes the problem when it returns false.</summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out SpdxExpression? expression, [NotNullWhen(false)] out string? error)
    {
        if (text is null)
        {
            expression = null;
            error = "the expression is missing";
            return false;
        }

        try
        {
            expression = Parse(text);
            error = null;
            return true;
        }
        catch (FormatException exception)
        {
            expression = null;
            error = exception.Message;
            return false;
        }
    }

    /// <summary>
    /// True when the expression can be satisfied using only licenses for which <paramref name="isAccepted"/> is true:
    /// one branch of every <c>OR</c>, every operand of an <c>AND</c>. The exception of a <c>WITH</c> clause only adds
    /// permissions and is ignored; a <c>+</c> ("or later") identifier is never accepted.
    /// </summary>
    public abstract bool IsSatisfiedBy(Func<string, bool> isAccepted);

    /// <summary>The expression with upper-case operators, single spaces and no redundant parentheses.</summary>
    public override string ToString()
    {
        StringBuilder builder = new();
        Append(builder);
        return builder.ToString();
    }

    private protected abstract void Append(StringBuilder builder);

    private static List<Token> Tokenize(string text)
    {
        List<Token> tokens = [];
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (c == '(')
            {
                tokens.Add(new Token(TokenKind.Open, "("));
                i++;
            }
            else if (c == ')')
            {
                tokens.Add(new Token(TokenKind.Close, ")"));
                i++;
            }
            else
            {
                int start = i;
                while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] != '(' && text[i] != ')')
                {
                    i++;
                }

                string word = text[start..i];
                if (word.Equals("AND", StringComparison.OrdinalIgnoreCase))
                {
                    tokens.Add(new Token(TokenKind.And, word));
                }
                else if (word.Equals("OR", StringComparison.OrdinalIgnoreCase))
                {
                    tokens.Add(new Token(TokenKind.Or, word));
                }
                else if (word.Equals("WITH", StringComparison.OrdinalIgnoreCase))
                {
                    tokens.Add(new Token(TokenKind.With, word));
                }
                else
                {
                    tokens.Add(new Token(TokenKind.Word, word));
                }
            }
        }

        return tokens;
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9.\-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex LicenseIdPattern();

    [GeneratedRegex(@"^(DocumentRef-[A-Za-z0-9.\-]+:)?LicenseRef-[A-Za-z0-9.\-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex LicenseRefPattern();

    private enum TokenKind
    {
        Word,
        And,
        Or,
        With,
        Open,
        Close,
    }

    private readonly record struct Token(TokenKind Kind, string Text);

    private sealed class Parser
    {
        private readonly List<Token> _tokens;
        private int _position;

        public Parser(List<Token> tokens)
        {
            _tokens = tokens;
        }

        public SpdxExpression ParseAll()
        {
            if (_tokens.Count == 0)
            {
                throw new FormatException("the expression is empty");
            }

            SpdxExpression expression = ParseOr();
            if (_position < _tokens.Count)
            {
                throw new FormatException($"unexpected '{_tokens[_position].Text}' after a complete expression");
            }

            return expression;
        }

        private SpdxExpression ParseOr()
        {
            List<SpdxExpression> operands = [ParseAnd()];
            while (Accept(TokenKind.Or))
            {
                operands.Add(ParseAnd());
            }

            return operands.Count == 1 ? operands[0] : new OrExpression(Flatten<OrExpression>(operands));
        }

        private SpdxExpression ParseAnd()
        {
            List<SpdxExpression> operands = [ParseWith()];
            while (Accept(TokenKind.And))
            {
                operands.Add(ParseWith());
            }

            return operands.Count == 1 ? operands[0] : new AndExpression(Flatten<AndExpression>(operands));
        }

        private SpdxExpression ParseWith()
        {
            SpdxExpression primary = ParsePrimary();
            if (!Accept(TokenKind.With))
            {
                return primary;
            }

            if (primary is not LicenseExpression license)
            {
                throw new FormatException("WITH needs a license identifier on its left, not a parenthesized expression");
            }

            if (_position >= _tokens.Count || _tokens[_position].Kind != TokenKind.Word)
            {
                throw new FormatException("WITH needs a license exception identifier after it");
            }

            string exception = _tokens[_position++].Text;
            if (!LicenseIdPattern().IsMatch(exception))
            {
                throw new FormatException($"'{exception}' is not a valid license exception identifier");
            }

            return new WithExpression(license, exception);
        }

        private SpdxExpression ParsePrimary()
        {
            if (_position >= _tokens.Count)
            {
                throw new FormatException("the expression ends where a license identifier or '(' is expected");
            }

            Token token = _tokens[_position++];
            switch (token.Kind)
            {
                case TokenKind.Open:
                    SpdxExpression inner = ParseOr();
                    if (!Accept(TokenKind.Close))
                    {
                        throw new FormatException("a '(' is not closed");
                    }

                    return inner;
                case TokenKind.Word:
                    return ParseLicense(token.Text);
                default:
                    throw new FormatException($"unexpected '{token.Text}' where a license identifier or '(' is expected");
            }
        }

        private static LicenseExpression ParseLicense(string word)
        {
            if (LicenseRefPattern().IsMatch(word))
            {
                return new LicenseExpression(word, orLater: false);
            }

            bool orLater = word.EndsWith('+');
            string id = orLater ? word[..^1] : word;
            if (!LicenseIdPattern().IsMatch(id))
            {
                throw new FormatException($"'{word}' is not a valid license identifier");
            }

            return new LicenseExpression(id, orLater);
        }

        private bool Accept(TokenKind kind)
        {
            if (_position < _tokens.Count && _tokens[_position].Kind == kind)
            {
                _position++;
                return true;
            }

            return false;
        }

        private static List<SpdxExpression> Flatten<T>(List<SpdxExpression> operands)
            where T : CompoundExpression
        {
            List<SpdxExpression> flat = [];
            foreach (SpdxExpression operand in operands)
            {
                if (operand is T compound)
                {
                    flat.AddRange(compound.Operands);
                }
                else
                {
                    flat.Add(operand);
                }
            }

            return flat;
        }
    }

    private sealed class LicenseExpression : SpdxExpression
    {
        private readonly string _id;
        private readonly bool _orLater;

        public LicenseExpression(string id, bool orLater)
        {
            _id = id;
            _orLater = orLater;
        }

        public override bool IsSatisfiedBy(Func<string, bool> isAccepted)
        {
            return !_orLater && isAccepted(_id);
        }

        private protected override void Append(StringBuilder builder)
        {
            builder.Append(_id);
            if (_orLater)
            {
                builder.Append('+');
            }
        }
    }

    private sealed class WithExpression : SpdxExpression
    {
        private readonly LicenseExpression _license;
        private readonly string _exception;

        public WithExpression(LicenseExpression license, string exception)
        {
            _license = license;
            _exception = exception;
        }

        public override bool IsSatisfiedBy(Func<string, bool> isAccepted)
        {
            return _license.IsSatisfiedBy(isAccepted);
        }

        private protected override void Append(StringBuilder builder)
        {
            _license.Append(builder);
            builder.Append(CultureInfo.InvariantCulture, $" WITH {_exception}");
        }
    }

    private abstract class CompoundExpression : SpdxExpression
    {
        protected CompoundExpression(List<SpdxExpression> operands)
        {
            Operands = operands;
        }

        public List<SpdxExpression> Operands { get; }
    }

    private sealed class AndExpression : CompoundExpression
    {
        public AndExpression(List<SpdxExpression> operands)
            : base(operands)
        {
        }

        public override bool IsSatisfiedBy(Func<string, bool> isAccepted)
        {
            return Operands.TrueForAll(operand => operand.IsSatisfiedBy(isAccepted));
        }

        private protected override void Append(StringBuilder builder)
        {
            for (int i = 0; i < Operands.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(" AND ");
                }

                bool parenthesize = Operands[i] is OrExpression;
                if (parenthesize)
                {
                    builder.Append('(');
                }

                Operands[i].Append(builder);
                if (parenthesize)
                {
                    builder.Append(')');
                }
            }
        }
    }

    private sealed class OrExpression : CompoundExpression
    {
        public OrExpression(List<SpdxExpression> operands)
            : base(operands)
        {
        }

        public override bool IsSatisfiedBy(Func<string, bool> isAccepted)
        {
            return Operands.Exists(operand => operand.IsSatisfiedBy(isAccepted));
        }

        private protected override void Append(StringBuilder builder)
        {
            for (int i = 0; i < Operands.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(" OR ");
                }

                Operands[i].Append(builder);
            }
        }
    }
}
