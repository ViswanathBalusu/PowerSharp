// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Export.Pdf;

/// <summary>What an export with certain options writes: the standards, what they force and what they do not allow (spec 27 section 6.1).</summary>
/// <remarks><see cref="PdfExport.ResolveProfile"/> returns it without writing anything.</remarks>
public sealed record PdfProfile
{
    /// <summary>Gets the standards that the file conforms to, with <see cref="Version"/> as the version.</summary>
    /// <remarks>PDF/A-4f without anything to embed becomes PDF/A-4 (FR-PDF-297).</remarks>
    public required PdfCompliance Compliance { get; init; }

    /// <summary>Gets the version of the file. Encryption can raise it (FR-PDF-361).</summary>
    public PdfVersion Version => Compliance.Version;

    /// <summary>Gets the part and level of PDF/A.</summary>
    public PdfAPart PdfA => Compliance.PdfA;

    /// <summary>Gets the part of PDF/UA.</summary>
    public PdfUaPart PdfUa => Compliance.PdfUa;

    /// <summary>Gets the conformance to Well-Tagged PDF.</summary>
    public WtpdfConformance Wtpdf => Compliance.Wtpdf;

    /// <summary>Gets the settings whose value the profile decides, in a fixed order.</summary>
    public required IReadOnlyList<PdfProfileRule> ForcedSettings { get; init; }

    /// <summary>Gets what the profile does not allow, in a fixed order.</summary>
    public required IReadOnlyList<PdfProfileRule> DisabledFeatures { get; init; }
}

/// <summary>One setting that a profile decides (spec 27 section 6.1).</summary>
/// <param name="Setting">The name of the setting, for example <c>ObjectStreams</c>.</param>
/// <param name="Value">The value that the export uses, for example <c>false</c>.</param>
/// <param name="Reason">Why, as one English sentence.</param>
/// <param name="ChangesOption">Whether the options ask for something else. The export then reports <c>PS2702</c>.</param>
public sealed record PdfProfileRule(string Setting, string Value, string Reason, bool ChangesOption);
