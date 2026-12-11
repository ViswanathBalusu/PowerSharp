// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Animation.Formulas;

/// <summary>
/// A function of the formula language (spec 20 section 6.6, FR-ANI-430, FR-ANI-431). The names are case-sensitive; every other name
/// is <see cref="Unknown"/>, which makes the formula unsupported (FR-ANI-433) without making it unparsable.
/// </summary>
public enum FormulaFunction
{
    /// <summary>The absolute value, <c>abs</c>.</summary>
    Abs,

    /// <summary>The arc cosine in radians, <c>acos</c>.</summary>
    Acos,

    /// <summary>The arc sine in radians, <c>asin</c>.</summary>
    Asin,

    /// <summary>The arc tangent in radians, <c>atan</c>.</summary>
    Atan,

    /// <summary>The smallest integer not below the argument, <c>ceil</c>.</summary>
    Ceil,

    /// <summary>The cosine of an angle in radians, <c>cos</c>.</summary>
    Cos,

    /// <summary>The hyperbolic cosine, <c>cosh</c>.</summary>
    Cosh,

    /// <summary>The conversion of radians to degrees, <c>deg</c>.</summary>
    Deg,

    /// <summary>The exponential function, <c>exp</c>.</summary>
    Exp,

    /// <summary>The largest integer not above the argument, <c>floor</c>.</summary>
    Floor,

    /// <summary>The natural logarithm, <c>ln</c>.</summary>
    Ln,

    /// <summary>The largest of its arguments, <c>max</c>.</summary>
    Max,

    /// <summary>The smallest of its arguments, <c>min</c>.</summary>
    Min,

    /// <summary>The conversion of degrees to radians, <c>rad</c>.</summary>
    Rad,

    /// <summary>A pseudo-random number from 0 up to, not including, the argument, <c>rand</c> (FR-ANI-431).</summary>
    Rand,

    /// <summary>The sine of an angle in radians, <c>sin</c>.</summary>
    Sin,

    /// <summary>The hyperbolic sine, <c>sinh</c>.</summary>
    Sinh,

    /// <summary>The square root, <c>sqrt</c>.</summary>
    Sqrt,

    /// <summary>The tangent of an angle in radians, <c>tan</c>.</summary>
    Tan,

    /// <summary>The hyperbolic tangent, <c>tanh</c>.</summary>
    Tanh,

    /// <summary>A name that the grammar does not define; <see cref="FormulaCallNode.Name"/> keeps it.</summary>
    Unknown,
}

/// <summary>
/// A variable of the formula language (spec 20 section 6.6, FR-ANI-415, FR-ANI-430). The names are case-sensitive; every other name
/// is <see cref="Unknown"/>, which makes the formula unsupported (FR-ANI-433).
/// </summary>
public enum FormulaVariableKind
{
    /// <summary>The current value of the animation, <c>$</c>.</summary>
    Value,

    /// <summary>The constant pi, <c>pi</c>.</summary>
    Pi,

    /// <summary>The constant e, <c>e</c>.</summary>
    E,

    /// <summary>The horizontal position of the center of the target, <c>ppt_x</c>; with a leading <c>#</c> its declared position.</summary>
    PptX,

    /// <summary>The vertical position of the center of the target, <c>ppt_y</c>; with a leading <c>#</c> its declared position.</summary>
    PptY,

    /// <summary>The width of the target, <c>ppt_w</c>; with a leading <c>#</c> its declared width.</summary>
    PptW,

    /// <summary>The height of the target, <c>ppt_h</c>; with a leading <c>#</c> its declared height.</summary>
    PptH,

    /// <summary>A name that the grammar does not define; <see cref="FormulaVariableNode.Name"/> keeps it.</summary>
    Unknown,
}

/// <summary>The operator of a <see cref="FormulaUnaryNode"/>.</summary>
public enum FormulaUnaryOperator
{
    /// <summary>The sign <c>+</c>, which leaves the value as it is.</summary>
    Plus,

