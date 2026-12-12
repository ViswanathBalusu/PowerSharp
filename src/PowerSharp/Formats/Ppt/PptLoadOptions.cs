// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Formats.Ppt;

/// <summary>Which animation records of a PPT file the reader builds the animation model from (spec 22 section 3.3, FR-PPT-203).</summary>
public enum LegacyAnimationMode
{
    /// <summary>The round-trip timing XML is used when it is valid, then the PowerPoint 2002+ extended timing, then the legacy records. It is the default.</summary>
    PreferExtendedTiming = 0,

    /// <summary>Only the legacy animation records (<c>AnimationInfoAtom</c>) are read; the timing XML and the extended timing are ignored.</summary>
    LegacyOnly = 1,

    /// <summary>No animation is read.</summary>
    Ignore = 2,
}

/// <summary>What the reader does with a PowerPoint 95 file (spec 22 section 3.3).</summary>
public enum PowerPoint95Handling
{
    /// <summary>The load fails: PowerPoint 95 is detected but not read. It is the default.</summary>
    Reject = 0,

    /// <summary>The reader reads what it can of the file. Priority P3; until it lands the load fails as it does for <see cref="Reject"/>.</summary>
    ReadBestEffort = 1,
}

/// <summary>
/// Options of reading a PPT, PPS or POT document (spec 22 section 3.3, IR-PPT-001). The defaults give the most complete model that the
/// file can yield.
/// </summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression, and call <see cref="Validate"/> to check it. The shared load settings
/// (diagnostics, limits, blob store, password) are those of <see cref="LoadOptions"/>.
/// </remarks>
public sealed record PptLoadOptions : OptionsBase
{
    /// <summary>
    /// Gets a value indicating whether the OOXML that PowerPoint 2007+ stores in <c>RoundTrip*12</c> records is used to restore the fidelity
    /// that the binary records lack (theme, layouts, color map, text styles, timing). The default is <see langword="true"/>.
    /// </summary>
    public bool UseRoundTripRecords { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the reader scans for the last <c>UserEditAtom</c> when the <c>Current User</c> stream is missing or
    /// unusable (FR-PPT-026). The default is <see langword="true"/>; when it is <see langword="false"/> such a file fails to load with
    /// <c>CorruptDocumentException</c>.
    /// </summary>
    public bool RecoverMissingCurrentUser { get; init; } = true;

    /// <summary>Gets which animation records the reader builds the animation model from. The default is <see cref="LegacyAnimationMode.PreferExtendedTiming"/>.</summary>
    public LegacyAnimationMode LegacyAnimation { get; init; } = LegacyAnimationMode.PreferExtendedTiming;

    /// <summary>Gets what the reader does with a PowerPoint 95 file. The default is <see cref="PowerPoint95Handling.Reject"/>.</summary>
    public PowerPoint95Handling PowerPoint95 { get; init; } = PowerPoint95Handling.Reject;

    /// <summary>
    /// Gets a value indicating whether the load fills <c>Presentation.LoadReport</c> with the records that cannot be mapped and the
    /// approximations that were applied (IR-PPT-004). The default is <see langword="true"/>.
    /// </summary>
    public bool ReportConversion { get; init; } = true;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="LegacyAnimation"/> or <see cref="PowerPoint95"/> is not a member of its enumeration; the <see cref="ArgumentException.ParamName"/>
    /// is the name of the property.
    /// </exception>
    public override void Validate()
    {
        if (!Enum.IsDefined(LegacyAnimation))
        {
            ThrowInvalid(
                nameof(LegacyAnimation),
                FormattableString.Invariant($"The legacy animation mode must be PreferExtendedTiming, LegacyOnly or Ignore, but is {(int)LegacyAnimation}."));
        }

        if (!Enum.IsDefined(PowerPoint95))
        {
            ThrowInvalid(
                nameof(PowerPoint95),
                FormattableString.Invariant($"The PowerPoint 95 handling must be Reject or ReadBestEffort, but is {(int)PowerPoint95}."));
        }
    }
}
