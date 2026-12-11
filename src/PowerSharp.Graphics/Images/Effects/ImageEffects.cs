// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

#pragma warning disable PSR003 // The blur radius is a float point length of the display list (spec 03 section 4.6, IR-DLS-008), not a Length value.
namespace PowerSharp.Graphics.Images.Effects;

/// <summary>
/// <c>alphaBiLevel</c> (ECMA-376-1:2016 section 20.1.8.1): the alpha becomes 1 where it is at least the threshold and 0 elsewhere
/// (spec 10 section 6.14, FR-FMT-151).
/// </summary>
public sealed record AlphaBiLevelEffect : ImageEffect
{
    /// <summary>Creates the effect and validates the threshold.</summary>
    /// <param name="threshold">The alpha threshold as a fraction in [0, 1] (<c>thresh</c> of DrawingML, 100,000 = 1).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="threshold"/> is not a number in [0, 1].</exception>
    public AlphaBiLevelEffect(float threshold)
    {
        EffectChecks.RequireUnit(threshold, nameof(threshold));
        Threshold = threshold;
    }

    /// <summary>Gets the alpha threshold as a fraction in [0, 1].</summary>
    public float Threshold { get; }

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>AlphaBiLevelEffect threshold 0.5</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"AlphaBiLevelEffect threshold {Threshold}");
    }
}

/// <summary><c>alphaCeiling</c> (ECMA-376-1:2016 section 20.1.8.2): every alpha above 0 becomes 1 (spec 10 section 6.14, FR-FMT-152).</summary>
public sealed record AlphaCeilingEffect : ImageEffect
{
    /// <summary>Formats the effect.</summary>
    /// <returns><c>AlphaCeilingEffect</c>.</returns>
    public override string ToString()
    {
        return nameof(AlphaCeilingEffect);
    }
}

/// <summary><c>alphaFloor</c> (ECMA-376-1:2016 section 20.1.8.3): every alpha below 1 becomes 0 (spec 10 section 6.14, FR-FMT-153).</summary>
public sealed record AlphaFloorEffect : ImageEffect
{
    /// <summary>Formats the effect.</summary>
    /// <returns><c>AlphaFloorEffect</c>.</returns>
    public override string ToString()
    {
        return nameof(AlphaFloorEffect);
    }
}

/// <summary>
/// <c>alphaInv</c> (ECMA-376-1:2016 section 20.1.8.4): the alpha becomes 1 minus the alpha and, when the effect carries a color, the red,
/// green and blue components become those of the color (spec 10 section 6.14, FR-FMT-154).
/// </summary>
public sealed record AlphaInverseEffect : ImageEffect
{
    /// <summary>Creates the effect and validates the color.</summary>
    /// <param name="color">The replacement color, or <see langword="null"/> to keep the color of the pixels. Its components are finite and its alpha is in [0, 1]; the alpha is not used.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="color"/> has a component that is NaN or infinite or an alpha outside [0, 1].</exception>
    public AlphaInverseEffect(ColorF? color = null)
    {
        if (color is { } value)
        {
            EffectChecks.RequireColor(value, nameof(color));
        }

        Color = color;
    }

    /// <summary>Gets the replacement color, or <see langword="null"/> when the pixels keep their color.</summary>
    public ColorF? Color { get; }

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>AlphaInverseEffect color (1, 0, 0, 1)</c>.</returns>
    public override string ToString()
    {
        return Color is { } color
            ? string.Create(CultureInfo.InvariantCulture, $"AlphaInverseEffect color ({color.R}, {color.G}, {color.B}, {color.A})")
            : nameof(AlphaInverseEffect);
    }
}

/// <summary>
/// <c>alphaMod</c> (ECMA-376-1:2016 section 20.1.8.5): the alpha is multiplied by the alpha that the nested chain produces from the same input
/// (spec 10 section 6.14, FR-FMT-155).
/// </summary>
/// <remarks>
/// The nested chain is the image-effect part of the effect container of the DrawingML element; other effects of that container are approximated
/// by the importer before they get here. The nesting is limited to <see cref="MaxNestingDepth"/> levels, which keeps comparison and formatting
/// of the chain from recursing without bound.
/// </remarks>
public sealed record AlphaModulateEffect : ImageEffect
{
    /// <summary>The largest number of <see cref="AlphaModulateEffect"/> records that contain one another (16).</summary>
    public const int MaxNestingDepth = 16;

