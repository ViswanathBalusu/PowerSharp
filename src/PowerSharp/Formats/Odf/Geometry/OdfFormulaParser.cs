// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Odf.Geometry;

/// <summary>What a node of an <see cref="OdfExpression"/> is.</summary>
internal enum OdfExpressionKind : byte
{
    /// <summary>A number.</summary>
    Number,

    /// <summary><c>$n</c>: a value of <c>draw:modifiers</c>, counted from 0.</summary>
    Modifier,

    /// <summary><c>?name</c>: the value of another equation.</summary>
    Equation,

    /// <summary>A constant of the shape, such as <c>width</c>.</summary>
    Constant,

    /// <summary><c>-a</c>.</summary>
    Negate,

    /// <summary><c>a + b</c>.</summary>
    Add,

    /// <summary><c>a - b</c>.</summary>
    Subtract,

    /// <summary><c>a * b</c>.</summary>
    Multiply,

    /// <summary><c>a / b</c>.</summary>
    Divide,

    /// <summary><c>abs(a)</c>.</summary>
    Abs,

    /// <summary><c>sqrt(a)</c>.</summary>
    Sqrt,

    /// <summary><c>sin(a)</c>.</summary>
    Sin,

    /// <summary><c>cos(a)</c>.</summary>
    Cos,

    /// <summary><c>tan(a)</c>.</summary>
    Tan,

    /// <summary><c>atan(a)</c>.</summary>
    Atan,

    /// <summary><c>atan2(a, b)</c>: the angle of the point (b, a).</summary>
    Atan2,

    /// <summary><c>min(a, b)</c>.</summary>
    Min,

    /// <summary><c>max(a, b)</c>.</summary>
    Max,

    /// <summary><c>if(a, b, c)</c>: b when a is above 0, else c.</summary>
    If,
}

/// <summary>The constants of a formula (ODF 1.4 part 3, <c>draw:formula</c>).</summary>
internal enum OdfGeometryConstant : byte
{
    /// <summary><c>pi</c>.</summary>
    Pi,

    /// <summary><c>left</c>: the left edge of the view box.</summary>
    Left,

    /// <summary><c>top</c>: the top edge of the view box.</summary>
    Top,

    /// <summary><c>right</c>: the right edge of the view box.</summary>
    Right,

    /// <summary><c>bottom</c>: the bottom edge of the view box.</summary>
    Bottom,

    /// <summary><c>xstretch</c>: the horizontal stretch point.</summary>
    XStretch,

    /// <summary><c>ystretch</c>: the vertical stretch point.</summary>
    YStretch,

    /// <summary><c>hasstroke</c>: 1 when the shape has a line.</summary>
    HasStroke,

    /// <summary><c>hasfill</c>: 1 when the shape has a fill.</summary>
    HasFill,

    /// <summary><c>width</c>: the width of the view box.</summary>
    Width,

    /// <summary><c>height</c>: the height of the view box.</summary>
    Height,

    /// <summary><c>logwidth</c>: the width of the shape in 1/100 mm.</summary>
    LogWidth,

    /// <summary><c>logheight</c>: the height of the shape in 1/100 mm.</summary>
    LogHeight,
}

/// <summary>A formula as a tree.</summary>
/// <param name="Kind">What the node is.</param>
/// <param name="A">The first operand.</param>
/// <param name="B">The second operand.</param>
/// <param name="C">The third operand.</param>
internal sealed record OdfExpression(OdfExpressionKind Kind, OdfExpression? A = null, OdfExpression? B = null, OdfExpression? C = null)
{
    /// <summary>Gets the number of a <see cref="OdfExpressionKind.Number"/>.</summary>
    public double Number { get; init; }

    /// <summary>Gets the index of a <see cref="OdfExpressionKind.Modifier"/>.</summary>
    public int Index { get; init; }

    /// <summary>Gets the name of a <see cref="OdfExpressionKind.Equation"/>.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the constant of a <see cref="OdfExpressionKind.Constant"/>.</summary>
    public OdfGeometryConstant Constant { get; init; }

    /// <summary>Makes a number.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The node.</returns>
    public static OdfExpression Of(double value)
    {
        return new OdfExpression(OdfExpressionKind.Number) { Number = value };
    }

