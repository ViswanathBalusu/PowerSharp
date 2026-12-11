// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp.Animation.Formulas;

/// <summary>
/// The recursive-descent parser of the formula grammar of spec 20 section 6.6 (FR-ANI-430). It reads each token once with one token of
/// look-ahead and never backtracks, so its time is linear in the length of the text. The depth of the recursion, and the height of the
/// tree it builds, are bounded by the depth limit, so that no formula can exhaust the stack of the parser or of a later walk of the tree
/// (FR-ANI-801). It stops at the first problem.
/// </summary>
/// <remarks>
/// <para>
/// Precedence, loosest first: <c>+ -</c> (left to right), <c>* / %</c> (left to right), <c>^</c> (right to left), a single unary sign, then
/// the primaries. The sign binds tighter than the power, as in the grammar, so <c>-2^2</c> is <c>(-2)^2</c>, and only one sign is allowed
/// in front of a primary: <c>--2</c> needs parentheses.
/// </para>
/// <para>
/// A name that the grammar does not define is not a syntax error: an unknown variable or an unknown function becomes a node of kind
/// <c>Unknown</c> and the formula is unsupported (FR-ANI-433). A known function with the wrong number of arguments is a syntax error:
/// <c>max</c> and <c>min</c> take one or more arguments and every other function takes one.
/// </para>
/// </remarks>
internal sealed class FormulaParser
{
    private readonly string _text;
    private readonly int _maxDepth;
    private FormulaLexer _lexer;
    private FormulaToken _token;
    private int _depth;

    private FormulaParser(string text, int maxDepth)
    {
        _text = text;
        _maxDepth = maxDepth;
        _lexer = new FormulaLexer(text);
        _token = _lexer.Next();
    }

    /// <summary>Gets the problem when a parse failed.</summary>
    internal FormulaParseError Error { get; private set; }

    /// <summary>Gets a value indicating whether the tree has an unknown variable or function.</summary>
    internal bool HasUnknownName { get; private set; }

    /// <summary>Parses a whole formula.</summary>
    /// <param name="text">The formula text.</param>
    /// <param name="maxDepth">The largest nesting and tree height.</param>
    /// <param name="root">The tree, or <see langword="null"/> on failure.</param>
    /// <param name="hasUnknownName">Whether the tree has a name that the grammar does not define.</param>
    /// <param name="error">The failure, or the default value on success.</param>
    /// <returns><see langword="true"/> on success.</returns>
    internal static bool TryParse(string text, int maxDepth, [NotNullWhen(true)] out FormulaNode? root, out bool hasUnknownName, out FormulaParseError error)
    {
        var parser = new FormulaParser(text, maxDepth);
        root = parser.ParseWhole();
        hasUnknownName = parser.HasUnknownName;
        error = root is null ? parser.Error : default;
        return root is not null;
    }

    private FormulaNode? ParseWhole()
    {
        if (_token.Kind == FormulaTokenKind.End)
        {
            Fail(0, "The formula is empty.");
            return null;
        }

        FormulaNode? root = ParseAdditive();
        if (root is null)
        {
            return null;
        }

        if (_token.Kind != FormulaTokenKind.End)
        {
            Fail(_token, "Expected an operator or the end of the formula but found " + TokenText(_token) + ".");
            return null;
        }

        return root;
    }

    // additive = multiplicative *( ("+" / "-") multiplicative )
    private FormulaNode? ParseAdditive()
    {
        if (!Enter())
        {
            return null;
        }

        FormulaNode? left = ParseMultiplicative();
        while (left is not null && _token.Kind is FormulaTokenKind.Plus or FormulaTokenKind.Minus)
        {
            FormulaBinaryOperator op = _token.Kind == FormulaTokenKind.Plus ? FormulaBinaryOperator.Add : FormulaBinaryOperator.Subtract;
            FormulaToken operatorToken = _token;
            Advance();
            FormulaNode? right = ParseMultiplicative();
            left = right is null ? null : Combine(op, left, right, operatorToken);
        }

        _depth--;
        return left;
    }

