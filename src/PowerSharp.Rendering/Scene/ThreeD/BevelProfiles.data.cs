// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The cross sections of the bevel presets, authored by the PowerSharp team from measurements of renders of a team-made deck: how far the
/// surface tilts at a distance from the outer edge of the shape, in degrees. A positive tilt faces away from the shape, a negative one its middle.
/// </summary>
internal static class BevelProfiles
{
    /// <summary>The number of values of a profile. Value i is the tilt at (i + 0.75) / 60 of the width of the bevel.</summary>
    internal const int SampleCount = 60;

    // Method (T10.14.01). Squares with a matte bevel 60 points wide and 60 points high were rendered by PowerPoint 16.0 build 20625 (32-bit, Office
    // Home & Business 2019 retail) at 2 pixels per point, under the rig twoPt from the top and from the left. The lights of the rig are known
    // (LightRigPresets), so that the eight colors at one distance on the four sides give the tilt; it was found by least squares in steps of a quarter of a
    // degree. The root mean square residual is at most 1.2 of 255. Of two pixels one was taken, and values are rounded to half a degree.
    private static readonly double[][] s_profiles =
    [
        // RelaxedInset.
        [83, 78, 75.5, 72.5, 70, 68, 65.5, 63, 60.5, 59.5, 57.5, 56, 53, 52, 50.5, 49, 47, 45, 44, 42,
         40, 38.5, 37, 35, 34, 32.5, 31, 29.5, 28, 26.5, -48, -50.5, -50.5, -50.5, -50.5, -50.5, -50, -49.5, -49, -48,
         -47, -46, -44.5, -42, -40, -38, -35, -32, -29, -26, -22.5, -19, -16.5, -14, -10.5, -8, -6, -4, -2, 0],

        // Circle.
        [81, 75.5, 72, 69, 66, 64.5, 61.5, 60.5, 58.5, 57, 54.5, 53, 51.5, 50, 49, 47, 46, 44, 43, 42,
         41, 40, 38, 37, 35.5, 34.5, 33, 32, 31, 30, 29, 28, 27, 26, 24.5, 23, 22, 21.5, 20.5, 19.5,
         18.5, 17.5, 16.5, 16, 15, 13.5, 12, 11.5, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0],

        // Slope.
        [79, 78, 78, 78, 78, 78, 78, 75, 70, 63.5, 56, 48, 39, 31, 22.5, 17, 11, 8, 6, 4.5,
         3, 0.5, 0, 0, 0, 0, 0, 0, 0, 0, -2, -3.5, -5.5, -7.5, -9.5, -15.5, -20.5, -28, -36, -45,
         -53.5, -60.5, -68, -74, -77, -78, -78, -78, -78, -78, -78, -78, -70.5, -57, -45, -34.5, -25.5, -16, -7, -1],

        // Cross.
        [52.5, 41, 29.5, 19, 10, 0.5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
         0, 0, 0, 1, 11, 20, 31.5, 43, 57, 81.5, 54, 42, 31, 20, 11, 1, 0, 0, 0, 0,
         0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0],

        // Angle (measured 44.75 to 45).
        [45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45,
         45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45,
         45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45],

        // SoftRound.
        [85, 83, 81, 79.5, 77, 74.5, 70, 63, 41, -14.5, -37, -49.5, -56, -59, -60.5, -61, -61, -60.5, -59.5, -58,
         -57, -56, -55, -53.5, -52, -50.5, -49, -47, -46, -44, -42, -41, -39, -37.5, -36, -34, -32, -31, -29, -28,
         -26.5, -25, -23, -21, -20, -18.5, -17, -15, -14.5, -12.5, -11, -10, -8, -7.5, -6, -5, -3.5, -3, -2, -0.5],

        // Convex.
        [48, 34, 18.5, 12.5, 6, 1, 2.5, 5, 7.5, 10, 12, 13.5, 15, 17, 18.5, 21, 22, 24, 26, 27,
         29, 30, 31.5, 33, 34, 35.5, 36.5, 38, 39, 40, 41.5, 42.5, 43.5, 44.5, 45, 46, 47, 48, 49, 50,
         51, 52, 53, 54, 55.5, 57, 58, 59.5, 61, 62, 65, 67, 71, 83, 57, 39, 24.5, 14.5, 8, 1],

        // CoolSlant.
        [76, 71.5, 69, 68, 67, 67, 66, 65.5, 65.5, 65.5, 65, 65, 65, 65, 65, 64, 61, 58, 55.5, 52,
         48.5, 45, 41, 37, 33, 29, 25.5, 21, 17, 13, 10, 6.5, 3.5, 2, 0, 0, 0, 0, 0, 0,
         0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0],

        // Divot.
        [81, 77, 74, 72.5, 70.5, 68.5, 67, 65, 63, 62, 60, 58, 56, 53, 50, 47, 45, 43, 41, 39,
         37, 35, 33, 31, 29, 27, 24.5, 22, 20, 17.5, 15, 12, -29.5, 0, 0, 0, 0, 0, 0, 0,
         0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 72.5, 33, 26.5, 19, 12, 10, 7, 3.5, 1],

        // Riblet.
        [80, 74, 70.5, 68, 65, 62.5, 61, 60, 59, 57.5, 56, 54.5, 53.5, 53, 52, 51, 50, 49, 48, 47,
         46, 45, 45, 44, 43.5, 42, 41, 39.5, 37, 34.5, 31.5, 28, 25, 21, 17, 14.5, 11, 8, 6, 4,
         3, 1.5, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 6, 20, 54, 59.5, 32, 15, 8.5, 2],

        // HardEdge.
        [80, 79, 79, 79, 79, 79, 79, 79, 79, 77, 46, 25.5, 13.5, 7, 3, 0, 0, 0, 0, 0,
         0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, -2, -14, -39, -64,
         -51.5, -44, -39, -34, -30.5, -27, -24.5, -22, -19.5, -17, -15, -13, -11.5, -9, -8, -6, -4.5, -3, -2, -0.5],

        // ArtDeco.
        [71.5, 63, 57, 53, 48, 44, 41, 37, 33.5, 31, 27, 24, 21, 18, 15.5, 12, 9, 6.5, 3, 48,
         77, 71, 67, 64, 60, 57.5, 56, 53, 51, 49, 46.5, 44.5, 43, 41, 39, 37, 35.5, 34, 32, 31,
         29, 27.5, 26, 24, 22.5, 21, 19.5, 18, 16, 15, 14, 12, 11, 9, 7.5, 6, 4.5, 3, 2, 0],
    ];

    /// <summary>Gets the profile of a preset; <see cref="BevelPreset.Unknown"/> is drawn as the default, a circle.</summary>
    internal static ReadOnlySpan<double> Get(BevelPreset preset)
    {
        return s_profiles[(int)(preset == BevelPreset.Unknown ? BevelPreset.Circle : preset)];
    }
}
