// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>
/// The reflection effect of a shape (<c>a:reflection</c>, FR-FMT-126, SR-FMT-068): a mirrored, fading copy of the shape. The 14
/// members are the 14 attributes of the element. <see cref="Default"/> has every one at its schema default.
/// </summary>
/// <remarks>
/// <para>
/// The opacities and positions are ratios of 0 to 100,000 units; the direction and fade direction are angles from 0 up to
/// 21,599,999 units; the skews are angles from -5,400,000 to 5,400,000 units. The record keeps what it is given; a reader clamps
/// out-of-range values from a file and reports PS1007.
/// </para>
/// </remarks>
/// <param name="BlurRadius">The blur radius of the copy (<c>blurRad</c>, default 0).</param>
/// <param name="StartOpacity">The opacity at the start of the fade (<c>stA</c>, default 100,000).</param>
/// <param name="StartPosition">The position of the start of the fade along the fade direction (<c>stPos</c>, default 0).</param>
/// <param name="EndOpacity">The opacity at the end of the fade (<c>endA</c>, default 0).</param>
/// <param name="EndPosition">The position of the end of the fade (<c>endPos</c>, default 100,000).</param>
/// <param name="Distance">The distance of the copy from the shape (<c>dist</c>, default 0).</param>
/// <param name="Direction">The direction of the offset (<c>dir</c>, default 0).</param>
/// <param name="FadeDirection">The direction of the fade (<c>fadeDir</c>, default 5,400,000, 90 degrees).</param>
/// <param name="ScaleX">The horizontal scale of the copy (<c>sx</c>, default 100,000).</param>
/// <param name="ScaleY">The vertical scale of the copy (<c>sy</c>, default 100,000).</param>
/// <param name="SkewX">The horizontal skew of the copy (<c>kx</c>, default 0).</param>
/// <param name="SkewY">The vertical skew of the copy (<c>ky</c>, default 0).</param>
/// <param name="Alignment">The anchor of scale and skew in the shape's box (<c>algn</c>, default <see cref="RectAlignment.Bottom"/>).</param>
/// <param name="RotateWithShape">Whether the copy rotates with the shape (<c>rotWithShape</c>, default <see langword="true"/>).</param>
public sealed record Reflection(
    Length BlurRadius,
    Ratio StartOpacity,
    Ratio StartPosition,
    Ratio EndOpacity,
    Ratio EndPosition,
    Length Distance,
    Angle Direction,
    Angle FadeDirection,
    Ratio ScaleX,
    Ratio ScaleY,
    Angle SkewX,
    Angle SkewY,
    RectAlignment Alignment,
    bool RotateWithShape)
{
    /// <summary>Gets the reflection with every attribute at its schema default (SR-FMT-068).</summary>
    /// <remarks>Part of the mapping of <c>a:reflection</c> (ECMA-376 Part 1).</remarks>
    public static Reflection Default { get; } = new(
        BlurRadius: Length.Zero,
        StartOpacity: Ratio.One,
        StartPosition: Ratio.Zero,
        EndOpacity: Ratio.Zero,
        EndPosition: Ratio.One,
        Distance: Length.Zero,
        Direction: Angle.Zero,
        FadeDirection: Angle.Quarter,
        ScaleX: Ratio.One,
        ScaleY: Ratio.One,
        SkewX: Angle.Zero,
        SkewY: Angle.Zero,
        Alignment: RectAlignment.Bottom,
        RotateWithShape: true);
}
