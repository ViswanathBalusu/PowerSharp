// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Layers;

/// <summary>Tells which channel of the rendered mask sub-list a <see cref="SoftMask"/> takes its values from (FR-DLS-042).</summary>
/// <remarks>The numeric values are stable; they are stored in the binary encoding of the display list.</remarks>
public enum SoftMaskKind
{
    /// <summary>The mask value is the alpha of the rendered sub-list.</summary>
    Alpha = 0,

    /// <summary>The mask value is the luminance of the rendered sub-list composited on the backdrop color of the mask, times its alpha.</summary>
    Luminosity = 1,
}
