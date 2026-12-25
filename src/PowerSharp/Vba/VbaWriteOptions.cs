// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Vba;

/// <summary>
/// Options of writing a VBA project (spec 33 section 3.2, IR-VBA-003). They are composed into
/// <see cref="SaveOptions.Vba"/>.
/// </summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression. A value that is not defined is rejected as it
/// is assigned, and again by <see cref="Validate"/>.
/// </remarks>
public sealed record VbaWriteOptions
{
    private readonly VbaRemovalPolicy _onMacroFreeFormat = VbaRemovalPolicy.RemoveWithWarning;

    /// <summary>
    /// Gets what saving a presentation that has a project to a macro-free format does (FR-VBA-100). The default is
    /// <see cref="VbaRemovalPolicy.RemoveWithWarning"/>.
    /// </summary>
    /// <exception cref="ArgumentException">The assigned value is not a defined <see cref="VbaRemovalPolicy"/>.</exception>
    public VbaRemovalPolicy OnMacroFreeFormat
    {
        get => _onMacroFreeFormat;
        init
        {
            RequireDefined(value);
            _onMacroFreeFormat = value;
        }
    }

    /// <summary>
    /// Gets a value indicating whether digital signatures of the project are kept when the project is unchanged
    /// (FR-VBA-124, FR-VBA-125). The default is <see langword="true"/>; an edited project drops them with <c>PS3308</c>.
    /// </summary>
    public bool PreserveSignaturesWhenUnchanged { get; init; } = true;

    /// <summary>
    /// Gets the signature that the save makes for the VBA project (FR-VBA-126), or <see langword="null"/>, the default, for none. The signature is over the project as it is
    /// written, in the agile and the V3 scheme, and takes the place of every signature that the project was loaded with. A presentation without a project, or a format that leaves the
    /// project out, has nothing to sign.
    /// </summary>
    public VbaSignatureRequest? Signature { get; init; }

    /// <summary>Gets the default write options.</summary>
    public static VbaWriteOptions Default { get; } = new();

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">
    /// <see cref="OnMacroFreeFormat"/> is not a defined <see cref="VbaRemovalPolicy"/>; <see cref="ArgumentException.ParamName"/>
    /// is <c>OnMacroFreeFormat</c>.
    /// </exception>
    public void Validate()
    {
        RequireDefined(_onMacroFreeFormat);
    }

    private static void RequireDefined(VbaRemovalPolicy policy)
    {
        if (!Enum.IsDefined(policy))
        {
            Invalid(
                nameof(OnMacroFreeFormat),
                FormattableString.Invariant($"The value {(int)policy} is not a defined VBA removal policy."));
        }
    }

    [DoesNotReturn]
    private static void Invalid(string propertyName, string message)
    {
        throw new ArgumentException(message, propertyName);
    }
}
