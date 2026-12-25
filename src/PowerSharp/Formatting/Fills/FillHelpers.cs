// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formatting;

/// <summary>The variation of a gradient built from one theme color.</summary>
/// <remarks>Maps to EG_FillProperties (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum ThemeGradientVariation
{
    /// <summary>A light tint at the start, the color in the middle and a darker shade at the end.</summary>
    /// <remarks>A value of EG_FillProperties (ECMA-376 Part 1).</remarks>
    LightToDark,

    /// <summary>The same stops the other way round.</summary>
    /// <remarks>A value of EG_FillProperties (ECMA-376 Part 1).</remarks>
    DarkToLight,
}

public abstract partial record Fill
{
    /// <summary>Creates a light to dark linear gradient of one theme color, which keeps following the theme (FR-FMT-028).</summary>
    /// <param name="color">The theme slot.</param>
    /// <param name="angle">The clockwise direction of the gradient; 90 degrees runs from top to bottom.</param>
    /// <returns>The fill.</returns>
    /// <remarks>Part of the mapping of EG_FillProperties (<c>a:noFill</c>, <c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:blipFill</c>, <c>a:pattFill</c>, <c>a:grpFill</c>) (ECMA-376 Part 1).</remarks>
    public static GradientFill ThemeGradient(SchemeColor color, Angle angle)
    {
        return ThemeGradient(color, angle, ThemeGradientVariation.LightToDark);
    }

    /// <summary>Creates a linear gradient of one theme color, which keeps following the theme (FR-FMT-028).</summary>
    /// <param name="color">The theme slot.</param>
    /// <param name="angle">The clockwise direction of the gradient; 90 degrees runs from top to bottom.</param>
    /// <param name="variation">Which end is light.</param>
    /// <returns>The fill.</returns>
    /// <remarks>Part of the mapping of EG_FillProperties (<c>a:noFill</c>, <c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:blipFill</c>, <c>a:pattFill</c>, <c>a:grpFill</c>) (ECMA-376 Part 1).</remarks>
    public static GradientFill ThemeGradient(SchemeColor color, Angle angle, ThemeGradientVariation variation)
    {
        return LinearGradient(angle, ThemeStops(color, variation));
    }

    /// <summary>Creates a circular gradient of one theme color that starts at a focus preset.</summary>
    /// <param name="color">The theme slot.</param>
    /// <param name="focus">A preset of <see cref="GradientFocus"/>.</param>
    /// <param name="variation">Which end is light; the start is at the focus.</param>
    /// <returns>The fill.</returns>
    /// <remarks>Part of the mapping of EG_FillProperties (<c>a:noFill</c>, <c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:blipFill</c>, <c>a:pattFill</c>, <c>a:grpFill</c>) (ECMA-376 Part 1).</remarks>
    public static GradientFill ThemeGradient(SchemeColor color, (RelativeRect Focus, RelativeRect Tile) focus, ThemeGradientVariation variation)
    {
        return PathGradient(PathShadeKind.Circle, focus, ThemeStops(color, variation));
    }

    private static GradientStop[] ThemeStops(SchemeColor color, ThemeGradientVariation variation)
    {
        (int Position, int LumMod, int LumOff)[] recipe = GradientRecipes.LightToDark;
        var stops = new GradientStop[recipe.Length];
        var slot = ColorSpec.FromScheme(color);
        for (int i = 0; i < recipe.Length; i++)
        {
            (int position, int lumMod, int lumOff) = recipe[variation == ThemeGradientVariation.LightToDark ? i : recipe.Length - 1 - i];
            ColorSpec shade = slot;
            if (lumMod != 100)
            {
                shade = shade.AddTransform(ColorTransform.LuminanceModulation(Ratio.FromPercent(lumMod)));
            }

            if (lumOff != 0)
            {
                shade = shade.AddTransform(ColorTransform.LuminanceOffset(Ratio.FromPercent(lumOff)));
            }

            stops[i] = new GradientStop(Ratio.FromPercent(recipe[i].Position), shade);
        }

        return stops;
    }
}
