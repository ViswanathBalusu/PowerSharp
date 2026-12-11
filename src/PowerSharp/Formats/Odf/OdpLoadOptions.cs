// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Formats.Odf;

/// <summary>How a gradient angle without a unit is read from an ODP file (spec 23 section 3.3).</summary>
public enum UnitlessAngleMode
{
    /// <summary>The producer decides (FR-ODP-171): the OpenOffice.org and LibreOffice lineage is read as tenths of a degree, all other producers as degrees. It is the default.</summary>
    ByGenerator = 0,

    /// <summary>A unitless angle is in degrees.</summary>
    Degrees = 1,

    /// <summary>A unitless angle is in tenths of a degree.</summary>
    TenthsOfDegree = 2,
}

/// <summary>
/// Options of reading an ODP, OTP or FODP document (spec 23 section 3.3, IR-ODP-001). The defaults read what the library itself and common
/// producers write.
/// </summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression, and call <see cref="Validate"/> to check it. The shared load settings
/// (diagnostics, limits, blob store) are those of <see cref="LoadOptions"/>.
/// </remarks>
public sealed record OdpLoadOptions : OptionsBase
{
    /// <summary>
    /// Gets a value indicating whether the master pages that the library wrote with round-trip markers are regrouped into the original
    /// masters and layouts. The default is <see langword="true"/>.
    /// </summary>
    public bool UseRoundTripMarkers { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether attributes of the <c>loext:</c> and <c>officeooo:</c> namespaces that the mapping knows are honoured.
    /// The default is <see langword="true"/>.
    /// </summary>
    public bool ReadExtensions { get; init; } = true;

    /// <summary>Gets how unitless gradient angles are read. The default is <see cref="UnitlessAngleMode.ByGenerator"/>.</summary>
    public UnitlessAngleMode UnitlessGradientAngles { get; init; } = UnitlessAngleMode.ByGenerator;

    /// <summary>
    /// Gets a value indicating whether the load fills <c>Presentation.LoadReport</c> with the losses and approximations of the conversion
    /// (IR-ODP-004). The default is <see langword="true"/>.
    /// </summary>
    public bool ReportConversion { get; init; } = true;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><see cref="UnitlessGradientAngles"/> is not a member of <see cref="UnitlessAngleMode"/>.</exception>
    public override void Validate()
    {
        if (!Enum.IsDefined(UnitlessGradientAngles))
        {
            ThrowInvalid(
                nameof(UnitlessGradientAngles),
                FormattableString.Invariant($"The unitless angle mode must be ByGenerator, Degrees or TenthsOfDegree, but is {(int)UnitlessGradientAngles}."));
        }
    }
}
