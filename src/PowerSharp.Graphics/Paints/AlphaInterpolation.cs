// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Paints;

/// <summary>
/// How the alpha component takes part when the stops of a gradient are interpolated (spec 03 section 4.3, FR-DLS-032).
/// </summary>
/// <remarks>The numeric values are stable; they are stored in the binary encoding. <see cref="Premultiplied"/> is zero because it is the default.</remarks>
public enum AlphaInterpolation
{
    /// <summary>The color components are multiplied by the alpha before they are interpolated, and divided again afterwards. The default.</summary>
    Premultiplied = 0,

    /// <summary>The color components and the alpha are interpolated independently.</summary>
    Straight = 1,
}
