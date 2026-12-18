// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace PowerSharp.Import.Html;

/// <summary>
/// What a relative length refers to (FR-IMP-355): the font sizes behind <c>em</c> and <c>rem</c>, the size that <c>%</c> is a part of and the size of the viewport,
/// all in points. The two factories set <c>em</c> and <c>%</c> as the rule of the property needs.
/// </summary>
internal readonly struct CssLengthContext
{
    /// <summary>Initializes a context; a size that is not finite or not positive counts as 0, and a viewport size that is not finite or not positive as unknown.</summary>
    /// <param name="emPoints">What <c>1em</c> is, in points.</param>
    /// <param name="rootEmPoints">What <c>1rem</c> is (the base font size of the import), in points.</param>
    /// <param name="percentBasisPoints">What <c>100%</c> is, in points, or <see langword="null"/> when percentages of the property cannot be resolved.</param>
    /// <param name="viewportWidthPoints">The width of the target text body, in points, or <see langword="null"/> when it is not known.</param>
    /// <param name="viewportHeightPoints">The height of the target text body, in points, or <see langword="null"/> when it is not known.</param>
    public CssLengthContext(double emPoints, double rootEmPoints, double? percentBasisPoints = null, double? viewportWidthPoints = null, double? viewportHeightPoints = null)
    {
        EmPoints = Size(emPoints);
        RootEmPoints = Size(rootEmPoints);
        PercentBasisPoints = percentBasisPoints is double basis && double.IsFinite(basis) ? basis : null;
        ViewportWidthPoints = Viewport(viewportWidthPoints);
        ViewportHeightPoints = Viewport(viewportHeightPoints);
    }

    /// <summary>Gets what <c>1em</c> is, in points.</summary>
    public double EmPoints { get; }

    /// <summary>Gets what <c>1rem</c> is, in points.</summary>
    public double RootEmPoints { get; }

    /// <summary>Gets what <c>100%</c> is, in points, or <see langword="null"/> when percentages cannot be resolved.</summary>
    public double? PercentBasisPoints { get; }

    /// <summary>Gets the width of the target text body in points, or <see langword="null"/> when it is not known.</summary>
    public double? ViewportWidthPoints { get; }

    /// <summary>Gets the height of the target text body in points, or <see langword="null"/> when it is not known.</summary>
    public double? ViewportHeightPoints { get; }

    /// <summary>Creates the context of <c>font-size</c>: <c>em</c> and <c>%</c> refer to the font size of the parent (FR-IMP-355).</summary>
    /// <param name="parentFontSizePoints">The font size of the parent element, in points.</param>
    /// <param name="rootFontSizePoints">The base font size, in points.</param>
    /// <param name="viewportWidthPoints">The width of the target text body, or <see langword="null"/>.</param>
    /// <param name="viewportHeightPoints">The height of the target text body, or <see langword="null"/>.</param>
    /// <returns>The context.</returns>
    public static CssLengthContext ForFontSize(double parentFontSizePoints, double rootFontSizePoints, double? viewportWidthPoints = null, double? viewportHeightPoints = null)
    {
        return new CssLengthContext(parentFontSizePoints, rootFontSizePoints, parentFontSizePoints, viewportWidthPoints, viewportHeightPoints);
    }

    /// <summary>Creates the context of every other property: <c>em</c> refers to the font size of the element itself (FR-IMP-355).</summary>
    /// <param name="elementFontSizePoints">The computed font size of the element, in points.</param>
    /// <param name="rootFontSizePoints">The base font size, in points.</param>
    /// <param name="percentBasisPoints">What <c>100%</c> of the property is, in points, or <see langword="null"/> when the property's percentages cannot be resolved.</param>
    /// <param name="viewportWidthPoints">The width of the target text body, or <see langword="null"/>.</param>
    /// <param name="viewportHeightPoints">The height of the target text body, or <see langword="null"/>.</param>
    /// <returns>The context.</returns>
    public static CssLengthContext ForElement(
        double elementFontSizePoints,
        double rootFontSizePoints,
        double? percentBasisPoints = null,
        double? viewportWidthPoints = null,
        double? viewportHeightPoints = null)
    {
        return new CssLengthContext(elementFontSizePoints, rootFontSizePoints, percentBasisPoints, viewportWidthPoints, viewportHeightPoints);
    }

    private static double Size(double points)
    {
        return double.IsFinite(points) && points > 0 ? points : 0;
    }

    private static double? Viewport(double? points)
    {
        return points is double size && double.IsFinite(size) && size > 0 ? size : null;
    }
}

