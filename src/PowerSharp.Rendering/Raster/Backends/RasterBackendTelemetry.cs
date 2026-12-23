// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Rendering.Raster.Backends;

/// <summary>What the raster backends tell the telemetry of PowerSharp (FR-RAS-353, FR-ARC-085, T25.12.03).</summary>
internal static class RasterBackendTelemetry
{
    /// <summary>The span tag with the width in bits of the kernels that composited: 0 for scalar kernels and for a backend that does not say.</summary>
    internal const string SimdWidthTag = "powersharp.render.simd_width";

    /// <summary>Gets the token of a backend kind, <c>managed</c> or <c>native</c>.</summary>
    internal static string Token(RasterBackendKind kind)
    {
        return kind == RasterBackendKind.Native ? "native" : "managed";
    }

    /// <summary>Starts the span of rendering one page with an engine.</summary>
    /// <returns>The span, or <see langword="null"/> when nothing listens.</returns>
    internal static Activity? StartPage(int pageIndex, IRasterEngine engine)
    {
        Activity? activity = PowerSharpTelemetry.StartRenderPage(pageIndex, Token(engine.Kind));
        if (activity is { IsAllDataRequested: true })
        {
            _ = activity.SetTag(SimdWidthTag, engine is ManagedRasterEngine managed ? managed.Simd.Width : 0);
        }

        return activity;
    }

    /// <summary>Counts a render that used the managed backend although the native one was asked for, or was enabled and failed.</summary>
    internal static void Fallback(RasterBackendKind requested, bool supplied)
    {
        string kind = requested switch
        {
            RasterBackendKind.Native => "native",
            RasterBackendKind.Managed => "managed",
            _ => "auto",
        };
        PowerSharpTelemetry.AddNativeFallbacks(kind, supplied ? "unavailable" : "no_factory");
    }
}
