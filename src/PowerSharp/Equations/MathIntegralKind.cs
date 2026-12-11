// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Equations;

/// <summary>
/// The integral operators (spec 19 FR-MTH-093, section 3.4). Each member maps to one operator character, which
/// <see cref="MathIntegralKindExtensions.ToCharacter"/> returns and
/// <see cref="MathBuilder.Integral(MathIntegralKind, MathSpec?, MathSpec?, MathSpec, MathLimitLocation?)"/> declares. The limits of
/// an integral stand beside the sign unless the structure declares otherwise (spec 19 section 6.1).
/// </summary>
public enum MathIntegralKind
{
    /// <summary>The single integral, U+222B INTEGRAL.</summary>
#pragma warning disable CA1720 // Single and Double are the kind names of spec 19 section 3.4 (FR-MTH-093); they are not System types.
    Single = 0,

    /// <summary>The double integral, U+222C DOUBLE INTEGRAL.</summary>
    Double = 1,
#pragma warning restore CA1720

    /// <summary>The triple integral, U+222D TRIPLE INTEGRAL.</summary>
    Triple = 2,

    /// <summary>The contour integral, U+222E CONTOUR INTEGRAL.</summary>
    Contour = 3,

    /// <summary>The surface integral, U+222F SURFACE INTEGRAL.</summary>
    Surface = 4,

    /// <summary>The volume integral, U+2230 VOLUME INTEGRAL.</summary>
    Volume = 5,
}

/// <summary>Maps the members of <see cref="MathIntegralKind"/> to their characters (FR-MTH-093).</summary>
public static class MathIntegralKindExtensions
{
    // Indexed by the value of the member; the order is that of the enumeration.
    private static readonly string[] s_characters =
    [
        "∫", // Single
        "∬", // Double
        "∭", // Triple
        "∮", // Contour
        "∯", // Surface
        "∰", // Volume
    ];

    /// <summary>Returns the operator character of a member, such as U+222C for <see cref="MathIntegralKind.Double"/>.</summary>
    /// <param name="kind">The integral kind.</param>
    /// <returns>A string of one Unicode code point.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="MathIntegralKind"/>.</exception>
    public static string ToCharacter(this MathIntegralKind kind)
    {
        if ((uint)kind >= (uint)s_characters.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The value is not a member of MathIntegralKind.");
        }

        return s_characters[(int)kind];
    }
}
