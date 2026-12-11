// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Equations;

/// <summary>
/// The names of the standard functions (spec 19 FR-MTH-094, section 3.4): the one-argument names, which take their argument
/// directly, and the limit-taking names <see cref="Log"/>, <see cref="Lim"/>, <see cref="Min"/>, <see cref="Max"/>,
/// <see cref="Sup"/> and <see cref="Inf"/>. <see cref="MathFunctionNameExtensions.ToText"/> returns the text of a name and
/// <see cref="MathBuilder.Function(MathFunctionName, MathSpec)"/> sets it as the name of a function.
/// </summary>
public enum MathFunctionName
{
    /// <summary>The sine, <c>sin</c>.</summary>
    Sin = 0,

    /// <summary>The cosine, <c>cos</c>.</summary>
    Cos = 1,

    /// <summary>The tangent, <c>tan</c>.</summary>
    Tan = 2,

    /// <summary>The cosecant, <c>csc</c>.</summary>
    Csc = 3,

    /// <summary>The secant, <c>sec</c>.</summary>
    Sec = 4,

    /// <summary>The cotangent, <c>cot</c>.</summary>
    Cot = 5,

    /// <summary>The hyperbolic sine, <c>sinh</c>.</summary>
    Sinh = 6,

    /// <summary>The hyperbolic cosine, <c>cosh</c>.</summary>
    Cosh = 7,

    /// <summary>The hyperbolic tangent, <c>tanh</c>.</summary>
    Tanh = 8,

    /// <summary>The hyperbolic cosecant, <c>csch</c>.</summary>
    Csch = 9,

    /// <summary>The hyperbolic secant, <c>sech</c>.</summary>
    Sech = 10,

    /// <summary>The hyperbolic cotangent, <c>coth</c>.</summary>
    Coth = 11,

    /// <summary>The inverse sine, <c>arcsin</c>.</summary>
    Arcsin = 12,

    /// <summary>The inverse cosine, <c>arccos</c>.</summary>
    Arccos = 13,

    /// <summary>The inverse tangent, <c>arctan</c>.</summary>
    Arctan = 14,

    /// <summary>The inverse cosecant, <c>arccsc</c>.</summary>
    Arccsc = 15,

    /// <summary>The inverse secant, <c>arcsec</c>.</summary>
    Arcsec = 16,

    /// <summary>The inverse cotangent, <c>arccot</c>.</summary>
    Arccot = 17,

    /// <summary>The inverse hyperbolic sine, <c>arcsinh</c>.</summary>
    Arcsinh = 18,

    /// <summary>The inverse hyperbolic cosine, <c>arccosh</c>.</summary>
    Arccosh = 19,

    /// <summary>The inverse hyperbolic tangent, <c>arctanh</c>.</summary>
    Arctanh = 20,

    /// <summary>The inverse hyperbolic cosecant, <c>arccsch</c>.</summary>
    Arccsch = 21,

    /// <summary>The inverse hyperbolic secant, <c>arcsech</c>.</summary>
    Arcsech = 22,

    /// <summary>The inverse hyperbolic cotangent, <c>arccoth</c>.</summary>
    Arccoth = 23,

    /// <summary>The inverse hyperbolic sine in the area-function spelling, <c>arsinh</c>.</summary>
    Arsinh = 24,

    /// <summary>The inverse hyperbolic cosine in the area-function spelling, <c>arcosh</c>.</summary>
    Arcosh = 25,

    /// <summary>The inverse hyperbolic tangent in the area-function spelling, <c>artanh</c>.</summary>
    Artanh = 26,

    /// <summary>The inverse hyperbolic cosecant in the area-function spelling, <c>arcsch</c>.</summary>
    Arcsch = 27,

    /// <summary>The inverse hyperbolic secant in the area-function spelling, <c>arsech</c>.</summary>
    Arsech = 28,

    /// <summary>The inverse hyperbolic cotangent in the area-function spelling, <c>arcoth</c>.</summary>
    Arcoth = 29,

    /// <summary>The decimal logarithm, <c>lg</c>.</summary>
    Lg = 30,

    /// <summary>The natural logarithm, <c>ln</c>.</summary>
    Ln = 31,

    /// <summary>The exponential function, <c>exp</c>.</summary>
    Exp = 32,

    /// <summary>The determinant, <c>det</c>.</summary>
    Det = 33,

    /// <summary>The dimension, <c>dim</c>.</summary>
    Dim = 34,

    /// <summary>The kernel, <c>ker</c>.</summary>
    Ker = 35,

