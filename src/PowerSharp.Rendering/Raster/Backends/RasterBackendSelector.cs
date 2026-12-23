// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Rendering.Raster.Backends;

/// <summary>Chooses the engine of a render (FR-RAS-353, T25.12.02). The engine also renders the raster islands, so both follow one rule.</summary>
internal static class RasterBackendSelector
{
    // PS2601 is registered for the assembly of the native core, whose descriptors are internal, so the diagnostic is built here with the
    // code, severity, category and message of the registry.
    private static readonly DiagnosticCode s_unavailable = DiagnosticCode.Parse("PS2601", CultureInfo.InvariantCulture);

    /// <summary>Creates the engine that the options ask for.</summary>
    /// <param name="options">The output options; <see cref="RasterOptions.BackendOptions"/> holds the backends.</param>
    /// <param name="diagnostics">The reporter that receives <c>PS2601</c> when the native backend was asked for and is not available.</param>
    /// <returns>The engine, which names its kind; the caller disposes it.</returns>
    internal static IRasterEngine Select(RasterOptions options, DiagnosticsReporter diagnostics)
    {
        RasterBackendOptions backend = options.BackendOptions ?? RasterBackendOptions.Default;
        backend.Validate();
        if (options.Backend == RasterBackendKind.Managed)
        {
            return new ManagedRasterEngine(backend);
        }

        IRasterBackendFactory? native = backend.Backends.Native;
        bool forced = options.Backend == RasterBackendKind.Native;
        if (native is { IsAvailable: true } && (forced || native.IsEnabledForCurrentPlatform))
        {
            return native.CreateEngine(backend);
        }

        // An enabled factory that cannot serve is a fallback of an automatic choice too (FR-RAS-353).
        if (forced || native is { IsEnabledForCurrentPlatform: true })
        {
            RasterBackendTelemetry.Fallback(options.Backend, native is not null);
        }

        if (forced)
        {
            string reason = MessageText.Sanitize(native is null ? "no native factory supplied" : native.UnavailableReason ?? "no reason given");
            diagnostics.Report(new Diagnostic
            {
                Code = s_unavailable,
                Severity = DiagnosticSeverity.Info,
                Category = DiagnosticCategory.UnexpectedContent,
                Message = "Native library not found or failed to load (probed paths listed); managed backend used. Reason: " + reason,
            });
        }

        return new ManagedRasterEngine(backend);
    }
}
