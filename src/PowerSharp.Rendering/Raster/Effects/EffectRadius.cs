// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable PSR003 // Effect radii are float points of the display list (spec 03 section 4.5, IR-DLS-008), not Length values.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Rendering.Raster.Strokes;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>
/// Converts the radius of an effect from page points to device pixels and enforces <see cref="RasterLimits.MaxEffectRadiusPoints"/>
/// (spec 25 sections 6.7 and 8, FR-RAS-239, FR-RAS-380, T25.05.06).
/// </summary>
/// <remarks>
/// <para>
/// <b>Scale.</b> An effect radius is a length in the space of its <c>PushLayer</c> command (spec 03 section 4.5). Its device length is the
/// radius × √|det M|, where M is the 2 × 2 part of the current transform at <c>PopLayer</c> (<see cref="ThinStrokePolicy.DeviceScale"/>):
/// the geometric mean of the axis scales, the scale itself for a uniform scale or a rotation. Transforms are scoped, so the transform at
/// <c>PopLayer</c> is the one of <c>PushLayer</c>, moved to the origin of the layer surface by a translation that does not change the scale.
/// </para>
/// <para>
/// <b>Limits.</b> A radius above <see cref="RasterLimits.MaxEffectRadiusPoints"/> is clamped to it with <c>PS2502</c>, which is the same as
/// clamping the device radius to the limit converted to device pixels. A device radius above <see cref="MaxDeviceRadius"/>
/// (2^16 pixels, twice the largest surface side of the default limits) is clamped to it with <c>PS2502</c> as well, so that the
/// kernels and their line buffers stay bounded whatever the transform; such a blur is wider than any surface and its result differs from
/// the unclamped one only by its tiny residue. A radius that is 0, negative or not a number is 0: the effect is the identity.
/// </para>
/// </remarks>
internal static class EffectRadius
{
    /// <summary>The largest device radius in pixels that an effect is rendered with: 2^16.</summary>
    internal const double MaxDeviceRadius = 65_536.0;

    /// <summary>Gives the device radius of an effect, clamping it to the limits with <c>PS2502</c>.</summary>
    /// <param name="context">The context of the render, whose current transform gives the scale.</param>
    /// <param name="radiusPoints">The radius of the effect in the space of its layer command.</param>
    /// <param name="effect">The name of the effect, for the diagnostic: for example <c>blur</c>.</param>
    /// <returns>The radius in device pixels, from 0 to <see cref="MaxDeviceRadius"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="effect"/> is <see langword="null"/>.</exception>
    internal static double ToDevicePixels(RenderContext context, float radiusPoints, string effect)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(effect);
        if (!(radiusPoints > 0f))
        {
            return 0.0;
        }

        double points = radiusPoints;
        float limit = context.Limits.MaxEffectRadiusPoints;
        if (points > limit)
        {
            Report(context, effect, nameof(RasterLimits.MaxEffectRadiusPoints), MessageText.Invariant(limit), MessageText.Invariant(radiusPoints));
            points = limit;
        }

        double scale = ThinStrokePolicy.DeviceScale(context.State.Transform);
        double device = points * scale;
        if (!(device > 0.0))
        {
            return 0.0;
        }

        if (device > MaxDeviceRadius)
        {
            Report(context, effect, "device radius", MessageText.Invariant(MaxDeviceRadius), MessageText.Invariant(device));
            return MaxDeviceRadius;
        }

        return device;
    }

    private static void Report(RenderContext context, string effect, string limit, string configured, string observed)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.RasterLayerLimitReached;
        DiagnosticsReporter reporter = context.Diagnostics;
        if (!reporter.IsEnabled(descriptor))
        {
            return;
        }

        int pageIndex = context.Page?.Info.Index ?? -1;
        reporter.Report(
            descriptor,
            context.Location,
            [
                new KeyValuePair<string, string>("limit", limit),
                new KeyValuePair<string, string>("configured", configured),
                new KeyValuePair<string, string>("observed", observed),
                new KeyValuePair<string, string>("effect", effect),
                new KeyValuePair<string, string>("command", MessageText.Invariant(context.CommandIndex)),
                new KeyValuePair<string, string>("action", "radius clamped"),
            ],
            deduplicationKey: string.Concat(MessageText.Invariant(pageIndex), "|PopLayer|", effect, "|", limit),
            elementRef: context.State.ElementRef);
    }
}
