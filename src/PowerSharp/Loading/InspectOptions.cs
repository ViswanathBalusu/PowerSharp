// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Security;

namespace PowerSharp;

/// <summary>
/// Options of <c>Presentation.Inspect</c> and of the operations of the <see cref="PresentationInfo"/> it returns (spec 01 section 5, spec 07
/// section 3.4, FR-DOM-305 to FR-DOM-309).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. The <see cref="PresentationInfo"/> keeps the options it was made with:
/// <see cref="PresentationInfo.ReadProperties"/>, <see cref="PresentationInfo.CheckPassword(SecretValue)"/> and
/// <see cref="PresentationInfo.CheckWriteProtection(SecretValue)"/> run with the same diagnostics, limits and password sources.
/// </para>
/// <para>
/// The password is only needed to read the properties of an encrypted document (FR-DOM-308); <c>Inspect</c> reports the encryption flags without
/// it and never calls <see cref="PasswordProvider"/>.
/// </para>
/// </remarks>
public sealed record InspectOptions : OptionsBase
{
    private const int DefaultMaxPasswordAttempts = 3;
    private const int MaxPasswordAttemptsLimit = 10;

    /// <summary>
    /// Gets the clock of the inspection, which times <c>MaxDuration</c> of <see cref="Limits"/> (spec 01 section 7). The default is
    /// <see cref="System.TimeProvider.System"/>.
    /// </summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets the diagnostics settings of the inspection and of the later operations of its <see cref="PresentationInfo"/> (spec 05 section 3.1).
    /// The default is <see cref="DiagnosticsOptions.Default"/>, which discards diagnostics.
    /// </summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;

    /// <summary>
    /// Gets the limits that bound the inspection: sizes, counts, depths and time (spec 05 section 3.2). The default is
    /// <see cref="ResourceLimits.Server"/>.
    /// </summary>
    public ResourceLimits Limits { get; init; } = ResourceLimits.Server;

    /// <summary>
    /// Gets the password of an encrypted document, or <see langword="null"/> (the default) (spec 07 FR-DOM-308, spec 32 IR-SEC-003). It is used only
    /// by <see cref="PresentationInfo.ReadProperties"/> for a document whose properties are encrypted, and is tried first, as attempt 1 of
    /// <see cref="MaxPasswordAttempts"/>. The caller owns the secret and must keep it undisposed while it uses the <see cref="PresentationInfo"/>.
    /// </summary>
    public SecretValue? Password { get; init; }

    /// <summary>
    /// Gets the callback that supplies the password of an encrypted document when <see cref="Password"/> is missing or was rejected, or
    /// <see langword="null"/> (the default) (spec 32 FR-SEC-003). It is called as <see cref="LoadOptions.PasswordProvider"/> is, and only by
    /// <see cref="PresentationInfo.ReadProperties"/> for a document whose properties are encrypted.
    /// </summary>
    public Func<PasswordRequest, SecretValue?>? PasswordProvider { get; init; }

    /// <summary>
    /// Gets how many passwords <see cref="PresentationInfo.ReadProperties"/> verifies before it fails with <see cref="InvalidPasswordException"/>,
    /// from 1 to 10; <see cref="Password"/> counts as the first (spec 32 FR-SEC-003). The default is 3.
    /// </summary>
    public int MaxPasswordAttempts { get; init; } = DefaultMaxPasswordAttempts;

    /// <summary>
    /// Gets a value that tells whether the inspection also counts what the document holds and reports it as
    /// <see cref="PresentationInfo.Content"/> (spec 07 FR-DOM-309). The default is <see langword="false"/>: the counts read more of the package
    /// than the facts of FR-DOM-305 (spec 21 FR-PPTX-260), and <see cref="PresentationInfo.Content"/> is then <see langword="null"/>.
    /// </summary>
    public bool IncludeContentSummary { get; init; }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="TimeProvider"/>, <see cref="Diagnostics"/> or <see cref="Limits"/> is <see langword="null"/> or invalid, or
    /// <see cref="MaxPasswordAttempts"/> is not from 1 to 10; the <see cref="ArgumentException.ParamName"/> names the member.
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

        RequireNotNull(Limits, nameof(Limits));
        try
        {
            Limits.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Limits), "Limits is invalid: " + exception.Message);
        }

        if (MaxPasswordAttempts is < 1 or > MaxPasswordAttemptsLimit)
        {
            ThrowInvalid(
                nameof(MaxPasswordAttempts),
                FormattableString.Invariant($"The number of password attempts must be from 1 to {MaxPasswordAttemptsLimit}, but is {MaxPasswordAttempts}."));
        }
    }

    /// <summary>
    /// Returns the load options that carry the password sources of these options, for <see cref="PasswordResolution.Unlock"/>, which takes them
    /// from a <see cref="LoadOptions"/>.
    /// </summary>
    /// <returns>Load options with <see cref="Password"/>, <see cref="PasswordProvider"/>, <see cref="MaxPasswordAttempts"/>, the diagnostics, the limits and the clock.</returns>
    internal LoadOptions ToPasswordOptions()
    {
        return new LoadOptions
        {
            Password = Password,
            PasswordProvider = PasswordProvider,
            MaxPasswordAttempts = MaxPasswordAttempts,
            Diagnostics = Diagnostics,
            Limits = Limits,
            TimeProvider = TimeProvider,
        };
    }
}
