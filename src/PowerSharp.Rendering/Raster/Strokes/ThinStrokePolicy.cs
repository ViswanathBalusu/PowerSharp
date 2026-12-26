// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Raster.Compositing;

namespace PowerSharp.Rendering.Raster.Strokes;

/// <summary>
/// Strokes thinner than one device pixel (spec 25 section 4.6, FR-RAS-112, T25.02.03): they are drawn one device pixel wide in their
/// full color, as PowerPoint 16.0 build 20625 draws lines of 0, 0.125, 0.25 and 0.5 pt at two pixels a point: all four look the same.
/// </summary>
/// <remarks>
/// <para>
/// <b>Device width.</b> The device width of a stroke is its width × √|det M|, where M is the 2 × 2 part of the current transform: the
/// geometric mean of the axis scales, which is the scale itself for a uniform scale or a rotation. It is computed in
/// <see cref="double"/> with correctly rounded operations, so that the switch is the same on every platform.
/// </para>
/// <para>
/// <b>Thin strokes.</b> A stroke whose device width is above 0 and below 1 is outlined with the user-space width 1 ÷ √|det M|
/// (<see cref="Hairline.UserSpaceWidth(Matrix3x2)"/>), one device pixel, keeping the caps, joins, miter limit and dashes of its
/// style. Without <see cref="s_keepsFullColor"/> the alpha of its paint is multiplied by the 8-bit factor round(device width × 255), halves
/// rounded up, which keeps the weight of the line instead. A device width of one pixel or more takes the normal outline path; a width of 0
/// is a hairline (T25.02.02).
/// </para>
/// </remarks>
internal static class ThinStrokePolicy
{
    // PowerPoint does not fade thin lines.
    private static readonly bool s_keepsFullColor = true;

    /// <summary>Gets the geometric mean of the axis scales of a transform: √|det M| of its 2 × 2 part.</summary>
    /// <param name="transform">The transform from user space to device space.</param>
    /// <returns>The scale; 0 for a singular matrix, and not finite when the determinant overflows or is not a number.</returns>
    internal static double DeviceScale(Matrix3x2 transform)
    {
        double determinant = ((double)transform.M11 * transform.M22) - ((double)transform.M12 * transform.M21);
        return Math.Sqrt(Math.Abs(determinant));
    }

    /// <summary>Gets the device width of a stroke: its width × √|det M|.</summary>
    /// <param name="width">The width of the stroke in user space.</param>
    /// <param name="transform">The transform from user space to device space.</param>
    /// <returns>The device width in pixels.</returns>
    internal static double DeviceWidth(float width, Matrix3x2 transform)
    {
        return width * DeviceScale(transform);
    }

    /// <summary>Tells whether a stroke is thin, and if so with which width it is outlined and by which factor its alpha is multiplied.</summary>
    /// <param name="width">The width of the stroke in user space; 0 (a hairline) is never thin.</param>
    /// <param name="transform">The transform from user space to device space.</param>
    /// <param name="outlineWidth">The user-space width of one device pixel, 1 ÷ √|det M|, when the result is <see langword="true"/>; otherwise <paramref name="width"/>.</param>
    /// <param name="alphaFactor">The factor for the alpha of the paint: 255, unless thin strokes fade.</param>
    /// <returns><see langword="true"/> when the device width is above 0 and below 1 pixel.</returns>
    internal static bool IsThin(float width, Matrix3x2 transform, out float outlineWidth, out byte alphaFactor)
    {
        outlineWidth = width;
        alphaFactor = 255;
        double deviceWidth = DeviceWidth(width, transform);
        if (!(deviceWidth > 0.0) || !(deviceWidth < 1.0))
        {
            return false;
        }

        outlineWidth = Hairline.UserSpaceWidth(transform);
        alphaFactor = s_keepsFullColor ? (byte)255 : AlphaFactor(deviceWidth);
        return true;
    }

    /// <summary>Gets the 8-bit factor of a device width: round(width × 255), halves rounded up, clamped to [0, 255].</summary>
    /// <param name="deviceWidth">The device width in pixels.</param>
    /// <returns>The factor.</returns>
    internal static byte AlphaFactor(double deviceWidth)
    {
        return (byte)Math.Floor((Math.Clamp(deviceWidth, 0.0, 1.0) * 255.0) + 0.5);
    }

    /// <summary>
    /// Multiplies the alpha factor of a thin stroke into a paint source: <c>div255(channel × factor)</c> on every premultiplied channel
    /// of a constant colour, and a shader whose pixels are scaled the same way.
    /// </summary>
    /// <param name="source">The source of the paint.</param>
    /// <param name="factor">The factor; 255 returns the source as it is.</param>
    /// <param name="kernels">The kernels that scale the pixels of a shader.</param>
    /// <returns>The scaled source.</returns>
    internal static SpanSource Scale(in SpanSource source, byte factor, SimdKernelSet kernels)
    {
        if (factor == 255)
        {
            return source;
        }

        if (source.Shader is { } shader)
        {
            return SpanSource.FromShader(new ScaledShader(shader, factor, kernels));
        }

        return SpanSource.Solid(
            Div255.Multiply(source.Red, factor),
            Div255.Multiply(source.Green, factor),
            Div255.Multiply(source.Blue, factor),
            Div255.Multiply(source.Alpha, factor));
    }

    // A shader whose premultiplied pixels are all multiplied by a factor.
    private sealed class ScaledShader(ISpanShader inner, byte factor, SimdKernelSet kernels) : ISpanShader
    {
        public bool IsOpaque => inner.IsOpaque && factor == 255;

        public void Shade(int x, int y, Span<byte> destination)
        {
            inner.Shade(x, y, destination);
            SpanKernels.Multiply(kernels, destination[..(destination.Length & ~3)], factor);
        }
    }
}
