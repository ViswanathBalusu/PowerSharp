// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Objects;

/// <summary>
/// The tip shape of an ink brush (W3C InkML §4.1.4, the brush property <c>tip</c>; spec 15 SR-MED-072).
/// </summary>
public enum InkTip
{
    /// <summary>An elliptical tip (<c>ellipse</c>), drawn with round caps and joins.</summary>
    /// <remarks>Maps to the brush property <c>tip</c> (W3C InkML).</remarks>
    Ellipse = 0,

    /// <summary>A rectangular tip (<c>rectangle</c>), drawn with square caps and miter joins.</summary>
    /// <remarks>Maps to the brush property <c>tip</c> (W3C InkML).</remarks>
    Rectangle = 1,
}

/// <summary>
/// An Office ink effect of a brush (FR-MED-185): the textured strokes of Microsoft 365 ink. Spec 15 section 13 maps the brush
/// properties that carry them.
/// </summary>
/// <remarks>Maps to the brush property <c>inkEffects</c> ([MS-ODRAWXML]).</remarks>
public enum InkEffect
{
    /// <summary>A plain pen without an effect.</summary>
    /// <remarks>Maps to the brush property <c>inkEffects</c> ([MS-ODRAWXML]).</remarks>
    None = 0,

    /// <summary>The bronze effect.</summary>
    /// <remarks>Maps to the brush property <c>inkEffects</c> ([MS-ODRAWXML]).</remarks>
    Bronze = 1,

    /// <summary>The galaxy effect.</summary>
    /// <remarks>Maps to the brush property <c>inkEffects</c> ([MS-ODRAWXML]).</remarks>
    Galaxy = 2,

    /// <summary>The gold effect.</summary>
    /// <remarks>Maps to the brush property <c>inkEffects</c> ([MS-ODRAWXML]).</remarks>
    Gold = 3,

    /// <summary>The lava effect.</summary>
    /// <remarks>Maps to the brush property <c>inkEffects</c> ([MS-ODRAWXML]).</remarks>
    Lava = 4,

    /// <summary>The ocean effect.</summary>
    /// <remarks>Maps to the brush property <c>inkEffects</c> ([MS-ODRAWXML]).</remarks>
    Ocean = 5,

    /// <summary>The rainbow glitter effect.</summary>
    /// <remarks>Maps to the brush property <c>inkEffects</c> ([MS-ODRAWXML]).</remarks>
    RainbowGlitter = 6,

    /// <summary>The rose gold effect.</summary>
    /// <remarks>Maps to the brush property <c>inkEffects</c> ([MS-ODRAWXML]).</remarks>
    RoseGold = 7,

    /// <summary>The silver effect.</summary>
    /// <remarks>Maps to the brush property <c>inkEffects</c> ([MS-ODRAWXML]).</remarks>
    Silver = 8,

    /// <summary>An effect token that this version does not know; <see cref="InkBrush.RawEffect"/> keeps it (FR-MED-185).</summary>
    /// <remarks>Maps to the brush property <c>inkEffects</c> ([MS-ODRAWXML]).</remarks>
    Unknown = 9,
}