    // multiplicative = power *( ("*" / "/" / "%") power )
    private FormulaNode? ParseMultiplicative()
    {
        FormulaNode? left = ParsePower();
        while (left is not null && _token.Kind is FormulaTokenKind.Star or FormulaTokenKind.Slash or FormulaTokenKind.Percent)
        {
            FormulaBinaryOperator op = _token.Kind switch
            {
                FormulaTokenKind.Star => FormulaBinaryOperator.Multiply,
                FormulaTokenKind.Slash => FormulaBinaryOperator.Divide,
                _ => FormulaBinaryOperator.Modulo,
            };
            FormulaToken operatorToken = _token;
            Advance();
            FormulaNode? right = ParsePower();
            left = right is null ? null : Combine(op, left, right, operatorToken);
        }

        return left;
    }

    // power = unary [ "^" power ]
    private FormulaNode? ParsePower()
    {
        FormulaNode? left = ParseUnary();
        if (left is null || _token.Kind != FormulaTokenKind.Caret)
        {
            return left;
        }

        FormulaToken operatorToken = _token;
        Advance();
        if (!Enter())
        {
            return null;
        }

        FormulaNode? right = ParsePower();
        _depth--;
        return right is null ? null : Combine(FormulaBinaryOperator.Power, left, right, operatorToken);
    }

    // unary = [ "-" / "+" ] primary
    private FormulaNode? ParseUnary()
    {
        if (_token.Kind is FormulaTokenKind.Plus or FormulaTokenKind.Minus)
        {
            FormulaUnaryOperator op = _token.Kind == FormulaTokenKind.Plus ? FormulaUnaryOperator.Plus : FormulaUnaryOperator.Negate;
            FormulaToken signToken = _token;
            Advance();
            FormulaNode? operand = ParsePrimary();
            if (operand is null)
            {
                return null;
            }

            return Checked(new FormulaUnaryNode(op, operand), signToken);
        }

        return ParsePrimary();
    }

    // primary = number / variable / function "(" formula *( "," formula ) ")" / "(" formula ")"
    private FormulaNode? ParsePrimary()
    {
        FormulaToken token = _token;
        switch (token.Kind)
        {
            case FormulaTokenKind.Number:
                Advance();
                return new FormulaNumberNode(token.Value);
            case FormulaTokenKind.Dollar:
                Advance();
                return new FormulaVariableNode(FormulaVariableKind.Value, false, "$");
            case FormulaTokenKind.Hash:
                return ParseDeclaredVariable();
            case FormulaTokenKind.Identifier:
                return ParseName();
            case FormulaTokenKind.OpenParenthesis:
                return ParseGroup();
            case FormulaTokenKind.Invalid:
                Fail(token, token.Problem ?? "Invalid token.");
                return null;
            default:
                Fail(token, "Expected a number, a variable, a function or '(' but found " + TokenText(token) + ".");
                return null;
        }
    }

    // [ "#" ] ( "ppt_x" / ... ): a name with the leading '#', which stands for the declared value.
    private FormulaVariableNode? ParseDeclaredVariable()
    {
        Advance();
        if (_token.Kind != FormulaTokenKind.Identifier)
        {
            Fail(_token, "Expected a variable name after '#' but found " + TokenText(_token) + ".");
            return null;
        }

        FormulaToken name = _token;
        Advance();
        ReadOnlySpan<char> text = _text.AsSpan(name.Start, name.Length);
        FormulaVariableKind kind = FormulaWriter.VariableOf(text);

        // Only the position and size variables have a declared value; '#pi' is not a name of the grammar.
        if (kind is FormulaVariableKind.Pi or FormulaVariableKind.E)
        {
            kind = FormulaVariableKind.Unknown;
        }

        if (kind == FormulaVariableKind.Unknown)
        {
            HasUnknownName = true;
        }

        return new FormulaVariableNode(kind, true, text.ToString());
    }

