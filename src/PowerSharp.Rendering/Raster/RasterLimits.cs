// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable PSR003 // The effect radius is a float length in points, like the lengths of the display list (spec 03 section 4.5, IR-DLS-008), not a Length value.

namespace PowerSharp.Rendering.Raster;

/// <summary>
/// The limits that the managed rasterizer enforces: the view of the resource limits of spec 05 that spec 25 section 8 names
/// (FR-RAS-380).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. A limit of 0 is allowed and refuses everything that it limits;
/// a negative limit is invalid (<see cref="RasterBackendOptions.Validate"/>).
/// </para>
/// <para>
/// This type carries the values only. The enforcement and the mapping from <c>ResourceLimits</c> are added with the output-size policy
/// (T25.08.05).
/// </para>
/// </remarks>
/// <param name="MaxRenderPixels">The most pixels that one output surface may have: 268,435,456 (256 Mi) by default.</param>
/// <param name="MaxRenderDimension">The longest side in pixels that one output surface may have: 32,768 by default.</param>
/// <param name="MaxRasterIslandPixels">The most pixels that one raster island may have: 67,108,864 (64 Mi) by default.</param>
/// <param name="MaxRasterLayerDepth">The deepest nesting of layers and sub-lists that is drawn with effects: 64 by default.</param>
/// <param name="MaxRasterLayerPixels">The most pixels that all live layer surfaces of one render may have together: 1,073,741,824 (1 Gi) by default.</param>
/// <param name="MaxEffectRadiusPoints">The largest blur, glow or shadow radius in points: 500 by default.</param>
public sealed record RasterLimits(
    long MaxRenderPixels = 268_435_456,
    int MaxRenderDimension = 32_768,
    long MaxRasterIslandPixels = 67_108_864,
    int MaxRasterLayerDepth = 64,
    long MaxRasterLayerPixels = 1_073_741_824,
    float MaxEffectRadiusPoints = 500)
{
    /// <summary>Gets the limits with every member at its default.</summary>
    public static RasterLimits Default { get; } = new();
}
