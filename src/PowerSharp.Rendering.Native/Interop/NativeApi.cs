// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using PowerSharp.Rendering.Native.Loading;
using PowerSharp.Rendering.Native.Rendering;

namespace PowerSharp.Rendering.Native.Interop;

/// <summary>The functions of the core that <c>NativeRasterBackend</c> calls. <see cref="NativeApi"/> is the implementation.</summary>
internal interface INativeRenderApi : INativeListStore, INativeContextStore
{
    /// <summary>The <c>version()</c> string of the library.</summary>
    string LibraryVersion { get; }

    /// <summary>The latest minor version of the display-list format that the core reads.</summary>
    int DisplayListMaxMinor { get; }

    /// <summary>Whether a call answered that library and binding do not fit; nothing calls the library after that.</summary>
    bool IsDisabled { get; }

    /// <summary>Stops every later use of the library.</summary>
    void Disable();

    /// <summary>The functions that the glyph outlines of a call are written with.</summary>
    PathSinkFunctions SinkFunctions();

    /// <summary>Calls <c>render_page</c>. The caller keeps the pixels and the state alive.</summary>
    PsStatus RenderPage(nint context, nint list, PsRenderParams parameters, RenderCallState state, PsSurfaceDesc target);

    /// <summary>Calls <c>render_island</c>. The caller keeps the pixels and the state alive.</summary>
    PsStatus RenderIsland(nint context, nint list, PsIslandParams parameters, RenderCallState state, PsSurfaceDesc target);

    /// <summary>The message of the last failed call on the context, or <see langword="null"/>.</summary>
    string? LastError(nint context);
}

/// <summary>The image functions of the core, which <c>NativeImageKernels</c> calls.</summary>
internal interface INativeKernelApi : INativeContextStore
{
    /// <summary>Calls <c>resample</c>. The caller checks the lengths and keeps the pixels alive.</summary>
    PsStatus Resample(nint context, PsImageDesc source, PsSurfaceDesc target, uint filter);

    /// <summary>Calls <c>blur</c>. The caller checks the length and keeps the pixels alive.</summary>
    PsStatus Blur(nint context, PsSurfaceDesc image, float sigmaX, float sigmaY);
}

/// <summary>The function table of a loaded native core, copied into a managed object after the ABI negotiation.</summary>
internal sealed class NativeApi : INativeRenderApi, INativeKernelApi
{
    /// <summary>The ABI major this binding speaks.</summary>
    internal const ushort AbiMajorVersion = 1;

    /// <summary>The lowest ABI minor this binding needs.</summary>
    internal const ushort MinAbiMinorVersion = 0;

    /// <summary>The bytes of a message of <c>last_error</c> that are read, with the terminating 0.</summary>
    private const int MaxErrorBytes = 1024;

    // How far a library that refuses ABI 1.0 is asked for its version.
    private const ushort LargestProbedMajor = 16;

    private readonly PsApi _table;
    private volatile bool _isDisabled;

    // SAFETY: the pointer is an out slot of the caller, as in NativeMethods.
    private unsafe delegate PsStatus GetApi(ushort major, ushort minMinor, PsApi** table);

    private NativeApi(in PsApi table, string version)
    {
        _table = table;
        LibraryVersion = version;
    }

    public string LibraryVersion { get; }

    internal int AbiMajor => _table.AbiMajor;

    internal int AbiMinor => _table.AbiMinor;

    internal int DisplayListMajor => _table.DisplayListMajor;

    public int DisplayListMaxMinor => _table.DisplayListMaxMinor;

    internal ref readonly PsApi Table => ref _table;

    public bool IsDisabled => _isDisabled;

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
    /// <param name="status">The status of <c>ps_get_api</c>.</param>
    /// <param name="failure">What is wrong with a library that was refused.</param>
    /// <param name="offered">The ABI of a library that was refused, or <see langword="null"/> when it is not known.</param>
    /// <returns>The functions, or <see langword="null"/>.</returns>
    // SAFETY: the pointer goes to a local of Negotiate.
    internal static unsafe NativeApi? TryCreate(out PsStatus status, out string? failure, out string? offered)
    {
        NativeLibraryLoader.Shared.EnsureResolver();
        offered = null;
        try
        {
            return Negotiate(static (major, minor, table) => NativeMethods.ps_get_api(major, minor, table), out status, out failure, out offered);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            status = PsStatus.Internal;
            failure = exception.Message;
            return null;
        }
    }

    /// <summary>Negotiates as <see cref="TryCreate"/> with the <c>ps_get_api</c> at an address, for tests that load a library of their own.</summary>
    // SAFETY: the address is the export of a loaded library, and the pointer goes to a local of Negotiate.
    internal static unsafe NativeApi? TryCreateFrom(nint function, out PsStatus status, out string? failure, out string? offered)
    {
        return Negotiate((major, minor, table) => ((delegate* unmanaged[Cdecl]<ushort, ushort, PsApi**, PsStatus>)function)(major, minor, table), out status, out failure, out offered);
    }

