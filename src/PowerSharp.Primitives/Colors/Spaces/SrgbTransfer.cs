// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Primitives.Colors.Spaces;

/// <summary>
/// The sRGB transfer functions of IEC 61966-2-1 as spec 04 section 6.5 defines them (FR-CORE-172). The power function is
/// <see cref="DeterministicMath.Pow(double, double)"/>, so the results are bit-identical on every platform, and the
/// operations around it are plain IEEE 754 double arithmetic in a fixed order (FR-CORE-111).
/// </summary>
public static class SrgbTransfer
{
    private const double DecodeThreshold = 0.04045;
    private const double EncodeThreshold = 0.0031308;
    private const double LinearSlope = 12.92;
    private const double Offset = 0.055;
    private const double Scale = 1.055;
    private const double Gamma = 2.4;
    private const double InverseGamma = 1.0 / 2.4;

    /// <summary>Converts a gamma-encoded sRGB component to linear light.</summary>
    /// <param name="encoded">
    /// The encoded component. It is clamped to [0, 1] first, and NaN counts as 0, so the result is always a finite number
    /// in [0, 1]. Exactly 0 and exactly 1 map to themselves.
    /// </param>
    /// <returns>The linear-light component in [0, 1].</returns>
    public static double Decode(double encoded)
    {
        double c = Clamp01(encoded);
        if (c <= DecodeThreshold)
        {
            return c / LinearSlope;
        }

        if (c >= 1.0)
        {
            return 1.0;
        }

        return Clamp01(DeterministicMath.Pow((c + Offset) / Scale, Gamma));
    }

    /// <summary>Converts a linear-light component to a gamma-encoded sRGB component.</summary>
    /// <param name="linear">
    /// The linear component. It is clamped to [0, 1], and NaN counts as 0, so the result is always a finite number in
    /// [0, 1]. Exactly 0 and exactly 1 map to themselves.
    /// </param>
    /// <returns>The encoded component in [0, 1].</returns>
    public static double Encode(double linear)
    {
        double l = Clamp01(linear);
        if (l <= EncodeThreshold)
        {
            return LinearSlope * l;
        }

        if (l >= 1.0)
        {
            return 1.0;
        }

        return Clamp01((Scale * DeterministicMath.Pow(l, InverseGamma)) - Offset);
    }

    private static double Clamp01(double value)
    {
        if (!(value > 0.0))
        {
            return 0.0;
        }

        return value > 1.0 ? 1.0 : value;
    }
}
