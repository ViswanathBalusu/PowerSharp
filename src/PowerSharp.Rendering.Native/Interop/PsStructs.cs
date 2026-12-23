// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The structs of native/include/powersharp_render.h (spec 26 section 3.2). Layouts are checked against
// native/crates/ps-abi-tests/baseline by StructLayoutTests through PsLayout.

using System.Runtime.InteropServices;

namespace PowerSharp.Rendering.Native.Interop;

/// <summary>Opaque context handle.</summary>
internal struct PsContext;

/// <summary>Opaque display-list handle.</summary>
internal struct PsDisplayList;

/// <summary>Opaque path sink of <c>get_glyph_outline</c>.</summary>
internal struct PsPathSink;

// SAFETY: pixels points at caller-owned, pinned memory of at least (height - 1) * stride + width * 4 bytes for one call.
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct PsSurfaceDesc
{
    public byte* Pixels;
    public uint Width;
    public uint Height;
    public nuint Stride;
    public uint Format;

    /// <summary>The address of the first pixel.</summary>
    internal readonly nint Address => (nint)Pixels;
}

// SAFETY: pixels stays pinned from get_image until release_image.
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct PsImageDesc
{
    public byte* Pixels;
    public uint Width;
    public uint Height;
    public nuint Stride;
    public uint Format;
}

/// <summary>The callbacks of one render call. The core refuses a null function pointer; only <see cref="CancelFlag"/> may be null.</summary>
// SAFETY: the function pointers are [UnmanagedCallersOnly] methods of this assembly and user and cancel_flag outlive the call.
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct PsCallbacks
{
    public uint Size;
    public void* User;
    public delegate* unmanaged[Cdecl]<void*, uint, uint, uint, PsImageDesc*, PsStatus> GetImage;
    public delegate* unmanaged[Cdecl]<void*, uint, PsImageDesc*, void> ReleaseImage;
    public delegate* unmanaged[Cdecl]<void*, uint, PsPathSink*, PsStatus> GetGlyphOutline;
    public int* CancelFlag;
}

/// <summary>The limits of a context; 0 selects the default of the core. <c>ContextOptions</c> fills it.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PsContextOptions
{
    public uint Size;
    public uint MaxThreads;
    public ulong MaxPixels;
    public uint MaxLayerDepth;
    public ulong MaxLayerPixels;
    public ulong MaxIslandPixels;
    public ulong MemoryBudgetBytes;
    public float MaxEffectRadiusPx;
    public uint SimdOverride;
    public uint MaxDisplayListCommands;
    public uint MaxDisplayListPathPoints;
    public uint MaxDisplayListResourcesPerKind;
    public uint MaxSubListDepth;
}

// SAFETY: a fixed-size buffer of six floats inside the struct; no pointer leaves it.
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct PsRenderParams
{
    public uint Size;
    public uint Flags;
    public fixed float DeviceTransform[6];
    public uint InterpolationOverride;

    /// <summary>A copy of the matrix, row by row.</summary>
    internal readonly float[] ReadDeviceTransform()
    {
        return MemoryMarshal.CreateReadOnlySpan(in DeviceTransform[0], 6).ToArray();
    }
}

// SAFETY: a fixed-size buffer of six floats inside the struct; no pointer leaves it.
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct PsIslandParams
{
    public uint Size;
    public uint Flags;
    public int LayerCommandIndex;
    public fixed float DeviceTransform[6];
}

[StructLayout(LayoutKind.Sequential)]
internal struct PsRenderResult
{
    public uint Size;
    public uint DegradedFlags;
}
