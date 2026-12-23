// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.Native;

/// <summary>
/// The factory of <see cref="NativeRenderCore.CreateFactory"/> (FR-NAT-098). The library is loaded at the first question about it, and never
/// with <see cref="NativeMode.Disabled"/>.
/// </summary>
internal sealed class NativeRasterBackendFactory(NativeCoreHost host, NativeBackendOptions native) : IRasterBackendFactory
{
    private readonly Lock _gate = new();
    private NativeRasterResources? _shared;

    public RasterBackendKind Kind => RasterBackendKind.Native;

    public bool IsAvailable => native.Mode != NativeMode.Disabled && host.Load(native.LibraryPath).Api is { IsDisabled: false };

    public bool IsEnabledForCurrentPlatform => IsAvailable && host.Uses(native);

    public string? UnavailableReason
    {
        get
        {
            if (native.Mode == NativeMode.Disabled)
            {
                return "NativeMode.Disabled";
            }

            NativeCore core = host.Load(native.LibraryPath);
            return core.Api is null
                ? string.Join(' ', core.Status.Diagnostics.Select(static diagnostic => diagnostic.Message))
                : core.Api.IsDisabled ? "The library was disabled after a version mismatch." : null;
        }
    }

    public IRasterEngine CreateEngine(RasterBackendOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        if (!IsAvailable)
        {
            throw new InvalidOperationException("The native core is not available: " + MessageText.Sanitize(UnavailableReason ?? "unknown"));
        }

        return new NativeRasterBackend(Shared(), options, native);
    }

    private NativeRasterResources Shared()
    {
        lock (_gate)
        {
            return _shared ??= new NativeRasterResources(host.Load(native.LibraryPath).Api!);
        }
    }
}
