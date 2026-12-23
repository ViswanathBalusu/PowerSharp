// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Lint.Color;

/// <summary>
/// How colors look to a viewer without the long-wave or the medium-wave cones: the matrices for severity 1.0 of G. M. Machado, M. M. Oliveira and
/// L. A. F. Fernandes, "A Physiologically-based Model for Simulation of Color Vision Deficiency", IEEE TVCG 15 (2009), on linear sRGB (T17.25.03).
/// </summary>
internal sealed class ColorVisionDeficiency
{
    private readonly double[] _matrix;

    private ColorVisionDeficiency(string name, params double[] matrix)
    {
        Name = name;
        _matrix = matrix;
    }

    internal static ColorVisionDeficiency Protanopia { get; } = new(
        "protanopia",
        0.152286, 1.052583, -0.204868,
        0.114503, 0.786281, 0.099216,
        -0.003882, -0.048116, 1.051998);

    internal static ColorVisionDeficiency Deuteranopia { get; } = new(
        "deuteranopia",
        0.367322, 0.860646, -0.227968,
        0.280085, 0.672501, 0.047413,
        -0.011820, 0.042940, 0.968881);

    internal static IReadOnlyList<ColorVisionDeficiency> All { get; } = [Protanopia, Deuteranopia];

    /// <summary>Gets the name for messages.</summary>
    internal string Name { get; }

    /// <summary>Gets a color as it looks to such a viewer.</summary>
    internal LabColor Simulate(ColorF color)
    {
        (double r, double g, double b) = (LabColor.ToLinear(color.R), LabColor.ToLinear(color.G), LabColor.ToLinear(color.B));
        return LabColor.FromLinear(Row(0), Row(3), Row(6));

        double Row(int at)
        {
            return Math.Clamp((_matrix[at] * r) + (_matrix[at + 1] * g) + (_matrix[at + 2] * b), 0, 1);
        }
    }
}
