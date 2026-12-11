// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp;

/// <summary>
/// Options of <c>Presentation.Create</c> (spec 07 section 4.17).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. Shared settings are composed from the
/// options types of <c>PowerSharp.Primitives</c> and are validated by <see cref="Validate"/>.
/// </para>
/// </remarks>
public sealed record CreateOptions : OptionsBase
{
    /// <summary>
    /// Gets the clock of the new presentation: <c>Create</c> takes the creation timestamp and the identifier
    /// seed from it (spec 07 FR-DOM-188). Tests pass a fixed provider. The default is
    /// <see cref="System.TimeProvider.System"/>.
    /// </summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets the seed of the deterministic identifiers of the new presentation: section, comment and field GUIDs and
    /// page creation IDs (spec 07 section 6.10, FR-DOM-006, FR-DOM-150). When <see langword="null"/> (the default) the
    /// seed is derived from the UTC ticks of <see cref="TimeProvider"/>, so a fixed provider gives a fixed seed. Pass a
    /// value to reproduce the identifiers of an earlier run.
    /// </summary>
    public Guid? IdSeed { get; init; }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="TimeProvider"/> is <see langword="null"/>, or a composed options value is invalid.
    /// </exception>
    public override void Validate()
    {
        RequireNotNull(TimeProvider, nameof(TimeProvider));
    }
}