    /// <summary>Creates the effect and validates the nested chain.</summary>
    /// <param name="content">The nested chain, in document order; it may be empty.</param>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Nesting <paramref name="content"/> would exceed <see cref="MaxNestingDepth"/> levels.</exception>
    public AlphaModulateEffect(ImageEffectChain content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.NestingDepth >= MaxNestingDepth)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The nested chain already holds {content.NestingDepth} levels of alphaMod; at most {MaxNestingDepth} are allowed."),
                nameof(content));
        }

        Content = content;
    }

    /// <summary>Gets the nested chain whose resulting alpha multiplies the alpha of the image.</summary>
    public ImageEffectChain Content { get; }

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>AlphaModulateEffect content ImageEffectChain [AlphaModulateFixedEffect amount 0.5]</c>.</returns>
    public override string ToString()
    {
        return "AlphaModulateEffect content " + Content;
    }
}

/// <summary>
/// <c>alphaModFix</c> (ECMA-376-1:2016 section 20.1.8.6): the alpha is multiplied by the amount and limited to 1 (spec 10 section 6.14, FR-FMT-156).
/// </summary>
public sealed record AlphaModulateFixedEffect : ImageEffect
{
    /// <summary>Creates the effect and validates the amount.</summary>
    /// <param name="amount">The factor for the alpha as a fraction, finite and not negative (<c>amt</c> of DrawingML, 100,000 = 1, which leaves the alpha unchanged). It may exceed 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amount"/> is negative, NaN or infinite.</exception>
    public AlphaModulateFixedEffect(float amount = 1f)
    {
        EffectChecks.RequireNonNegative(amount, nameof(amount));
        Amount = amount;
    }

    /// <summary>Gets the factor for the alpha as a fraction.</summary>
    public float Amount { get; }

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>AlphaModulateFixedEffect amount 0.5</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"AlphaModulateFixedEffect amount {Amount}");
    }
}

/// <summary><c>alphaRepl</c> (ECMA-376-1:2016 section 20.1.8.8): the alpha of every pixel becomes the given alpha (spec 10 section 6.14, FR-FMT-157).</summary>
public sealed record AlphaReplaceEffect : ImageEffect
{
    /// <summary>Creates the effect and validates the alpha.</summary>
    /// <param name="alpha">The new alpha as a fraction in [0, 1] (<c>a</c> of DrawingML).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="alpha"/> is not a number in [0, 1].</exception>
    public AlphaReplaceEffect(float alpha)
    {
        EffectChecks.RequireUnit(alpha, nameof(alpha));
        Alpha = alpha;
    }

    /// <summary>Gets the new alpha as a fraction in [0, 1].</summary>
    public float Alpha { get; }

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>AlphaReplaceEffect alpha 0.25</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"AlphaReplaceEffect alpha {Alpha}");
    }
}

/// <summary>
/// <c>biLevel</c> (ECMA-376-1:2016 section 20.1.8.11): the color becomes white where the luma is at least the threshold and black elsewhere, keeping
/// the alpha (spec 10 section 6.14, FR-FMT-158).
/// </summary>
public sealed record BiLevelEffect : ImageEffect
{
    /// <summary>Creates the effect and validates the threshold.</summary>
    /// <param name="threshold">The luma threshold as a fraction in [0, 1] (<c>thresh</c> of DrawingML, 100,000 = 1).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="threshold"/> is not a number in [0, 1].</exception>
    public BiLevelEffect(float threshold)
    {
        EffectChecks.RequireUnit(threshold, nameof(threshold));
        Threshold = threshold;
    }

    /// <summary>Gets the luma threshold as a fraction in [0, 1].</summary>
    public float Threshold { get; }

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>BiLevelEffect threshold 0.5</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"BiLevelEffect threshold {Threshold}");
    }
}