/// <summary>
/// Converts CSS lengths and percentages to points (FR-IMP-355, CSS Values and Units Level 4 sections 5 and 6): <c>px</c> = 0.75 pt, <c>pc</c> = 12 pt,
/// <c>in</c> = 72 pt, <c>cm</c> = 72/2.54 pt, <c>mm</c> = 72/25.4 pt and <c>Q</c> = 0.25 mm; <c>em</c> and <c>%</c> of the size that the context sets (the parent's for
/// <c>font-size</c>, the element's elsewhere), <c>rem</c> of the base size, <c>ex</c> and <c>ch</c> = 0.5 em, and the viewport units of the target text body.
/// </summary>
/// <remarks>
/// <para>
/// A unit is matched without regard to case. Beyond the table of FR-IMP-355 the converter accepts <c>rex</c> and <c>rch</c> (0.5 rem), <c>ic</c> and <c>ric</c>
/// (1 em and 1 rem, the fallback that section 5.1.1 prescribes when the ideographic advance is not known), and the viewport units <c>vi</c> and <c>vb</c> (the
/// width and the height, as the text is horizontal) and the <c>s</c>, <c>l</c> and <c>d</c> variants of all of them (equal to the plain units, because the
/// target has no user-interface chrome that resizes). <c>vw</c> and <c>vh</c> are 1% of the width and the height, <c>vmin</c> and <c>vmax</c> 1% of the smaller
/// and the larger of the two. A unitless <c>0</c> is a length; any other unitless number is not.
/// </para>
/// <para>
/// Units that need layout or font metrics (<c>lh</c>, <c>rlh</c>, <c>cap</c>, <c>rcap</c> and the container units), the math functions and <c>var()</c> are
/// <see cref="CssValueStatus.Unsupported"/>, as are viewport units while the size of the target is unknown and percentages while the context has no basis (FR-IMP-355
/// says such lengths are ignored). Anything else, including an unknown unit, is <see cref="CssValueStatus.Invalid"/>. A result is clamped to ±<see cref="MaxPoints"/>
/// so that it is always a finite number; negative zero becomes zero. The arithmetic is plain IEEE 754 double arithmetic, so the results do not depend on the
/// culture or the platform.
/// </para>
/// </remarks>
internal static class CssLengths
{
    /// <summary>The largest magnitude of a converted length, in points.</summary>
    public const double MaxPoints = 1e9;

    /// <summary>The number of points in a CSS pixel (FR-IMP-355).</summary>
    public const double PointsPerPixel = 0.75;

    private const double PointsPerInch = 72.0;

    private enum UnitKind
    {
        Absolute,
        Em,
        RootEm,
        ViewportWidth,
        ViewportHeight,
        ViewportMin,
        ViewportMax,
        Unsupported,
    }

    private readonly record struct Unit(UnitKind Kind, double Factor);

    private static readonly FrozenDictionary<string, Unit> s_units = BuildUnits();

