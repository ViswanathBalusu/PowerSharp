// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formatting;

// The ten image effects of a:blip that work on color, brightness or the picture as a whole (FR-FMT-150, SR-FMT-080, SR-FMT-085 to
// SR-FMT-088; the pixel math is FR-FMT-158 to FR-FMT-167). Each record keeps the attributes as declared, and the defaults are the schema
// defaults of ECMA-376 Part 1 section 20.1.8: zero for the attributes of blur, hsl, lum and tint, grow true and useA true.

/// <summary>
/// The <c>a:biLevel</c> image effect: sets the color of every pixel to white where its luminance is at or above
/// <see cref="Threshold"/> and to black elsewhere, keeping the alpha (FR-FMT-158).
/// </summary>
/// <param name="Threshold">The luminance threshold (<c>thresh</c>, <c>ST_PositiveFixedPercentage</c>); the attribute is required, so there is no default.</param>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record BiLevelEffect(Ratio Threshold) : ImageEffect;

/// <summary>
/// The <c>a:blur</c> image effect inside <c>a:blip</c> (FR-FMT-159, SR-FMT-085): a Gaussian blur of <see cref="Radius"/> that, when
/// <see cref="Grow"/> is set, enlarges the canvas by the radius. The shape effect of the same name is <c>Blur</c>.
/// </summary>
/// <param name="Radius">The blur radius (<c>rad</c>, <c>ST_PositiveCoordinate</c>); zero when the attribute is absent.</param>
/// <param name="Grow">Whether the canvas grows by the radius (<c>grow</c>); <see langword="true"/> when the attribute is absent.</param>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record BlurImageEffect(Length Radius = default, bool Grow = true) : ImageEffect;

/// <summary>
/// The <c>a:clrChange</c> image effect: replaces the pixels of color <see cref="From"/> by <see cref="To"/> (FR-FMT-160, SR-FMT-086).
/// </summary>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record ColorChangeEffect : ImageEffect
{
    private readonly ColorSpec _from;
    private readonly ColorSpec _to;

    /// <summary>Initializes a color-change effect.</summary>
    /// <param name="from">The color to replace (<c>a:clrFrom</c>).</param>
    /// <param name="to">The replacement color (<c>a:clrTo</c>).</param>
    /// <param name="useAlpha">Whether the alpha of <paramref name="to"/> is used (<c>useA</c>); <see langword="true"/> when the attribute is absent.</param>
    /// <exception cref="ArgumentNullException"><paramref name="from"/> or <paramref name="to"/> is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public ColorChangeEffect(ColorSpec from, ColorSpec to, bool useAlpha = true)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        _from = from;
        _to = to;
        UseAlpha = useAlpha;
    }

    /// <summary>Gets the color to replace (<c>a:clrFrom</c>).</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public ColorSpec From
    {
        get => _from;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _from = value;
        }
    }

    /// <summary>Gets the replacement color (<c>a:clrTo</c>).</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public ColorSpec To
    {
        get => _to;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _to = value;
        }
    }

    /// <summary>Gets whether the alpha of <see cref="To"/> replaces the alpha of a matching pixel (<c>useA</c>); <see langword="true"/> when the attribute is absent.</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public bool UseAlpha { get; init; }

    /// <summary>Deconstructs the effect into its members.</summary>
    /// <param name="from">The color to replace.</param>
    /// <param name="to">The replacement color.</param>
    /// <param name="useAlpha">Whether the alpha of the replacement color is used.</param>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out ColorSpec from, out ColorSpec to, out bool useAlpha)
    {
        from = _from;
        to = _to;
        useAlpha = UseAlpha;
    }
}

/// <summary>
/// The <c>a:clrRepl</c> image effect: replaces the color of every pixel by <see cref="Color"/> and multiplies the alpha by the alpha of
/// that color (FR-FMT-161, SR-FMT-086).
/// </summary>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record ColorReplaceEffect : ImageEffect
{
    private readonly ColorSpec _color;

    /// <summary>Initializes a color-replace effect.</summary>
    /// <param name="color">The replacement color.</param>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public ColorReplaceEffect(ColorSpec color)
    {
        ArgumentNullException.ThrowIfNull(color);
        _color = color;
    }

    /// <summary>Gets the replacement color.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public ColorSpec Color
    {
        get => _color;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _color = value;
        }
    }

    /// <summary>Deconstructs the effect into its color.</summary>
    /// <param name="color">The replacement color.</param>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out ColorSpec color)
    {
        color = _color;
    }
}

