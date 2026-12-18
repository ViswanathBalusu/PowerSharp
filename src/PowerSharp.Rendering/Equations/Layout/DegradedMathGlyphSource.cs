// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Tables;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>
/// The glyph source of the degraded layout (chapter 19 section 6.7, FR-MTH-181; T19.12.03): the constants of
/// <see cref="DegradedMathConstants"/> from the text font of the run, large operators from that font scaled uniformly to
/// <see cref="MathConstant.DisplayOperatorMinHeight"/> in display style, and stretchy characters and radical signs synthesized as
/// paths by <see cref="SynthesizedMathGlyphs"/>. Every use reports PS1906 through the <see cref="DegradedMathNotice"/> of the render.
/// </summary>
/// <remarks>The source is immutable and thread-safe when its text face is.</remarks>
internal sealed class DegradedMathGlyphSource : IMathGlyphSource
{
    private readonly FontFace? _textFace;
    private readonly DegradedMathNotice? _notice;

    /// <summary>Initializes the source for the text face of a run.</summary>
    /// <param name="textFace">The face of the run's typeface, or <see langword="null"/> when the provider has none; large operators then have no glyph.</param>
    /// <param name="notice">The latch of the render that reports PS1906, or <see langword="null"/> for none.</param>
    public DegradedMathGlyphSource(FontFace? textFace, DegradedMathNotice? notice = null)
    {
        _textFace = textFace;
        _notice = notice;
        Constants = textFace is null ? DegradedMathConstants.Default : new DegradedMathConstants(textFace);
    }

    /// <summary>Gets the constants of the text font.</summary>
    public DegradedMathConstants Constants { get; }

    /// <inheritdoc/>
    public bool IsDegraded => true;

    /// <summary>Creates the source for a selection that chose the degraded layout.</summary>
    /// <param name="selection">The selection of <see cref="MathFontSelector"/>; its <see cref="MathFontSelection.TextFace"/> is the font that the layout measures and draws with.</param>
    /// <param name="notice">The latch of the render that reports PS1906, or <see langword="null"/> for none.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="selection"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="selection"/> is not the degraded layout.</exception>
    public static DegradedMathGlyphSource Create(MathFontSelection selection, DegradedMathNotice? notice = null)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (!selection.IsDegraded)
        {
            throw new ArgumentException("The selection has a math font; the degraded layout is for runs without one.", nameof(selection));
        }

        return new DegradedMathGlyphSource(selection.TextFace, notice);
    }

    /// <inheritdoc/>
    public float GetConstant(MathConstant constant, float fontSize)
    {
        _ = _notice?.Report();
        return Constants.GetConstant(constant, fontSize);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The glyph is the one that the text font has for the character. In display style it is scaled uniformly, from the origin of the
    /// glyph, until its ink is <see cref="MathConstant.DisplayOperatorMinHeight"/> high (1.4 em), up or down; otherwise it is drawn at the
    /// font size. The advance scales with it. The layout centers the operator on the math axis.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontSize"/> is not above 0 or not finite.</exception>
    public MathShape? CreateLargeOperator(int codePoint, float fontSize, bool isDisplayStyle)
    {
        _ = _notice?.Report();
        RequireFontSize(fontSize);
        FontFace? face = _textFace;
        if (face is null || !face.TryGetGlyph(codePoint, out ushort glyph))
        {
            return null;
        }

        GlyphOutline outline = face.GetOutline(glyph);
        if (outline.IsEmpty)
        {
            return null;
        }

        RectangleF ink = outline.Bounds;
        float inkHeight = ink.Height;
        if (!(inkHeight > 0))
        {
            return null;
        }

        float scale = fontSize / face.UnitsPerEm;
        if (isDisplayStyle)
        {
            scale = Constants.GetConstant(MathConstant.DisplayOperatorMinHeight, fontSize) / inkHeight;
        }

        // The bounds are in font units with y up, so Bottom (Y + Height) is the top of the ink and Top (Y) its bottom.
        // The path goes from font units, y up, to points, y down.
        GraphicsPath path = PathTransform.Transform(outline.Path, new Matrix3x2(scale, 0, 0, -scale, 0, 0));
        float advance = face.GetGlyphMetrics(glyph).Advance * scale;
        return new MathShape(path, advance, ink.Bottom * scale, -ink.Top * scale);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative or not finite, or <paramref name="fontSize"/> is not above 0 or not finite.</exception>
    public MathShape? CreateStretchy(int codePoint, float size, float fontSize)
    {
        _ = _notice?.Report();
        float axis = Constants.GetConstant(MathConstant.AxisHeight, fontSize);
        float rule = Constants.GetConstant(MathConstant.RadicalRuleThickness, fontSize);
        return SynthesizedMathGlyphs.Synthesize(codePoint, size, fontSize, rule, axis);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException">A measure is not finite, or <paramref name="fontSize"/> is not above 0.</exception>
    public MathShape CreateRadical(float ascent, float descent, float fontSize)
    {
        _ = _notice?.Report();
        float rule = Constants.GetConstant(MathConstant.RadicalRuleThickness, fontSize);
        return SynthesizedMathGlyphs.SynthesizeRadical(ascent, descent, fontSize, rule);
    }

    private static void RequireFontSize(float fontSize)
    {
        if (!float.IsFinite(fontSize) || fontSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fontSize), fontSize, "The font size must be finite and above 0.");
        }
    }
}
