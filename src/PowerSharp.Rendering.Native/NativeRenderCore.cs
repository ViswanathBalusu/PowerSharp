// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Native.Diagnostics;
using PowerSharp.Rendering.Native.Gate;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Loading;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.Native;

/// <summary>
/// The optional Rust rendering core. A missing, foreign or too old library never makes a call fail: the status says why, and
/// rendering stays managed.
/// </summary>
public static class NativeRenderCore
{
    /// <summary>
    /// Gets what the load found. The first use loads the library, at most once per process; later uses return the same result.
    /// </summary>
    public static NativeCoreStatus Status => NativeCoreHost.Shared.Load(null).Status;

    /// <summary>Gets a value that tells whether the library is loaded and usable, whatever the gate says.</summary>
    public static bool IsAvailable => Status.Loaded;

    /// <summary>
    /// Creates the factory that lets the raster pipeline draw with the core. A page that the core cannot draw is drawn by the managed
    /// rasterizer with the same picture, so the factory may be used whether or not the library is there.
    /// </summary>
    /// <param name="options">The options of the core; <see langword="null"/> uses the defaults.</param>
    /// <returns>The factory. The library is loaded when the factory is first asked about it.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A value of <paramref name="options"/> is not valid.</exception>
    public static IRasterBackendFactory CreateFactory(NativeBackendOptions? options = null)
    {
        options ??= new NativeBackendOptions();
        options.Validate();
        return new NativeRasterBackendFactory(NativeCoreHost.Shared, options);
    }
}

/// <summary>The outcome of the ABI negotiation.</summary>
internal sealed record NativeNegotiation(
    PsStatus Status,
    string? Failure = null,
    string? Version = null,
    int AbiMajor = 0,
    int AbiMinor = 0,
    ulong CpuFeatures = 0,
    INativeRenderApi? Api = null);

/// <summary>A load result: the status and, when loaded, the table.</summary>
internal sealed record NativeCore(NativeCoreStatus Status, INativeRenderApi? Api);

/// <summary>Loads the core once and answers whether a given option set uses it.</summary>
internal sealed class NativeCoreHost(
    Func<string?, NativeLoadResult> load,
    Func<NativeNegotiation> negotiate,
    IReadOnlyList<GateEntry> gate,
    string rid)
{
    private readonly Lock _gate = new();
    private NativeCore? _core;

    internal static NativeCoreHost Shared { get; } = new(
        static path => NativeLibraryLoader.Shared.Load(ProbePlan.Create(path, AppContext.BaseDirectory, ProbePlatform.Current)),
        Negotiate,
        GateTable.Entries,
        ProbePlatform.Current.PortableRid);

    /// <summary>The cached result of the first load; <paramref name="libraryPath"/> only matters for that one.</summary>
    internal NativeCore Load(string? libraryPath)
    {
        lock (_gate)
        {
            return _core ??= LoadCore(libraryPath);
        }
    }

    /// <summary>Tells whether rendering with these options uses the core. <c>Disabled</c> never loads it.</summary>
    internal bool Uses(NativeBackendOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        if (options.Mode == NativeMode.Disabled)
        {
            return false;
        }

        NativeCoreStatus status = Load(options.LibraryPath).Status;
        return status.Loaded && (options.Mode == NativeMode.Prefer || status.EnabledByGate);
    }

    private static NativeNegotiation Negotiate()
    {
        return Outcome(NativeApi.TryCreate(out PsStatus status, out string? failure, out string? offered), status, failure, offered);
    }

    /// <summary>What a negotiation found.</summary>
    internal static NativeNegotiation Outcome(NativeApi? api, PsStatus status, string? failure, string? offered)
    {
        return api is null
            ? new NativeNegotiation(status, failure, offered)
            : new NativeNegotiation(status, null, api.LibraryVersion, api.AbiMajor, api.AbiMinor, api.CpuFeatures(), api);
    }

    private static NativeCore Failed(Diagnostic diagnostic)
    {
        return new NativeCore(new NativeCoreStatus(false, null, 0, 0, 0, false, ImmutableArray.Create(diagnostic)), null);
    }

    private static Diagnostic Info(DiagnosticDescriptor descriptor, string? detail)
    {
        string message = descriptor.MessageTemplate.Format(ImmutableArray<KeyValuePair<string, string>>.Empty);
        return new Diagnostic
        {
            Code = descriptor.Code,
            Severity = descriptor.DefaultSeverity,
            Category = descriptor.Category,
            Message = detail is null ? message : message + " " + MessageText.Sanitize(detail),
        };
    }

    private NativeCore LoadCore(string? libraryPath)
    {
        NativeLoadResult loaded = load(libraryPath);
        if (!loaded.Loaded)
        {
            return Failed(loaded.Diagnostic!);
        }

        NativeNegotiation negotiation = negotiate();
        if (negotiation.Status != PsStatus.Ok)
        {
            return Failed(negotiation.Status == PsStatus.AbiMismatch
                ? StatusMapper.Decide(new NativeCallResult(negotiation.Status, negotiation.Failure, LibraryVersion: negotiation.Version)).Diagnostic!
                : Info(DiagnosticDescriptors.NativeLibraryUnavailable, negotiation.Failure));
        }

        bool enabled = GateTable.IsEnabled(gate, rid, negotiation.CpuFeatures);
        ImmutableArray<Diagnostic> diagnostics = enabled ? [] : [Info(DiagnosticDescriptors.NativeNotEnabledByGate, null)];
        var status = new NativeCoreStatus(true, negotiation.Version, negotiation.AbiMajor, negotiation.AbiMinor, negotiation.CpuFeatures, enabled, diagnostics);
        return new NativeCore(status, negotiation.Api);
    }
}
