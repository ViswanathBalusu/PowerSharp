// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace PowerSharp.Import.Html;

/// <summary>
/// Resolves <c>font-size</c> values (FR-IMP-357, CSS Fonts Module Level 4 section 2.5): the absolute-size keywords scale the base size by the factors of the
/// table, <c>smaller</c> and <c>larger</c> scale the size of the parent by 1/1.2 and 1.2, a length or percentage goes through <see cref="CssLengths"/> with
/// <c>em</c> and <c>%</c> of the parent's size, and the size of a <c>&lt;font size&gt;</c> attribute (1 to 7, with <c>+n</c> and <c>-n</c> relative to 3) maps to
/// <c>x-small</c> through <c>xxx-large</c>.
/// </summary>
/// <remarks>
/// <para>
/// Factors: <c>xx-small</c> 3/5, <c>x-small</c> 3/4, <c>small</c> 8/9, <c>medium</c> 1, <c>large</c> 6/5, <c>x-large</c> 3/2, <c>xx-large</c> 2 and
/// <c>xxx-large</c> 3. Keywords are matched without regard to case. <c>math</c> (a size that depends on the nesting of formulas) is valid CSS that has no meaning
/// here, so it is <see cref="CssValueStatus.Unsupported"/>; the CSS-wide keywords (<c>inherit</c>, <c>initial</c>, <c>unset</c>) belong to the cascade and are
/// <see cref="CssValueStatus.Invalid"/> for these methods. A negative length or percentage is invalid.
/// </para>
/// <para>The legacy size is read by the rules for parsing a legacy font size of the HTML Living Standard (the rendering section on the <c>font</c> element): leading white space is
/// skipped, an optional sign and then a run of digits are read, trailing characters are ignored, and the result is clamped to 1 to 7.</para>
/// </remarks>
internal static class FontSizes
{
    /// <summary>The factor of <c>larger</c>; <c>smaller</c> is its inverse (FR-IMP-357).</summary>
    public const double RelativeStep = 1.2;

    /// <summary>The size of <c>medium</c>, 16 CSS pixels, in points: the usual base size.</summary>
    public const double MediumPoints = 12.0;

    // Index 0 is unused: legacy size n maps to the absolute-size keyword at index n (HTML Living Standard, rendering of the font element).
    private static readonly double[] s_legacyFactors = [0, 3.0 / 4.0, 8.0 / 9.0, 1.0, 6.0 / 5.0, 3.0 / 2.0, 2.0, 3.0];

