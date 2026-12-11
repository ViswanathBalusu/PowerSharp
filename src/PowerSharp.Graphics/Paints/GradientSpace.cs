// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Paints;

/// <summary>
/// The color space in which the stops of a gradient are interpolated (spec 03 section 4.3, FR-DLS-032).
/// </summary>
/// <remarks>The numeric values are stable; they are stored in the binary encoding. <see cref="Srgb"/> is zero because it is the default.</remarks>
public enum GradientSpace
{
    /// <summary>Gamma-encoded sRGB, which is how PowerPoint blends stops. The default.</summary>
    Srgb = 0,

    /// <summary>Linear-light sRGB, for SVG and metafile sources that require it.</summary>
    LinearSrgb = 1,
}