    /// <summary>
    /// Computes the value. Angles are radians, as LibreOffice writes and reads them. A step without a finite result (a division by zero, the root of a negative
    /// number) gives 0, like the guides of the model.
    /// </summary>
    /// <param name="modifier">Gives the value of a modifier.</param>
    /// <param name="equation">Gives the value of an equation.</param>
    /// <param name="constant">Gives the value of a constant other than pi.</param>
    /// <returns>The value; always finite.</returns>
    public double Evaluate(Func<int, double> modifier, Func<string, double> equation, Func<OdfGeometryConstant, double> constant)
    {
        ArgumentNullException.ThrowIfNull(modifier);
        ArgumentNullException.ThrowIfNull(equation);
        ArgumentNullException.ThrowIfNull(constant);
        switch (Kind)
        {
            case OdfExpressionKind.Number:
                return Number;
            case OdfExpressionKind.Modifier:
                return Finite(modifier(Index));
            case OdfExpressionKind.Equation:
                return Finite(equation(Name!));
            case OdfExpressionKind.Constant:
                return Constant == OdfGeometryConstant.Pi ? Math.PI : Finite(constant(Constant));
            default:
                double a = A!.Evaluate(modifier, equation, constant);
                double b = B?.Evaluate(modifier, equation, constant) ?? 0;
                double c = C?.Evaluate(modifier, equation, constant) ?? 0;
                return Compute(Kind, a, b, c);
        }
    }

    /// <summary>Computes one operator or function.</summary>
    /// <param name="kind">The operator or function.</param>
    /// <param name="a">The first operand.</param>
    /// <param name="b">The second operand.</param>
    /// <param name="c">The third operand.</param>
    /// <returns>The value, or 0 when it is not finite.</returns>
    internal static double Compute(OdfExpressionKind kind, double a, double b, double c)
    {
        return Finite(kind switch
        {
            OdfExpressionKind.Negate => -a,
            OdfExpressionKind.Add => a + b,
            OdfExpressionKind.Subtract => a - b,
            OdfExpressionKind.Multiply => a * b,
            OdfExpressionKind.Divide => a / b,
            OdfExpressionKind.Abs => Math.Abs(a),
            OdfExpressionKind.Sqrt => Math.Sqrt(a),
            OdfExpressionKind.Sin => DeterministicMath.Sin(a),
            OdfExpressionKind.Cos => DeterministicMath.Cos(a),
            OdfExpressionKind.Tan => DeterministicMath.Tan(a),
            OdfExpressionKind.Atan => DeterministicMath.Atan(a),
            OdfExpressionKind.Atan2 => DeterministicMath.Atan2(a, b),
            OdfExpressionKind.Min => Math.Min(a, b),
            OdfExpressionKind.Max => Math.Max(a, b),
            OdfExpressionKind.If => a > 0 ? b : c,
            _ => 0,
        });
    }

    /// <summary>Lists the equations that the formula reads.</summary>
    /// <param name="names">The list to add to; a name appears as often as it is used.</param>
    public void CollectEquations(List<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (Kind == OdfExpressionKind.Equation)
        {
            names.Add(Name!);
        }

        A?.CollectEquations(names);
        B?.CollectEquations(names);
        C?.CollectEquations(names);
    }

    private static double Finite(double value)
    {
        return double.IsFinite(value) ? value : 0;
    }
}

