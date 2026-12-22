// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using PowerSharp.Rendering.Native.Interop;

namespace PowerSharp.Rendering.Native.Rendering;

/// <summary>
/// The callbacks of <c>PsCallbacks</c> (FR-NAT-097): static methods that reach the <see cref="RenderCallState"/> through
/// <c>user</c>, catch every exception, store it and return <c>PS_ERR_CALLBACK</c>.
/// </summary>
internal static class NativeCallbacks
{
    // SAFETY: the address of an [UnmanagedCallersOnly] method is taken; it is called only with the declared signature.
    internal static unsafe nint GetImagePointer => (nint)(delegate* unmanaged[Cdecl]<void*, uint, uint, uint, PsImageDesc*, PsStatus>)&GetImage;

    // SAFETY: as above.
    internal static unsafe nint ReleaseImagePointer => (nint)(delegate* unmanaged[Cdecl]<void*, uint, PsImageDesc*, void>)&ReleaseImage;

    // SAFETY: as above.
    internal static unsafe nint GetGlyphOutlinePointer => (nint)(delegate* unmanaged[Cdecl]<void*, uint, PsPathSink*, PsStatus>)&GetGlyphOutline;

    /// <summary>The callback struct of one call; valid while <paramref name="state"/> is not disposed.</summary>
    // SAFETY: user and cancel_flag belong to the state, which outlives the native call.
    internal static unsafe PsCallbacks Create(RenderCallState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new PsCallbacks
        {
            Size = (uint)sizeof(PsCallbacks),
            User = (void*)state.User,
            GetImage = &GetImage,
            ReleaseImage = &ReleaseImage,
            GetGlyphOutline = &GetGlyphOutline,
            CancelFlag = (int*)state.CancelFlag,
        };
    }

    // SAFETY: the core passes the user value it was given and a writable out struct.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe PsStatus GetImage(void* user, uint imageId, uint targetWidth, uint targetHeight, PsImageDesc* output)
    {
        RenderCallState? state = null;
        try
        {
            state = RenderCallState.FromUser((nint)user);
            *output = state.GetImage(imageId, targetWidth, targetHeight);
            return PsStatus.Ok;
        }
        catch (Exception exception)
        {
            // No exception may cross into native code (FR-NAT-097); it is rethrown after the call.
            state?.Capture(exception);
            return PsStatus.Callback;
        }
    }

    // SAFETY: the core passes back the descriptor that get_image filled; only its pixel address is read.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void ReleaseImage(void* user, uint imageId, PsImageDesc* image)
    {
        RenderCallState? state = null;
        try
        {
            state = RenderCallState.FromUser((nint)user);
            state.ReleaseImage(imageId, (nint)image->Pixels);
        }
        catch (Exception exception)
        {
            state?.Capture(exception);
        }
    }

    // SAFETY: the sink pointer is only handed back to the sink functions of the table.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe PsStatus GetGlyphOutline(void* user, uint outlineId, PsPathSink* sink)
    {
        RenderCallState? state = null;
        try
        {
            state = RenderCallState.FromUser((nint)user);
            state.EmitGlyphOutline(outlineId, sink);
            return PsStatus.Ok;
        }
        catch (Exception exception)
        {
            state?.Capture(exception);
            return PsStatus.Callback;
        }
    }
}
