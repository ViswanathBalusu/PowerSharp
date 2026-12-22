// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.SmartArt;

/// <summary>
/// What a person changed on one shape of a node, applied after the algorithm places it (the <c>cust*</c> attributes of <c>dgm:prSet</c>, spec 18 section 6.6,
/// FR-SMA-063). A member that is <see langword="null"/> is not declared.
/// </summary>
/// <param name="SizeX">The fixed width (<c>custSzX</c>).</param>
/// <param name="SizeY">The fixed height (<c>custSzY</c>).</param>
/// <param name="ScaleX">The scale of the width (<c>custScaleX</c>).</param>
/// <param name="ScaleY">The scale of the height (<c>custScaleY</c>).</param>
/// <param name="LinearFactorX">The offset in shape widths (<c>custLinFactX</c>).</param>
/// <param name="LinearFactorY">The offset in shape heights (<c>custLinFactY</c>).</param>
/// <param name="NeighborFactorX">The horizontal offset in neighbor spacings (<c>custLinFactNeighborX</c>).</param>
/// <param name="NeighborFactorY">The vertical offset in neighbor spacings (<c>custLinFactNeighborY</c>).</param>
/// <param name="RadialScale">The scale of the radius in a cycle (<c>custRadScaleRad</c>).</param>
/// <param name="RadialIncrement">The increment along a cycle (<c>custRadScaleInc</c>).</param>
/// <param name="Angle">The rotation (<c>custAng</c>).</param>
/// <param name="FlipHorizontal">Whether the shape is flipped horizontally (<c>custFlipHor</c>).</param>
/// <param name="FlipVertical">Whether the shape is flipped vertically (<c>custFlipVert</c>).</param>
/// <param name="CustomText">Whether the user fixed the text size (<c>custT</c>).</param>
public sealed record CustomPlacement(
    Length? SizeX = null,
    Length? SizeY = null,
    Ratio? ScaleX = null,
    Ratio? ScaleY = null,
    Ratio? LinearFactorX = null,
    Ratio? LinearFactorY = null,
    Ratio? NeighborFactorX = null,
    Ratio? NeighborFactorY = null,
    Ratio? RadialScale = null,
    Ratio? RadialIncrement = null,
    Angle? Angle = null,
    bool? FlipHorizontal = null,
    bool? FlipVertical = null,
    bool? CustomText = null)
{
    internal static CustomPlacement From(PointCustomPlacement? placement)
    {
        return placement is null
            ? new CustomPlacement()
            : new CustomPlacement(
                Emu(placement.SizeX),
                Emu(placement.SizeY),
                Part(placement.ScaleX),
                Part(placement.ScaleY),
                Part(placement.LinearFactorX),
                Part(placement.LinearFactorY),
                Part(placement.NeighborFactorX),
                Part(placement.NeighborFactorY),
                Part(placement.RadialScale),
                Part(placement.RadialIncrement),
                placement.Angle is { } angle ? new Angle(angle) : null,
                placement.FlipHorizontal,
                placement.FlipVertical,
                placement.CustomText);

        static Length? Emu(int? value)
        {
            return value is { } units ? new Length(units) : null;
        }

        static Ratio? Part(int? value)
        {
            return value is { } units ? new Ratio(units) : null;
        }
    }

    internal PointCustomPlacement ToPoint()
    {
        return new PointCustomPlacement
        {
            SizeX = SizeX is { } x ? checked((int)x.Emu) : null,
            SizeY = SizeY is { } y ? checked((int)y.Emu) : null,
            ScaleX = ScaleX?.Units,
            ScaleY = ScaleY?.Units,
            LinearFactorX = LinearFactorX?.Units,
            LinearFactorY = LinearFactorY?.Units,
            NeighborFactorX = NeighborFactorX?.Units,
            NeighborFactorY = NeighborFactorY?.Units,
            RadialScale = RadialScale?.Units,
            RadialIncrement = RadialIncrement?.Units,
            Angle = Angle?.Units,
            FlipHorizontal = FlipHorizontal,
            FlipVertical = FlipVertical,
            CustomText = CustomText,
        };
    }
}