    // A name is a variable, or a function when '(' follows.
    private FormulaNode? ParseName()
    {
        FormulaToken name = _token;
        Advance();
        string text = _text.Substring(name.Start, name.Length);
        if (_token.Kind != FormulaTokenKind.OpenParenthesis)
        {
            FormulaVariableKind kind = FormulaWriter.VariableOf(text);
            if (kind == FormulaVariableKind.Unknown)
            {
                HasUnknownName = true;
            }

            return new FormulaVariableNode(kind, false, text);
        }

        Advance();

        // Every argument is a whole formula, which counts one level of nesting.
        var arguments = new List<FormulaNode>();
        while (true)
        {
            FormulaNode? argument = ParseAdditive();
            if (argument is null)
            {
                return null;
            }

            arguments.Add(argument);
            if (_token.Kind == FormulaTokenKind.Comma)
            {
                Advance();
                continue;
            }

            break;
        }

        if (_token.Kind != FormulaTokenKind.CloseParenthesis)
        {
            Fail(_token, "Expected ',' or ')' in the arguments of '" + text + "' but found " + TokenText(_token) + ".");
            return null;
        }

        Advance();

        FormulaFunction function = FormulaWriter.FunctionOf(text);
        if (function == FormulaFunction.Unknown)
        {
            HasUnknownName = true;
        }
        else if (!HasValidArity(function, arguments.Count))
        {
            Fail(name, "The function '" + text + "' takes " + (function is FormulaFunction.Max or FormulaFunction.Min ? "one or more arguments" : "one argument")
                + " but was given " + arguments.Count.ToString(CultureInfo.InvariantCulture) + ".");
            return null;
        }

        return Checked(new FormulaCallNode(function, text, [.. arguments]), name);
    }

    // "(" formula ")": the parentheses only shape the tree, so the group has no node.
    private FormulaNode? ParseGroup()
    {
        Advance();
        FormulaNode? inner = ParseAdditive();
        if (inner is null)
        {
            return null;
        }

        if (_token.Kind != FormulaTokenKind.CloseParenthesis)
        {
            Fail(_token, "Expected ')' but found " + TokenText(_token) + ".");
            return null;
        }

        Advance();
        return inner;
    }

    private static bool HasValidArity(FormulaFunction function, int count)
    {
        return function is FormulaFunction.Max or FormulaFunction.Min ? count >= 1 : count == 1;
    }

    private FormulaNode? Combine(FormulaBinaryOperator op, FormulaNode left, FormulaNode right, FormulaToken operatorToken)
    {
        return Checked(new FormulaBinaryNode(op, left, right), operatorToken);
    }

    // The tree is as tall as the longest chain of nodes, which a walk of the tree recurses through.
    private FormulaNode? Checked(FormulaNode node, FormulaToken at)
    {
        if (node.Height > _maxDepth)
        {
            FailLimit(at, "The formula nests deeper than " + _maxDepth.ToString(CultureInfo.InvariantCulture) + " levels.");
            return null;
        }

        return node;
    }

    private bool Enter()
    {
        if (++_depth > _maxDepth)
        {
            FailLimit(_token, "The formula nests deeper than " + _maxDepth.ToString(CultureInfo.InvariantCulture) + " levels.");
            return false;
        }

        return true;
    }

    private void Advance()
    {
        _token = _lexer.Next();
    }

    private string TokenText(FormulaToken token)
    {
        return token.Kind switch
        {
            FormulaTokenKind.End => "the end of the formula",
            FormulaTokenKind.Invalid => token.Problem ?? "an invalid token",
            _ => string.Concat("'", _text.AsSpan(token.Start, token.Length), "'"),
        };
    }

    private void Fail(FormulaToken token, string message)
    {
        Fail(token.Start, message);
    }

    private void Fail(int position, string message)
    {
        Error = new FormulaParseError(position, message, false);
    }

    private void FailLimit(FormulaToken token, string message)
    {
        Error = new FormulaParseError(token.Start, message, true);
    }
}
