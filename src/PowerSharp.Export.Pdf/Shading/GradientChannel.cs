// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Pdf.Shading;

/// <summary>
/// What <see cref="GradientFillWriter.TryFill"/> paints of a gradient: its colors under the soft mask of its alphas, or one of the two alone
/// for a caller that paints several gradients under one soft mask (<see cref="AlphaGradientWriter.TryGetPaintedMaskState{TState}"/>).
/// </summary>
internal enum GradientChannel
{
    /// <summary>The colors, under a soft mask of the alphas when a stop alpha is below 1 (spec 27 section 6.5 step 2).</summary>
    ColorAndAlpha,

    /// <summary>The colors alone, opaque whatever the stop alphas: the color shading, or the opaque color of a gradient painted as a solid color.</summary>
    Color,

    /// <summary>The alphas alone, as opaque gray: the DeviceGray alpha shading, or the gray of the alpha of a gradient painted as a solid color.</summary>
    Alpha,
}
