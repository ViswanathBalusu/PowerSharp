// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formatting;

/// <summary>
/// The outer shadow effect of a shape (<c>a:outerShdw</c>, FR-FMT-121, SR-FMT-066): a blurred, offset, optionally scaled and
/// skewed copy behind the shape.
/// </summary>
/// <remarks>
/// <see cref="Default(ColorSpec)"/> builds a shadow with every attribute at its schema default. The record keeps the numbers as
/// given; a reader clamps out-of-range values from a file and reports PS1007.
/// </remarks>
/// <param name="Color">The declared color of the shadow (the color child of <c>a:outerShdw</c>).</param>
/// <param name="BlurRadius">The blur radius (<c>blurRad</c>, default 0).</param>
/// <param name="Distance">The distance of the offset (<c>dist</c>, default 0).</param>
/// <param name="Direction">The direction of the offset (<c>dir</c>, default 0).</param>
/// <param name="ScaleX">The horizontal scale (<c>sx</c>, default 100,000).</param>
/// <param name="ScaleY">The vertical scale (<c>sy</c>, default 100,000).</param>
/// <param name="SkewX">The horizontal skew (<c>kx</c>, <c>ST_FixedAngle</c>, default 0).</param>
/// <param name="SkewY">The vertical skew (<c>ky</c>, <c>ST_FixedAngle</c>, default 0).</param>
/// <param name="Alignment">The anchor of scale and skew in the shape's box (<c>algn</c>, default <see cref="RectAlignment.Bottom"/>).</param>
/// <param name="RotateWithShape">Whether the shadow rotates with the shape (<c>rotWithShape</c>, default <see langword="true"/>).</param>
public sealed record OuterShadow(
    ColorSpec Color,
    Length BlurRadius,
    Length Distance,
    Angle Direction,
    Ratio ScaleX,
    Ratio ScaleY,
    Angle SkewX,
    Angle SkewY,
    RectAlignment Alignment,
    bool RotateWithShape)
{
    private readonly ColorSpec _color = EffectArgument.NotNull(Color, nameof(Color));

    /// <summary>Gets the declared color of the shadow.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in a <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of <c>a:outerShdw</c> (ECMA-376 Part 1).</remarks>
    public ColorSpec Color
    {
        get => _color;
        init => _color = EffectArgument.NotNull(value, nameof(value));
    }

    /// <summary>Creates a shadow of one color with every other attribute at its schema default (SR-FMT-066).</summary>
    /// <param name="color">The declared color of the shadow.</param>
    /// <returns>A shadow with no blur, no offset, 100 percent scale, no skew, bottom alignment and rotation with the shape.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of <c>a:outerShdw</c> (ECMA-376 Part 1).</remarks>
    public static OuterShadow Default(ColorSpec color)
    {
        return new OuterShadow(color, Length.Zero, Length.Zero, Angle.Zero, Ratio.One, Ratio.One, Angle.Zero, Angle.Zero, RectAlignment.Bottom, true);
    }
}

/// <summary>
/// The inner shadow effect of a shape (<c>a:innerShdw</c>, FR-FMT-122, SR-FMT-065): a blurred, offset shadow cast inside the shape.
/// </summary>
/// <param name="Color">The declared color of the shadow (the color child of <c>a:innerShdw</c>).</param>
/// <param name="BlurRadius">The blur radius (<c>blurRad</c>, default 0).</param>
/// <param name="Distance">The distance of the offset (<c>dist</c>, default 0).</param>
/// <param name="Direction">The direction of the offset (<c>dir</c>, default 0).</param>
/// <remarks>Maps to <c>a:innerShdw</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record InnerShadow(ColorSpec Color, Length BlurRadius = default, Length Distance = default, Angle Direction = default)
{
    private readonly ColorSpec _color = EffectArgument.NotNull(Color, nameof(Color));

    /// <summary>Gets the declared color of the shadow.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in a <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of <c>a:innerShdw</c> (ECMA-376 Part 1).</remarks>
    public ColorSpec Color
    {
        get => _color;
        init => _color = EffectArgument.NotNull(value, nameof(value));
    }
}

