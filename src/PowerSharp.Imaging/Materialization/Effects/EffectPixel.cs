// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging;

/// <summary>A pixel with straight alpha, each part from 0 to 1.</summary>
internal readonly record struct EffectPixel(double R, double G, double B, double A)
{
    /// <summary>Gets the luma of spec 10 section 6.14.</summary>
    internal double Luma => (0.299 * R) + (0.587 * G) + (0.114 * B);

    /// <summary>Gets a gray pixel.</summary>
    internal static EffectPixel Gray(double value, double alpha)
    {
        return new EffectPixel(value, value, value, alpha);
    }
}
