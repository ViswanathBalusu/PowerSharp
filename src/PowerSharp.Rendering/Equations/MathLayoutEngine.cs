// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Equations;

/// <summary>
/// The math layout engine of chapter 19 §6.6 (FR-MTH-180..182). At this stage it holds the foundations every structure lays out from:
/// the styles of zones and arguments and the sizes of text at a style (FR-MTH-182, T19.12.04). The layout of runs and structures
/// (T19.13 onward) fills it; the public <c>Layout</c> entry point of chapter 19 §3 comes with them.
/// </summary>
internal sealed class MathLayoutEngine
{
    /// <summary>Gets the style a zone starts in (FR-MTH-182): display style for display math, text style for inline math.</summary>
    /// <param name="isDisplay"><see langword="true"/> for the zones of a math paragraph.</param>
    /// <returns>The starting style.</returns>
    public static MathStyleLevel GetZoneStyle(bool isDisplay)
    {
        return MathStyleLevel.ForZone(isDisplay);
    }

    /// <summary>Gets the style an argument is laid out in: the style table of chapter 19 §6.6.1 for its place, then its own <c>m:argSz</c>.</summary>
    /// <param name="structureStyle">The style of the structure that holds the argument.</param>
    /// <param name="role">The place of the argument in the structure.</param>
    /// <param name="argument">The argument, whose <see cref="MathArgument.EffectiveArgumentSize"/> changes the script level by minus its value.</param>
    /// <returns>The style of the content of the argument.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="argument"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="role"/> is not a defined value.</exception>
    public static MathStyleLevel GetArgumentStyle(MathStyleLevel structureStyle, MathStyleRole role, MathArgument argument)
    {
        ArgumentNullException.ThrowIfNull(argument);
        return structureStyle.GetChild(role).WithArgumentSize(argument.EffectiveArgumentSize);
    }

    /// <summary>Gets the font size of text at a style: the size at level 0 scaled by the percentages of the math font.</summary>
    /// <param name="baseFontSize">The font size at script level 0, in points.</param>
    /// <param name="style">The style.</param>
    /// <param name="mathFont">The data of the math font, or <see langword="null"/> in the degraded layout, which scales by 70 and 50 percent.</param>
    /// <returns>The size in points.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="baseFontSize"/> is negative, infinite or not a number.</exception>
    public static float GetFontSize(float baseFontSize, MathStyleLevel style, MathFontData? mathFont)
    {
        if (mathFont is null || !mathFont.HasConstants)
        {
            return style.GetFontSize(baseFontSize, MathStyleLevel.DefaultScriptPercentScaleDown, MathStyleLevel.DefaultScriptScriptPercentScaleDown);
        }

        return style.GetFontSize(
            baseFontSize,
            mathFont.GetConstant(MathConstant.ScriptPercentScaleDown, baseFontSize),
            mathFont.GetConstant(MathConstant.ScriptScriptPercentScaleDown, baseFontSize));
    }
}
