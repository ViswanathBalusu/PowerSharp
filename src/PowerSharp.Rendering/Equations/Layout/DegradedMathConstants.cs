// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>
/// The math constants of the degraded layout (chapter 19 section 6.7, FR-MTH-181; T19.12.03), which stand in for the <c>MathConstants</c>
/// of a <c>MATH</c> table when no font with one is available: the values of the default TeX font parameters, as fractions of the em,
/// with the rule thickness θ and the x-height x taken from the text font of the run.
/// </summary>
/// <remarks>
/// <para>
/// θ is the underline thickness of the text font (<see cref="FontMetrics.UnderlineThickness"/>), or 0.04 em when the font has none or
/// no font is known; a thickness above 0.1 em, which only a damaged font has, reads as 0.1 em, so that rules stay rules. x is the
/// x-height of the font, or 0.431 em (the x-height of the TeX fonts) without a font. The cap height, which the table does not
/// need, is only the stand-in of <see cref="MathConstant.FlattenedAccentBaseHeight"/>.
/// </para>
/// <para>
/// The rows of section 6.7 give the constants named there; every other constant of <see cref="MathConstant"/> takes the value of the
/// TeX parameter or rule that plays its part (listed on <see cref="GetEmValue(MathConstant)"/>), so that the layout can ask for any
/// constant. The object is immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class DegradedMathConstants
{
    /// <summary>The rule thickness θ in em when the text font gives none: 0.04.</summary>
    public const float DefaultRuleThickness = 0.04f;

    /// <summary>The greatest rule thickness θ in em: 0.1.</summary>
    public const float MaximumRuleThickness = 0.1f;

    /// <summary>The x-height x in em when no font is known: 0.431, the x-height of the TeX fonts.</summary>
    public const float DefaultXHeight = 0.431f;

    /// <summary>The cap height in em when no font gives one: 0.683, the cap height of the TeX fonts.</summary>
    public const float DefaultCapHeight = 0.683f;

    /// <summary>The <c>ScriptPercentScaleDown</c> of the degraded layout: 70.</summary>
    public const float ScriptPercentScaleDown = 70;

    /// <summary>The <c>ScriptScriptPercentScaleDown</c> of the degraded layout: 50.</summary>
    public const float ScriptScriptPercentScaleDown = 50;

    /// <summary>Initializes the constants of a text font.</summary>
    /// <param name="textFace">The face of the run's typeface, or <see langword="null"/> when the provider has none.</param>
    public DegradedMathConstants(FontFace? textFace)
    {
        float theta = DefaultRuleThickness;
        float xHeight = DefaultXHeight;
        float capHeight = DefaultCapHeight;
        if (textFace is not null)
        {
            FontMetrics metrics = textFace.Metrics;
            float unitsPerEm = textFace.UnitsPerEm;
            if (metrics.UnderlineThickness > 0)
            {
                theta = Math.Min(metrics.UnderlineThickness / unitsPerEm, MaximumRuleThickness);
            }

            if (metrics.XHeight > 0)
            {
                xHeight = metrics.XHeight / unitsPerEm;
            }

            if (metrics.CapHeight > 0)
            {
                capHeight = metrics.CapHeight / unitsPerEm;
            }
        }

        RuleThickness = theta;
        XHeight = xHeight;
        CapHeight = capHeight;
    }

    /// <summary>Gets the constants for a run without a known text font: θ = 0.04 em, x = 0.431 em.</summary>
    public static DegradedMathConstants Default { get; } = new(null);

    /// <summary>Gets θ, the thickness of the rules (fraction bar, radical, overbar, underbar), in em.</summary>
    public float RuleThickness { get; }

    /// <summary>Gets x, the x-height of the text font, in em.</summary>
    public float XHeight { get; }

    /// <summary>Gets the cap height of the text font, in em.</summary>
    public float CapHeight { get; }

    /// <summary>Gets a constant as a fraction of the em.</summary>
    /// <param name="constant">The constant.</param>
    /// <returns>
    /// The value in em; for the percentage constants (<see cref="MathFontData.IsPercentage(MathConstant)"/>) the percentage itself.
    /// The constants that section 6.7 does not list: <c>MathLeading</c> 0.1 (the <c>\lineskip</c> of TeX, 1 pt at 10 pt);
    /// <c>FlattenedAccentBaseHeight</c> the cap height; <c>SuperscriptBottomMaxWithSubscript</c> 0.8 x (rule 18e of TeX);
    /// <c>StackTopDisplayStyleShiftUp</c> and <c>StackBottomDisplayStyleShiftDown</c> 0.677 and 0.686 (<c>num1</c> and <c>denom1</c>);
    /// <c>StackGapMin</c> and <c>StackDisplayStyleGapMin</c> 3 θ and 7 θ (rule 15e); the stretch-stack constants those of the limits
    /// (0.2, 0.6, 0.111 and 0.167); <c>SkewedFractionHorizontalGap</c> 0 and <c>SkewedFractionVerticalGap</c> θ; <c>OverbarVerticalGap</c>
    /// and <c>UnderbarVerticalGap</c> 3 θ with <c>OverbarExtraAscender</c>, <c>UnderbarExtraDescender</c> and <c>RadicalExtraAscender</c> θ
    /// (rules 9 and 11 of TeX); <c>RadicalKernBeforeDegree</c> 5 mu (5/18), <c>RadicalKernAfterDegree</c> -10 mu (-10/18) and
    /// <c>RadicalDegreeBottomRaisePercent</c> 60 (the <c>\root</c> of plain TeX).
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="constant"/> is not a defined value.</exception>
    public float GetEmValue(MathConstant constant)
    {
        float theta = RuleThickness;
        float x = XHeight;
        return constant switch
        {
            MathConstant.ScriptPercentScaleDown => ScriptPercentScaleDown,
            MathConstant.ScriptScriptPercentScaleDown => ScriptScriptPercentScaleDown,
            MathConstant.DelimitedSubFormulaMinHeight => 1.01f,
            MathConstant.DisplayOperatorMinHeight => 1.4f,
            MathConstant.MathLeading => 0.1f,
            MathConstant.AxisHeight => 0.25f,
            MathConstant.AccentBaseHeight => x,
            MathConstant.FlattenedAccentBaseHeight => CapHeight,
            MathConstant.SubscriptShiftDown => 0.15f,
            MathConstant.SubscriptTopMax => 0.8f * x,
            MathConstant.SubscriptBaselineDropMin => 0.05f,
            MathConstant.SuperscriptShiftUp => 0.413f,
            MathConstant.SuperscriptShiftUpCramped => 0.289f,
            MathConstant.SuperscriptBottomMin => x / 4,
            MathConstant.SuperscriptBaselineDropMax => 0.386f,
            MathConstant.SubSuperscriptGapMin => 4 * theta,
            MathConstant.SuperscriptBottomMaxWithSubscript => 0.8f * x,
            MathConstant.SpaceAfterScript => 0.056f,
            MathConstant.UpperLimitGapMin => 0.111f,
            MathConstant.UpperLimitBaselineRiseMin => 0.2f,
            MathConstant.LowerLimitGapMin => 0.167f,
            MathConstant.LowerLimitBaselineDropMin => 0.6f,
            MathConstant.StackTopShiftUp => 0.444f,
            MathConstant.StackTopDisplayStyleShiftUp => 0.677f,
            MathConstant.StackBottomShiftDown => 0.345f,
            MathConstant.StackBottomDisplayStyleShiftDown => 0.686f,
            MathConstant.StackGapMin => 3 * theta,
            MathConstant.StackDisplayStyleGapMin => 7 * theta,
            MathConstant.StretchStackTopShiftUp => 0.2f,
            MathConstant.StretchStackBottomShiftDown => 0.6f,
            MathConstant.StretchStackGapAboveMin => 0.111f,
            MathConstant.StretchStackGapBelowMin => 0.167f,
            MathConstant.FractionNumeratorShiftUp => 0.394f,
            MathConstant.FractionNumeratorDisplayStyleShiftUp => 0.677f,
            MathConstant.FractionDenominatorShiftDown => 0.345f,
            MathConstant.FractionDenominatorDisplayStyleShiftDown => 0.686f,
            MathConstant.FractionNumeratorGapMin => theta,
            MathConstant.FractionNumDisplayStyleGapMin => 3 * theta,
            MathConstant.FractionRuleThickness => theta,
            MathConstant.FractionDenominatorGapMin => theta,
            MathConstant.FractionDenomDisplayStyleGapMin => 3 * theta,
            MathConstant.SkewedFractionHorizontalGap => 0,
            MathConstant.SkewedFractionVerticalGap => theta,
            MathConstant.OverbarVerticalGap => 3 * theta,
            MathConstant.OverbarRuleThickness => theta,
            MathConstant.OverbarExtraAscender => theta,
            MathConstant.UnderbarVerticalGap => 3 * theta,
            MathConstant.UnderbarRuleThickness => theta,
            MathConstant.UnderbarExtraDescender => theta,
            MathConstant.RadicalVerticalGap => 1.25f * theta,
            MathConstant.RadicalDisplayStyleVerticalGap => theta + (x / 4),
            MathConstant.RadicalRuleThickness => theta,
            MathConstant.RadicalExtraAscender => theta,
            MathConstant.RadicalKernBeforeDegree => 5f / 18,
            MathConstant.RadicalKernAfterDegree => -10f / 18,
            MathConstant.RadicalDegreeBottomRaisePercent => 60,
            _ => throw new ArgumentOutOfRangeException(nameof(constant), constant, "The math constant is not defined."),
        };
    }

    /// <summary>Gets a constant at a font size.</summary>
    /// <param name="constant">The constant.</param>
    /// <param name="fontSize">The font size in points, 0 or more and finite.</param>
    /// <returns>The value in points; for the percentage constants the percentage, unscaled (as <see cref="MathFontData.GetConstant(MathConstant, float)"/> does).</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontSize"/> is negative, infinite or not a number, or <paramref name="constant"/> is not a defined value.</exception>
    public float GetConstant(MathConstant constant, float fontSize)
    {
        if (!float.IsFinite(fontSize) || fontSize < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fontSize), fontSize, "The font size must be finite and not negative.");
        }

        float value = GetEmValue(constant);
        return MathFontData.IsPercentage(constant) ? value : value * fontSize;
    }
}
