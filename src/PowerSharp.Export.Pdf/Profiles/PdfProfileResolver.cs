// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Profiles;

/// <summary>Finds the profile of an export, and the options as the profile changes them (spec 27 section 6.1, FR-PDF-005).</summary>
internal static class PdfProfileResolver
{
    private const string True = "true";
    private const string False = "false";

    /// <summary>Resolves the profile of options that are valid.</summary>
    /// <param name="options">The options.</param>
    /// <param name="reporter">The reporter that receives <c>PS2701</c>, or <see langword="null"/>.</param>
    /// <returns>The profile.</returns>
    /// <exception cref="PdfExportException">Two settings contradict each other (<c>PS2701</c>).</exception>
    public static PdfProfile Resolve(PdfExportOptions options, DiagnosticsReporter? reporter = null)
    {
        PdfCompliance compliance = options.Compliance;
        CheckCombination(compliance, reporter);
        var forced = new List<PdfProfileRule>();
        var disabled = new List<PdfProfileRule>();
        bool pdfA = compliance.PdfA != PdfAPart.None;
        bool pdfA1 = compliance.PdfA is PdfAPart.A1a or PdfAPart.A1b;
        bool accessible = compliance.PdfUa != PdfUaPart.None || compliance.Wtpdf != WtpdfConformance.None;
        bool standard = pdfA || accessible;
        string name = standard ? (compliance with { Version = compliance.RequiredVersion ?? compliance.Version }).ToString() : "";

        if (standard)
        {
            forced.Add(new PdfProfileRule("Version", PdfCompliance.GetVersionText(compliance.Version), name + " is defined for this version.", false));
        }

        if (options.Encryption is { } encryption)
        {
            compliance = compliance with { Version = ResolveEncryption(compliance, encryption, name, accessible, forced, reporter) };
        }

        if (standard)
        {
            forced.Add(new PdfProfileRule("EmbedCommonFontsForAscii", True, name + " needs every font to be embedded.", !options.Fonts.EmbedCommonFontsForAscii));
            forced.Add(new PdfProfileRule("WriteXmp", True, name + " is declared in the XMP metadata.", !options.Metadata.WriteXmp));
        }

        if (accessible || compliance.PdfA is PdfAPart.A1a or PdfAPart.A2a or PdfAPart.A3a)
        {
            forced.Add(new PdfProfileRule("Tagged", True, name + " needs a structure for assistive technology.", !options.Accessibility.Tagged));
        }

        if (accessible)
        {
            forced.Add(new PdfProfileRule("DisplayDocTitle", True, name + " needs viewers to show the title.", !options.Navigation.DisplayDocTitle));
        }

        if (pdfA)
        {
            forced.Add(new PdfProfileRule("OutputIntent", "sRGB", name + " needs the color space of the document.", false));
            disabled.Add(new PdfProfileRule("Encryption", False, name + " does not allow encryption.", false));
            disabled.Add(new PdfProfileRule("PageTransitions", False, name + " does not allow page transitions.", options.Navigation.PageTransitions));
        }

        if (pdfA1)
        {
            disabled.Add(new PdfProfileRule("Transparency", False, name + " does not allow transparency, so it is flattened.", false));
        }

        if (compliance.Version == PdfVersion.Pdf14)
        {
            string reason = pdfA1 ? name + " does not allow object streams." : "PDF 1.4 does not have object streams.";
            disabled.Add(new PdfProfileRule("ObjectStreams", False, reason, options.Compression.ObjectStreams));
        }

        if (pdfA && compliance.PdfA is not (PdfAPart.A3a or PdfAPart.A3b or PdfAPart.A3u or PdfAPart.A4f))
        {
            disabled.Add(new PdfProfileRule("EmbedOleData", False, name + " does not allow embedded files.", options.Attachments.EmbedOleData));
            if (options.Attachments.FileAttachmentAnnotations)
            {
                disabled.Add(new PdfProfileRule("FileAttachmentAnnotations", False, name + " does not allow embedded files.", true));
            }
        }

        // FR-PDF-297. Whether a formula or the extension adds a file is known only at the end of the export, which then settles the level.
        if (compliance.PdfA == PdfAPart.A4f && !PdfA4Profile.MayEmbedFiles(options) && !(accessible && options.Accessibility.MathMLForFormulas))
        {
            compliance = compliance with { PdfA = PdfAPart.A4 };
            forced.Add(new PdfProfileRule("PdfA", compliance.PdfA.ToString(), "PDF/A-4f is for documents with embedded files, and nothing is embedded.", true));
        }

        return new PdfProfile { Compliance = compliance, ForcedSettings = forced, DisabledFeatures = disabled };
    }

    /// <summary>Reports <c>PS2702</c> once for every setting that the profile changes.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="reporter">The reporter.</param>
    public static void Report(PdfProfile profile, DiagnosticsReporter reporter)
    {
        foreach (IReadOnlyList<PdfProfileRule> rules in (IReadOnlyList<PdfProfileRule>[])[profile.ForcedSettings, profile.DisabledFeatures])
        {
            foreach (PdfProfileRule rule in rules)
            {
                if (rule.ChangesOption)
                {
                    PdfSecurityHandler.ReportAdjustment(reporter, rule.Setting, rule.Value);
                }
            }
        }
    }

