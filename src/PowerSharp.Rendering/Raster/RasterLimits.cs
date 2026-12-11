// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable PSR003 // The effect radius is a float length in points, like the lengths of the display list (spec 03 section 4.5, IR-DLS-008), not a Length value.

using System;
using PowerSharp.Primitives.Limits;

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
/// The defaults are the <c>Server</c> preset values of the limit catalog of spec 05 section 8.1, which is where <see cref="From"/>
/// reads them. The output-size limits (<see cref="MaxRenderPixels"/>, <see cref="MaxRenderDimension"/>) are enforced before a
/// surface is allocated by <c>SurfaceSizePolicy</c> (FR-RAS-022); the action that applies when one is exceeded, <c>Fail</c> or
/// <c>Clamp</c>, is not part of this view: it comes from the <c>ResourceLimits</c> of the operation's budget.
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

    /// <summary>
    /// Reads the raster limits from the resource limits of an operation (FR-RAS-380): the catalog limits <c>MaxRenderPixels</c>,
    /// <c>MaxRasterIslandPixels</c>, <c>MaxRenderDimension</c>, <c>MaxRasterLayerDepth</c>, <c>MaxRasterLayerPixels</c> and
    /// <c>MaxEffectRadiusPoints</c>.
    /// </summary>
    /// <remarks>
    /// <c>MemoryBudgetBytes</c> is not a member of the view: the pooled surfaces are charged to it by the budget itself. An effect radius
    /// above the largest finite <see cref="float"/> becomes <see cref="float.MaxValue"/>.
    /// </remarks>
    /// <param name="limits">The resource limits.</param>
    /// <returns>The raster limits with the values of <paramref name="limits"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
    public static RasterLimits From(ResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        double radius = limits.MaxEffectRadiusPoints;
        return new RasterLimits(
            limits.MaxRenderPixels,
            limits.MaxRenderDimension,
            limits.MaxRasterIslandPixels,
            limits.MaxRasterLayerDepth,
            limits.MaxRasterLayerPixels,
            radius >= float.MaxValue ? float.MaxValue : (float)radius);
    }
}
