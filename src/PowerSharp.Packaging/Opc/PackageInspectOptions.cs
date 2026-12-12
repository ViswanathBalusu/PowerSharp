// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Packaging.Opc;

/// <summary>The options of <see cref="PackageInspector.Inspect"/> (spec 06 section 4.20).</summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression. The cancellation token is a method parameter, not an option.
/// </remarks>
public sealed record PackageInspectOptions : OptionsBase
{
    /// <summary>Gets the options with every member at its default.</summary>
    public static PackageInspectOptions Default { get; } = new();

    /// <summary>Gets the limits of the inspection. The default is <see cref="ResourceLimits.Server"/>.</summary>
    public ResourceLimits Limits { get; init; } = ResourceLimits.Server;

    /// <summary>
    /// Gets the diagnostics settings. Every diagnostic that is delivered also goes to <see cref="PackageInfo.Diagnostics"/>; the sink of these
    /// settings, if any, receives it too. The default settings have no sink.
    /// </summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;

    /// <summary>
    /// Gets when a damaged ZIP archive is rebuilt from its local file headers (FR-PKG-080, FR-PKG-082); the default is
    /// <see cref="ZipRecoveryMode.OnFailure"/>. A package that was rebuilt has <see cref="PackageInfo.WasRecovered"/> set.
    /// </summary>
    public ZipRecoveryMode Recovery { get; init; } = ZipRecoveryMode.OnFailure;

    /// <summary>
    /// Gets the file name or path of the input, or <see langword="null"/>. Only its extension is used, to tell PPT, PPS and POT apart and to
    /// report an extension that contradicts the content with PS0680 (FR-PKG-409).
    /// </summary>
    public string? SourceName { get; init; }

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(Limits, nameof(Limits));
        RequireNotNull(Diagnostics, nameof(Diagnostics));
        if (!Enum.IsDefined(Recovery))
        {
            ThrowInvalid(nameof(Recovery), "The recovery mode is not a member of ZipRecoveryMode.");
        }

        try
        {
            Limits.Validate();
        }
        catch (ArgumentException exception)
        {
            throw new ArgumentException("The limits are invalid: " + exception.Message, nameof(Limits), exception);
        }

        try
        {
            Diagnostics.Validate();
        }
        catch (ArgumentException exception)
        {
            throw new ArgumentException("The diagnostics options are invalid: " + exception.Message, nameof(Diagnostics), exception);
        }
    }
}