    // SAFETY: the table pointer is read only after ps_get_api returned PS_OK: by FromTable when its size covers PsApi, and by Describe.
    private static unsafe NativeApi? Negotiate(GetApi getApi, out PsStatus status, out string? failure, out string? offered)
    {
        PsApi* table = null;
        offered = null;
        status = getApi(AbiMajorVersion, MinAbiMinorVersion, &table);
        if (status != PsStatus.Ok)
        {
            failure = "ps_get_api refused ABI 1.0";

            // A library of another major version says which one when it is asked for it.
            for (ushort major = 0; major <= LargestProbedMajor && status == PsStatus.AbiMismatch; major++)
            {
                if (major != AbiMajorVersion && getApi(major, 0, &table) == PsStatus.Ok)
                {
                    offered = Describe(table);
                    break;
                }
            }

            return null;
        }

        NativeApi? api = FromTable((nint)table);
        status = api is null ? PsStatus.AbiMismatch : PsStatus.Ok;
        failure = api is null ? "ps_get_api returned a table this binding cannot read" : null;
        offered = api is null ? Describe(table) : null;
        return api;
    }

    // SAFETY: the size and the versions are the first 8 bytes of the table in every major version (spec 26 section 3.2); nothing behind them is read.
    private static unsafe string? Describe(PsApi* table)
    {
        return table is null ? null : string.Create(CultureInfo.InvariantCulture, $"ABI {table->AbiMajor}.{table->AbiMinor}");
    }

    /// <summary>Copies the table that <c>ps_get_api</c> returned; <see langword="null"/> when this binding cannot read it.</summary>
    /// <param name="address">The table, which is valid as long as the library is loaded, or 0.</param>
    // SAFETY: the table is read only when its size covers PsApi.
    internal static unsafe NativeApi? FromTable(nint address)
    {
        var table = (PsApi*)address;
        return table is null || !IsCompatible(table->Size, table->AbiMajor)
            ? null
            : new NativeApi(in *table, Marshal.PtrToStringUTF8((nint)table->Version()) ?? string.Empty);
    }

    /// <summary>Calls <c>context_create</c>; <paramref name="context"/> is 0 unless the status is <see cref="PsStatus.Ok"/>.</summary>
    // SAFETY: both pointers refer to locals that live across the call; the library copies the options.
    public unsafe PsStatus CreateContext(PsContextOptions options, out nint context)
    {
        options.Size = (uint)sizeof(PsContextOptions);
        PsContext* created = null;
        PsStatus status = _table.ContextCreate(&options, &created);
        context = status == PsStatus.Ok ? (nint)created : 0;
        return status;
    }

    /// <summary>Calls <c>context_destroy</c>; 0 is accepted.</summary>
    // SAFETY: the handle came from CreateContext of this table and the caller destroys it once.
    public unsafe void DestroyContext(nint context)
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

    public void Disable()
    {
        _isDisabled = true;
    }

    // SAFETY: every pointer refers to a local or an argument that lives across the call; the handles came from this table, and the
    // caller keeps the pixels and the callback state alive.
    public unsafe PsStatus RenderPage(nint context, nint list, PsRenderParams parameters, RenderCallState state, PsSurfaceDesc target)
    {
        PsCallbacks callbacks = NativeCallbacks.Create(state);
        PsRenderResult result = new() { Size = (uint)sizeof(PsRenderResult) };
        PsStatus status = _table.RenderPage((PsContext*)context, (PsDisplayList*)list, &parameters, &callbacks, &target, &result);
        state.DegradedFlags = result.DegradedFlags;
        return status;
    }

    // SAFETY: as in RenderPage.
    public unsafe PsStatus RenderIsland(nint context, nint list, PsIslandParams parameters, RenderCallState state, PsSurfaceDesc target)
    {
        PsCallbacks callbacks = NativeCallbacks.Create(state);
        PsRenderResult result = new() { Size = (uint)sizeof(PsRenderResult) };
        PsStatus status = _table.RenderIsland((PsContext*)context, (PsDisplayList*)list, &parameters, &callbacks, &target, &result);
        state.DegradedFlags = result.DegradedFlags;
        return status;
    }

    // SAFETY: the descriptions are arguments that live across the call; the caller keeps the pixels they name alive.
    public unsafe PsStatus Resample(nint context, PsImageDesc source, PsSurfaceDesc target, uint filter)
    {
        return _table.Resample((PsContext*)context, &source, &target, filter);
    }

    // SAFETY: as in Resample.
    public unsafe PsStatus Blur(nint context, PsSurfaceDesc image, float sigmaX, float sigmaY)
    {
        return _table.Blur((PsContext*)context, &image, sigmaX, sigmaY);
    }

    // SAFETY: the library writes at most the capacity that it is told, the terminating 0 included.
    public unsafe string? LastError(nint context)
    {
        byte* buffer = stackalloc byte[MaxErrorBytes];
        nuint length = _table.LastError((PsContext*)context, buffer, MaxErrorBytes);
        int count = (int)Math.Min(length, MaxErrorBytes - 1);
        return count == 0 ? null : Encoding.UTF8.GetString(buffer, count);
    }

    /// <summary>The <c>PS_CPU_*</c> bits of <c>cpu_features()</c>.</summary>
    // SAFETY: a call without arguments through the library's table.
    internal unsafe ulong CpuFeatures()
    {
        return _table.CpuFeatures();
    }

    // SAFETY: the pointers are only converted to integers here.
    public unsafe PathSinkFunctions SinkFunctions()
    {
        return new PathSinkFunctions(
            (nint)_table.PathSinkMoveTo,
            (nint)_table.PathSinkLineTo,
            (nint)_table.PathSinkQuadTo,
            (nint)_table.PathSinkCubicTo,
            (nint)_table.PathSinkClose);
    }
}
