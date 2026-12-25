// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Imaging;

/// <summary>
/// Tells whether a profile describes sRGB closely enough to skip the conversion (spec 14 FR-IMG-613): every XYZ value of its colorants
/// and of their sum, the white, is within 0.005 of that of sRGB in the D50 connection space, and every tone curve, taken through the
/// sRGB encoding, is within 0.005 of the identity.
/// </summary>
internal static class SrgbDetector
{
    private const double Tolerance = 0.005;
    private const int Samples = 1024;

    /// <summary>Tells whether an RGB matrix/TRC profile is equivalent to sRGB.</summary>
    internal static bool IsSrgb(IccProfile profile)
    {
        if (!profile.IsMatrixTrc)
        {
            return false;
        }

        double[] expected = MatrixTrcTransform.SrgbToConnectionSpace();
        IccXyz white = default;
        for (int i = 0; i < 3; i++)
        {
            IccXyz colorant = profile.Colorants![i];
            if (!IsNear(colorant, new IccXyz(expected[i], expected[3 + i], expected[6 + i])))
            {
                return false;
            }

            white = new IccXyz(white.X + colorant.X, white.Y + colorant.Y, white.Z + colorant.Z);
        }

        return IsNear(white, MatrixTrcTransform.D50) && Array.TrueForAll(profile.ColorCurves!, IsSrgbCurve);
    }

    /// <summary>Tells whether the values of a gray TRC profile are those of an sRGB gray.</summary>
    internal static bool IsSrgbGray(IccProfile profile)
    {
        return profile.IsGrayTrc && profile.ConnectionSpace == IccColorSpace.Xyz && IsSrgbCurve(profile.GrayCurve!);
    }

    private static bool IsNear(IccXyz value, IccXyz expected)
    {
        return Math.Abs(value.X - expected.X) <= Tolerance && Math.Abs(value.Y - expected.Y) <= Tolerance && Math.Abs(value.Z - expected.Z) <= Tolerance;
    }

    private static bool IsSrgbCurve(IccCurve curve)
    {
        for (int i = 0; i < Samples; i++)
        {
            float x = i / (float)(Samples - 1);
            if (Math.Abs(SrgbTransfer.Encode(curve.Evaluate(x)) - x) > Tolerance)
            {
                return false;
            }
        }

        return true;
    }
}
