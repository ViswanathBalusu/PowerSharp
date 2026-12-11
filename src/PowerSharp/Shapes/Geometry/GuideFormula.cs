// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp.Shapes.Geometry;

/// <summary>The 17 operators of <c>ST_GeomGuideFormula</c> (ECMA-376 Part 1 section 20.1.9.11, spec 09 section 6.5), in the order of the preset tables.</summary>
public enum GuideOperator
{
    /// <summary><c>*/ x y z</c>: x*y/z.</summary>
    MultiplyDivide,

    /// <summary><c>+- x y z</c>: x + y - z.</summary>
    AddSubtract,

    /// <summary><c>+/ x y z</c>: (x + y)/z.</summary>
    AddDivide,

    /// <summary><c>?: x y z</c>: y when x is above 0, else z.</summary>
    IfElse,

    /// <summary><c>abs x</c>: the absolute value.</summary>
    Absolute,

    /// <summary><c>at2 x y</c>: the angle of the point (x, y) in 60,000ths of a degree.</summary>
    ArcTan2,

    /// <summary><c>cat2 x y z</c>: x * cos(atan2(z, y)).</summary>
    CosArcTan2,

    /// <summary><c>cos x y</c>: x * cos of an angle in 60,000ths of a degree.</summary>
    Cosine,

    /// <summary><c>max x y</c>: the larger value.</summary>
    Maximum,

    /// <summary><c>min x y</c>: the smaller value.</summary>
    Minimum,

    /// <summary><c>mod x y z</c>: sqrt(x^2 + y^2 + z^2).</summary>
    Modulus,

    /// <summary><c>pin x y z</c>: y limited to the range x to z.</summary>
    Pin,

    /// <summary><c>sat2 x y z</c>: x * sin(atan2(z, y)).</summary>
    SinArcTan2,

    /// <summary><c>sin x y</c>: x * sin of an angle in 60,000ths of a degree.</summary>
    Sine,

    /// <summary><c>sqrt x</c>: the square root.</summary>
    SquareRoot,

    /// <summary><c>tan x y</c>: x * tan of an angle in 60,000ths of a degree.</summary>
    Tangent,

    /// <summary><c>val x</c>: the value itself.</summary>
    Value,
}

/// <summary>
/// The formula of a guide or an adjust value (<c>a:gd@fmla</c>, <c>ST_GeomGuideFormula</c>, ECMA-376 Part 1 section 20.1.9.11):
/// an operator and its one to three operands (spec 09 section 6.5).
/// </summary>
/// <remarks>
/// <para>
/// The text form is the operator token followed by its operands, each a signed integer literal or a guide name, separated by
/// spaces: <c>*/ w 1 2</c>, <c>+- ss 0 adj</c>. <see cref="Parse(string, string?)"/> accepts one or more spaces between the tokens and
/// around them, and rejects an unknown operator, a wrong number of operands, an out-of-range literal and a name with a character
/// other than printable ASCII with a <see cref="FormatException"/> that names the token and its position (FR-SHP-101). The
/// five-edition attachment <c>presetShapeDefinitions.xml</c> has eight formulas with a fourth operand on <c>+-</c>; they are
/// rejected here (the preset tables are generated from them with the extra operand dropped, by tools/GeometryGen).
/// </para>
/// <para>
/// <see cref="ToString()"/> writes the canonical form, the operator and the operands in single-space form with literals in invariant
/// digits, independent of the culture. A formula that was parsed also keeps the text it was read from, <see cref="OriginalText"/>,
/// so that a rewrite of an unchanged formula is verbatim and only an edited one is written in canonical form (FR-SHP-122);
/// <see cref="Text"/> is the text to write. Equality compares the operator and the operands, not the text.
/// </para>
/// </remarks>
/// <param name="Operator">The operator.</param>
/// <param name="A">The first operand (<c>x</c>), present for every operator.</param>
/// <param name="B">The second operand (<c>y</c>), present for the operators with two or three operands.</param>
/// <param name="C">The third operand (<c>z</c>), present for the operators with three operands.</param>
public sealed record GuideFormula(GuideOperator Operator, GeometryValue A, GeometryValue? B = null, GeometryValue? C = null)
{
    // The text this formula was parsed from; null for a constructed one. A copy made with a `with` expression keeps it, so it is
    // only reported while it still means this formula (see OriginalText).
    private string? _parsedFrom;

