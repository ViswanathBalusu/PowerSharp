// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Formats.Ppt.Tables;

/// <summary>
/// The contrast of pictures (spec 22 section 6.5, T22.11.04). The binary format states a gain, the model a share of the way to black and white or to
/// gray. PowerPoint converts a gain g up to 1 to g − 1 and a greater one to 1 − 1 ÷ g; 21 measured points lie on this curve.
/// </summary>
internal static class ContrastCurve
{
    private const int Neutral = 0x10000;

    /// <summary>Converts <c>pictureContrast</c> to the contrast of the model.</summary>
    /// <param name="value">The gain in 16.16; a negative one counts as 0.</param>
    /// <returns>The contrast, −100% to 100%.</returns>
    internal static Ratio ToModel(int value)
    {
        // PowerPoint stores the greatest number for 100%.
        if (value == int.MaxValue)
        {
            return Ratio.One;
        }

        double gain = Math.Max(value, 0) / (double)Neutral;
        double contrast = gain <= 1 ? gain - 1 : 1 - (1 / gain);
        return new Ratio((int)Math.Round(contrast * Ratio.UnitsPerWhole, MidpointRounding.AwayFromZero));
    }

    /// <summary>Converts the contrast of the model to <c>pictureContrast</c>.</summary>
    /// <param name="contrast">The contrast; a value outside −100% to 100% is clamped.</param>
    /// <returns>The gain in 16.16; the greatest value for 100%.</returns>
    internal static int FromModel(Ratio contrast)
    {
        double share = Math.Clamp(contrast.Units / (double)Ratio.UnitsPerWhole, -1, 1);
        double gain = share <= 0 ? share + 1 : 1 / (1 - share);
        return gain * Neutral >= int.MaxValue ? int.MaxValue : (int)Math.Round(gain * Neutral, MidpointRounding.AwayFromZero);
    }
}
