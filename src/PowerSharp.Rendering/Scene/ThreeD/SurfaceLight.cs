// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Scene;

/// <summary>What light makes of a surface: the color c becomes c * <paramref name="Factor"/> + <paramref name="Summand"/>, at most 1.</summary>
/// <param name="Factor">The factor of each channel, not below 0.</param>
/// <param name="Summand">The highlight of each channel, from 0 to 1.</param>
/// <param name="Opacity">The opacity of the surface, from 0 to 1.</param>
internal readonly record struct SurfaceLight(Vector3 Factor, Vector3 Summand, float Opacity = 1)
{
    /// <summary>Gets the color that a layer of the blend mode Multiply needs, for what the factor darkens.</summary>
    internal ColorF Multiply => ToColor(Vector3.Min(Scale, Vector3.One));

    /// <summary>Gets the color that a layer of the blend mode ColorDodge needs above that, for what the factor brightens.</summary>
    internal ColorF Dodge => ToColor(Vector3.One - (Vector3.One / Vector3.Max(Scale, Vector3.One)));

    /// <summary>Gets the color that a layer of the blend mode Screen needs above both: the highlight.</summary>
    internal ColorF Screen => ToColor(Summand);

    /// <summary>Gets the opacity as a gray, for the mask of a layer.</summary>
    internal ColorF Mask => ToColor(new Vector3(Opacity));

    /// <summary>Gets the factor before the highlight h is screened, which turns c into c * (1 - h) + h.</summary>
    private Vector3 Scale => new(Divide(Factor.X, Summand.X), Divide(Factor.Y, Summand.Y), Divide(Factor.Z, Summand.Z));

    /// <summary>Gets the lit color of a surface.</summary>
    internal ColorF Apply(ColorF color)
    {
        return ToColor((new Vector3(color.R, color.G, color.B) * Factor) + Summand);
    }

    internal static SurfaceLight Lerp(SurfaceLight a, SurfaceLight b, float amount)
    {
        return new SurfaceLight(Vector3.Lerp(a.Factor, b.Factor, amount), Vector3.Lerp(a.Summand, b.Summand, amount), a.Opacity + ((b.Opacity - a.Opacity) * amount));
    }

    private static float Divide(float factor, float summand)
    {
        const float Least = 1f / 1024;
        return Math.Max(factor, 0) / Math.Max(1 - summand, Least);
    }

    private static ColorF ToColor(Vector3 value)
    {
        var color = Vector3.Clamp(value, Vector3.Zero, Vector3.One);
        return new ColorF(color.X, color.Y, color.Z, 1);
    }
}