/// <summary>
/// The preset shadow effect of a shape (<c>a:prstShdw</c>, FR-FMT-123, SR-FMT-067): one of the 20 presets with its own color,
/// distance and direction. Renderers expand it through the table of spec 10 section 6.13, where the element's distance,
/// direction and color override the table's.
/// </summary>
/// <remarks>
/// <see cref="PresetShadowKind.Unknown"/> means the file has a <c>prst</c> token that is not in the schema; <see cref="RawToken"/>
/// then holds that token so that it is written back. For a known preset <see cref="RawToken"/> is <see langword="null"/>.
/// </remarks>
/// <param name="Preset">The preset (<c>prst</c>, required in the schema).</param>
/// <param name="Color">The declared color of the shadow (the color child of <c>a:prstShdw</c>).</param>
/// <param name="Distance">The distance of the offset (<c>dist</c>, default 0).</param>
/// <param name="Direction">The direction of the offset (<c>dir</c>, default 0).</param>
/// <param name="RawToken">The token of an unrecognized preset, kept for write-back; <see langword="null"/> otherwise.</param>
public sealed record PresetShadow(PresetShadowKind Preset, ColorSpec Color, Length Distance = default, Angle Direction = default, string? RawToken = null)
{
    private readonly ColorSpec _color = EffectArgument.NotNull(Color, nameof(Color));

    /// <summary>Gets the declared color of the shadow.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in a <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of <c>a:prstShdw</c> (ECMA-376 Part 1).</remarks>
    public ColorSpec Color
    {
        get => _color;
        init => _color = EffectArgument.NotNull(value, nameof(value));
    }
}

/// <summary>
/// The 20 presets of <c>ST_PresetShadowVal</c> (<c>shdw1</c> to <c>shdw20</c>, FR-FMT-123) plus <see cref="Unknown"/>. Map members to
/// and from the exact schema tokens with <see cref="PresetShadowKindTokens"/>, not with the member names.
/// </summary>
/// <remarks>Maps to ST_PresetShadowVal (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum PresetShadowKind
{
    /// <summary>Top-left drop shadow, token <c>shdw1</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow1,

    /// <summary>Top-left large drop shadow, token <c>shdw2</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow2,

    /// <summary>Back-left long perspective shadow, token <c>shdw3</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow3,

    /// <summary>Back-right long perspective shadow, token <c>shdw4</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow4,

    /// <summary>Top-left double drop shadow, token <c>shdw5</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow5,

    /// <summary>Bottom-right small drop shadow, token <c>shdw6</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow6,

    /// <summary>Front-left long perspective shadow, token <c>shdw7</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow7,

    /// <summary>Front-right long perspective shadow, token <c>shdw8</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow8,

    /// <summary>3D outer box shadow, token <c>shdw9</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow9,

    /// <summary>3D inner box shadow, token <c>shdw10</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow10,

    /// <summary>Back-center perspective shadow, token <c>shdw11</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow11,

    /// <summary>Top-right drop shadow, token <c>shdw12</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow12,

    /// <summary>Front-bottom shadow, token <c>shdw13</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow13,

    /// <summary>Back-left perspective shadow, token <c>shdw14</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow14,

    /// <summary>Back-right perspective shadow, token <c>shdw15</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow15,

    /// <summary>Bottom-left drop shadow, token <c>shdw16</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow16,

    /// <summary>Bottom-right drop shadow, token <c>shdw17</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow17,

    /// <summary>Front-left perspective shadow, token <c>shdw18</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow18,

    /// <summary>Front-right perspective shadow, token <c>shdw19</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow19,

    /// <summary>Top-left small drop shadow, token <c>shdw20</c>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Shadow20,

    /// <summary>A <c>prst</c> token that is not in the schema; the token is kept in <see cref="PresetShadow.RawToken"/>.</summary>
    /// <remarks>A value of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    Unknown,
}