/// <summary>
/// Reads a <c>draw:formula</c> (FR-ODP-143): the operators <c>+ - * /</c> with their precedence, unary signs, parentheses, the functions <c>abs</c>,
/// <c>sqrt</c>, <c>sin</c>, <c>cos</c>, <c>tan</c>, <c>atan</c>, <c>atan2</c>, <c>min</c>, <c>max</c> and <c>if</c>, modifiers (<c>$0</c>), other equations
/// (<c>?f0</c>) and the constants of the shape.
/// </summary>
/// <remarks>
/// The nesting is limited to <see cref="MaxDepth"/>, for the tree is walked by recursion everywhere. A chain of operators of one level grows the tree as well, so
/// it counts too.
/// </remarks>
internal ref struct OdfFormulaParser
{
    /// <summary>The deepest tree that is read.</summary>
    internal const int MaxDepth = 256;

    private readonly ReadOnlySpan<char> _text;
    private int _position;
    private int _nesting;

    private OdfFormulaParser(ReadOnlySpan<char> text)
    {
        _text = text;
    }

    /// <summary>Reads a formula.</summary>
    /// <param name="text">The text, or <see langword="null"/>.</param>
    /// <param name="expression">The tree.</param>
    /// <returns><see langword="false"/> when the text is not a formula or nests deeper than <see cref="MaxDepth"/>.</returns>
    public static bool TryParse(string? text, [NotNullWhen(true)] out OdfExpression? expression)
    {
        expression = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parser = new OdfFormulaParser(text);
        if (parser.ReadSum(out OdfExpression? root, out _) && parser.Peek() == '\0' && parser._position == text.Length)
        {
            expression = root;
            return true;
        }

        return false;
    }

    /// <summary>Finds a constant by its name.</summary>
    /// <param name="name">The name; case is significant.</param>
    /// <param name="constant">The constant.</param>
    /// <returns>Whether there is one.</returns>
    internal static bool TryGetConstant(ReadOnlySpan<char> name, out OdfGeometryConstant constant)
    {
        OdfGeometryConstant? found = name switch
        {
            "pi" => OdfGeometryConstant.Pi,
            "left" => OdfGeometryConstant.Left,
            "top" => OdfGeometryConstant.Top,
            "right" => OdfGeometryConstant.Right,
            "bottom" => OdfGeometryConstant.Bottom,
            "xstretch" => OdfGeometryConstant.XStretch,
            "ystretch" => OdfGeometryConstant.YStretch,
            "hasstroke" => OdfGeometryConstant.HasStroke,
            "hasfill" => OdfGeometryConstant.HasFill,
            "width" => OdfGeometryConstant.Width,
            "height" => OdfGeometryConstant.Height,
            "logwidth" => OdfGeometryConstant.LogWidth,
            "logheight" => OdfGeometryConstant.LogHeight,
            _ => null,
        };
        constant = found ?? default;
        return found is not null;
    }

    private bool ReadSum([NotNullWhen(true)] out OdfExpression? result, out int depth)
    {
        if (!ReadProduct(out result, out depth))
        {
            return false;
        }

        while (Peek() is '+' or '-')
        {
            OdfExpressionKind kind = _text[_position++] == '+' ? OdfExpressionKind.Add : OdfExpressionKind.Subtract;
            if (!ReadProduct(out OdfExpression? right, out int other) || !Deepen(ref depth, other))
            {
                return false;
            }

            result = new OdfExpression(kind, result, right);
        }

        return true;
    }

    private bool ReadProduct([NotNullWhen(true)] out OdfExpression? result, out int depth)
    {
        if (!ReadUnary(out result, out depth))
        {
            return false;
        }

        while (Peek() is '*' or '/')
        {
            OdfExpressionKind kind = _text[_position++] == '*' ? OdfExpressionKind.Multiply : OdfExpressionKind.Divide;
            if (!ReadUnary(out OdfExpression? right, out int other) || !Deepen(ref depth, other))
            {
                return false;
            }

            result = new OdfExpression(kind, result, right);
        }

        return true;
    }

    private bool ReadUnary([NotNullWhen(true)] out OdfExpression? result, out int depth)
    {
        bool negative = false;
        bool signed = false;
        while (Peek() is '+' or '-')
        {
            negative ^= _text[_position++] == '-';
            signed = true;
        }

        if (!ReadPrimary(out result, out depth))
        {
            return false;
        }

        if (signed && negative)
        {
            result = result.Kind == OdfExpressionKind.Number ? OdfExpression.Of(-result.Number) : new OdfExpression(OdfExpressionKind.Negate, result);
            return Deepen(ref depth, 0);
        }

        return true;
    }

    private bool ReadPrimary([NotNullWhen(true)] out OdfExpression? result, out int depth)
    {
        result = null;
        depth = 1;
        char next = Peek();
        if (next == '(')
        {
            _position++;
            if (++_nesting > MaxDepth || !ReadSum(out result, out depth) || Peek() != ')')
            {
                return false;
            }

            _nesting--;
            _position++;
            return true;
        }

        if (next == '$')
        {
            _position++;
            int start = _position;
            while (_position < _text.Length && char.IsAsciiDigit(_text[_position]))
            {
                _position++;
            }

            if (!int.TryParse(_text[start.._position], NumberStyles.None, CultureInfo.InvariantCulture, out int index))
            {
                return false;
            }

            result = new OdfExpression(OdfExpressionKind.Modifier) { Index = index };
            return true;
        }

        if (next == '?')
        {
            _position++;
            ReadOnlySpan<char> name = ReadName();
            if (name.IsEmpty)
            {
                return false;
            }

            result = new OdfExpression(OdfExpressionKind.Equation) { Name = name.ToString() };
            return true;
        }

        if (char.IsAsciiDigit(next) || next == '.')
        {
            int length = OdfGeometryText.NumberLength(_text[_position..]);
            if (length == 0 || !double.TryParse(_text.Slice(_position, length), NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number))
            {
                return false;
            }

            _position += length;
            result = OdfExpression.Of(number);
            return true;
        }

        return ReadNamed(out result, out depth);
    }

    private bool ReadNamed([NotNullWhen(true)] out OdfExpression? result, out int depth)
    {
        result = null;
        depth = 1;
        ReadOnlySpan<char> name = ReadName();
        if (TryGetConstant(name, out OdfGeometryConstant constant))
        {
            result = new OdfExpression(OdfExpressionKind.Constant) { Constant = constant };
            return true;
        }

        (OdfExpressionKind kind, int count) = name switch
        {
            "abs" => (OdfExpressionKind.Abs, 1),
            "sqrt" => (OdfExpressionKind.Sqrt, 1),
            "sin" => (OdfExpressionKind.Sin, 1),
            "cos" => (OdfExpressionKind.Cos, 1),
            "tan" => (OdfExpressionKind.Tan, 1),
            "atan" => (OdfExpressionKind.Atan, 1),
            "atan2" => (OdfExpressionKind.Atan2, 2),
            "min" => (OdfExpressionKind.Min, 2),
            "max" => (OdfExpressionKind.Max, 2),
            "if" => (OdfExpressionKind.If, 3),
            _ => (OdfExpressionKind.Number, 0),
        };
        if (count == 0 || Peek() != '(' || ++_nesting > MaxDepth)
        {
            return false;
        }

        _position++;
        OdfExpression? second = null;
        OdfExpression? third = null;
        if (!ReadSum(out OdfExpression? first, out depth)
            || (count > 1 && !ReadArgument(out second, ref depth))
            || (count > 2 && !ReadArgument(out third, ref depth))
            || Peek() != ')')
        {
            return false;
        }

        _nesting--;
        _position++;
        result = new OdfExpression(kind, first, second, third);
        return Deepen(ref depth, 0);
    }

    private bool ReadArgument([NotNullWhen(true)] out OdfExpression? argument, ref int depth)
    {
        argument = null;
        if (Peek() != ',')
        {
            return false;
        }

        _position++;
        if (!ReadSum(out argument, out int other))
        {
            return false;
        }

        depth = Math.Max(depth, other);
        return true;
    }

    private static bool Deepen(ref int depth, int other)
    {
        depth = Math.Max(depth, other) + 1;
        return depth <= MaxDepth;
    }

    private ReadOnlySpan<char> ReadName()
    {
        int length = OdfGeometryText.NameLength(_text[_position..]);
        ReadOnlySpan<char> name = _text.Slice(_position, length);
        _position += length;
        return name;
    }

    // Skips white space; the end is the character 0.
    private char Peek()
    {
        while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
        {
            _position++;
        }

        return _position < _text.Length ? _text[_position] : '\0';
    }
}