/// <summary>
/// <c>blur</c> inside <c>a:blip</c> (ECMA-376-1:2016 section 20.1.8.15): a Gaussian blur with sigma = radius / 2 at the displayed size of the image
/// (spec 10 section 6.14, FR-FMT-159).
/// </summary>
public sealed record BlurImageEffect : ImageEffect
{
    /// <summary>Creates the effect and validates the radius.</summary>
    /// <param name="radius">The blur radius in points at the displayed size of the image (<c>rad</c> of DrawingML); finite and not negative.</param>
    /// <param name="grow"><see langword="true"/> (the DrawingML default) when the canvas grows by the radius; <see langword="false"/> when samples beyond the edge clamp to it.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="radius"/> is negative, NaN or infinite.</exception>
    public BlurImageEffect(float radius, bool grow = true)
    {
        EffectChecks.RequireNonNegative(radius, nameof(radius));
        Radius = radius;
        Grow = grow;
    }

    /// <summary>Gets the blur radius in points at the displayed size of the image.</summary>
    public float Radius { get; }

    /// <summary>Gets a value that tells whether the canvas of the image grows by the radius.</summary>
    public bool Grow { get; }

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>BlurImageEffect radius 4, grow True</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"BlurImageEffect radius {Radius}, grow {Grow}");
    }
}

/// <summary>
/// <c>clrChange</c> (ECMA-376-1:2016 section 20.1.8.16): pixels of one color become another color (spec 10 section 6.14, FR-FMT-160). The tolerance
/// of the match is a setting of the materializer, not part of the descriptor.
/// </summary>
public sealed record ColorChangeEffect : ImageEffect
{
    /// <summary>Creates the effect and validates both colors.</summary>
    /// <param name="from">The color to replace; its components are finite and its alpha is in [0, 1].</param>
    /// <param name="to">The replacement color; its components are finite and its alpha is in [0, 1].</param>
    /// <param name="useAlpha"><see langword="true"/> (the DrawingML default <c>useA</c>) when matching pixels take the alpha of <paramref name="to"/>; <see langword="false"/> when they keep their alpha.</param>
    /// <exception cref="ArgumentOutOfRangeException">A color has a component that is NaN or infinite or an alpha outside [0, 1].</exception>
    public ColorChangeEffect(ColorF from, ColorF to, bool useAlpha = true)
    {
        EffectChecks.RequireColor(from, nameof(from));
        EffectChecks.RequireColor(to, nameof(to));
        From = from;
        To = to;
        UseAlpha = useAlpha;
    }

    /// <summary>Gets the color that is replaced.</summary>
    public ColorF From { get; }

    /// <summary>Gets the replacement color.</summary>
    public ColorF To { get; }

    /// <summary>Gets a value that tells whether matching pixels take the alpha of <see cref="To"/>.</summary>
    public bool UseAlpha { get; }

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>ColorChangeEffect from (1, 1, 1, 1), to (1, 1, 1, 0), useAlpha True</c>.</returns>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"ColorChangeEffect from ({From.R}, {From.G}, {From.B}, {From.A}), to ({To.R}, {To.G}, {To.B}, {To.A}), useAlpha {UseAlpha}");
    }
}

/// <summary>
/// <c>clrRepl</c> (ECMA-376-1:2016 section 20.1.8.17): the red, green and blue components of every pixel become those of the color and the alpha is
/// multiplied by the alpha of the color (spec 10 section 6.14, FR-FMT-161).
/// </summary>
public sealed record ColorReplaceEffect : ImageEffect
{
    /// <summary>Creates the effect and validates the color.</summary>
    /// <param name="color">The replacement color; its components are finite and its alpha is in [0, 1].</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="color"/> has a component that is NaN or infinite or an alpha outside [0, 1].</exception>
    public ColorReplaceEffect(ColorF color)
    {
        EffectChecks.RequireColor(color, nameof(color));
        Color = color;
    }

