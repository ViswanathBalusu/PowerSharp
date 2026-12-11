// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Graphics.Images.Effects;

/// <summary>
/// One image effect of the chain of an <see cref="ImageResource"/> (spec 03 section 4.6, FR-DLS-052): one of the 17 sealed records of the
/// children of the DrawingML element <c>a:blip</c> (ECMA-376-1:2016): <see cref="AlphaBiLevelEffect"/>, <see cref="AlphaCeilingEffect"/>,
/// <see cref="AlphaFloorEffect"/>, <see cref="AlphaInverseEffect"/>, <see cref="AlphaModulateEffect"/>, <see cref="AlphaModulateFixedEffect"/>,
/// <see cref="AlphaReplaceEffect"/>, <see cref="BiLevelEffect"/>, <see cref="BlurImageEffect"/>, <see cref="ColorChangeEffect"/>,
/// <see cref="ColorReplaceEffect"/>, <see cref="DuotoneEffect"/>, <see cref="FillOverlayImageEffect"/>, <see cref="GrayscaleEffect"/>,
/// <see cref="HslEffect"/>, <see cref="LuminanceEffect"/> and <see cref="TintEffect"/>.
/// </summary>
/// <remarks>
/// <para>
/// A descriptor carries parameters only; the pixel algorithms are defined by spec 10 section 6.14 and run in the image materializer
/// (FR-DLS-053). Percentages are fractions (100,000 in DrawingML is 1), colors are resolved <see cref="PowerSharp.Primitives.Colors.ColorF"/>
/// values with straight alpha, hue angles are <see cref="Angle"/> values, and the blur radius is in points.
/// </para>
/// <para>
/// The constructor of the base record is not accessible outside this assembly, so the set of effects is fixed. An effect is immutable and compares
/// by value (numbers compare with <c>==</c>, so <c>0</c> and <c>-0</c> are equal; a validated number is never NaN); constructors validate their
/// arguments and throw <see cref="ArgumentOutOfRangeException"/> for a value outside its range.
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract record ImageEffect
{
    private protected ImageEffect()
    {
    }

    // A hue is ST_PositiveFixedAngle: at least 0 and below a full turn.
    private protected static void RequireHue(Angle hue, string paramName)
    {
        if ((uint)hue.Units >= (uint)Angle.FullCircleUnits)
        {
            throw new ArgumentOutOfRangeException(paramName, hue.Units, "The hue must be at least 0 and less than a full turn (21,600,000 units of 1/60,000 degree).");
        }
    }

    // A change of a saturation, luminance, brightness, contrast or tint amount is ST_FixedPercentage: -100% to 100%.
    private protected static void RequireSignedUnit(float value, string paramName)
    {
        if (!(value >= -1f && value <= 1f))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The value must be a number in [-1, 1].");
        }
    }
}