    /// <summary>Gets the operator.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The operator is not a member of <see cref="GuideOperator"/> (raised when the formula is created).</exception>
    /// <exception cref="ArgumentException">The operands do not match the operator: a missing second or third operand, or one that the operator does not take (raised when the formula is created).</exception>
    public GuideOperator Operator { get; init; } = CheckOperands(Operator, B, C);

    /// <summary>Gets the number of operands the operator takes: 1, 2 or 3.</summary>
    public int OperandCount => OperandCountOf(Operator);

    /// <summary>
    /// Gets the text the formula was parsed from, or <see langword="null"/> when it was constructed or has been changed since it was parsed.
    /// </summary>
    public string? OriginalText
    {
        get
        {
            string? text = _parsedFrom;
            return text is not null && TryParseCore(text, out GuideFormula? reparsed, out _) && SameValue(reparsed) ? text : null;
        }
    }

    /// <summary>Gets the text to write: <see cref="OriginalText"/> when the formula is unchanged since it was parsed, else the canonical form (FR-SHP-122).</summary>
    public string Text => OriginalText ?? ToString();

    /// <summary>Parses the text of a formula.</summary>
    /// <param name="fmla">The text, for example the value of <c>a:gd@fmla</c>: an operator and its operands, separated by one or more spaces.</param>
    /// <param name="guideName">The name of the guide, which the exception names (FR-SHP-101); optional.</param>
    /// <returns>The formula, which keeps <paramref name="fmla"/> as its <see cref="OriginalText"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fmla"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">
    /// The text is empty, has an unknown operator, a wrong number of operands, an operand that is not a literal in range or a valid
    /// guide name; the message names the token and its position.
    /// </exception>
    public static GuideFormula Parse(string fmla, string? guideName = null)
    {
        ArgumentNullException.ThrowIfNull(fmla);
        if (TryParseCore(fmla, out GuideFormula? formula, out ParseError error))
        {
            return formula;
        }

        string where = guideName is null ? "The guide formula" : string.Create(CultureInfo.InvariantCulture, $"The formula of the guide '{Clip(guideName)}'");
        throw new FormatException(string.Create(
            CultureInfo.InvariantCulture,
            $"{where} is not valid: {error.Reason} (token {error.Token}, position {error.Position})."));
    }

    /// <summary>Parses the text of a formula without throwing.</summary>
    /// <param name="fmla">The text, for example the value of <c>a:gd@fmla</c>.</param>
    /// <param name="formula">The formula when the text is valid.</param>
    /// <returns><see langword="true"/> when <paramref name="fmla"/> is a valid formula.</returns>
    public static bool TryParse([NotNullWhen(true)] string? fmla, [NotNullWhen(true)] out GuideFormula? formula)
    {
        if (fmla is null)
        {
            formula = null;
            return false;
        }

        return TryParseCore(fmla, out formula, out _);
    }

    /// <summary>Writes the canonical form: the operator token and the operands separated by single spaces, for example <c>*/ w 1 2</c>.</summary>
    /// <returns>The canonical text.</returns>
    public override string ToString()
    {
        string token = TokenOf(Operator);
        string a = A.ToString();
        int count = OperandCountOf(Operator);
        if (count == 1)
        {
            return string.Concat(token, " ", a);
        }

        string b = (B ?? default).ToString();
        return count == 2 ? string.Concat(token, " ", a, " ", b) : string.Concat(token, " ", a, " ", b, " ", (C ?? default).ToString());
    }

    /// <summary>Tells whether another formula has the same operator and operands; the text a formula was parsed from does not take part.</summary>
    /// <param name="other">The other formula.</param>
    /// <returns><see langword="true"/> when the formulas are equal.</returns>
    public bool Equals(GuideFormula? other)
    {
        return other is not null && SameValue(other);
    }

