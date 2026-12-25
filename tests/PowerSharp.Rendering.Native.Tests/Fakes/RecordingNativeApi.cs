// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Rendering;

namespace PowerSharp.Rendering.Native.Tests.Fakes;

/// <summary>The functions of a library, with the status of each page and island, so that a test sees when the managed rasterizer drew instead.</summary>
internal sealed class RecordingNativeApi(INativeRenderApi inner) : INativeRenderApi
{
    /// <summary>Gets what each page and island returned, with the message of a failure.</summary>
    public List<(PsStatus Status, string? Error)> Renders { get; } = [];

    /// <summary>Gets what runs before each page is drawn, with its target.</summary>
    public Action<PsSurfaceDesc>? BeforePage { get; init; }

    public string LibraryVersion => inner.LibraryVersion;

    public int DisplayListMaxMinor => inner.DisplayListMaxMinor;

    public bool IsDisabled => inner.IsDisabled;

    public void Disable()
    {
        inner.Disable();
    }

    public PathSinkFunctions SinkFunctions()
    {
        return inner.SinkFunctions();
    }

    public PsStatus CreateContext(PsContextOptions options, out nint context)
    {
        return inner.CreateContext(options, out context);
    }

    public void DestroyContext(nint context)
    {
        inner.DestroyContext(context);
    }

    public PsStatus LoadList(nint context, ReadOnlySpan<byte> data, out nint list)
    {
        return inner.LoadList(context, data, out list);
    }

    public void ReleaseList(nint list)
    {
        inner.ReleaseList(list);
    }

    public PsStatus RenderPage(nint context, nint list, PsRenderParams parameters, RenderCallState state, PsSurfaceDesc target)
    {
        BeforePage?.Invoke(target);
        return Record(context, inner.RenderPage(context, list, parameters, state, target));
    }

    public PsStatus RenderIsland(nint context, nint list, PsIslandParams parameters, RenderCallState state, PsSurfaceDesc target)
    {
        return Record(context, inner.RenderIsland(context, list, parameters, state, target));
    }

    public string? LastError(nint context)
    {
        return inner.LastError(context);
    }

    private PsStatus Record(nint context, PsStatus status)
    {
        Renders.Add((status, status == PsStatus.Ok ? null : inner.LastError(context)));
        return status;
    }
}
