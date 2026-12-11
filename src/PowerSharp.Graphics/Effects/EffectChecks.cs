// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Graphics.Effects;

/// <summary>Argument checks shared by the effect records (FR-DLS-043).</summary>
internal static class EffectChecks
{
    // A shadow or glow color has finite components and an alpha in [0, 1]; the red, green and blue components are kept as given
    // (they may leave [0, 1] for wide-gamut colors), as for a SolidPaint.
    internal static void RequireColor(ColorF color, string paramName)
    {
        if (!(float.IsFinite(color.R) && float.IsFinite(color.G) && float.IsFinite(color.B)))
        {
            throw new ArgumentOutOfRangeException(paramName, PaintChecks.Format(color), "The color must have finite components.");
        }

        if (!(color.A >= 0f && color.A <= 1f))
        {
            throw new ArgumentOutOfRangeException(paramName, PaintChecks.Format(color), "The alpha of the color must be a number in [0, 1].");
        }
    }

    // Radii and distances.
    internal static void RequireNonNegative(float value, string paramName)
    {
        if (!(float.IsFinite(value) && value >= 0f))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The value must be a finite number that is not negative.");
        }
    }

    // Opacities and positions.
    internal static void RequireUnit(float value, string paramName)
    {
        if (!(value >= 0f && value <= 1f))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The value must be a number in [0, 1].");
        }
    }

    // Angles: any finite number of radians is accepted; it is not wrapped.
    internal static void RequireFinite(float value, string paramName)
    {
        if (!float.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The value must be a finite number.");
        }
    }

    // Scale factors: negative values mirror, zero would collapse the effect.
    internal static void RequireNonZero(float value, string paramName)
    {
        if (!float.IsFinite(value) || value == 0f)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The value must be a finite number other than zero.");
        }
    }

    internal static void RequireDefined(EffectAlignment value, string paramName)
    {
        if ((uint)value > (uint)EffectAlignment.BottomRight)
        {
            throw new ArgumentOutOfRangeException(paramName, (int)value, "The value is not defined by the enumeration.");
        }
    }

    internal static void RequireDefined(BlendMode value, string paramName)
    {
        if ((uint)value > (uint)BlendMode.Luminosity)
        {
            throw new ArgumentOutOfRangeException(paramName, (int)value, "The value is not defined by the enumeration.");
        }
    }
}