/// <summary>
/// A brush of ink traces (W3C InkML §4.1.4 and spec 15 FR-MED-184, SR-MED-072): its color, size, tip, transparency, whether it
/// highlights (the raster operation <c>maskPen</c>, drawn multiplied), whether it ignores pressure, whether its strokes are fitted
/// to curves, whether they are anti-aliased, and its Office ink effect. Immutable (IR-MED-006).
/// </summary>
/// <remarks>
/// <para>
/// The sizes are EMU lengths: the reader converts the InkML <c>width</c> and <c>height</c> through their units. Equality is by
/// value, so equal brushes are one brush of <see cref="InkShape.Brushes"/>.
/// </para>
/// <para>
/// Every constructor argument and every <see langword="init"/> value is checked: the color is not <see langword="null"/>, the width
/// and height are not negative, the transparency is within 0 to 100 percent, and the tip and the effect are members of their
/// enumerations. A brush made with <c>default</c> members cannot exist; the type has no parameterless constructor.
/// </para>
/// </remarks>
/// <param name="Id">The InkML <c>xml:id</c> of the brush, or <see langword="null"/> when it has none.</param>
/// <param name="Color">The stroke color (<c>color</c>, <c>#RRGGBB</c> in InkML).</param>
/// <param name="Width">The width of the tip; not negative.</param>
/// <param name="Height">The height of the tip; not negative.</param>
/// <param name="Tip">The tip shape.</param>
/// <param name="Transparency">The transparency (<c>transparency</c> 0 to 255 in InkML) as a ratio of 0 to 100 percent; the alpha of the stroke is one minus it.</param>
/// <param name="IsHighlighter"><see langword="true"/> for the raster operation <c>maskPen</c>; <see langword="false"/> for <c>copyPen</c>.</param>
/// <param name="IgnorePressure"><see langword="true"/> when the pressure of the points does not change the stroke width.</param>
/// <param name="FitToCurve"><see langword="true"/> when the stroke is a curve fitted through the points rather than a polyline.</param>
/// <param name="AntiAliased"><see langword="true"/> when the stroke is anti-aliased.</param>
/// <param name="Effect">The Office ink effect; <see cref="InkEffect.None"/> for a plain pen.</param>
/// <param name="RawEffect">The effect token as read, kept for an effect that is <see cref="InkEffect.Unknown"/>; otherwise normally <see langword="null"/>.</param>
public sealed record InkBrush(
    string? Id,
    ColorSpec Color,
    Length Width,
    Length Height,
    InkTip Tip,
    Ratio Transparency,
    bool IsHighlighter,
    bool IgnorePressure,
    bool FitToCurve,
    bool AntiAliased,
    InkEffect Effect,
    string? RawEffect)
{
    private readonly ColorSpec _color = RequireColor(Color);
    private readonly Length _width = RequireSize(Width, nameof(Width));
    private readonly Length _height = RequireSize(Height, nameof(Height));
    private readonly InkTip _tip = RequireTip(Tip);
    private readonly Ratio _transparency = RequireTransparency(Transparency, nameof(Transparency));
    private readonly InkEffect _effect = RequireEffect(Effect);

    /// <summary>Gets the stroke color; never <see langword="null"/>.</summary>
    /// <remarks>Maps to the brush property <c>color</c> (W3C InkML).</remarks>
    public ColorSpec Color
    {
        get => _color;
        init => _color = RequireColor(value);
    }

    /// <summary>Gets the width of the tip; not negative.</summary>
    /// <remarks>Maps to the brush property <c>width</c> (W3C InkML).</remarks>
    public Length Width
    {
        get => _width;
        init => _width = RequireSize(value, nameof(Width));
    }

    /// <summary>Gets the height of the tip; not negative.</summary>
    /// <remarks>Maps to the brush property <c>height</c> (W3C InkML).</remarks>
    public Length Height
    {
        get => _height;
        init => _height = RequireSize(value, nameof(Height));
    }

    /// <summary>Gets the tip shape.</summary>
    /// <remarks>Maps to the brush property <c>tip</c> (W3C InkML).</remarks>
    public InkTip Tip
    {
        get => _tip;
        init => _tip = RequireTip(value);
    }

    /// <summary>Gets the transparency as a ratio of 0 to 100 percent; the alpha of the stroke is one minus it.</summary>
    /// <remarks>Maps to the brush property <c>transparency</c> (W3C InkML).</remarks>
    public Ratio Transparency
    {
        get => _transparency;
        init => _transparency = RequireTransparency(value, nameof(Transparency));
    }

    /// <summary>Gets the Office ink effect.</summary>
    /// <remarks>Maps to the brush property <c>inkEffects</c> ([MS-ODRAWXML]).</remarks>
    public InkEffect Effect
    {
        get => _effect;
        init => _effect = RequireEffect(value);
    }

    private static ColorSpec RequireColor(ColorSpec? color)
    {
        ArgumentNullException.ThrowIfNull(color);
        return color;
    }

    private static Length RequireSize(Length size, string paramName)
    {
        if (size.Emu < 0)
        {
            throw new ArgumentOutOfRangeException(paramName, size, "A brush size is not negative.");
        }

        return size;
    }

    private static InkTip RequireTip(InkTip tip)
    {
        ModelProperty.ThrowIfUndefined(tip, nameof(Tip));
        return tip;
    }

    private static Ratio RequireTransparency(Ratio transparency, string paramName)
    {
        if (transparency.Units < 0 || transparency.Units > Ratio.UnitsPerWhole)
        {
            throw new ArgumentOutOfRangeException(paramName, transparency, "A transparency is within 0 and 100 percent.");
        }

        return transparency;
    }

    private static InkEffect RequireEffect(InkEffect effect)
    {
        ModelProperty.ThrowIfUndefined(effect, nameof(Effect));
        return effect;
    }
}
