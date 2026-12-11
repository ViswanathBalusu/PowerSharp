// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// The hairline policy of spec 03 (section 4.4, section 6.3, FR-DLS-028): a stroke of width 0 is a hairline, which every
/// backend draws one device pixel wide whatever the transform, and which the shared stroker never turns into an outline.
/// </summary>
/// <remarks>
/// <para>
/// A hairline is defined in device space, not in user space: its width does not scale with the transform of the drawing
/// command. Rasterizers draw it directly as a one-pixel line with antialiased coverage; vector backends write their native
/// hairline (PDF line width 0, SVG <c>vector-effect="non-scaling-stroke"</c> with width 1 device unit). Everything else in the
/// style still applies: caps and joins have no visible extent at one pixel, and dashes are measured in user space.
/// </para>
/// <para>
/// Code that has to work in user space, such as hit testing, converts the device width to a user-space width with
/// <see cref="UserSpaceWidth(Matrix3x2)"/>.
/// </para>
/// </remarks>
[SuppressMessage(
    "PowerSharp.Api",
    "PSR003",
    Justification = "Display-list lengths are float points in the user space of the drawing command (spec 03 section 3, IR-DLS-008); Length is the model unit type, not the drawing contract's.")]
public static class Hairline
{
    /// <summary>The width, in device pixels, at which backends draw a hairline: one pixel.</summary>
    public const float DeviceWidth = 1f;

    /// <summary>Tells whether a stroke style is a hairline.</summary>
    /// <param name="style">The style to examine.</param>
    /// <returns><see langword="true"/> when the width of the style is 0, which backends draw <see cref="DeviceWidth"/> device pixel wide.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    public static bool IsHairline(StrokeStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return style.Width == 0f;
    }

    /// <summary>Gets the width in user space that one device pixel covers under a transform.</summary>
    /// <param name="transform">The transform from user space to device space.</param>
    /// <returns>
    /// <see cref="DeviceWidth"/> divided by the scale of the transform, taken as the square root of the absolute determinant of its
    /// linear part, which is exact for uniform scales and rotations and the geometric mean for anisotropic ones. A singular or
    /// non-finite matrix returns <see cref="DeviceWidth"/> unchanged.
    /// </returns>
    public static float UserSpaceWidth(Matrix3x2 transform)
    {
        double determinant = ((double)transform.M11 * transform.M22) - ((double)transform.M12 * transform.M21);
        double scale = Math.Sqrt(Math.Abs(determinant));
        if (!(scale > 0.0) || double.IsInfinity(scale))
        {
            return DeviceWidth;
        }

        float width = (float)(DeviceWidth / scale);
        return width > 0f && float.IsFinite(width) ? width : DeviceWidth;
    }
}
