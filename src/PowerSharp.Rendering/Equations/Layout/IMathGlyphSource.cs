// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Text.Fonts.OpenType.Tables;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>The direction in which a stretchy character grows.</summary>
internal enum MathStretchDirection
{
    /// <summary>The character grows in height: delimiters, radical signs and vertical arrows.</summary>
    Vertical,

    /// <summary>The character grows in width: horizontal arrows, braces, brackets and parentheses over and under a base.</summary>
    Horizontal,
}

/// <summary>
/// A shape that the math layout draws as a filled path in the run's fill (chapter 19 section 6.7, RR-MTH-009): a stretched delimiter, a
/// radical sign, an arrow, or a large operator scaled to the display size.
/// </summary>
/// <param name="Path">The path in points, with the origin at the left end of the baseline and the y axis pointing down (as the boxes of <see cref="MathLayoutBox"/>); to be filled with the non-zero rule.</param>
/// <param name="Width">The advance width in points.</param>
/// <param name="Ascent">The extent of the ink above the baseline in points (negative when the ink lies below it).</param>
/// <param name="Descent">The extent of the ink below the baseline in points (negative when the ink lies above it).</param>
internal sealed record MathShape(GraphicsPath Path, float Width, float Ascent, float Descent)
{
    /// <summary>Gets the height of the ink: <see cref="Ascent"/> plus <see cref="Descent"/>.</summary>
    public float Height => Ascent + Descent;
}

/// <summary>
/// Where the math layout gets the constants and the shapes of stretchy and large characters from: the seam between the layout
/// of chapter 19 section 6.6 and the font that it runs on (T19.12.03). <see cref="DegradedMathGlyphSource"/> answers from the text
/// font and from synthesized paths when no font with a <c>MATH</c> table is available; the source of a <c>MATH</c> font is added by
/// the layout tasks that use its variants and assemblies.
/// </summary>
internal interface IMathGlyphSource
{
    /// <summary>Gets a value indicating whether the source is the degraded layout of section 6.7, which draws its stretchy shapes as paths.</summary>
    bool IsDegraded { get; }

    /// <summary>Gets a math constant at a font size.</summary>
    /// <param name="constant">The constant.</param>
    /// <param name="fontSize">The font size in points.</param>
    /// <returns>The value in points; for the percentage constants the percentage.</returns>
    float GetConstant(MathConstant constant, float fontSize);

    /// <summary>Gets a large operator at a font size.</summary>
    /// <param name="codePoint">The operator character, such as U+2211.</param>
    /// <param name="fontSize">The font size in points.</param>
    /// <param name="isDisplayStyle">Whether the operator is set in display style, where it is as high as <see cref="MathConstant.DisplayOperatorMinHeight"/>.</param>
    /// <returns>The shape, or <see langword="null"/> when the source has no glyph for the character.</returns>
    MathShape? CreateLargeOperator(int codePoint, float fontSize, bool isDisplayStyle);

    /// <summary>Gets a stretchy character stretched to a size.</summary>
    /// <param name="codePoint">The character, such as U+0028 or U+2192.</param>
    /// <param name="size">The height (vertical characters, centered on the math axis) or the width (horizontal characters) to stretch to, in points.</param>
    /// <param name="fontSize">The font size in points.</param>
    /// <returns>The shape, or <see langword="null"/> when the source cannot stretch the character.</returns>
    MathShape? CreateStretchy(int codePoint, float size, float fontSize);

    /// <summary>Gets the radical sign for a radicand.</summary>
    /// <param name="ascent">The distance from the baseline to the top of the sign (the top of the overbar), in points.</param>
    /// <param name="descent">The distance from the baseline to the bottom of the sign, in points.</param>
    /// <param name="fontSize">The font size in points.</param>
    /// <returns>The shape, whose top edge joins the overbar that the layout draws from the right edge of the shape.</returns>
    MathShape CreateRadical(float ascent, float descent, float fontSize);
}
