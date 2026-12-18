// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Security;

namespace PowerSharp;

/// <summary>
/// Options of <c>Presentation.UpdateProperties</c>, which rewrites only the property parts of a document (spec 01 section 7, spec 07
/// section 3.4, FR-DOM-307, FR-DOM-308).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. It has the shared members of every operation (the clock, the diagnostics
/// and the limits) and the password sources of <see cref="InspectOptions"/>: a document that is encrypted needs its password to be updated, and
/// the output is encrypted again (FR-DOM-308).
/// </para>
/// <para>
/// Chapter 07 names the type without listing its members; these are the members the contract needs, chosen as those of <see cref="InspectOptions"/>
/// without <see cref="InspectOptions.IncludeContentSummary"/>.
/// </para>
/// </remarks>
public sealed record UpdatePropertiesOptions : OptionsBase
{
    /// <summary>
    /// Gets the clock of the update, which times <c>MaxDuration</c> of <see cref="Limits"/> (spec 01 section 7). The default is
    /// <see cref="System.TimeProvider.System"/>.
    /// </summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets the diagnostics settings of the update (spec 05 section 3.1). The default is <see cref="DiagnosticsOptions.Default"/>, which discards
    /// diagnostics.
    /// </summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;

    /// <summary>
    /// Gets the limits that bound the update: sizes, counts, depths and time (spec 05 section 3.2). The default is
    /// <see cref="ResourceLimits.Server"/>.
    /// </summary>
    public ResourceLimits Limits { get; init; } = ResourceLimits.Server;

    /// <summary>
    /// Gets the password of an encrypted document, or <see langword="null"/> (the default) (spec 07 FR-DOM-308, spec 32 IR-SEC-003). It is tried
    /// first, as attempt 1 of <see cref="MaxPasswordAttempts"/>. The caller owns the secret and keeps it undisposed until the update returns.
    /// </summary>
    public SecretValue? Password { get; init; }

    /// <summary>
    /// Gets the callback that supplies the password of an encrypted document when <see cref="Password"/> is missing or was rejected, or
    /// <see langword="null"/> (the default) (spec 32 FR-SEC-003). It is called as <see cref="LoadOptions.PasswordProvider"/> is.
    /// </summary>
    public Func<PasswordRequest, SecretValue?>? PasswordProvider { get; init; }

    /// <summary>
    /// Gets how many passwords the update verifies before it fails with <see cref="InvalidPasswordException"/>, from 1 to 10;
    /// <see cref="Password"/> counts as the first (spec 32 FR-SEC-003). The default is 3.
    /// </summary>
    public int MaxPasswordAttempts { get; init; } = 3;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="TimeProvider"/>, <see cref="Diagnostics"/> or <see cref="Limits"/> is <see langword="null"/> or invalid, or
    /// <see cref="MaxPasswordAttempts"/> is not from 1 to 10; the <see cref="ArgumentException.ParamName"/> names the member.
    /// </exception>
    public override void Validate()
    {
        // The members are those of the inspection options, with the same names and rules, so one check serves both.
        ToInspectOptions().Validate();
    }

    /// <summary>
    /// Returns the inspection options that carry the members of these options: the update starts with the inspection of the document and reads
    /// its properties with the same limits, diagnostics, clock and password sources.
    /// </summary>
    /// <returns>Inspection options without the content summary.</returns>
    internal InspectOptions ToInspectOptions()
    {
        return new InspectOptions
        {
            TimeProvider = TimeProvider,
            Diagnostics = Diagnostics,
            Limits = Limits,
            Password = Password,
            PasswordProvider = PasswordProvider,
            MaxPasswordAttempts = MaxPasswordAttempts,
        };
    }
}