    /// <summary>Reads a value that must be one length or percentage.</summary>
    /// <param name="value">The tokens of the declaration value (<see cref="CssDeclaration.Value"/>).</param>
    /// <param name="context">What the relative units refer to.</param>
    /// <param name="allowNegative">Whether the property accepts a negative length; a negative one is otherwise invalid.</param>
    /// <param name="points">The length in points, 0 unless the result is <see cref="CssValueStatus.Valid"/>.</param>
    /// <returns>The status of the value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static CssValueStatus TryParse(IReadOnlyList<CssToken> value, in CssLengthContext context, bool allowNegative, out double points)
    {
        ArgumentNullException.ThrowIfNull(value);
        points = 0;
        int first = 0;
        int last = value.Count - 1;
        while (first <= last && value[first].Kind == CssTokenKind.Whitespace)
        {
            first++;
        }

        while (last >= first && value[last].Kind == CssTokenKind.Whitespace)
        {
            last--;
        }

        if (first != last)
        {
            // Nothing, or more than one token. A function (calc(), var()) has several tokens and is a value form that is not supported.
            return first < last && value[first].Kind == CssTokenKind.Function ? CssValueStatus.Unsupported : CssValueStatus.Invalid;
        }

        return TryConvert(value[first], in context, allowNegative, out points);
    }

    /// <summary>Converts one number, dimension or percentage token.</summary>
    /// <param name="token">The token.</param>
    /// <param name="context">What the relative units refer to.</param>
    /// <param name="allowNegative">Whether a negative length is acceptable.</param>
    /// <param name="points">The length in points, 0 unless the result is <see cref="CssValueStatus.Valid"/>.</param>
    /// <returns>The status of the token.</returns>
    public static CssValueStatus TryConvert(CssToken token, in CssLengthContext context, bool allowNegative, out double points)
    {
        points = 0;
        double result;
        switch (token.Kind)
        {
            case CssTokenKind.Number:
                if (token.Number != 0)
                {
                    return CssValueStatus.Invalid;
                }

                result = 0;
                break;
            case CssTokenKind.Percentage:
                if (context.PercentBasisPoints is not double basis)
                {
                    return CssValueStatus.Unsupported;
                }

                result = token.Number / 100.0 * basis;
                break;
            case CssTokenKind.Dimension:
                CssValueStatus status = ConvertDimension(token, in context, out result);
                if (status != CssValueStatus.Valid)
                {
                    return status;
                }

                break;
            case CssTokenKind.Function:
                return CssValueStatus.Unsupported;
            default:
                return CssValueStatus.Invalid;
        }

        if (result < 0 && !allowNegative)
        {
            return CssValueStatus.Invalid;
        }

        // Adding zero turns negative zero into zero; the clamp keeps the result finite.
        points = Math.Clamp(result, -MaxPoints, MaxPoints) + 0.0;
        return CssValueStatus.Valid;
    }

    /// <summary>Gets the number of points in one unit of an absolute length unit.</summary>
    /// <param name="unit">The unit, for example <c>mm</c>, in any case.</param>
    /// <param name="pointsPerUnit">The points in one unit, 0 when the unit is not absolute.</param>
    /// <returns><see langword="true"/> when <paramref name="unit"/> is <c>px</c>, <c>pt</c>, <c>pc</c>, <c>in</c>, <c>cm</c>, <c>mm</c> or <c>Q</c>.</returns>
    public static bool TryGetAbsoluteFactor(string unit, out double pointsPerUnit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        if (s_units.TryGetValue(unit, out Unit info) && info.Kind == UnitKind.Absolute)
        {
            pointsPerUnit = info.Factor;
            return true;
        }

        pointsPerUnit = 0;
        return false;
    }

    private static CssValueStatus ConvertDimension(CssToken token, in CssLengthContext context, out double result)
    {
        result = 0;
        if (!s_units.TryGetValue(token.Value, out Unit unit))
        {
            return CssValueStatus.Invalid;
        }

        switch (unit.Kind)
        {
            case UnitKind.Absolute:
                result = token.Number * unit.Factor;
                return CssValueStatus.Valid;
            case UnitKind.Em:
                result = token.Number * unit.Factor * context.EmPoints;
                return CssValueStatus.Valid;
            case UnitKind.RootEm:
                result = token.Number * unit.Factor * context.RootEmPoints;
                return CssValueStatus.Valid;
            case UnitKind.ViewportWidth:
                if (context.ViewportWidthPoints is not double knownWidth)
                {
                    return CssValueStatus.Unsupported;
                }

                result = token.Number / 100.0 * knownWidth;
                return CssValueStatus.Valid;
            case UnitKind.ViewportHeight:
                if (context.ViewportHeightPoints is not double knownHeight)
                {
                    return CssValueStatus.Unsupported;
                }

                result = token.Number / 100.0 * knownHeight;
                return CssValueStatus.Valid;
            case UnitKind.ViewportMin or UnitKind.ViewportMax:
                if (context.ViewportWidthPoints is not double minMaxWidth || context.ViewportHeightPoints is not double minMaxHeight)
                {
                    return CssValueStatus.Unsupported;
                }

                result = token.Number / 100.0 * (unit.Kind == UnitKind.ViewportMin ? Math.Min(minMaxWidth, minMaxHeight) : Math.Max(minMaxWidth, minMaxHeight));
                return CssValueStatus.Valid;
            default:
                return CssValueStatus.Unsupported;
        }
    }

