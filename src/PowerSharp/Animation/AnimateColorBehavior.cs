// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Animation;

/// <summary>
/// The color space in which a color behavior interpolates (<c>p:animClr@clrSpc</c>, <c>ST_TLAnimateColorSpace</c>, spec 20 section 3.5,
/// FR-ANI-065, SR-ANI-065, FR-ANI-414).
/// </summary>
public enum ColorAnimationSpace
{
    /// <summary>The color changes per red, green and blue channel (<c>rgb</c>).</summary>
    Rgb,

    /// <summary>The color changes per hue, saturation and luminance (<c>hsl</c>).</summary>
    Hsl,

    /// <summary>A token that the schema does not define; <see cref="AnimateColorBehavior.ColorSpaceToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>
/// The way that the hue of a color behavior turns in the HSL color space (<c>p:animClr@dir</c>, <c>ST_TLAnimateColorDirection</c>, spec 20
/// section 3.5, FR-ANI-065, SR-ANI-065, FR-ANI-414).
/// </summary>
public enum ColorAnimationDirection
{
    /// <summary>The hue turns clockwise (<c>cw</c>).</summary>
    Clockwise,

    /// <summary>The hue turns counterclockwise (<c>ccw</c>).</summary>
    CounterClockwise,

    /// <summary>A token that the schema does not define; <see cref="AnimateColorBehavior.DirectionToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>The token tables of the enumerations of the color behavior (SR-ANI-065).</summary>
internal static class ColorTokens
{
    /// <summary>The tokens of <see cref="ColorAnimationSpace"/> (<c>ST_TLAnimateColorSpace</c>).</summary>
    internal static readonly TimingTokenTable<ColorAnimationSpace> Spaces =
        new(["rgb", "hsl"]);

    /// <summary>The tokens of <see cref="ColorAnimationDirection"/> (<c>ST_TLAnimateColorDirection</c>).</summary>
    internal static readonly TimingTokenTable<ColorAnimationDirection> Directions =
        new(["cw", "ccw"]);
}

/// <summary>
/// A behavior that changes a color attribute of its target from one color to another or by an offset (<c>p:animClr</c>, spec 20 section
/// 3.5, FR-ANI-065, SR-ANI-065): the fill color, the line color or the text color, whichever <see cref="BehaviorNode.AttributeNames"/>
/// names.
/// </summary>
/// <remarks>
/// <para>
/// The attributes are declared values (spec 01 section 6.2): <see langword="null"/> means that the attribute or element is absent and is
/// not written. <see cref="FromColor"/> and <see cref="ToColor"/> are colors as the file declares them, with their transforms and before
/// a theme resolves them; <see cref="ByOffset"/> is the offset of <c>p:by</c>, in the color space that its kind names. The color space
/// the behavior interpolates in is <see cref="ColorSpace"/>, which is a separate attribute and does not have to agree with the kind of
/// the offset; the engine decides what a mismatch means.
/// </para>
/// <para>
/// The enumerations (<see cref="ColorSpace"/> and <see cref="Direction"/>) end with <c>Unknown</c>, for a token that the schema does not
/// define; the token itself is available from the property with the suffix <c>Token</c>. An unknown value only comes from a file:
/// assigning <c>Unknown</c> throws, except when it is already the value.
/// </para>
/// </remarks>
public sealed class AnimateColorBehavior : BehaviorNode
{
    private TimingEnumSlot<ColorAnimationSpace>? _colorSpace;
    private TimingEnumSlot<ColorAnimationDirection>? _direction;
    private ColorSpec? _fromColor;
    private ColorSpec? _toColor;
    private ColorOffset? _byOffset;

    /// <summary>Initializes a detached color behavior without declared attributes.</summary>
    public AnimateColorBehavior()
    {
    }

    /// <summary>
    /// Gets or sets the color space in which the color changes (<c>clrSpc</c>), or <see langword="null"/> when the attribute is absent. A
    /// token that the schema does not define is <see cref="ColorAnimationSpace.Unknown"/> and <see cref="ColorSpaceToken"/> keeps it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="ColorAnimationSpace"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="ColorAnimationSpace.Unknown"/> and the behavior does not have an unknown value.</exception>
    public ColorAnimationSpace? ColorSpace
    {
        get => _colorSpace?.Value;
        set => SetEnum(ref _colorSpace, ColorTokens.Spaces, value);
    }

    /// <summary>Gets the <c>clrSpc</c> token that is written: the schema token or the raw token of an unknown value; <see langword="null"/> when absent.</summary>
    public string? ColorSpaceToken => TokenOf(_colorSpace, ColorTokens.Spaces);

    /// <summary>
    /// Gets or sets the way that the hue turns in the HSL color space (<c>dir</c>), or <see langword="null"/> when the attribute is
    /// absent. A token that the schema does not define is <see cref="ColorAnimationDirection.Unknown"/> and
    /// <see cref="DirectionToken"/> keeps it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="ColorAnimationDirection"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="ColorAnimationDirection.Unknown"/> and the behavior does not have an unknown value.</exception>
    public ColorAnimationDirection? Direction
    {
        get => _direction?.Value;
        set => SetEnum(ref _direction, ColorTokens.Directions, value);
    }

    /// <summary>Gets the <c>dir</c> token that is written: the schema token or the raw token of an unknown value; <see langword="null"/> when absent.</summary>
    public string? DirectionToken => TokenOf(_direction, ColorTokens.Directions);

    /// <summary>Gets or sets the color that the animation starts from (<c>p:from</c>), unresolved, or <see langword="null"/> when the element is absent.</summary>
    public ColorSpec? FromColor
    {
        get => _fromColor;
        set => ModelProperty.Set(this, ref _fromColor, value);
    }

    /// <summary>Gets or sets the color that the animation ends at (<c>p:to</c>), unresolved, or <see langword="null"/> when the element is absent.</summary>
    public ColorSpec? ToColor
    {
        get => _toColor;
        set => ModelProperty.Set(this, ref _toColor, value);
    }

    /// <summary>Gets or sets the offset that the animation adds to the color (<c>p:by</c>), or <see langword="null"/> when the element is absent.</summary>
    public ColorOffset? ByOffset
    {
        get => _byOffset;
        set => ModelProperty.Set(this, ref _byOffset, value);
    }

    /// <summary>Sets the color space from the <c>clrSpc</c> attribute of a file; any token that is not in the schema is kept as <see cref="ColorAnimationSpace.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetColorSpaceFromToken(string token)
    {
        SetEnumFromToken(ref _colorSpace, ColorTokens.Spaces, token);
    }

    /// <summary>Sets the direction from the <c>dir</c> attribute of a file; any token that is not in the schema is kept as <see cref="ColorAnimationDirection.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetDirectionFromToken(string token)
    {
        SetEnumFromToken(ref _direction, ColorTokens.Directions, token);
    }
}
