// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging;

/// <summary>
/// The reconstruction filter of a resampling (spec 14 section 6.11.2, FR-IMG-581). Every filter but <see cref="Nearest"/> is separable,
/// is widened by the reduction factor when it downsamples, and runs on premultiplied pixels with fixed-point weights.
/// </summary>
public enum ResampleFilter
{
    /// <summary>
    /// Point sampling: each output pixel copies the source pixel under its centre, <c>⌊(i + 0.5) × n_in ÷ n_out⌋</c>, without any
    /// arithmetic, so that every pixel format, palette indices included, keeps its exact values.
    /// </summary>
    Nearest,

    /// <summary>The box filter: 1 for <c>|x| &lt; 0.5</c>, radius 0.5; the average of the covered pixels when downsampling.</summary>
    Box,

    /// <summary>The triangle (tent, bilinear) filter: <c>1 - |x|</c>, radius 1.</summary>
    Triangle,

    /// <summary>The Catmull–Rom cubic: the Mitchell–Netravali family with <c>(B, C) = (0, 0.5)</c>, radius 2; interpolating.</summary>
    CatmullRom,

    /// <summary>The Mitchell–Netravali cubic with <c>(B, C) = (1/3, 1/3)</c>, radius 2; smooths slightly, so it is not interpolating.</summary>
    MitchellNetravali,

    /// <summary>The Lanczos filter with three lobes: <c>sinc(x) sinc(x ÷ 3)</c> for <c>|x| &lt; 3</c>, radius 3; the default.</summary>
    Lanczos3,
}
