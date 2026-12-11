// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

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

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="TimeProvider"/> is <see langword="null"/>, or a composed options value is invalid.
    /// </exception>
    public override void Validate()
    {
        RequireNotNull(TimeProvider, nameof(TimeProvider));
    }
}