    private static readonly FrozenDictionary<string, double> s_absoluteFactors = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
    {
        ["xx-small"] = 3.0 / 5.0,
        ["x-small"] = 3.0 / 4.0,
        ["small"] = 8.0 / 9.0,
        ["medium"] = 1.0,
        ["large"] = 6.0 / 5.0,
        ["x-large"] = 3.0 / 2.0,
        ["xx-large"] = 2.0,
        ["xxx-large"] = 3.0,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the factor of an absolute-size keyword.</summary>
    /// <param name="keyword">The keyword, for example <c>x-large</c>, in any case.</param>
    /// <param name="factor">The factor by which it scales the base size, 0 when it is not a keyword.</param>
    /// <returns><see langword="true"/> when <paramref name="keyword"/> is <c>xx-small</c> to <c>xxx-large</c>.</returns>
    public static bool TryGetAbsoluteFactor(string keyword, out double factor)
    {
        ArgumentNullException.ThrowIfNull(keyword);
        return s_absoluteFactors.TryGetValue(keyword, out factor);
    }

    /// <summary>Reads the value of <c>font-size</c>.</summary>
    /// <param name="value">The tokens of the declaration value (<see cref="CssDeclaration.Value"/>).</param>
    /// <param name="context">The context of <c>font-size</c> (<see cref="CssLengthContext.ForFontSize"/>): <c>EmPoints</c> is the font size of the parent and <c>RootEmPoints</c> the base size that the keywords scale.</param>
    /// <param name="points">The font size in points, 0 unless the result is <see cref="CssValueStatus.Valid"/>.</param>
    /// <returns>The status of the value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static CssValueStatus TryParse(IReadOnlyList<CssToken> value, in CssLengthContext context, out double points)
    {
        ArgumentNullException.ThrowIfNull(value);
        points = 0;
        if (value.Count == 1 && value[0].Kind == CssTokenKind.Ident)
        {
            string keyword = value[0].Value;
            if (s_absoluteFactors.TryGetValue(keyword, out double factor))
            {
                points = Math.Min(context.RootEmPoints * factor, CssLengths.MaxPoints);
                return CssValueStatus.Valid;
            }

            if (keyword.Equals("larger", StringComparison.OrdinalIgnoreCase))
            {
                points = Larger(context.EmPoints);
                return CssValueStatus.Valid;
            }

            if (keyword.Equals("smaller", StringComparison.OrdinalIgnoreCase))
            {
                points = Smaller(context.EmPoints);
                return CssValueStatus.Valid;
            }

            return keyword.Equals("math", StringComparison.OrdinalIgnoreCase) ? CssValueStatus.Unsupported : CssValueStatus.Invalid;
        }

        return CssLengths.TryParse(value, in context, allowNegative: false, out points);
    }

    /// <summary>Gets the size that <c>larger</c> gives.</summary>
    /// <param name="parentPoints">The font size of the parent, in points.</param>
    /// <returns><paramref name="parentPoints"/> times 1.2, at most <see cref="CssLengths.MaxPoints"/>.</returns>
    public static double Larger(double parentPoints)
    {
        return Math.Min(parentPoints * RelativeStep, CssLengths.MaxPoints);
    }

    /// <summary>Gets the size that <c>smaller</c> gives.</summary>
    /// <param name="parentPoints">The font size of the parent, in points.</param>
    /// <returns><paramref name="parentPoints"/> divided by 1.2.</returns>
    public static double Smaller(double parentPoints)
    {
        return parentPoints / RelativeStep;
    }

    /// <summary>Reads the <c>size</c> attribute of a <c>font</c> element.</summary>
    /// <param name="text">The attribute value, for example <c>+2</c>.</param>
    /// <param name="size">The size, 1 to 7, 0 when the value is not valid.</param>
    /// <returns><see langword="true"/> when the value starts with a number (after white space and an optional sign).</returns>
    public static bool TryParseLegacySize(ReadOnlySpan<char> text, out int size)
    {
        size = 0;
        int position = 0;
        while (position < text.Length && text[position] is ' ' or '\t' or '\n' or '\f' or '\r')
        {
            position++;
        }

        int sign = 0;
        if (position < text.Length && text[position] is '+' or '-')
        {
            sign = text[position] == '+' ? 1 : -1;
            position++;
        }

        if (position >= text.Length || !char.IsAsciiDigit(text[position]))
        {
            return false;
        }

        // The digits are read up to a cap far above the range that matters, so that a long run cannot overflow.
        int number = 0;
        while (position < text.Length && char.IsAsciiDigit(text[position]))
        {
            if (number < 10_000)
            {
                number = (number * 10) + (text[position] - '0');
            }

            position++;
        }

        int result = sign == 0 ? number : 3 + (sign * number);
        size = Math.Clamp(result, 1, 7);
        return true;
    }

    /// <summary>Gets the font size of a legacy size.</summary>
    /// <param name="size">The size, 1 to 7; another value is clamped to that range.</param>
    /// <param name="basePoints">The base font size (<c>medium</c>), in points.</param>
    /// <returns>The size of <c>x-small</c> (1), <c>small</c> (2), <c>medium</c> (3), <c>large</c> (4), <c>x-large</c> (5), <c>xx-large</c> (6) or <c>xxx-large</c> (7), in points.</returns>
    public static double FromLegacySize(int size, double basePoints)
    {
        return Math.Min(basePoints * s_legacyFactors[Math.Clamp(size, 1, 7)], CssLengths.MaxPoints);
    }
}
