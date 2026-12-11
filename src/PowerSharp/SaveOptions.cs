// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp;

/// <summary>
/// Options of <c>Presentation.Save</c> and <c>Presentation.SaveAsync</c> (spec 01 section 7, spec 07 section 4).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. Format-specific options are composed
/// into it, not inherited. The cancellation token of a save is a method parameter, not an option.
/// </para>
/// </remarks>
public sealed record SaveOptions : OptionsBase
{
    /// <summary>
    /// Gets the clock of the save. Library code reads time only through it (spec 01 section 7); tests pass a
    /// fixed provider. The default is <see cref="System.TimeProvider.System"/>.
    /// </summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets a value that tells whether saving sets the modified timestamp (and last-modified-by) of the core
    /// properties from <see cref="TimeProvider"/>. The default is <see langword="false"/>: saving never invents
    /// timestamps, so saving an unchanged presentation again produces the same bytes (IR-ARC-009).
    /// </summary>
    public bool UpdateModifiedTime { get; init; }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="TimeProvider"/> is <see langword="null"/>, or a composed options value is invalid.
    /// </exception>
    public override void Validate()
    {
        RequireNotNull(TimeProvider, nameof(TimeProvider));
    }
}
