// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Images;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.Native.Rendering;

/// <summary>
/// One call of <c>render_page</c> or <c>render_island</c> (T26.04.05): its parameters in the terms of the core, and the handles, callbacks and
/// pixels that have to live as long as the call.
/// </summary>
internal static class NativeRenderCall
{
    /// <summary><c>PS_RENDER_ANTIALIAS</c>.</summary>
    internal const uint Antialias = 1u << 0;

    /// <summary><c>PS_RENDER_TRANSPARENT_BACKGROUND</c>: the commands inside background artifacts are left out.</summary>
    internal const uint TransparentBackground = 1u << 1;

    /// <summary><c>PS_ISLAND_INCLUDE_BACKDROP</c>.</summary>
    internal const uint IncludeBackdrop = 1u << 0;

    /// <summary>The <c>layer_command_index</c> of a whole page.</summary>
    internal const int WholePage = -1;

    /// <summary>Gets the parameters of a page. The background colour is on the target already, so the core never draws it.</summary>
    // SAFETY: the matrix is written into the fixed buffer of a local struct, six floats of six.
    internal static unsafe PsRenderParams PageParameters(RasterDrawParameters parameters)
    {
        PsRenderParams native = new()
        {
            Size = (uint)sizeof(PsRenderParams),
            Flags = (parameters.Antialias ? Antialias : 0) | (parameters.SkipBackgroundArtifacts ? TransparentBackground : 0),
            InterpolationOverride = InterpolationOverride(parameters.InterpolationOverride),
        };
        Write(parameters.DeviceTransform, new Span<float>(native.DeviceTransform, 6));
        return native;
    }

    /// <summary>Gets the parameters of an island.</summary>
    // SAFETY: as in PageParameters.
    internal static unsafe PsIslandParams IslandParameters(Matrix3x2 device, int layerCommand, bool includeBackdrop)
    {
        PsIslandParams native = new()
        {
            Size = (uint)sizeof(PsIslandParams),
            Flags = includeBackdrop ? IncludeBackdrop : 0,
            LayerCommandIndex = layerCommand,
        };
        Write(device, new Span<float>(native.DeviceTransform, 6));
        return native;
    }

    /// <summary>Draws a page into a surface.</summary>
    internal static PsStatus RenderPage(INativeRenderApi api, NativeContext context, NativeListHandle list, in PsRenderParams parameters, RenderCallState state, PsSurfaceDesc target)
    {
        bool added = false;
        try
        {
            // The list stays loaded for the call although its display list may be collected on another thread.
            list.DangerousAddRef(ref added);
            return api.RenderPage(context.Handle, list.DangerousGetHandle(), parameters, state, target);
        }
        finally
        {
            if (added)
            {
                list.DangerousRelease();
            }

            GC.KeepAlive(state);
        }
    }

    /// <summary>Draws an island into a surface.</summary>
    internal static PsStatus RenderIsland(INativeRenderApi api, NativeContext context, NativeListHandle list, in PsIslandParams parameters, RenderCallState state, PsSurfaceDesc target)
    {
        bool added = false;
        try
        {
            list.DangerousAddRef(ref added);
            return api.RenderIsland(context.Handle, list.DangerousGetHandle(), parameters, state, target);
        }
        finally
        {
            if (added)
            {
                list.DangerousRelease();
            }

            GC.KeepAlive(state);
        }
    }

    // 0 keeps the interpolation of each image; the others are 1 more than the value of the enum.
    private static uint InterpolationOverride(ImageInterpolation? interpolation)
    {
        return interpolation is { } value ? 1 + (uint)value : 0;
    }

    private static void Write(Matrix3x2 matrix, Span<float> target)
    {
        target[0] = matrix.M11;
        target[1] = matrix.M12;
        target[2] = matrix.M21;
        target[3] = matrix.M22;
        target[4] = matrix.M31;
        target[5] = matrix.M32;
    }
}
