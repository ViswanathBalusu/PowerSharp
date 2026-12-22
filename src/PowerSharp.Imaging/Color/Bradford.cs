// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging;

/// <summary>
/// The linearized Bradford chromatic adaptation of ICC.1:2022 annex E, and the 3 × 3 matrix arithmetic that the matrix/TRC transform
/// needs. Matrices are nine values, row by row.
/// </summary>
internal static class Bradford
{
    // Equation E.1.
    private static readonly double[] s_cone = [0.8951, 0.2664, -0.1614, -0.7502, 1.7135, 0.0367, 0.0389, -0.0685, 1.0296];

    /// <summary>Returns the matrix that adapts XYZ values from one white point to another (equations E.2 to E.4).</summary>
    internal static double[] Adaptation(IccXyz source, IccXyz destination)
    {
        double[] ratio = new double[9];
        for (int row = 0; row < 3; row++)
        {
            double from = (s_cone[row * 3] * source.X) + (s_cone[(row * 3) + 1] * source.Y) + (s_cone[(row * 3) + 2] * source.Z);
            double to = (s_cone[row * 3] * destination.X) + (s_cone[(row * 3) + 1] * destination.Y) + (s_cone[(row * 3) + 2] * destination.Z);
            ratio[row * 4] = to / from;
        }

        return Multiply(Invert(s_cone), Multiply(ratio, s_cone));
    }

    /// <summary>Returns the product of two matrices.</summary>
    internal static double[] Multiply(ReadOnlySpan<double> a, ReadOnlySpan<double> b)
    {
        double[] product = new double[9];
        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                product[(row * 3) + column] = (a[row * 3] * b[column]) + (a[(row * 3) + 1] * b[3 + column]) + (a[(row * 3) + 2] * b[6 + column]);
            }
        }

        return product;
    }

    /// <summary>Returns the inverse of a matrix that has one.</summary>
    internal static double[] Invert(ReadOnlySpan<double> m)
    {
        double a = (m[4] * m[8]) - (m[5] * m[7]);
        double b = (m[5] * m[6]) - (m[3] * m[8]);
        double c = (m[3] * m[7]) - (m[4] * m[6]);
        double determinant = (m[0] * a) + (m[1] * b) + (m[2] * c);
        return
        [
            a / determinant,
            ((m[2] * m[7]) - (m[1] * m[8])) / determinant,
            ((m[1] * m[5]) - (m[2] * m[4])) / determinant,
            b / determinant,
            ((m[0] * m[8]) - (m[2] * m[6])) / determinant,
            ((m[2] * m[3]) - (m[0] * m[5])) / determinant,
            c / determinant,
            ((m[1] * m[6]) - (m[0] * m[7])) / determinant,
            ((m[0] * m[4]) - (m[1] * m[3])) / determinant,
        ];
    }
}
