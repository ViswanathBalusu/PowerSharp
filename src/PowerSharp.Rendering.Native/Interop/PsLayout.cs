// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Rendering.Native.Interop;

/// <summary>One line of the layout baseline: a struct (<see cref="Name"/> without a dot) or one of its fields.</summary>
internal readonly record struct PsLayoutEntry(string Name, int Offset, int Size);

/// <summary>The sizes and field offsets of the interop structs as this process lays them out, for StructLayoutTests.</summary>
internal static class PsLayout
{
    // SAFETY: only addresses of fields of a local struct are subtracted; nothing is read or written through them.
    internal static unsafe List<PsLayoutEntry> Describe()
    {
        var entries = new List<PsLayoutEntry>();
        PsSurfaceDesc vSurfaceDesc = default;
        entries.Add(new("PsSurfaceDesc", 0, sizeof(PsSurfaceDesc)));
        entries.Add(new("PsSurfaceDesc.pixels", (int)((byte*)&vSurfaceDesc.Pixels - (byte*)&vSurfaceDesc), sizeof(byte*)));
        entries.Add(new("PsSurfaceDesc.width", (int)((byte*)&vSurfaceDesc.Width - (byte*)&vSurfaceDesc), sizeof(uint)));
        entries.Add(new("PsSurfaceDesc.height", (int)((byte*)&vSurfaceDesc.Height - (byte*)&vSurfaceDesc), sizeof(uint)));
        entries.Add(new("PsSurfaceDesc.stride", (int)((byte*)&vSurfaceDesc.Stride - (byte*)&vSurfaceDesc), sizeof(nuint)));
        entries.Add(new("PsSurfaceDesc.format", (int)((byte*)&vSurfaceDesc.Format - (byte*)&vSurfaceDesc), sizeof(uint)));
        PsImageDesc vImageDesc = default;
        entries.Add(new("PsImageDesc", 0, sizeof(PsImageDesc)));
        entries.Add(new("PsImageDesc.pixels", (int)((byte*)&vImageDesc.Pixels - (byte*)&vImageDesc), sizeof(byte*)));
        entries.Add(new("PsImageDesc.width", (int)((byte*)&vImageDesc.Width - (byte*)&vImageDesc), sizeof(uint)));
        entries.Add(new("PsImageDesc.height", (int)((byte*)&vImageDesc.Height - (byte*)&vImageDesc), sizeof(uint)));
        entries.Add(new("PsImageDesc.stride", (int)((byte*)&vImageDesc.Stride - (byte*)&vImageDesc), sizeof(nuint)));
        entries.Add(new("PsImageDesc.format", (int)((byte*)&vImageDesc.Format - (byte*)&vImageDesc), sizeof(uint)));
        PsCallbacks vCallbacks = default;
        entries.Add(new("PsCallbacks", 0, sizeof(PsCallbacks)));
        entries.Add(new("PsCallbacks.size", (int)((byte*)&vCallbacks.Size - (byte*)&vCallbacks), sizeof(uint)));
        entries.Add(new("PsCallbacks.user", (int)((byte*)&vCallbacks.User - (byte*)&vCallbacks), sizeof(void*)));
        entries.Add(new("PsCallbacks.get_image", (int)((byte*)&vCallbacks.GetImage - (byte*)&vCallbacks), sizeof(delegate* unmanaged[Cdecl]<void*, uint, uint, uint, PsImageDesc*, PsStatus>)));
        entries.Add(new("PsCallbacks.release_image", (int)((byte*)&vCallbacks.ReleaseImage - (byte*)&vCallbacks), sizeof(delegate* unmanaged[Cdecl]<void*, uint, PsImageDesc*, void>)));
        entries.Add(new("PsCallbacks.get_glyph_outline", (int)((byte*)&vCallbacks.GetGlyphOutline - (byte*)&vCallbacks), sizeof(delegate* unmanaged[Cdecl]<void*, uint, PsPathSink*, PsStatus>)));
        entries.Add(new("PsCallbacks.cancel_flag", (int)((byte*)&vCallbacks.CancelFlag - (byte*)&vCallbacks), sizeof(int*)));
        PsContextOptions vContextOptions = default;
        entries.Add(new("PsContextOptions", 0, sizeof(PsContextOptions)));
        entries.Add(new("PsContextOptions.size", (int)((byte*)&vContextOptions.Size - (byte*)&vContextOptions), sizeof(uint)));
        entries.Add(new("PsContextOptions.max_threads", (int)((byte*)&vContextOptions.MaxThreads - (byte*)&vContextOptions), sizeof(uint)));
        entries.Add(new("PsContextOptions.max_pixels", (int)((byte*)&vContextOptions.MaxPixels - (byte*)&vContextOptions), sizeof(ulong)));
        entries.Add(new("PsContextOptions.max_layer_depth", (int)((byte*)&vContextOptions.MaxLayerDepth - (byte*)&vContextOptions), sizeof(uint)));
        entries.Add(new("PsContextOptions.max_layer_pixels", (int)((byte*)&vContextOptions.MaxLayerPixels - (byte*)&vContextOptions), sizeof(ulong)));
        entries.Add(new("PsContextOptions.max_island_pixels", (int)((byte*)&vContextOptions.MaxIslandPixels - (byte*)&vContextOptions), sizeof(ulong)));
        entries.Add(new("PsContextOptions.memory_budget_bytes", (int)((byte*)&vContextOptions.MemoryBudgetBytes - (byte*)&vContextOptions), sizeof(ulong)));
        entries.Add(new("PsContextOptions.max_effect_radius_px", (int)((byte*)&vContextOptions.MaxEffectRadiusPx - (byte*)&vContextOptions), sizeof(float)));
        entries.Add(new("PsContextOptions.simd_override", (int)((byte*)&vContextOptions.SimdOverride - (byte*)&vContextOptions), sizeof(uint)));
        entries.Add(new("PsContextOptions.max_display_list_commands", (int)((byte*)&vContextOptions.MaxDisplayListCommands - (byte*)&vContextOptions), sizeof(uint)));
        entries.Add(new("PsContextOptions.max_display_list_path_points", (int)((byte*)&vContextOptions.MaxDisplayListPathPoints - (byte*)&vContextOptions), sizeof(uint)));
        entries.Add(new("PsContextOptions.max_display_list_resources_per_kind", (int)((byte*)&vContextOptions.MaxDisplayListResourcesPerKind - (byte*)&vContextOptions), sizeof(uint)));
        entries.Add(new("PsContextOptions.max_sub_list_depth", (int)((byte*)&vContextOptions.MaxSubListDepth - (byte*)&vContextOptions), sizeof(uint)));
        PsRenderParams vRenderParams = default;
        entries.Add(new("PsRenderParams", 0, sizeof(PsRenderParams)));
        entries.Add(new("PsRenderParams.size", (int)((byte*)&vRenderParams.Size - (byte*)&vRenderParams), sizeof(uint)));
        entries.Add(new("PsRenderParams.flags", (int)((byte*)&vRenderParams.Flags - (byte*)&vRenderParams), sizeof(uint)));
        entries.Add(new("PsRenderParams.device_transform", (int)((byte*)vRenderParams.DeviceTransform - (byte*)&vRenderParams), 6 * sizeof(float)));
        entries.Add(new("PsRenderParams.interpolation_override", (int)((byte*)&vRenderParams.InterpolationOverride - (byte*)&vRenderParams), sizeof(uint)));
        PsIslandParams vIslandParams = default;
        entries.Add(new("PsIslandParams", 0, sizeof(PsIslandParams)));
        entries.Add(new("PsIslandParams.size", (int)((byte*)&vIslandParams.Size - (byte*)&vIslandParams), sizeof(uint)));
        entries.Add(new("PsIslandParams.flags", (int)((byte*)&vIslandParams.Flags - (byte*)&vIslandParams), sizeof(uint)));
        entries.Add(new("PsIslandParams.layer_command_index", (int)((byte*)&vIslandParams.LayerCommandIndex - (byte*)&vIslandParams), sizeof(int)));
        entries.Add(new("PsIslandParams.device_transform", (int)((byte*)vIslandParams.DeviceTransform - (byte*)&vIslandParams), 6 * sizeof(float)));
        PsRenderResult vRenderResult = default;
        entries.Add(new("PsRenderResult", 0, sizeof(PsRenderResult)));
        entries.Add(new("PsRenderResult.size", (int)((byte*)&vRenderResult.Size - (byte*)&vRenderResult), sizeof(uint)));
        entries.Add(new("PsRenderResult.degraded_flags", (int)((byte*)&vRenderResult.DegradedFlags - (byte*)&vRenderResult), sizeof(uint)));
        PsApi vApi = default;
        entries.Add(new("PsApi", 0, sizeof(PsApi)));
        entries.Add(new("PsApi.size", (int)((byte*)&vApi.Size - (byte*)&vApi), sizeof(uint)));
        entries.Add(new("PsApi.abi_major", (int)((byte*)&vApi.AbiMajor - (byte*)&vApi), sizeof(ushort)));
        entries.Add(new("PsApi.abi_minor", (int)((byte*)&vApi.AbiMinor - (byte*)&vApi), sizeof(ushort)));
        entries.Add(new("PsApi.display_list_major", (int)((byte*)&vApi.DisplayListMajor - (byte*)&vApi), sizeof(ushort)));
        entries.Add(new("PsApi.display_list_max_minor", (int)((byte*)&vApi.DisplayListMaxMinor - (byte*)&vApi), sizeof(ushort)));
        entries.Add(new("PsApi.version", (int)((byte*)&vApi.Version - (byte*)&vApi), sizeof(delegate* unmanaged[Cdecl]<byte*>)));
        entries.Add(new("PsApi.cpu_features", (int)((byte*)&vApi.CpuFeatures - (byte*)&vApi), sizeof(delegate* unmanaged[Cdecl]<ulong>)));
        entries.Add(new("PsApi.context_create", (int)((byte*)&vApi.ContextCreate - (byte*)&vApi), sizeof(delegate* unmanaged[Cdecl]<PsContextOptions*, PsContext**, PsStatus>)));
        entries.Add(new("PsApi.context_destroy", (int)((byte*)&vApi.ContextDestroy - (byte*)&vApi), sizeof(delegate* unmanaged[Cdecl]<PsContext*, void>)));
        entries.Add(new("PsApi.display_list_load", (int)((byte*)&vApi.DisplayListLoad - (byte*)&vApi), sizeof(delegate* unmanaged[Cdecl]<PsContext*, byte*, nuint, PsDisplayList**, PsStatus>)));
        entries.Add(new("PsApi.display_list_release", (int)((byte*)&vApi.DisplayListRelease - (byte*)&vApi), sizeof(delegate* unmanaged[Cdecl]<PsDisplayList*, void>)));
        entries.Add(new("PsApi.render_page", (int)((byte*)&vApi.RenderPage - (byte*)&vApi), sizeof(delegate* unmanaged[Cdecl]<PsContext*, PsDisplayList*, PsRenderParams*, PsCallbacks*, PsSurfaceDesc*, PsRenderResult*, PsStatus>)));
        entries.Add(new("PsApi.render_island", (int)((byte*)&vApi.RenderIsland - (byte*)&vApi), sizeof(delegate* unmanaged[Cdecl]<PsContext*, PsDisplayList*, PsIslandParams*, PsCallbacks*, PsSurfaceDesc*, PsRenderResult*, PsStatus>)));
        entries.Add(new("PsApi.resample", (int)((byte*)&vApi.Resample - (byte*)&vApi), sizeof(delegate* unmanaged[Cdecl]<PsContext*, PsImageDesc*, PsSurfaceDesc*, uint, PsStatus>)));
        entries.Add(new("PsApi.blur", (int)((byte*)&vApi.Blur - (byte*)&vApi), sizeof(delegate* unmanaged[Cdecl]<PsContext*, PsSurfaceDesc*, float, float, PsStatus>)));
        entries.Add(new("PsApi.last_error", (int)((byte*)&vApi.LastError - (byte*)&vApi), sizeof(delegate* unmanaged[Cdecl]<PsContext*, byte*, nuint, nuint>)));
        entries.Add(new("PsApi.path_sink_move_to", (int)((byte*)&vApi.PathSinkMoveTo - (byte*)&vApi), sizeof(delegate* unmanaged[Cdecl]<PsPathSink*, float, float, void>)));
        entries.Add(new("PsApi.path_sink_line_to", (int)((byte*)&vApi.PathSinkLineTo - (byte*)&vApi), sizeof(delegate* unmanaged[Cdecl]<PsPathSink*, float, float, void>)));
        entries.Add(new("PsApi.path_sink_quad_to", (int)((byte*)&vApi.PathSinkQuadTo - (byte*)&vApi), sizeof(delegate* unmanaged[Cdecl]<PsPathSink*, float, float, float, float, void>)));
        entries.Add(new("PsApi.path_sink_cubic_to", (int)((byte*)&vApi.PathSinkCubicTo - (byte*)&vApi), sizeof(delegate* unmanaged[Cdecl]<PsPathSink*, float, float, float, float, float, float, void>)));
        entries.Add(new("PsApi.path_sink_close", (int)((byte*)&vApi.PathSinkClose - (byte*)&vApi), sizeof(delegate* unmanaged[Cdecl]<PsPathSink*, void>)));
        return entries;
    }
}
