// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Conversion;
using PowerSharp.Primitives;

namespace PowerSharp.Formats.Odf;

/// <summary>The edition of the OpenDocument standard that an ODP file is written for (spec 23 section 3.3).</summary>
public enum OdfVersion
{
    /// <summary>OpenDocument 1.2.</summary>
    Odf12 = 0,

    /// <summary>OpenDocument 1.3, the default.</summary>
    Odf13 = 1,

    /// <summary>OpenDocument 1.4. It is enabled once ODF 1.4 is an OASIS Standard (D-056).</summary>
    Odf14 = 2,
}

/// <summary>The producer extensions that an ODP file is written with (spec 23 section 3.3). Combine the members with <c>|</c>.</summary>
[Flags]
public enum OdfExtensions
{
    /// <summary>No extension: the output uses only elements and attributes of the chosen ODF version.</summary>
    None = 0,

    /// <summary>The <c>loext:</c> and <c>officeooo:</c> extensions that LibreOffice reads.</summary>
    LibreOffice = 1,

    /// <summary>The markers that let PowerSharp restore the original masters, layouts and structure when it reads the file again.</summary>
    PowerSharpRoundTrip = 2,
}

/// <summary>Whether tables are written with their table template as well as direct cell styles (spec 23 FR-ODP-382).</summary>
public enum TableStyleOutput
{
    /// <summary>A <c>table:table-template</c> and the <c>table:use-*</c> flags are written next to the direct styles. It is the default.</summary>
    TemplateAndDirect = 0,

    /// <summary>Only the direct cell styles that were resolved from the effective table style are written.</summary>
    DirectOnly = 1,
}

/// <summary>
/// Options of writing an ODP, OTP or FODP document (spec 23 section 3.3, IR-ODP-001).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression, and call <see cref="Validate"/> to check it. The shared save settings
/// (diagnostics, layout services) are those of <see cref="SaveOptions"/>.
/// </para>
/// <para>
/// <see cref="Flat"/> and <see cref="Template"/> are mutually exclusive: a flat document is a <c>.fodp</c> file and a template is a package
/// with the template media type. <see cref="LossPolicy"/> and <see cref="ReportCollector"/> are shared with the PPT writer (spec 22 section 3.3).
/// </para>
/// </remarks>
public sealed record OdpSaveOptions : OptionsBase
{
    /// <summary>Gets the ODF edition to write. The default is <see cref="OdfVersion.Odf13"/>.</summary>
    public OdfVersion Version { get; init; } = OdfVersion.Odf13;

    /// <summary>
    /// Gets the producer extensions to write. The default is <see cref="OdfExtensions.LibreOffice"/> together with
    /// <see cref="OdfExtensions.PowerSharpRoundTrip"/>.
    /// </summary>
    public OdfExtensions Extensions { get; init; } = OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip;

    /// <summary>Gets a value indicating whether a flat document (FODP, one XML file) is written instead of a package. The default is <see langword="false"/>.</summary>
    public bool Flat { get; init; }

    /// <summary>Gets a value indicating whether a template (OTP) is written instead of a presentation. The default is <see langword="false"/>.</summary>
    public bool Template { get; init; }

    /// <summary>Gets how table styles are written. The default is <see cref="TableStyleOutput.TemplateAndDirect"/>.</summary>
    public TableStyleOutput TableStyles { get; init; } = TableStyleOutput.TemplateAndDirect;