    /// <summary>Gets the replacement color.</summary>
    public ColorF Color { get; }

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>ColorReplaceEffect color (0, 0, 1, 1)</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"ColorReplaceEffect color ({Color.R}, {Color.G}, {Color.B}, {Color.A})");
    }
}

/// <summary>
/// <c>duotone</c> (ECMA-376-1:2016 section 20.1.8.23): the color of every pixel becomes the linear interpolation from the first to the second
/// color by the luma of the pixel, keeping the alpha (spec 10 section 6.14, FR-FMT-162).
/// </summary>
public sealed record DuotoneEffect : ImageEffect
{
    /// <summary>Creates the effect and validates both colors.</summary>
    /// <param name="color1">The color for luma 0; its components are finite and its alpha is in [0, 1] (the alpha is not used).</param>
    /// <param name="color2">The color for luma 1; its components are finite and its alpha is in [0, 1] (the alpha is not used).</param>
    /// <exception cref="ArgumentOutOfRangeException">A color has a component that is NaN or infinite or an alpha outside [0, 1].</exception>
    public DuotoneEffect(ColorF color1, ColorF color2)
    {
        EffectChecks.RequireColor(color1, nameof(color1));
        EffectChecks.RequireColor(color2, nameof(color2));
        Color1 = color1;
        Color2 = color2;
    }

    /// <summary>Gets the color for luma 0.</summary>
    public ColorF Color1 { get; }

    /// <summary>Gets the color for luma 1.</summary>
    public ColorF Color2 { get; }

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>DuotoneEffect (0, 0, 0.5, 1) to (1, 1, 0.5, 1)</c>.</returns>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"DuotoneEffect ({Color1.R}, {Color1.G}, {Color1.B}, {Color1.A}) to ({Color2.R}, {Color2.G}, {Color2.B}, {Color2.A})");
    }
}

/// <summary>
/// <c>fillOverlay</c> inside <c>a:blip</c> (ECMA-376-1:2016 section 20.1.8.29): a paint, laid out over the image box, is blended onto the image within
/// the alpha of the image (spec 10 section 6.14, FR-FMT-163).
/// </summary>
/// <remarks>The paint is a resource of the display list; the effect holds its ID, which is a position in the paint table and is checked only for not being negative.</remarks>
public sealed record FillOverlayImageEffect : ImageEffect
{
    /// <summary>Creates the effect and validates its values.</summary>
    /// <param name="paint">The paint that is blended onto the image; its index is not negative.</param>
    /// <param name="blend">The blend mode of the paint against the image.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="paint"/> has a negative index, or <paramref name="blend"/> is not defined.</exception>
    public FillOverlayImageEffect(PaintId paint, BlendMode blend = BlendMode.Normal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(paint.Index, nameof(paint));
        EffectChecks.RequireDefined(blend, nameof(blend));
        Paint = paint;
        Blend = blend;
    }

    /// <summary>Gets the paint that is blended onto the image.</summary>
    public PaintId Paint { get; }

    /// <summary>Gets the blend mode of the paint against the image.</summary>
    public BlendMode Blend { get; }

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>FillOverlayImageEffect paint 3, Multiply</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"FillOverlayImageEffect paint {Paint.Index}, {Blend}");
    }
}

/// <summary><c>grayscl</c> (ECMA-376-1:2016 section 20.1.8.34): red, green and blue become the luma of the pixel (spec 10 section 6.14, FR-FMT-164).</summary>
public sealed record GrayscaleEffect : ImageEffect
{
    /// <summary>Formats the effect.</summary>
    /// <returns><c>GrayscaleEffect</c>.</returns>
    public override string ToString()
    {
        return nameof(GrayscaleEffect);
    }
}

