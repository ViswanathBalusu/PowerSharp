// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.Native.Tests.Fakes;

/// <summary>Draws with the functions of a test, whatever the gate says.</summary>
internal sealed class RecordingFactory(INativeRenderApi api) : IRasterBackendFactory
{
    public RasterBackendKind Kind => RasterBackendKind.Native;

    public bool IsAvailable => true;

    public bool IsEnabledForCurrentPlatform => true;

    public string? UnavailableReason => null;

    public IRasterEngine CreateEngine(RasterBackendOptions options)
    {
        return new NativeRasterBackend(new NativeRasterResources(api), options, new NativeBackendOptions(NativeMode.Prefer));
    }
}
