// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;

namespace PowerSharp.Formats.Odf.Tables;

/// <summary>The styles of <c>draw:hatch</c>.</summary>
internal enum OdfHatchStyle
{
    /// <summary>One set of lines.</summary>
    Single = 0,

    /// <summary>Two sets at a right angle.</summary>
    Double = 1,

    /// <summary>Two sets at a right angle and one between them.</summary>
    Triple = 2,
}

/// <summary>How close the lines of a hatch are.</summary>
internal enum OdfHatchDensity
{
    /// <summary>At most 0.1 mm apart.</summary>
    Dense = 0,

    /// <summary>At most 0.5 mm apart.</summary>
    Regular = 1,

    /// <summary>Further apart.</summary>
    Sparse = 2,
}

/// <summary>The hatch rows of table 5.5 of spec 23: which preset pattern is nearest to a hatch, and the hatch that a pattern is written as.</summary>
internal static class HatchPatternTable
{
    // The columns are the density classes; the rows are 0, 45, 90 and 135 degrees counterclockwise.
    private static readonly PresetPattern[,] s_single =
    {
        { PresetPattern.DarkHorizontal, PresetPattern.Horizontal, PresetPattern.LightHorizontal },
        { PresetPattern.DarkUpwardDiagonal, PresetPattern.UpwardDiagonal, PresetPattern.LightUpwardDiagonal },
        { PresetPattern.DarkVertical, PresetPattern.Vertical, PresetPattern.LightVertical },
        { PresetPattern.DarkDownwardDiagonal, PresetPattern.DownwardDiagonal, PresetPattern.LightDownwardDiagonal },
    };

    private static readonly PresetPattern[] s_double = [PresetPattern.SmallGrid, PresetPattern.Cross, PresetPattern.LargeGrid];

    // The distances that the reverse lookup gives: one inside each class.
    private static readonly Length[] s_distances = [Length.FromHundredthsOfMillimeter(10), Length.FromHundredthsOfMillimeter(50), Length.FromHundredthsOfMillimeter(100)];

    /// <summary>Gets the class of a distance between lines.</summary>
    /// <param name="distance">The distance.</param>
    /// <returns>The class.</returns>
    public static OdfHatchDensity DensityOf(Length distance)
    {
        return distance <= s_distances[0] ? OdfHatchDensity.Dense : distance <= s_distances[1] ? OdfHatchDensity.Regular : OdfHatchDensity.Sparse;
    }

    /// <summary>Gets the nearest pattern.</summary>
    /// <param name="style">The style.</param>
    /// <param name="angle">The angle of the first set of lines, counterclockwise from horizontal.</param>
    /// <param name="density">The density.</param>
    /// <returns>The pattern.</returns>
    public static PresetPattern Find(OdfHatchStyle style, Angle angle, OdfHatchDensity density)
    {
        // Lines look the same after half a turn, so the nearest eighth is counted modulo four.
        const int Eighth = Angle.FullCircleUnits / 8;
        int eighth = (angle.Normalize().Units + (Eighth / 2)) / Eighth % 4;
        return style switch
        {
            OdfHatchStyle.Single => s_single[eighth, (int)density],
            OdfHatchStyle.Double when eighth % 2 == 0 => s_double[(int)density],
            _ => PresetPattern.DiagonalCross,
        };
    }

    /// <summary>Gets the hatch that a pattern of the table is written as.</summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="style">The style.</param>
    /// <param name="angle">The angle.</param>
    /// <param name="distance">The distance between the lines.</param>
    /// <returns><see langword="true"/> when the table has the pattern.</returns>
    public static bool TryGetHatch(PresetPattern pattern, out OdfHatchStyle style, out Angle angle, out Length distance)
    {
        style = OdfHatchStyle.Single;
        for (int row = 0; row < s_single.GetLength(0); row++)
        {
            for (int column = 0; column < s_single.GetLength(1); column++)
            {
                if (s_single[row, column] == pattern)
                {
                    angle = new Angle(row * (Angle.FullCircleUnits / 8));
                    distance = s_distances[column];
                    return true;
                }
            }
        }

        style = OdfHatchStyle.Double;
        int grid = Array.IndexOf(s_double, pattern);
        if (grid >= 0)
        {
            angle = Angle.Zero;
            distance = s_distances[grid];
            return true;
        }

        angle = new Angle(Angle.FullCircleUnits / 8);
        distance = s_distances[1];
        return pattern == PresetPattern.DiagonalCross;
    }
}
