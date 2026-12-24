// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Conversion;
using PowerSharp.Primitives;

namespace PowerSharp.Formats.Ppt;

/// <summary>The class identifiers that PowerPoint 97-2003 files carry (spec 22 section 3.3).</summary>
public static class PptClassIds
{
    /// <summary>
    /// The class identifier of the root storage of a PowerPoint 97-2003 presentation, <c>{64818D10-4F9B-11CF-86EA-00AA00B929E8}</c>
    /// (FR-PPT-005). It is the default of <see cref="PptSaveOptions.RootStorageClassId"/>.
    /// </summary>
    public static readonly Guid Presentation = new("64818D10-4F9B-11CF-86EA-00AA00B929E8");
}

/// <summary>
/// Options of writing a PPT, PPS or POT document (spec 22 section 3.3, IR-PPT-001). The defaults write the most complete file that
/// PowerPoint 97-2003 and PowerPoint 2007+ both open.
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression, and call <see cref="Validate"/> to check it. The shared save settings
/// (diagnostics, time provider, layout services) are those of <see cref="SaveOptions"/>.
/// </para>
/// </remarks>
public sealed record PptSaveOptions : OptionsBase
{
    /// <summary>
    /// Gets the class identifier of the root storage of the compound file (FR-PPT-005). The default is
    /// <see cref="PptClassIds.Presentation"/>; <see cref="Guid.Empty"/> writes a root storage without one. The same value is written for
    /// <c>.ppt</c>, <c>.pps</c> and <c>.pot</c> files (FR-PPT-338).
    /// </summary>
    public Guid RootStorageClassId { get; init; } = PptClassIds.Presentation;

    /// <summary>
    /// Gets a value indicating whether the OOXML that lets PowerPoint 2007+ restore what the binary records lack (theme, layouts, color map,
    /// text styles, timing) is written in <c>RoundTrip*12</c> records (FR-PPT-332). The default is <see langword="true"/>.
    /// </summary>
    public bool WriteRoundTripRecords { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether <c>AnimationInfoAtom</c> approximations of the animations are written for PowerPoint 97 (FR-PPT-327).
    /// The default is <see langword="true"/>.
    /// </summary>
    public bool WriteLegacyAnimation { get; init; } = true;

    /// <summary>Gets a value indicating whether metafile blips are compressed with DEFLATE (FR-PPT-324). The default is <see langword="true"/>.</summary>
    public bool CompressMetafiles { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the storages of embedded OLE objects and the VBA storage are compressed (FR-PPT-330, FR-PPT-334).
    /// The default is <see langword="true"/>.
    /// </summary>
    public bool CompressEmbeddedStorages { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the thumbnail property is written when a thumbnail service is present (FR-PPT-336). The default is
    /// <see langword="true"/>.
    /// </summary>
    public bool WriteThumbnail { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the fonts whose embedding permissions allow it are embedded as <c>FontEmbedDataBlob</c> (FR-PPT-337).
    /// The default is <see langword="false"/>.
    /// </summary>
    public bool EmbedFonts { get; init; }

    /// <summary>
    /// Gets a value indicating whether lossless OOXML copies of the downgraded elements are stored in a private programmable binary tag, so
    /// that a PowerSharp-to-PowerSharp round trip loses nothing (FR-PPT-370, an enhancement). The default is <see langword="false"/>.
    /// </summary>
    public bool PreserveDowngradedOoxml { get; init; }

    /// <summary>
    /// Gets the handler that names a file for embedded videos and for embedded sounds that are not WAV, which the format cannot embed (FR-PPT-329), or
    /// <see langword="null"/> (the default) to keep only their poster pictures.
    /// </summary>
    public IMediaLinkHandler? MediaLinks { get; init; }

    /// <summary>
    /// Gets what the save does when PPT cannot hold a value exactly (FR-PPT-351). The default is
    /// <see cref="ConversionLossPolicy.ApproximateAndReport"/>.
    /// </summary>
    public ConversionLossPolicy LossPolicy { get; init; } = ConversionLossPolicy.ApproximateAndReport;

    /// <summary>
    /// Gets the collector that receives the <see cref="ConversionReport"/> of the save (FR-PPT-350), or <see langword="null"/> (the default)
    /// when the caller does not want it. The collector is a reference: copies of the options share it.
    /// </summary>
    public ConversionReportCollector? ReportCollector { get; init; }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><see cref="LossPolicy"/> is not a member of its enumeration; the <see cref="ArgumentException.ParamName"/> is the name of the property.</exception>
    /// <remarks>
    /// <see cref="RootStorageClassId"/> accepts any value, and the other members except <see cref="LossPolicy"/> are flags or references.
    /// </remarks>
    public override void Validate()
    {
        if (!Enum.IsDefined(LossPolicy))
        {
            ThrowInvalid(
                nameof(LossPolicy),
                FormattableString.Invariant($"The loss policy must be ApproximateAndReport, DropAndReport or Fail, but is {(int)LossPolicy}."));
        }
    }
}