    /// <summary>
    /// Gets a value indicating whether <c>Thumbnails/thumbnail.png</c> is written; it needs a thumbnail service in the layout services. The
    /// default is <see langword="true"/>.
    /// </summary>
    public bool WriteThumbnail { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether a PNG replacement image is written for every chart and embedded object. The default is
    /// <see langword="true"/>.
    /// </summary>
    public bool WriteObjectReplacements { get; init; } = true;

    /// <summary>Gets a value indicating whether a PNG is written next to every SVG image as a fallback. The default is <see langword="true"/>.</summary>
    public bool WriteSvgRasterFallback { get; init; } = true;

    /// <summary>Gets a value indicating whether embeddable fonts are embedded. The default is <see langword="false"/>.</summary>
    public bool EmbedFonts { get; init; }

    /// <summary>Gets the encryption settings, used when the presentation has a password. The default is <c>new OdfEncryptionOptions()</c>.</summary>
    public OdfEncryptionOptions Encryption { get; init; } = new();

    /// <summary>
    /// Gets what the save does when ODP cannot hold a value exactly (FR-ODP-400). The default is
    /// <see cref="ConversionLossPolicy.ApproximateAndReport"/>.
    /// </summary>
    public ConversionLossPolicy LossPolicy { get; init; } = ConversionLossPolicy.ApproximateAndReport;

    /// <summary>
    /// Gets the collector that receives the <see cref="ConversionReport"/> of the save (IR-ODP-003), or <see langword="null"/> (the default)
    /// when the caller does not want it. The collector is a reference: copies of the options share it.
    /// </summary>
    public ConversionReportCollector? ReportCollector { get; init; }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="Version"/>, <see cref="TableStyles"/>, <see cref="LossPolicy"/> or <see cref="Extensions"/> has an undefined value; <see cref="Flat"/> and
    /// <see cref="Template"/> are both set; <see cref="Encryption"/> is <see langword="null"/> or invalid (its
    /// <see cref="ArgumentException.ParamName"/> is <c>Encryption</c>); or <see cref="OdfEncryptionOptions.Cipher"/> is
    /// <see cref="OdfCipher.Aes256Gcm"/> while <see cref="Version"/> is not <see cref="OdfVersion.Odf14"/>,
    /// or it has <see cref="OdfEncryptionOptions.OpenPgpRecipients"/> while <see cref="Version"/> is <see cref="OdfVersion.Odf12"/>.
    /// </exception>
    public override void Validate()
    {
        if (!Enum.IsDefined(Version))
        {
            ThrowInvalid(nameof(Version), FormattableString.Invariant($"The ODF version must be Odf12, Odf13 or Odf14, but is {(int)Version}."));
        }

        if (((int)Extensions & ~(int)(OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip)) != 0)
        {
            ThrowInvalid(nameof(Extensions), FormattableString.Invariant($"The extensions must combine LibreOffice and PowerSharpRoundTrip only, but are {(int)Extensions}."));
        }

        if (!Enum.IsDefined(TableStyles))
        {
            ThrowInvalid(nameof(TableStyles), FormattableString.Invariant($"The table style output must be TemplateAndDirect or DirectOnly, but is {(int)TableStyles}."));
        }

        if (!Enum.IsDefined(LossPolicy))
        {
            ThrowInvalid(nameof(LossPolicy), FormattableString.Invariant($"The loss policy must be ApproximateAndReport, DropAndReport or Fail, but is {(int)LossPolicy}."));
        }

        if (Flat && Template)
        {
            ThrowInvalid(nameof(Template), "Flat and Template are mutually exclusive: a flat document (FODP) cannot be a template (OTP).");
        }

        RequireNotNull(Encryption, nameof(Encryption));
        try
        {
            Encryption.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Encryption), "Encryption is invalid: " + exception.Message);
        }

        if (Encryption.Cipher == OdfCipher.Aes256Gcm && Version != OdfVersion.Odf14)
        {
            ThrowInvalid(nameof(Encryption), "The cipher Aes256Gcm requires Version to be Odf14.");
        }

        if (Encryption.OpenPgpRecipients.Count > 0 && Version == OdfVersion.Odf12)
        {
            ThrowInvalid(nameof(Encryption), "OpenPGP recipients require Version to be Odf13 or Odf14.");
        }
    }

    /// <summary>
    /// Returns the document format that these options write: <see cref="DocumentFormat.Fodp"/> for <see cref="Flat"/>,
    /// <see cref="DocumentFormat.Otp"/> for <see cref="Template"/> and <see cref="DocumentFormat.Odp"/> otherwise.
    /// </summary>
    /// <returns>The format; for the invalid combination of both flags, <see cref="DocumentFormat.Fodp"/>.</returns>
    internal DocumentFormat ToDocumentFormat()
    {
        if (Flat)
        {
            return DocumentFormat.Fodp;
        }

        return Template ? DocumentFormat.Otp : DocumentFormat.Odp;
    }
}
