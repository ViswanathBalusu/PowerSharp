// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.InteropServices;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Rendering;

namespace PowerSharp.Rendering.Native.Tests.Fakes;

/// <summary>A core that answers with the statuses of a script (T26.04.05).</summary>
internal sealed class FakeNativeApi : INativeRenderApi, IDisposable
{
    private const nint ContextHandle = 0x1000;
    private const nint ListHandle = 0x2000;

    // The size of a PsImageDesc on every platform, rounded up.
    private const int ImageDescBytes = 64;

    private delegate int GetImageDelegate(nint user, uint imageId, uint width, uint height, nint output);

    private delegate void ReleaseImageDelegate(nint user, uint imageId, nint image);

    public FakeNativeApi Api => this;

    /// <summary>Gets or sets the status of <c>context_create</c>.</summary>
    public PsStatus CreateStatus { get; set; }

    /// <summary>Gets or sets the status of <c>display_list_load</c>.</summary>
    public PsStatus LoadStatus { get; set; }

    /// <summary>Gets or sets the status of the two render functions.</summary>
    public PsStatus RenderStatus { get; set; }

    /// <summary>Gets or sets the <c>PS_DEGRADED_*</c> bits of a render.</summary>
    public uint DegradedFlags { get; set; }

    /// <summary>Gets or sets what <c>last_error</c> returns.</summary>
    public string? LastError { get; set; }

    /// <summary>Gets or sets a value that tells whether a render asks for image 0 first and returns the status of the callback when that fails.</summary>
    public bool AsksForImage { get; set; }

    /// <summary>Gets or sets what runs inside a render.</summary>
    public Action? DuringRender { get; set; }

    /// <summary>Gets or sets a value that tells whether a render writes 0x77 into every pixel before it returns its status.</summary>
    public bool Paints { get; set; }

    /// <summary>Gets or sets what sees the bytes of each display list that is loaded.</summary>
    public Action<byte[]>? OnLoad { get; set; }

    public int Creates { get; private set; }

    public int Destroys { get; private set; }

    public int Renders { get; private set; }

    public PsRenderParams PageParameters { get; private set; }

    public PsIslandParams IslandParameters { get; private set; }

    public bool SawCancelFlag { get; private set; }

    public string LibraryVersion => "fake";

    public int DisplayListMaxMinor { get; set; } = 2;

    public bool IsDisabled { get; private set; }

    public void Disable()
    {
        IsDisabled = true;
    }

    public PathSinkFunctions SinkFunctions()
    {
        return default;
    }

    public PsStatus CreateContext(PsContextOptions options, out nint context)
    {
        Creates++;
        context = CreateStatus == PsStatus.Ok ? ContextHandle : 0;
        return CreateStatus;
    }

    public void DestroyContext(nint context)
    {
        Destroys++;
    }

    public PsStatus LoadList(nint context, ReadOnlySpan<byte> data, out nint list)
    {
        OnLoad?.Invoke(data.ToArray());
        list = LoadStatus == PsStatus.Ok ? ListHandle : 0;
        return LoadStatus;
    }

    public void ReleaseList(nint list)
    {
    }

    public PsStatus RenderPage(nint context, nint list, PsRenderParams parameters, RenderCallState state, PsSurfaceDesc target)
    {
        PageParameters = parameters;
        return Render(state, target);
    }

    public PsStatus RenderIsland(nint context, nint list, PsIslandParams parameters, RenderCallState state, PsSurfaceDesc target)
    {
        IslandParameters = parameters;
        return Render(state, target);
    }

    string? INativeRenderApi.LastError(nint context)
    {
        return LastError;
    }

    public void Dispose()
    {
    }

    private static PsStatus AskForImage(RenderCallState state)
    {
        nint image = Marshal.AllocHGlobal(ImageDescBytes);
        try
        {
            var status = (PsStatus)Marshal.GetDelegateForFunctionPointer<GetImageDelegate>(NativeCallbacks.GetImagePointer)(state.User, 0, 4, 4, image);
            if (status == PsStatus.Ok)
            {
                Marshal.GetDelegateForFunctionPointer<ReleaseImageDelegate>(NativeCallbacks.ReleaseImagePointer)(state.User, 0, image);
            }

            return status;
        }
        finally
        {
            Marshal.FreeHGlobal(image);
        }
    }

    private PsStatus Render(RenderCallState state, PsSurfaceDesc target)
    {
        Renders++;
        state.DegradedFlags = DegradedFlags;
        DuringRender?.Invoke();
        SawCancelFlag = Marshal.ReadInt32(state.CancelFlag) != 0;
        if (Paints)
        {
            byte[] row = new byte[(int)target.Width * 4];
            Array.Fill(row, (byte)0x77);
            for (int y = 0; y < (int)target.Height; y++)
            {
                Marshal.Copy(row, 0, target.Address + (y * (int)target.Stride), row.Length);
            }
        }

        PsStatus image = AsksForImage ? AskForImage(state) : PsStatus.Ok;
        return image == PsStatus.Ok ? RenderStatus : image;
    }
}