/// <summary>
/// The schema tokens of <see cref="PresetShadowKind"/> (<c>shdw1</c> to <c>shdw20</c>, SR-FMT-067): the member at position
/// <c>n - 1</c> has the token <c>shdwn</c>.
/// </summary>
/// <remarks>Maps to ST_PresetShadowVal (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public static class PresetShadowKindTokens
{
    // The longest token, "shdw20", has six characters; sixteen leaves room for the check in the UTF-8 lookup.
    private const int MaxTokenLength = 16;

    private static readonly string[] s_tokens =
    [
        "shdw1",
        "shdw2",
        "shdw3",
        "shdw4",
        "shdw5",
        "shdw6",
        "shdw7",
        "shdw8",
        "shdw9",
        "shdw10",
        "shdw11",
        "shdw12",
        "shdw13",
        "shdw14",
        "shdw15",
        "shdw16",
        "shdw17",
        "shdw18",
        "shdw19",
        "shdw20",
    ];

    private static readonly Dictionary<string, PresetShadowKind> s_lookup = BuildLookup();

    /// <summary>Gets the number of <c>ST_PresetShadowVal</c> tokens, which is the number of <see cref="PresetShadowKind"/> members except <see cref="PresetShadowKind.Unknown"/> (20).</summary>
    /// <remarks>Part of the mapping of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    public static int Count => s_tokens.Length;

    /// <summary>Gets the schema token of a preset shadow, for example <c>shdw1</c> or <c>shdw20</c>.</summary>
    /// <param name="kind">The preset shadow.</param>
    /// <returns>The exact token. The same instance is returned on every call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is <see cref="PresetShadowKind.Unknown"/> or not a defined member.</exception>
    /// <remarks>Part of the mapping of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    public static string GetToken(PresetShadowKind kind)
    {
        if ((uint)kind >= (uint)s_tokens.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The preset shadow has no schema token.");
        }

        return s_tokens[(int)kind];
    }

    /// <summary>Finds the preset shadow of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="token">The token as UTF-16 characters, for example the value of <c>a:prstShdw@prst</c>.</param>
    /// <returns>The member, or <see cref="PresetShadowKind.Unknown"/> when <paramref name="token"/> is not an <c>ST_PresetShadowVal</c> token.</returns>
    /// <remarks>Part of the mapping of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    public static PresetShadowKind GetKind(ReadOnlySpan<char> token)
    {
        return s_lookup.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(token, out PresetShadowKind kind)
            ? kind
            : PresetShadowKind.Unknown;
    }

    /// <summary>Finds the preset shadow of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="utf8Token">The token as UTF-8 bytes.</param>
    /// <returns>The member, or <see cref="PresetShadowKind.Unknown"/> when the bytes are not an <c>ST_PresetShadowVal</c> token.</returns>
    /// <remarks>Part of the mapping of ST_PresetShadowVal (ECMA-376 Part 1).</remarks>
    public static PresetShadowKind GetKind(ReadOnlySpan<byte> utf8Token)
    {
        if (utf8Token.Length > MaxTokenLength)
        {
            return PresetShadowKind.Unknown;
        }

        Span<char> chars = stackalloc char[MaxTokenLength];
        if (System.Text.Ascii.ToUtf16(utf8Token, chars, out int written) != OperationStatus.Done)
        {
            return PresetShadowKind.Unknown;
        }

        return GetKind(chars[..written]);
    }

    private static Dictionary<string, PresetShadowKind> BuildLookup()
    {
        var lookup = new Dictionary<string, PresetShadowKind>(s_tokens.Length, StringComparer.Ordinal);
        for (int i = 0; i < s_tokens.Length; i++)
        {
            lookup.Add(s_tokens[i], (PresetShadowKind)i);
        }

        return lookup;
    }
}