    /// <summary>The sign <c>-</c>, which negates the value.</summary>
    Negate,
}

/// <summary>The operator of a <see cref="FormulaBinaryNode"/>, from the loosest to the tightest binding.</summary>
public enum FormulaBinaryOperator
{
    /// <summary>The addition <c>+</c>.</summary>
    Add,

    /// <summary>The subtraction <c>-</c>.</summary>
    Subtract,

    /// <summary>The multiplication <c>*</c>.</summary>
    Multiply,

    /// <summary>The division <c>/</c>.</summary>
    Divide,

    /// <summary>The modulo <c>%</c> (FR-ANI-430).</summary>
    Modulo,

    /// <summary>The power <c>^</c>, which groups to the right.</summary>
    Power,
}

/// <summary>
/// A node of the immutable syntax tree of an <see cref="AnimationFormula"/> (spec 20 section 6.6, FR-ANI-235): a number, a variable,
/// a call, a unary or a binary operation. A parenthesized group has no node of its own; the parentheses only decide the shape of the
/// tree. Nodes compare by value.
/// </summary>
/// <remarks>
/// <see cref="ToString"/> returns the canonical text of the subtree: no white space, the shortest digits that round-trip a number and
/// only the parentheses that the grammar needs, so that parsing the text gives an equal tree.
/// </remarks>
[ModelHierarchy]
public abstract record FormulaNode
{
    private protected FormulaNode(int height)
    {
        Height = height;
    }

    /// <summary>Gets the height of the subtree: 1 for a number or a variable, one more than the tallest child for any other node.</summary>
    internal int Height { get; }

    /// <summary>Returns the canonical text of the subtree.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public sealed override string ToString()
    {
        var builder = new StringBuilder();
        FormulaWriter.Write(this, builder);
        return builder.ToString();
    }
}

/// <summary>A number of the formula (<c>number</c> of the grammar). It is never negative or infinite: a sign is a <see cref="FormulaUnaryNode"/>.</summary>
public sealed record FormulaNumberNode : FormulaNode
{
    internal FormulaNumberNode(double value)
        : base(1)
    {
        Value = value;
    }

    /// <summary>Gets the value.</summary>
    public double Value { get; }
}

/// <summary>A variable of the formula (<c>variable</c> of the grammar).</summary>
public sealed record FormulaVariableNode : FormulaNode
{
    internal FormulaVariableNode(FormulaVariableKind kind, bool isDeclared, string name)
        : base(1)
    {
        Kind = kind;
        IsDeclared = isDeclared;
        Name = name;
    }

    /// <summary>Gets which variable it is; <see cref="FormulaVariableKind.Unknown"/> for a name that the grammar does not define.</summary>
    public FormulaVariableKind Kind { get; }

    /// <summary>Gets a value indicating whether the name has the leading <c>#</c>, which stands for the declared value of the target rather than the animated one (FR-ANI-415).</summary>
    public bool IsDeclared { get; }

    /// <summary>Gets the name without the leading <c>#</c>: <c>$</c>, <c>pi</c>, <c>ppt_x</c> and so on, or the text of an unknown name.</summary>
    public string Name { get; }
}

/// <summary>A unary sign in front of a primary (<c>unary</c> of the grammar).</summary>
public sealed record FormulaUnaryNode : FormulaNode
{
    internal FormulaUnaryNode(FormulaUnaryOperator op, FormulaNode operand)
        : base(operand.Height + 1)
    {
        Operator = op;
        Operand = operand;
    }

    /// <summary>Gets the sign.</summary>
    public FormulaUnaryOperator Operator { get; }

    /// <summary>Gets the operand.</summary>
    public FormulaNode Operand { get; }
}

/// <summary>A binary operation (<c>additive</c>, <c>multiplicative</c> and <c>power</c> of the grammar).</summary>
public sealed record FormulaBinaryNode : FormulaNode
{
    internal FormulaBinaryNode(FormulaBinaryOperator op, FormulaNode left, FormulaNode right)
        : base(Math.Max(left.Height, right.Height) + 1)
    {
        Operator = op;
        Left = left;
        Right = right;
    }

