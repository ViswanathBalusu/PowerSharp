// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Graphics.Testing.Parity;

/// <summary>The scales of the parity tests (RR-TST-004, T36.07.04): the second one shows differences below one pixel of the first.</summary>
public static class ParityScales
{
    /// <summary>The resolution of scale 1.</summary>
    public const float BaseDpi = 96;

    /// <summary>Gets the scales.</summary>
    public static IReadOnlyList<int> All { get; } = [1, 2];

    /// <summary>Gets the resolution of a scale.</summary>
    /// <param name="scale">The scale.</param>
    /// <returns>The resolution in dots per inch.</returns>
    public static float Dpi(int scale)
    {
        return BaseDpi * scale;
    }
}