    /// <summary>The argument of a complex number, <c>arg</c>.</summary>
    Arg = 36,

    /// <summary>The degree, <c>deg</c>.</summary>
    Deg = 37,

    /// <summary>The greatest common divisor, <c>gcd</c>.</summary>
    Gcd = 38,

    /// <summary>The set of homomorphisms, <c>hom</c>.</summary>
    Hom = 39,

    /// <summary>The probability, <c>Pr</c>.</summary>
    Pr = 40,

    /// <summary>The logarithm, <c>log</c>, whose base is a subscript.</summary>
    Log = 41,

    /// <summary>The limit, <c>lim</c>, whose approach stands below the name.</summary>
    Lim = 42,

    /// <summary>The minimum, <c>min</c>, whose condition stands below the name.</summary>
    Min = 43,

    /// <summary>The maximum, <c>max</c>, whose condition stands below the name.</summary>
    Max = 44,

    /// <summary>The supremum, <c>sup</c>, whose condition stands below the name.</summary>
    Sup = 45,

    /// <summary>The infimum, <c>inf</c>, whose condition stands below the name.</summary>
    Inf = 46,
}

/// <summary>Maps the members of <see cref="MathFunctionName"/> to their text and classifies them (FR-MTH-094).</summary>
public static class MathFunctionNameExtensions
{
    // Indexed by the value of the member; the order is that of the enumeration.
    private static readonly string[] s_texts =
    [
        "sin", "cos", "tan", "csc", "sec", "cot",
        "sinh", "cosh", "tanh", "csch", "sech", "coth",
        "arcsin", "arccos", "arctan", "arccsc", "arcsec", "arccot",
        "arcsinh", "arccosh", "arctanh", "arccsch", "arcsech", "arccoth",
        "arsinh", "arcosh", "artanh", "arcsch", "arsech", "arcoth",
        "lg", "ln", "exp", "det", "dim", "ker", "arg", "deg", "gcd", "hom", "Pr",
        "log", "lim", "min", "max", "sup", "inf",
    ];

    // The first limit-taking member: Log, Lim, Min, Max, Sup and Inf follow the one-argument names.
    private const int FirstLimitTaking = (int)MathFunctionName.Log;

    // The first member whose limit stands below the name: Lim, Min, Max, Sup and Inf.
    private const int FirstLimitBelow = (int)MathFunctionName.Lim;

    /// <summary>Returns the text of a function name, such as <c>sin</c> or <c>Pr</c>.</summary>
    /// <param name="name">The function name.</param>
    /// <returns>The text: ASCII letters, in the spelling the function is written with.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="name"/> is not a member of <see cref="MathFunctionName"/>.</exception>
    public static string ToText(this MathFunctionName name)
    {
        if ((uint)name >= (uint)s_texts.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(name), name, "The value is not a member of MathFunctionName.");
        }

        return s_texts[(int)name];
    }

    /// <summary>
    /// Tests whether a name takes a limit or a base next to it: <see cref="MathFunctionName.Log"/> (its base is a subscript) and
    /// <see cref="MathFunctionName.Lim"/>, <see cref="MathFunctionName.Min"/>, <see cref="MathFunctionName.Max"/>,
    /// <see cref="MathFunctionName.Sup"/> and <see cref="MathFunctionName.Inf"/> (their limit stands below).
    /// </summary>
    /// <param name="name">The function name.</param>
    /// <returns><see langword="true"/> for the six limit-taking names, <see langword="false"/> for the one-argument names.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="name"/> is not a member of <see cref="MathFunctionName"/>.</exception>
    public static bool IsLimitTaking(this MathFunctionName name)
    {
        _ = name.ToText();
        return (int)name >= FirstLimitTaking;
    }

    /// <summary>
    /// Tests whether the limit of a name stands below it, as under <c>lim</c>: true for <see cref="MathFunctionName.Lim"/>,
    /// <see cref="MathFunctionName.Min"/>, <see cref="MathFunctionName.Max"/>, <see cref="MathFunctionName.Sup"/> and
    /// <see cref="MathFunctionName.Inf"/>; false for <see cref="MathFunctionName.Log"/>, whose base is a subscript, and for the
    /// one-argument names.
    /// </summary>
    /// <param name="name">The function name.</param>
    /// <returns><see langword="true"/> when the limit stands below the name.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="name"/> is not a member of <see cref="MathFunctionName"/>.</exception>
    public static bool TakesLimitBelow(this MathFunctionName name)
    {
        _ = name.ToText();
        return (int)name >= FirstLimitBelow;
    }
}
