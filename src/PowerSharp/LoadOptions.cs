// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Vba;

namespace PowerSharp;

/// <summary>
/// Options of <c>Presentation.Load</c> and <c>Presentation.LoadAsync</c> (spec 07 section 3.4).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. Shared settings are composed from the
/// options types of <c>PowerSharp.Primitives</c> and are validated by <see cref="Validate"/>. The cancellation
/// token of a load is a method parameter, not an option.
/// </para>
/// </remarks>
public sealed record LoadOptions : OptionsBase
{
    /// <summary>
    /// Gets the clock of the load. Library code reads time only through it (spec 01 section 7); tests pass a fixed
    /// provider. The default is <see cref="System.TimeProvider.System"/>.
    /// </summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets the seed of the deterministic identifiers that the loaded presentation allocates from now on: section,
    /// comment and field GUIDs and page creation IDs (spec 07 section 6.10, FR-DOM-006, FR-DOM-150). When
    /// <see langword="null"/> (the default) the seed is the first 16 bytes of SHA-256 over the bytes of the main part,
    /// so loading the same file twice gives the same new identifiers. Identifiers already in the file keep their values.
    /// </summary>
    public Guid? IdSeed { get; init; }

    /// <summary>
    /// Gets the options of reading the VBA project of the presentation (spec 33 IR-VBA-003). The default is
    /// <see cref="VbaReadOptions.Default"/>.
    /// </summary>
    public VbaReadOptions Vba { get; init; } = VbaReadOptions.Default;

    /// <summary>
    /// Gets the diagnostics settings of the load: the sink, severity filtering, caps, suppression, overrides, abort
    /// threshold and telemetry (spec 05 section 3.1, spec 07 section 3.4). The default is
    /// <see cref="DiagnosticsOptions.Default"/>, which discards diagnostics.
    /// </summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="TimeProvider"/> or <see cref="Diagnostics"/> is <see langword="null"/>, or a composed options value is
    /// invalid; for <see cref="Diagnostics"/> the <see cref="ArgumentException.ParamName"/> is <c>Diagnostics</c>.
    /// </exception>
    public override void Validate()
    {
        RequireNotNull(TimeProvider, nameof(TimeProvider));
        RequireNotNull(Diagnostics, nameof(Diagnostics));
        try
        {
            Diagnostics.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Diagnostics), "Diagnostics is invalid: " + exception.Message);
        }

        RequireNotNull(Vba, nameof(Vba));
    }
}