    /// <summary>Returns the options with the values that the profile uses.</summary>
    /// <param name="options">The options that the profile was resolved from.</param>
    /// <param name="profile">The profile.</param>
    /// <returns>The effective options.</returns>
    public static PdfExportOptions Apply(PdfExportOptions options, PdfProfile profile)
    {
        PdfExportOptions result = options with { Compliance = profile.Compliance };
        foreach (IReadOnlyList<PdfProfileRule> rules in (IReadOnlyList<PdfProfileRule>[])[profile.ForcedSettings, profile.DisabledFeatures])
        {
            foreach (PdfProfileRule rule in rules)
            {
                if (rule.ChangesOption)
                {
                    result = Apply(result, rule.Setting);
                }
            }
        }

        return result;
    }

    private static PdfExportOptions Apply(PdfExportOptions options, string setting)
    {
        return setting switch
        {
            "EmbedCommonFontsForAscii" => options with { Fonts = options.Fonts with { EmbedCommonFontsForAscii = true } },
            "WriteXmp" => options with { Metadata = options.Metadata with { WriteXmp = true } },
            "Tagged" => options with { Accessibility = options.Accessibility with { Tagged = true } },
            "DisplayDocTitle" => options with { Navigation = options.Navigation with { DisplayDocTitle = true } },
            "PageTransitions" => options with { Navigation = options.Navigation with { PageTransitions = false } },
            "ObjectStreams" => options with { Compression = options.Compression with { ObjectStreams = false } },
            "EmbedOleData" => options with { Attachments = options.Attachments with { EmbedOleData = false } },
            "FileAttachmentAnnotations" => options with { Attachments = options.Attachments with { FileAttachmentAnnotations = false } },
            "ExtractForAccessibility" => options with
            {
                Encryption = options.Encryption! with { Permissions = options.Encryption.Permissions | PdfPermissions.ExtractForAccessibility },
            },
            "EncryptMetadata" => options with { Encryption = options.Encryption! with { EncryptMetadata = true } },

            // The version and the PDF/A level are part of the compliance.
            _ => options,
        };
    }

    // The supported combinations of section 6.1.
    private static void CheckCombination(PdfCompliance compliance, DiagnosticsReporter? reporter)
    {
        (PdfVersion version, PdfAPart pdfA, PdfUaPart pdfUa, WtpdfConformance wtpdf) = compliance;
        bool pdfA1 = pdfA is PdfAPart.A1a or PdfAPart.A1b;
        bool pdfA4 = pdfA is PdfAPart.A4 or PdfAPart.A4f or PdfAPart.A4e;
        if (pdfA != PdfAPart.None && pdfUa != PdfUaPart.None && (pdfA1 || pdfA4 != (pdfUa == PdfUaPart.Ua2)))
        {
            Conflict(reporter, "PdfA = " + pdfA, "PdfUa = " + pdfUa);
        }

        if (wtpdf != WtpdfConformance.None)
        {
            if (pdfUa == PdfUaPart.Ua1)
            {
                Conflict(reporter, "PdfUa = " + pdfUa, "Wtpdf = " + wtpdf);
            }

            if (pdfA != PdfAPart.None && !pdfA4)
            {
                Conflict(reporter, "PdfA = " + pdfA, "Wtpdf = " + wtpdf);
            }

            // The list has WTPDF only together with PDF/UA-2.
            if (pdfUa == PdfUaPart.None)
            {
                Conflict(reporter, "PdfUa = " + pdfUa, "Wtpdf = " + wtpdf);
            }
        }

        if (compliance.RequiredVersion is { } required && required != version)
        {
            string standard = pdfA != PdfAPart.None ? "PdfA = " + pdfA : pdfUa != PdfUaPart.None ? "PdfUa = " + pdfUa : "Wtpdf = " + wtpdf;
            Conflict(reporter, "Version = " + version, standard);
        }
    }

    private static PdfVersion ResolveEncryption(
        PdfCompliance compliance,
        PdfEncryptionOptions encryption,
        string name,
        bool accessible,
        List<PdfProfileRule> forced,
        DiagnosticsReporter? reporter)
    {
        if (compliance.PdfA != PdfAPart.None)
        {
            Conflict(reporter, "PdfA = " + compliance.PdfA, "Encryption.Algorithm = " + encryption.Algorithm);
        }

        PdfVersion version = compliance.Version;
        (int major, int minor) = GetNumbers(version);
        PdfEncryptionVersion needed = PdfSecurityHandler.ResolveVersion(encryption.Algorithm, major, minor);
        if (needed.Conflict)
        {
            Conflict(reporter, "Version = " + version, "Encryption.Algorithm = " + encryption.Algorithm);
        }

        if (needed.Raised)
        {
            version = needed.Minor == 6 ? PdfVersion.Pdf16 : PdfVersion.Pdf17;
            forced.Add(new PdfProfileRule("Version", PdfCompliance.GetVersionText(version), "The encryption algorithm needs this version.", true));
        }

        if (accessible)
        {
            bool missing = (encryption.Permissions & PdfPermissions.ExtractForAccessibility) == 0;
            forced.Add(new PdfProfileRule("ExtractForAccessibility", True, name + " needs assistive technology to read the text.", missing));
        }

        if (encryption.Algorithm is PdfEncryptionAlgorithm.Rc4With40BitKey or PdfEncryptionAlgorithm.Rc4With128BitKey)
        {
            forced.Add(new PdfProfileRule("EncryptMetadata", True, "RC4 encryption always covers the metadata.", !encryption.EncryptMetadata));
        }

        return version;
    }

    internal static (int Major, int Minor) GetNumbers(PdfVersion version)
    {
        return version == PdfVersion.Pdf20 ? (2, 0) : (1, 4 + (int)version);
    }

    private static void Conflict(DiagnosticsReporter? reporter, string first, string second)
    {
        PdfExportException.Throw(reporter, DiagnosticDescriptors.OptionConflictsWithResolvedProfile, first + " cannot be combined with " + second + ".");
    }
}