    /// <summary>Gets the operator.</summary>
    public FormulaBinaryOperator Operator { get; }

    /// <summary>Gets the left operand.</summary>
    public FormulaNode Left { get; }

    /// <summary>Gets the right operand.</summary>
    public FormulaNode Right { get; }
}

/// <summary>A call of a function with its arguments (<c>function "(" formula *( "," formula ) ")"</c> of the grammar).</summary>
public sealed record FormulaCallNode : FormulaNode
{
    private readonly FormulaNode[] _arguments;

    internal FormulaCallNode(FormulaFunction function, string name, FormulaNode[] arguments)
        : base(MaxHeight(arguments) + 1)
    {
        Function = function;
        Name = name;
        _arguments = arguments;
        Arguments = new ReadOnlyCollection<FormulaNode>(arguments);
    }

    /// <summary>Gets which function it is; <see cref="FormulaFunction.Unknown"/> for a name that the grammar does not define.</summary>
    public FormulaFunction Function { get; }

    /// <summary>Gets the name of the function as the text has it.</summary>
    public string Name { get; }

    /// <summary>Gets the arguments in order; never empty.</summary>
    public IReadOnlyList<FormulaNode> Arguments { get; }

    /// <summary>Returns whether another call has the same function, name and arguments.</summary>
    /// <param name="other">The other call.</param>
    /// <returns><see langword="true"/> when the calls are equal.</returns>
    public bool Equals(FormulaCallNode? other)
    {
        return other is not null
            && Function == other.Function
            && string.Equals(Name, other.Name, StringComparison.Ordinal)
            && _arguments.AsSpan().SequenceEqual(other._arguments);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Function);
        hash.Add(Name, StringComparer.Ordinal);
        foreach (FormulaNode argument in _arguments)
        {
            hash.Add(argument);
        }

        return hash.ToHashCode();
    }

    private static int MaxHeight(FormulaNode[] arguments)
    {
        int height = 0;
        foreach (FormulaNode argument in arguments)
        {
            height = Math.Max(height, argument.Height);
        }

        return height;
    }
}

/// <summary>The names of the formula language, which the parser looks up, and the writer of the canonical text of a tree.</summary>
internal static class FormulaWriter
{
    // The binding strength of a node: a child needs parentheses when it binds looser than its place asks for.
    private const int AdditivePrecedence = 1;
    private const int MultiplicativePrecedence = 2;
    private const int PowerPrecedence = 3;
    private const int UnaryPrecedence = 4;
    private const int PrimaryPrecedence = 5;

    private static readonly string[] s_functionNames =
    [
        "abs", "acos", "asin", "atan", "ceil", "cos", "cosh", "deg", "exp", "floor",
        "ln", "max", "min", "rad", "rand", "sin", "sinh", "sqrt", "tan", "tanh",
    ];

    /// <summary>Finds a function by its case-sensitive name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The function, or <see cref="FormulaFunction.Unknown"/>.</returns>
    internal static FormulaFunction FunctionOf(ReadOnlySpan<char> name)
    {
        for (int i = 0; i < s_functionNames.Length; i++)
        {
            if (name.SequenceEqual(s_functionNames[i]))
            {
                return (FormulaFunction)i;
            }
        }

        return FormulaFunction.Unknown;
    }

    /// <summary>Gets the name of a known function.</summary>
    /// <param name="function">A function other than <see cref="FormulaFunction.Unknown"/>.</param>
    /// <returns>The name.</returns>
    internal static string NameOf(FormulaFunction function)
    {
        return s_functionNames[(int)function];
    }

    /// <summary>Finds a variable by its case-sensitive name, without the leading <c>#</c>.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The variable, or <see cref="FormulaVariableKind.Unknown"/>.</returns>
    internal static FormulaVariableKind VariableOf(ReadOnlySpan<char> name)
    {
        return name switch
        {
            "pi" => FormulaVariableKind.Pi,
            "e" => FormulaVariableKind.E,
            "ppt_x" => FormulaVariableKind.PptX,
            "ppt_y" => FormulaVariableKind.PptY,
            "ppt_w" => FormulaVariableKind.PptW,
            "ppt_h" => FormulaVariableKind.PptH,
            _ => FormulaVariableKind.Unknown,
        };
    }