/// <summary>
/// The <c>a:duotone</c> image effect: sets the color of every pixel to the interpolation from <see cref="Color1"/> to
/// <see cref="Color2"/> by its luminance, keeping the alpha (FR-FMT-162, SR-FMT-086).
/// </summary>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record DuotoneEffect : ImageEffect
{
    private readonly ColorSpec _color1;
    private readonly ColorSpec _color2;

    /// <summary>Initializes a duotone effect.</summary>
    /// <param name="color1">The color of the darkest pixels (the first color child).</param>
    /// <param name="color2">The color of the lightest pixels (the second color child).</param>
    /// <exception cref="ArgumentNullException"><paramref name="color1"/> or <paramref name="color2"/> is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public DuotoneEffect(ColorSpec color1, ColorSpec color2)
    {
        ArgumentNullException.ThrowIfNull(color1);
        ArgumentNullException.ThrowIfNull(color2);
        _color1 = color1;
        _color2 = color2;
    }

    /// <summary>Gets the first color child, the color of the darkest pixels.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public ColorSpec Color1
    {
        get => _color1;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _color1 = value;
        }
    }

    /// <summary>Gets the second color child, the color of the lightest pixels.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public ColorSpec Color2
    {
        get => _color2;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _color2 = value;
        }
    }

    /// <summary>Deconstructs the effect into its two colors.</summary>
    /// <param name="color1">The first color.</param>
    /// <param name="color2">The second color.</param>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out ColorSpec color1, out ColorSpec color2)
    {
        color1 = _color1;
        color2 = _color2;
    }
}

/// <summary>
/// The <c>a:fillOverlay</c> image effect inside <c>a:blip</c> (FR-FMT-163, SR-FMT-087): blends a fill, laid out over the image box, onto
/// the image with a blend mode. The shape effect of the same name is <c>FillOverlay</c>.
/// </summary>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record FillOverlayImageEffect : ImageEffect
{
    private readonly Fill _fill;

    /// <summary>Initializes a fill-overlay image effect.</summary>
    /// <param name="fill">The overlay fill.</param>
    /// <param name="blend">The blend mode (<c>blend</c>, required).</param>
    /// <exception cref="ArgumentNullException"><paramref name="fill"/> is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public FillOverlayImageEffect(Fill fill, BlendMode blend)
    {
        ArgumentNullException.ThrowIfNull(fill);
        _fill = fill;
        Blend = blend;
    }

    /// <summary>Gets the overlay fill.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public Fill Fill
    {
        get => _fill;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _fill = value;
        }
    }

    /// <summary>Gets the blend mode of the overlay.</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public BlendMode Blend { get; init; }

    /// <summary>Deconstructs the effect into its fill and blend mode.</summary>
    /// <param name="fill">The overlay fill.</param>
    /// <param name="blend">The blend mode.</param>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out Fill fill, out BlendMode blend)
    {
        fill = _fill;
        blend = Blend;
    }
}

/// <summary>The <c>a:grayscl</c> image effect: sets red, green and blue of every pixel to its luminance (FR-FMT-164, SR-FMT-081). It has no attributes.</summary>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record GrayscaleEffect : ImageEffect;

/// <summary>
/// The <c>a:hsl</c> image effect: rotates the hue and moves the saturation and luminance of every pixel (FR-FMT-165, SR-FMT-088).
/// </summary>
/// <param name="Hue">The hue rotation (<c>hue</c>, <c>ST_PositiveFixedAngle</c>); zero when the attribute is absent.</param>
/// <param name="Saturation">The saturation shift (<c>sat</c>, <c>ST_FixedPercentage</c>); zero when the attribute is absent.</param>
/// <param name="Luminance">The luminance shift (<c>lum</c>, <c>ST_FixedPercentage</c>); zero when the attribute is absent.</param>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record HslEffect(Angle Hue = default, Ratio Saturation = default, Ratio Luminance = default) : ImageEffect;

/// <summary>The <c>a:lum</c> image effect: changes the brightness and the contrast of every pixel (FR-FMT-166, SR-FMT-088).</summary>
/// <param name="Brightness">The brightness change (<c>bright</c>, <c>ST_FixedPercentage</c>); zero when the attribute is absent.</param>
/// <param name="Contrast">The contrast change (<c>contrast</c>, <c>ST_FixedPercentage</c>); zero when the attribute is absent.</param>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record LuminanceEffect(Ratio Brightness = default, Ratio Contrast = default) : ImageEffect;

/// <summary>The <c>a:tint</c> image effect: shifts the colors toward a hue, away from it for a negative amount (FR-FMT-167, SR-FMT-088).</summary>
/// <param name="Hue">The hue to shift toward (<c>hue</c>, <c>ST_PositiveFixedAngle</c>); zero when the attribute is absent.</param>
/// <param name="Amount">The strength of the shift (<c>amt</c>, <c>ST_FixedPercentage</c>); zero when the attribute is absent.</param>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record TintEffect(Angle Hue = default, Ratio Amount = default) : ImageEffect;