    private static FrozenDictionary<string, Unit> BuildUnits()
    {
        var units = new Dictionary<string, Unit>(StringComparer.OrdinalIgnoreCase)
        {
            // CSS Values and Units Level 4 section 6.2: 1in = 2.54cm = 96px = 72pt = 6pc, 1Q = 1/40cm.
            ["px"] = new Unit(UnitKind.Absolute, PointsPerPixel),
            ["pt"] = new Unit(UnitKind.Absolute, 1.0),
            ["pc"] = new Unit(UnitKind.Absolute, 12.0),
            ["in"] = new Unit(UnitKind.Absolute, PointsPerInch),
            ["cm"] = new Unit(UnitKind.Absolute, PointsPerInch / 2.54),
            ["mm"] = new Unit(UnitKind.Absolute, PointsPerInch / 25.4),
            ["q"] = new Unit(UnitKind.Absolute, PointsPerInch / 101.6),

            // Section 6.1: font-relative units. ex and ch fall back to 0.5em when the metrics are unknown (FR-IMP-355), ic to 1em.
            ["em"] = new Unit(UnitKind.Em, 1.0),
            ["ex"] = new Unit(UnitKind.Em, 0.5),
            ["ch"] = new Unit(UnitKind.Em, 0.5),
            ["ic"] = new Unit(UnitKind.Em, 1.0),
            ["rem"] = new Unit(UnitKind.RootEm, 1.0),
            ["rex"] = new Unit(UnitKind.RootEm, 0.5),
            ["rch"] = new Unit(UnitKind.RootEm, 0.5),
            ["ric"] = new Unit(UnitKind.RootEm, 1.0),

            // Units that need line boxes or glyph outlines, and the container units: valid CSS, not supported.
            ["lh"] = new Unit(UnitKind.Unsupported, 0),
            ["rlh"] = new Unit(UnitKind.Unsupported, 0),
            ["cap"] = new Unit(UnitKind.Unsupported, 0),
            ["rcap"] = new Unit(UnitKind.Unsupported, 0),
            ["cqw"] = new Unit(UnitKind.Unsupported, 0),
            ["cqh"] = new Unit(UnitKind.Unsupported, 0),
            ["cqi"] = new Unit(UnitKind.Unsupported, 0),
            ["cqb"] = new Unit(UnitKind.Unsupported, 0),
            ["cqmin"] = new Unit(UnitKind.Unsupported, 0),
            ["cqmax"] = new Unit(UnitKind.Unsupported, 0),
        };

        // Section 6.1.2: the viewport units and their small, large and dynamic variants; the text of the target is horizontal, so the inline axis is the width.
        foreach (string prefix in new[] { string.Empty, "s", "l", "d" })
        {
            units[prefix + "vw"] = new Unit(UnitKind.ViewportWidth, 1.0);
            units[prefix + "vi"] = new Unit(UnitKind.ViewportWidth, 1.0);
            units[prefix + "vh"] = new Unit(UnitKind.ViewportHeight, 1.0);
            units[prefix + "vb"] = new Unit(UnitKind.ViewportHeight, 1.0);
            units[prefix + "vmin"] = new Unit(UnitKind.ViewportMin, 1.0);
            units[prefix + "vmax"] = new Unit(UnitKind.ViewportMax, 1.0);
        }

        return units.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}