    /// <summary>Appends the canonical text of a subtree.</summary>
    /// <param name="node">The subtree.</param>
    /// <param name="builder">The builder that receives the text.</param>
    internal static void Write(FormulaNode node, StringBuilder builder)
    {
        switch (node)
        {
            case FormulaNumberNode number:
                WriteNumber(number.Value, builder);
                break;
            case FormulaVariableNode variable:
                if (variable.IsDeclared)
                {
                    builder.Append('#');
                }

                builder.Append(variable.Name);
                break;
            case FormulaUnaryNode unary:
                builder.Append(unary.Operator == FormulaUnaryOperator.Negate ? '-' : '+');
                WriteChild(unary.Operand, PrimaryPrecedence, builder);
                break;
            case FormulaBinaryNode binary:
                WriteBinary(binary, builder);
                break;
            case FormulaCallNode call:
                builder.Append(call.Name).Append('(');
                for (int i = 0; i < call.Arguments.Count; i++)
                {
                    if (i > 0)
                    {
                        builder.Append(',');
                    }

                    Write(call.Arguments[i], builder);
                }

                builder.Append(')');
                break;
            default:
                throw new InvalidOperationException("Unknown formula node " + node.GetType().Name + ".");
        }
    }

    private static void WriteBinary(FormulaBinaryNode binary, StringBuilder builder)
    {
        int leftMinimum;
        int rightMinimum;
        switch (binary.Operator)
        {
            case FormulaBinaryOperator.Add or FormulaBinaryOperator.Subtract:
                // Left to right: the right operand cannot be another addition without parentheses.
                leftMinimum = AdditivePrecedence;
                rightMinimum = MultiplicativePrecedence;
                break;
            case FormulaBinaryOperator.Power:
                // The left operand of the power is a unary; the right one is a power, which groups to the right.
                leftMinimum = UnaryPrecedence;
                rightMinimum = PowerPrecedence;
                break;
            default:
                leftMinimum = MultiplicativePrecedence;
                rightMinimum = PowerPrecedence;
                break;
        }

        WriteChild(binary.Left, leftMinimum, builder);
        builder.Append(binary.Operator switch
        {
            FormulaBinaryOperator.Add => '+',
            FormulaBinaryOperator.Subtract => '-',
            FormulaBinaryOperator.Multiply => '*',
            FormulaBinaryOperator.Divide => '/',
            FormulaBinaryOperator.Modulo => '%',
            _ => '^',
        });
        WriteChild(binary.Right, rightMinimum, builder);
    }

    private static void WriteChild(FormulaNode child, int minimum, StringBuilder builder)
    {
        if (PrecedenceOf(child) < minimum)
        {
            builder.Append('(');
            Write(child, builder);
            builder.Append(')');
        }
        else
        {
            Write(child, builder);
        }
    }

    private static int PrecedenceOf(FormulaNode node)
    {
        return node switch
        {
            FormulaBinaryNode { Operator: FormulaBinaryOperator.Add or FormulaBinaryOperator.Subtract } => AdditivePrecedence,
            FormulaBinaryNode { Operator: FormulaBinaryOperator.Power } => PowerPrecedence,
            FormulaBinaryNode => MultiplicativePrecedence,
            FormulaUnaryNode => UnaryPrecedence,
            _ => PrimaryPrecedence,
        };
    }

    private static void WriteNumber(double value, StringBuilder builder)
    {
        Span<char> buffer = stackalloc char[40];
        if (!InvariantFormat.TryFormat(value, DoubleField.XsdDouble, buffer, out int written))
        {
            throw new InvalidOperationException("A double does not fit into 40 characters.");
        }

        builder.Append(buffer[..written]);
    }
}
