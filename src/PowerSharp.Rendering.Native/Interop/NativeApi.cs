// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using PowerSharp.Rendering.Native.Loading;
using PowerSharp.Rendering.Native.Rendering;

namespace PowerSharp.Rendering.Native.Interop;

/// <summary>The function table of a loaded native core, copied into a managed object after the ABI negotiation.</summary>
internal sealed class NativeApi : INativeListStore
{
    /// <summary>The ABI major this binding speaks.</summary>
    internal const ushort AbiMajorVersion = 1;

    /// <summary>The lowest ABI minor this binding needs.</summary>
    internal const ushort MinAbiMinorVersion = 0;

    private readonly PsApi _table;

    private NativeApi(in PsApi table, string version)
    {
        _table = table;
        LibraryVersion = version;
    }

    /// <summary>The <c>version()</c> string of the library.</summary>
    internal string LibraryVersion { get; }

    internal int AbiMajor => _table.AbiMajor;

    internal int AbiMinor => _table.AbiMinor;

    internal int DisplayListMajor => _table.DisplayListMajor;

    internal int DisplayListMaxMinor => _table.DisplayListMaxMinor;

    internal ref readonly PsApi Table => ref _table;

    /// <summary>Tells whether a table of this size and ABI major can be read by this binding (FR-NAT-021, FR-NAT-022).</summary>
    // SAFETY: sizeof only; no memory is accessed.
    internal static unsafe bool IsCompatible(uint size, ushort abiMajor)
    {
        return size >= (uint)sizeof(PsApi) && abiMajor == AbiMajorVersion;
    }

    /// <summary>
    /// Negotiates ABI 1.0 with <c>ps_get_api</c>. Never throws for a missing, foreign or too old library: it returns
    /// <see langword="null"/> with the status and a description, and the caller renders with the managed backend (FR-NAT-093).
    /// </summary>
    // SAFETY: the table pointer is read only after ps_get_api returned PS_OK, and only when its size covers PsApi.
    internal static unsafe NativeApi? TryCreate(out PsStatus status, out string? failure)
    {
        NativeLibraryLoader.Shared.EnsureResolver();
        PsApi* table = null;
        try
        {
            status = NativeMethods.ps_get_api(AbiMajorVersion, MinAbiMinorVersion, &table);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            status = PsStatus.Internal;
            failure = exception.Message;
            return null;
        }

        if (status != PsStatus.Ok)
        {
            failure = "ps_get_api refused ABI 1.0";
            return null;
        }

        if (table is null || !IsCompatible(table->Size, table->AbiMajor))
        {
            status = PsStatus.AbiMismatch;
            failure = "ps_get_api returned a table this binding cannot read";
            return null;
        }

        failure = null;
        return new NativeApi(in *table, Marshal.PtrToStringUTF8((nint)table->Version()) ?? string.Empty);
    }

    /// <summary>Calls <c>context_create</c>; <paramref name="context"/> is 0 unless the status is <see cref="PsStatus.Ok"/>.</summary>
    // SAFETY: both pointers refer to locals that live across the call; the library copies the options.
    internal unsafe PsStatus CreateContext(PsContextOptions options, out nint context)
    {
        options.Size = (uint)sizeof(PsContextOptions);
        PsContext* created = null;
        PsStatus status = _table.ContextCreate(&options, &created);
        context = status == PsStatus.Ok ? (nint)created : 0;
        return status;
    }

    /// <summary>Calls <c>context_destroy</c>; 0 is accepted.</summary>
    // SAFETY: the handle came from CreateContext of this table and the caller destroys it once.
    internal unsafe void DestroyContext(nint context)
    {
        _table.ContextDestroy((PsContext*)context);
    }

    // SAFETY: the bytes are pinned for the call and the library copies what it keeps (FR-NAT-025); the out pointer is a local.
    public unsafe PsStatus LoadList(nint context, ReadOnlySpan<byte> data, out nint list)
    {
        PsDisplayList* loaded = null;
        fixed (byte* bytes = data)
        {
            PsStatus status = _table.DisplayListLoad((PsContext*)context, bytes, (nuint)data.Length, &loaded);
            list = status == PsStatus.Ok ? (nint)loaded : 0;
            return status;
        }
    }

    // SAFETY: the handle came from LoadList of this table and is released once by its SafeHandle.
    public unsafe void ReleaseList(nint list)
    {
        _table.DisplayListRelease((PsDisplayList*)list);
    }

    /// <summary>The <c>PS_CPU_*</c> bits of <c>cpu_features()</c>.</summary>
    // SAFETY: a call without arguments through the library's table.
    internal unsafe ulong CpuFeatures()
    {
        return _table.CpuFeatures();
    }

    /// <summary>The path-sink functions that <c>get_glyph_outline</c> writes through.</summary>
    // SAFETY: the pointers are only converted to integers here.
    internal unsafe PathSinkFunctions SinkFunctions()
    {
        return new PathSinkFunctions(
            (nint)_table.PathSinkMoveTo,
            (nint)_table.PathSinkLineTo,
            (nint)_table.PathSinkQuadTo,
            (nint)_table.PathSinkCubicTo,
            (nint)_table.PathSinkClose);
    }
}