/// <summary>
/// <c>hsl</c> (ECMA-376-1:2016 section 20.1.8.39): rotates the hue and moves the saturation and the luminance (spec 10 section 6.14, FR-FMT-165).
/// </summary>
public sealed record HslEffect : ImageEffect
{
    /// <summary>Creates the effect and validates every value.</summary>
    /// <param name="hue">The rotation of the hue, at least 0 and less than a full turn (<c>hue</c> of DrawingML, <c>ST_PositiveFixedAngle</c>).</param>
    /// <param name="saturation">The change of the saturation as a fraction in [-1, 1] (<c>sat</c> of DrawingML).</param>
    /// <param name="luminance">The change of the luminance as a fraction in [-1, 1] (<c>lum</c> of DrawingML).</param>
    /// <exception cref="ArgumentOutOfRangeException">An argument is outside the range given for it.</exception>
    public HslEffect(Angle hue = default, float saturation = 0f, float luminance = 0f)
    {
        RequireHue(hue, nameof(hue));
        RequireSignedUnit(saturation, nameof(saturation));
        RequireSignedUnit(luminance, nameof(luminance));
        Hue = hue;
        Saturation = saturation;
        Luminance = luminance;
    }

    /// <summary>Gets the rotation of the hue, at least 0 and less than a full turn.</summary>
    public Angle Hue { get; }

    /// <summary>Gets the change of the saturation as a fraction in [-1, 1].</summary>
    public float Saturation { get; }

    /// <summary>Gets the change of the luminance as a fraction in [-1, 1].</summary>
    public float Luminance { get; }

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>HslEffect hue 30, saturation 0.2, luminance -0.1</c>, the hue in degrees.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"HslEffect hue {Hue.Degrees}, saturation {Saturation}, luminance {Luminance}");
    }
}

/// <summary>
/// <c>lum</c> (ECMA-376-1:2016 section 20.1.8.42): brightness and contrast per channel (spec 10 section 6.14, FR-FMT-166).
/// </summary>
public sealed record LuminanceEffect : ImageEffect
{
    /// <summary>Creates the effect and validates both values.</summary>
    /// <param name="brightness">The change of the brightness as a fraction in [-1, 1] (<c>bright</c> of DrawingML).</param>
    /// <param name="contrast">The change of the contrast as a fraction in [-1, 1] (<c>contrast</c> of DrawingML).</param>
    /// <exception cref="ArgumentOutOfRangeException">An argument is not a number in [-1, 1].</exception>
    public LuminanceEffect(float brightness = 0f, float contrast = 0f)
    {
        RequireSignedUnit(brightness, nameof(brightness));
        RequireSignedUnit(contrast, nameof(contrast));
        Brightness = brightness;
        Contrast = contrast;
    }

    /// <summary>Gets the change of the brightness as a fraction in [-1, 1].</summary>
    public float Brightness { get; }

    /// <summary>Gets the change of the contrast as a fraction in [-1, 1].</summary>
    public float Contrast { get; }

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>LuminanceEffect brightness 0.2, contrast -0.3</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"LuminanceEffect brightness {Brightness}, contrast {Contrast}");
    }
}

/// <summary>
/// <c>tint</c> (ECMA-376-1:2016 section 20.1.8.60): shifts the colors toward a hue by an amount, away from it for a negative amount (spec 10 section 6.14, FR-FMT-167).
/// </summary>
public sealed record TintEffect : ImageEffect
{
    /// <summary>Creates the effect and validates both values.</summary>
    /// <param name="hue">The hue to shift toward, at least 0 and less than a full turn (<c>hue</c> of DrawingML, <c>ST_PositiveFixedAngle</c>).</param>
    /// <param name="amount">The amount of the shift as a fraction in [-1, 1] (<c>amt</c> of DrawingML); a negative amount shifts toward the opposite hue.</param>
    /// <exception cref="ArgumentOutOfRangeException">An argument is outside the range given for it.</exception>
    public TintEffect(Angle hue = default, float amount = 0f)
    {
        RequireHue(hue, nameof(hue));
        RequireSignedUnit(amount, nameof(amount));
        Hue = hue;
        Amount = amount;
    }

    /// <summary>Gets the hue to shift toward, at least 0 and less than a full turn.</summary>
    public Angle Hue { get; }

    /// <summary>Gets the amount of the shift as a fraction in [-1, 1].</summary>
    public float Amount { get; }

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>TintEffect hue 210, amount 0.4</c>, the hue in degrees.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"TintEffect hue {Hue.Degrees}, amount {Amount}");
    }
}
