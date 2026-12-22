// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace PowerSharp.Rendering.Native.Interop;

/// <summary>
/// The function table that <c>ps_get_api</c> returns, ABI 1.0, in the order of the header. <c>RenderPage</c> and
/// <c>RenderIsland</c> refuse null parameters, callbacks and targets with <see cref="PsStatus.InvalidArgument"/>; only their result
/// may be null.
/// </summary>
// SAFETY: the pointers come from the library's immutable table and are called with the signatures of powersharp_render.h.
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct PsApi
{
    public uint Size;
    public ushort AbiMajor;
    public ushort AbiMinor;
    public ushort DisplayListMajor;
    public ushort DisplayListMaxMinor;
    public delegate* unmanaged[Cdecl]<byte*> Version;
    public delegate* unmanaged[Cdecl]<ulong> CpuFeatures;
    public delegate* unmanaged[Cdecl]<PsContextOptions*, PsContext**, PsStatus> ContextCreate;
    public delegate* unmanaged[Cdecl]<PsContext*, void> ContextDestroy;
    public delegate* unmanaged[Cdecl]<PsContext*, byte*, nuint, PsDisplayList**, PsStatus> DisplayListLoad;
    public delegate* unmanaged[Cdecl]<PsDisplayList*, void> DisplayListRelease;
    public delegate* unmanaged[Cdecl]<PsContext*, PsDisplayList*, PsRenderParams*, PsCallbacks*, PsSurfaceDesc*, PsRenderResult*, PsStatus> RenderPage;
    public delegate* unmanaged[Cdecl]<PsContext*, PsDisplayList*, PsIslandParams*, PsCallbacks*, PsSurfaceDesc*, PsRenderResult*, PsStatus> RenderIsland;
    public delegate* unmanaged[Cdecl]<PsContext*, PsImageDesc*, PsSurfaceDesc*, uint, PsStatus> Resample;
    public delegate* unmanaged[Cdecl]<PsContext*, PsSurfaceDesc*, float, float, PsStatus> Blur;
    public delegate* unmanaged[Cdecl]<PsContext*, byte*, nuint, nuint> LastError;
    public delegate* unmanaged[Cdecl]<PsPathSink*, float, float, void> PathSinkMoveTo;
    public delegate* unmanaged[Cdecl]<PsPathSink*, float, float, void> PathSinkLineTo;
    public delegate* unmanaged[Cdecl]<PsPathSink*, float, float, float, float, void> PathSinkQuadTo;
    public delegate* unmanaged[Cdecl]<PsPathSink*, float, float, float, float, float, float, void> PathSinkCubicTo;
    public delegate* unmanaged[Cdecl]<PsPathSink*, void> PathSinkClose;
}