/// <summary>The words that formulas and paths share.</summary>
internal static class OdfGeometryText
{
    /// <summary>Gets the length of the unsigned number at the start of a text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The length, or 0 when there is none.</returns>
    public static int NumberLength(ReadOnlySpan<char> text)
    {
        int length = Digits(text, 0);
        bool any = length > 0;
        if (length < text.Length && text[length] == '.')
        {
            int end = Digits(text, length + 1);
            any |= end > length + 1;
            length = end;
        }

        if (!any)
        {
            return 0;
        }

        if (length < text.Length && text[length] is 'e' or 'E')
        {
            int digits = length + 1;
            if (digits < text.Length && text[digits] is '+' or '-')
            {
                digits++;
            }

            int end = Digits(text, digits);
            if (end > digits)
            {
                length = end;
            }
        }

        return length;
    }

    /// <summary>Gets the length of the name at the start of a text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The length, or 0 when there is none.</returns>
    public static int NameLength(ReadOnlySpan<char> text)
    {
        int length = 0;
        while (length < text.Length && (char.IsAsciiLetterOrDigit(text[length]) || text[length] == '_'))
        {
            length++;
        }

        return length;
    }

    private static int Digits(ReadOnlySpan<char> text, int start)
    {
        while (start < text.Length && char.IsAsciiDigit(text[start]))
        {
            start++;
        }

        return start;
    }
}
