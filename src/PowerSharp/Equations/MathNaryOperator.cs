// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Equations;

/// <summary>
/// The large operators of n-ary structures other than the integrals (spec 19 FR-MTH-093, section 3.4). Each member maps to one
/// operator character, which <see cref="MathNaryOperatorExtensions.ToCharacter"/> returns and
/// <see cref="MathBuilder.Nary(MathNaryOperator, MathSpec?, MathSpec?, MathSpec, MathLimitLocation?)"/> declares. Any other
/// character is passed as a string to <see cref="MathBuilder.Nary(string, MathSpec?, MathSpec?, MathSpec, MathLimitLocation?)"/>.
/// </summary>
public enum MathNaryOperator
{
    /// <summary>The summation sign, U+2211 N-ARY SUMMATION.</summary>
    Sum = 0,

    /// <summary>The product sign, U+220F N-ARY PRODUCT.</summary>
    Product = 1,

    /// <summary>The coproduct sign, U+2210 N-ARY COPRODUCT.</summary>
    Coproduct = 2,

    /// <summary>The large intersection, U+22C2 N-ARY INTERSECTION.</summary>
    Intersection = 3,

    /// <summary>The large union, U+22C3 N-ARY UNION.</summary>
    Union = 4,

    /// <summary>The large logical and, U+22C0 N-ARY LOGICAL AND.</summary>
    LogicalAnd = 5,

    /// <summary>The large logical or, U+22C1 N-ARY LOGICAL OR.</summary>
    LogicalOr = 6,
}

/// <summary>Maps the members of <see cref="MathNaryOperator"/> to their characters (FR-MTH-093).</summary>
public static class MathNaryOperatorExtensions
{
    // Indexed by the value of the member; the order is that of the enumeration.
    private static readonly string[] s_characters =
    [
        "∑", // Sum
        "∏", // Product
        "∐", // Coproduct
        "⋂", // Intersection
        "⋃", // Union
        "⋀", // LogicalAnd
        "⋁", // LogicalOr
    ];

    /// <summary>Returns the operator character of a member, such as U+2211 for <see cref="MathNaryOperator.Sum"/>.</summary>
    /// <param name="op">The operator.</param>
    /// <returns>A string of one Unicode code point.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="op"/> is not a member of <see cref="MathNaryOperator"/>.</exception>
    public static string ToCharacter(this MathNaryOperator op)
    {
        if ((uint)op >= (uint)s_characters.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(op), op, "The value is not a member of MathNaryOperator.");
        }

        return s_characters[(int)op];
    }
}
