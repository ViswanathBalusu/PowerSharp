// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Imaging;

/// <summary>What the effects need besides the pixels (spec 14 section 6.13.3).</summary>
/// <param name="ColorChangeTolerance">The tolerance of <c>clrChange</c> per 8-bit channel.</param>
/// <param name="BlurPixelsPerPoint">The pixels of the source per point of the displayed image, or <see langword="null"/> to leave blur out.</param>
/// <param name="OverlayPaint">Gives the paint of a fill overlay over the given number of pixels, or <see langword="null"/> to leave overlays out.</param>
/// <param name="Limits">The limits that a grown or painted image keeps.</param>
internal sealed record EffectContext(int ColorChangeTolerance, float? BlurPixelsPerPoint, Func<PaintId, Size2I, RasterImage?>? OverlayPaint, ImageLimits Limits)
{
    /// <summary>Gets a context without blur and fill overlay.</summary>
    internal static EffectContext None { get; } = new(0, null, null, ImageLimits.Default);
}
