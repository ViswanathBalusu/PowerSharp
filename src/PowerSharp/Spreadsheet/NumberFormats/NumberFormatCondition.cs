// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Spreadsheet;

/// <summary>The comparison of a section condition such as <c>[&gt;100]</c>.</summary>
internal enum NumberFormatConditionOperator : byte
{
    /// <summary><c>[=n]</c>.</summary>
    Equal,

    /// <summary><c>[&lt;&gt;n]</c>.</summary>
    NotEqual,

    /// <summary><c>[&lt;n]</c>.</summary>
    Less,

    /// <summary><c>[&lt;=n]</c>.</summary>
    LessOrEqual,

    /// <summary><c>[&gt;n]</c>.</summary>
    Greater,

    /// <summary><c>[&gt;=n]</c>.</summary>
    GreaterOrEqual,
}

/// <summary>A section condition: a comparison of the value with an invariant number (spec 16 section 6.13.3).</summary>
/// <param name="Operator">The comparison.</param>
/// <param name="Operand">The number the value is compared with.</param>
internal readonly record struct NumberFormatCondition(NumberFormatConditionOperator Operator, double Operand)
{
    /// <summary>Tells whether <paramref name="value"/> satisfies the condition. The value is compared before any rounding (FR-CHM-367).</summary>
    /// <param name="value">The number.</param>
    /// <returns><see langword="true"/> when the comparison holds.</returns>
    public bool Matches(double value)
    {
        return Operator switch
        {
            NumberFormatConditionOperator.Equal => value == Operand,
            NumberFormatConditionOperator.NotEqual => value != Operand,
            NumberFormatConditionOperator.Less => value < Operand,
            NumberFormatConditionOperator.LessOrEqual => value <= Operand,
            NumberFormatConditionOperator.Greater => value > Operand,
            NumberFormatConditionOperator.GreaterOrEqual => value >= Operand,
            _ => false,
        };
    }
}
