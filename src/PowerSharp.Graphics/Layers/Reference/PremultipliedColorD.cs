// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Layers.Reference;

/// <summary>
/// A premultiplied RGBA color in double precision, the working type of the reference compositor: the gamma-encoded components
/// have been multiplied by the alpha, as in <see cref="PremultipliedColorF"/>, and the compositor rounds to <see langword="float"/>
/// only once at the end of a chain.
/// </summary>
/// <param name="R">The encoded red component multiplied by <paramref name="A"/>.</param>
/// <param name="G">The encoded green component multiplied by <paramref name="A"/>.</param>
/// <param name="B">The encoded blue component multiplied by <paramref name="A"/>.</param>
/// <param name="A">The alpha in [0, 1].</param>
internal readonly record struct PremultipliedColorD(double R, double G, double B, double A)
{
    /// <summary>Gets the transparent black color, the value that <see langword="default"/> also gives.</summary>
    internal static PremultipliedColorD Transparent => default;

    /// <summary>Widens a single-precision color; every float is exactly representable.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The same components as doubles.</returns>
    internal static PremultipliedColorD From(PremultipliedColorF color)
    {
        return new PremultipliedColorD(color.R, color.G, color.B, color.A);
    }

    /// <summary>Rounds the components to single precision, nearest even.</summary>
    /// <returns>The single-precision color.</returns>
    internal PremultipliedColorF ToSingle()
    {
        return new PremultipliedColorF((float)R, (float)G, (float)B, (float)A);
    }
}