    /// <summary>Gets a hash code of the operator and the operands.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        return HashCode.Combine(Operator, A, B, C);
    }

    /// <summary>Gets the token of an operator, for example <c>+-</c> for <see cref="GuideOperator.AddSubtract"/>.</summary>
    internal static string TokenOf(GuideOperator op)
    {
        return op switch
        {
            GuideOperator.MultiplyDivide => "*/",
            GuideOperator.AddSubtract => "+-",
            GuideOperator.AddDivide => "+/",
            GuideOperator.IfElse => "?:",
            GuideOperator.Absolute => "abs",
            GuideOperator.ArcTan2 => "at2",
            GuideOperator.CosArcTan2 => "cat2",
            GuideOperator.Cosine => "cos",
            GuideOperator.Maximum => "max",
            GuideOperator.Minimum => "min",
            GuideOperator.Modulus => "mod",
            GuideOperator.Pin => "pin",
            GuideOperator.SinArcTan2 => "sat2",
            GuideOperator.Sine => "sin",
            GuideOperator.SquareRoot => "sqrt",
            GuideOperator.Tangent => "tan",
            GuideOperator.Value => "val",
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Not a guide operator."),
        };
    }

    /// <summary>Gets the number of operands of an operator (spec 09 section 6.5): 1 for <c>abs</c>, <c>sqrt</c> and <c>val</c>, 2 for <c>at2</c>, <c>cos</c>, <c>max</c>, <c>min</c>, <c>sin</c> and <c>tan</c>, else 3.</summary>
    internal static int OperandCountOf(GuideOperator op)
    {
        return op switch
        {
            GuideOperator.Absolute or GuideOperator.SquareRoot or GuideOperator.Value => 1,
            GuideOperator.ArcTan2 or GuideOperator.Cosine or GuideOperator.Maximum or GuideOperator.Minimum or GuideOperator.Sine or GuideOperator.Tangent => 2,
            GuideOperator.MultiplyDivide or GuideOperator.AddSubtract or GuideOperator.AddDivide or GuideOperator.IfElse or GuideOperator.CosArcTan2
                or GuideOperator.Modulus or GuideOperator.Pin or GuideOperator.SinArcTan2 => 3,
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Not a guide operator."),
        };
    }

    /// <summary>Parses formula text; on failure reports the reason, the 1-based number of the offending token and its 0-based character position (the end of the text when operands are missing).</summary>
    internal static bool TryParseCore(string fmla, [NotNullWhen(true)] out GuideFormula? formula, out ParseError error)
    {
        formula = null;
        ReadOnlySpan<char> text = fmla;
        int position = 0;
        int token = 0;

        if (!NextToken(text, ref position, out ReadOnlySpan<char> operatorText, out int operatorPosition))
        {
            error = new ParseError("the formula is empty", 1, text.Length);
            return false;
        }

        token++;
        if (!TryFindOperator(operatorText, out GuideOperator op))
        {
            error = new ParseError(string.Create(CultureInfo.InvariantCulture, $"unknown operator '{Clip(operatorText)}'"), token, operatorPosition);
            return false;
        }

        int count = OperandCountOf(op);
        GeometryValue first = default;
        GeometryValue second = default;
        GeometryValue third = default;
        for (int i = 0; i < count; i++)
        {
            if (!NextToken(text, ref position, out ReadOnlySpan<char> operandText, out int operandPosition))
            {
                error = new ParseError(
                    string.Create(CultureInfo.InvariantCulture, $"the operator '{TokenOf(op)}' takes {count} operand(s) but the formula has {i}"),
                    token + 1,
                    text.Length);
                return false;
            }

            token++;
            ref GeometryValue slot = ref (i == 0 ? ref first : ref (i == 1 ? ref second : ref third));
            if (!GeometryValue.TryParseOperand(operandText, out slot, out string? reason))
            {
                error = new ParseError(string.Create(CultureInfo.InvariantCulture, $"operand '{Clip(operandText)}': {reason}"), token, operandPosition);
                return false;
            }
        }

        if (NextToken(text, ref position, out ReadOnlySpan<char> extraText, out int extraPosition))
        {
            error = new ParseError(
                string.Create(CultureInfo.InvariantCulture, $"the operator '{TokenOf(op)}' takes {count} operand(s) but the formula has more; unexpected '{Clip(extraText)}'"),
                token + 1,
                extraPosition);
            return false;
        }

        error = default;
        formula = new GuideFormula(op, first, count >= 2 ? second : null, count == 3 ? third : null) { _parsedFrom = fmla };
        return true;
    }

    // Spaces separate tokens; any other character, a tab included, belongs to a token and is judged there. This is what
    // tools/GeometryGen does, so that the generator and the library accept the same text.
    private static bool NextToken(ReadOnlySpan<char> text, ref int position, out ReadOnlySpan<char> token, out int start)
    {
        int index = position;
        while (index < text.Length && text[index] == ' ')
        {
            index++;
        }

        start = index;
        if (index == text.Length)
        {
            position = index;
            token = default;
            return false;
        }

        while (index < text.Length && text[index] != ' ')
        {
            index++;
        }

        token = text[start..index];
        position = index;
        return true;
    }

    private static bool TryFindOperator(ReadOnlySpan<char> token, out GuideOperator op)
    {
        // Ordinal and case-sensitive, as the schema's tokens are.
        switch (token)
        {
            case "*/": op = GuideOperator.MultiplyDivide; return true;
            case "+-": op = GuideOperator.AddSubtract; return true;
            case "+/": op = GuideOperator.AddDivide; return true;
            case "?:": op = GuideOperator.IfElse; return true;
            case "abs": op = GuideOperator.Absolute; return true;
            case "at2": op = GuideOperator.ArcTan2; return true;
            case "cat2": op = GuideOperator.CosArcTan2; return true;
            case "cos": op = GuideOperator.Cosine; return true;
            case "max": op = GuideOperator.Maximum; return true;
            case "min": op = GuideOperator.Minimum; return true;
            case "mod": op = GuideOperator.Modulus; return true;
            case "pin": op = GuideOperator.Pin; return true;
            case "sat2": op = GuideOperator.SinArcTan2; return true;
            case "sin": op = GuideOperator.Sine; return true;
            case "sqrt": op = GuideOperator.SquareRoot; return true;
            case "tan": op = GuideOperator.Tangent; return true;
            case "val": op = GuideOperator.Value; return true;
            default: op = default; return false;
        }
    }

    // The checks of a constructed formula: the operator is a member and the operands are those it takes.
    private static GuideOperator CheckOperands(GuideOperator op, GeometryValue? b, GeometryValue? c)
    {
        int count = OperandCountOf(op);
        if ((count >= 2) != b.HasValue)
        {
            throw new ArgumentException(
                count >= 2 ? $"The operator '{TokenOf(op)}' needs a second operand." : $"The operator '{TokenOf(op)}' takes one operand.",
                nameof(b));
        }

        if ((count == 3) != c.HasValue)
        {
            throw new ArgumentException(
                count == 3
                    ? $"The operator '{TokenOf(op)}' needs a third operand."
                    : string.Create(CultureInfo.InvariantCulture, $"The operator '{TokenOf(op)}' takes {count} operand(s)."),
                nameof(c));
        }

        return op;
    }

    private bool SameValue(GuideFormula other)
    {
        return Operator == other.Operator && A.Equals(other.A) && Nullable.Equals(B, other.B) && Nullable.Equals(C, other.C);
    }

    // Text of a document goes into messages in a bounded length.
    private static string Clip(ReadOnlySpan<char> text)
    {
        return text.Length <= 40 ? text.ToString() : string.Concat(text[..40], "...");
    }

    /// <summary>Why formula text is not valid and where: the reason, the 1-based token number and the 0-based character position.</summary>
    internal readonly record struct ParseError(string Reason, int Token, int Position);
}
