// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf.Profiles;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Tests.Profiles;

/// <summary>T27.03.03: the supported combinations, the forced settings and the adjustments of spec 27 section 6.1.</summary>
[TestClass]
public sealed class PdfProfileResolverTests
{
    // Every combination that section 6.1 lists; the test tries all others and expects PS2701.
    private static readonly HashSet<string> s_supported =
    [
        "pdf-1.4", "pdf-1.5", "pdf-1.6", "pdf-1.7", "pdf-2.0", "pdfa-1a", "pdfa-1b",
        "pdfa-2a", "pdfa-2b", "pdfa-2u", "pdfa-3a", "pdfa-3b", "pdfa-3u",
        "pdfa-2a+pdfua-1", "pdfa-2b+pdfua-1", "pdfa-2u+pdfua-1", "pdfa-3a+pdfua-1", "pdfa-3b+pdfua-1", "pdfa-3u+pdfua-1",
        "pdfa-4", "pdfa-4f", "pdfa-4e", "pdfa-4+pdfua-2", "pdfa-4f+pdfua-2", "pdfa-4e+pdfua-2",
        "pdfa-4+pdfua-2+wtpdf-accessibility", "pdfa-4f+pdfua-2+wtpdf-accessibility", "pdfa-4e+pdfua-2+wtpdf-accessibility",
        "pdfa-4+pdfua-2+wtpdf-reuse", "pdfa-4f+pdfua-2+wtpdf-reuse", "pdfa-4e+pdfua-2+wtpdf-reuse",
        "pdfa-4+pdfua-2+wtpdf-accessibility+wtpdf-reuse", "pdfa-4f+pdfua-2+wtpdf-accessibility+wtpdf-reuse", "pdfa-4e+pdfua-2+wtpdf-accessibility+wtpdf-reuse",
        "pdfua-1", "pdfua-2", "pdfua-2+wtpdf-accessibility", "pdfua-2+wtpdf-reuse", "pdfua-2+wtpdf-accessibility+wtpdf-reuse",
    ];

    [TestMethod]
    public void EveryCombination_IsSupportedOrRefusedByTheList()
    {
        int supported = 0;
        foreach (PdfVersion version in Enum.GetValues<PdfVersion>())
        {
            foreach (PdfAPart pdfA in Enum.GetValues<PdfAPart>())
            {
                foreach (PdfUaPart pdfUa in Enum.GetValues<PdfUaPart>())
                {
                    foreach (WtpdfConformance wtpdf in Enum.GetValues<WtpdfConformance>())
                    {
                        var compliance = new PdfCompliance(version, pdfA, pdfUa, wtpdf);
                        var options = new PdfExportOptions { Compliance = compliance, Attachments = new PdfAttachmentOptions { EmbedOleData = true } };
                        if (s_supported.Contains(compliance.ToString()))
                        {
                            Assert.AreEqual(compliance, PdfProfileResolver.Resolve(options).Compliance);
                            supported++;
                        }
                        else
                        {
                            PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => PdfProfileResolver.Resolve(options), compliance.ToString());
                            Assert.AreEqual("PS2701", exception.Code.ToString());
                        }
                    }
                }
            }
        }

        Assert.AreEqual(s_supported.Count, supported);
    }

    [TestMethod]
    public void AConflict_NamesBothSettingsAndIsReported()
    {
        var sink = new CollectingDiagnosticsSink();
        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(
            () => PdfProfileResolver.Resolve(
                new PdfExportOptions { Compliance = new PdfCompliance(PdfVersion.Pdf14, PdfAPart.A1b, PdfUaPart.Ua1) },
                new DiagnosticsReporter(sink)));

        Assert.Contains("PdfA = A1b", exception.Message);
        Assert.Contains("PdfUa = Ua1", exception.Message);
        Assert.AreEqual("PS2701", sink.Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    [DataRow("pdfa-2b", PdfEncryptionAlgorithm.Aes256, "PdfA = A2b")]
    [DataRow("pdf-2.0", PdfEncryptionAlgorithm.Aes128, "Version = Pdf20")]
    [DataRow("pdf-2.0", PdfEncryptionAlgorithm.Rc4With40BitKey, "Version = Pdf20")]
    [DataRow("pdfua-2", PdfEncryptionAlgorithm.Rc4With128BitKey, "Version = Pdf20")]
    public void EncryptionThatTheProfileForbids_IsAConflict(string compliance, PdfEncryptionAlgorithm algorithm, string other)
    {
        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => PdfProfileResolver.Resolve(Encrypted(compliance, algorithm)));

        Assert.AreEqual("PS2701", exception.Code.ToString());
        Assert.Contains(other, exception.Message);
        Assert.Contains("Encryption.Algorithm = " + algorithm, exception.Message);
    }

    // Requested version, algorithm, version of the file (FR-PDF-361).
    [TestMethod]
    [DataRow("pdf-1.4", PdfEncryptionAlgorithm.Rc4With40BitKey, PdfVersion.Pdf14)]
    [DataRow("pdf-1.4", PdfEncryptionAlgorithm.Rc4With128BitKey, PdfVersion.Pdf14)]
    [DataRow("pdf-1.4", PdfEncryptionAlgorithm.Aes128, PdfVersion.Pdf16)]
    [DataRow("pdf-1.5", PdfEncryptionAlgorithm.Aes256, PdfVersion.Pdf17)]
    [DataRow("pdf-1.7", PdfEncryptionAlgorithm.Aes128, PdfVersion.Pdf17)]
    [DataRow("pdf-2.0", PdfEncryptionAlgorithm.Aes256, PdfVersion.Pdf20)]
    public void Encryption_RaisesTheVersion(string compliance, PdfEncryptionAlgorithm algorithm, PdfVersion expected)
    {
        PdfExportOptions options = Encrypted(compliance, algorithm);
        PdfProfile profile = PdfProfileResolver.Resolve(options);

        Assert.AreEqual(expected, profile.Version);
        Assert.AreEqual(expected != options.Compliance.Version, Changed(profile).Any(static rule => rule.Setting == "Version"));
    }

    // The table of section 6.1: what is forced and what is off, without looking at whether an option changes.
    [TestMethod]
    [DataRow("pdf-1.4", "", "ObjectStreams=false")]
    [DataRow("pdf-1.7", "", "")]
    [DataRow("pdfa-1a", "Version=1.4 EmbedCommonFontsForAscii=true WriteXmp=true Tagged=true OutputIntent=sRGB", "Encryption=false PageTransitions=false Transparency=false ObjectStreams=false EmbedOleData=false")]
    [DataRow("pdfa-1b", "Version=1.4 EmbedCommonFontsForAscii=true WriteXmp=true OutputIntent=sRGB", "Encryption=false PageTransitions=false Transparency=false ObjectStreams=false EmbedOleData=false")]
    [DataRow("pdfa-2b", "Version=1.7 EmbedCommonFontsForAscii=true WriteXmp=true OutputIntent=sRGB", "Encryption=false PageTransitions=false EmbedOleData=false")]
    [DataRow("pdfa-3a", "Version=1.7 EmbedCommonFontsForAscii=true WriteXmp=true Tagged=true OutputIntent=sRGB", "Encryption=false PageTransitions=false")]
    [DataRow("pdfa-4", "Version=2.0 EmbedCommonFontsForAscii=true WriteXmp=true OutputIntent=sRGB", "Encryption=false PageTransitions=false EmbedOleData=false")]
    [DataRow("pdfua-1", "Version=1.7 EmbedCommonFontsForAscii=true WriteXmp=true Tagged=true DisplayDocTitle=true", "")]
    [DataRow("pdfua-2+wtpdf-reuse", "Version=2.0 EmbedCommonFontsForAscii=true WriteXmp=true Tagged=true DisplayDocTitle=true", "")]
    public void EveryProfile_ForcesTheSettingsOfTheTable(string compliance, string forced, string disabled)
    {
        PdfProfile profile = PdfProfileResolver.Resolve(new PdfExportOptions { Compliance = PdfCompliance.Parse(compliance) });

        Assert.AreEqual(forced, string.Join(' ', profile.ForcedSettings.Select(static rule => rule.Setting + "=" + rule.Value)));
        Assert.AreEqual(disabled, string.Join(' ', profile.DisabledFeatures.Select(static rule => rule.Setting + "=" + rule.Value)));
        Assert.IsTrue(profile.ForcedSettings.Concat(profile.DisabledFeatures).All(static rule => rule.Reason.EndsWith('.')));
    }

    [TestMethod]
    [DataRow("pdf-1.4", "ObjectStreams")]
    [DataRow("pdf-1.5", "")]
    [DataRow("pdfa-1b", "EmbedCommonFontsForAscii WriteXmp PageTransitions ObjectStreams EmbedOleData")]
    [DataRow("pdfa-3b", "EmbedCommonFontsForAscii WriteXmp PageTransitions")]
    [DataRow("pdfa-2a", "EmbedCommonFontsForAscii WriteXmp Tagged PageTransitions EmbedOleData")]
    [DataRow("pdfua-1", "EmbedCommonFontsForAscii WriteXmp Tagged DisplayDocTitle")]
    public void ChangedOptions_AreReportedOnceAndApplied(string compliance, string expected)
    {
        var options = new PdfExportOptions
        {
            Compliance = PdfCompliance.Parse(compliance),
            Fonts = new PdfFontOptions { EmbedCommonFontsForAscii = false },
            Metadata = new PdfMetadataOptions { WriteXmp = false },
            Accessibility = new PdfAccessibilityOptions { Tagged = false },
            Navigation = new PdfNavigationOptions { DisplayDocTitle = false, PageTransitions = true },
            Attachments = new PdfAttachmentOptions { EmbedOleData = true },
        };
        PdfProfile profile = PdfProfileResolver.Resolve(options);
        var sink = new CollectingDiagnosticsSink();
        PdfProfileResolver.Report(profile, new DiagnosticsReporter(sink));

        Assert.AreEqual(expected, string.Join(' ', sink.Diagnostics.Select(static item => item.Arguments.Single(static argument => argument.Key == "setting").Value)));
        Assert.IsTrue(sink.Diagnostics.All(static item => item.Code.ToString() == "PS2702" && item.Severity == DiagnosticSeverity.Info));

        // The effective options need no further change.
        Assert.IsEmpty(Changed(PdfProfileResolver.Resolve(PdfProfileResolver.Apply(options, profile))));
    }

    [TestMethod]
    public void Encryption_AdjustsPermissionsAndMetadata()
    {
        PdfExportOptions accessible = Encrypted("pdfua-1", PdfEncryptionAlgorithm.Aes256) with
        {
            Encryption = new PdfEncryptionOptions { Permissions = PdfPermissions.Print },
        };
        PdfProfile profile = PdfProfileResolver.Resolve(accessible);
        Assert.AreEqual("ExtractForAccessibility", Changed(profile).Single().Setting);
        Assert.AreEqual(PdfPermissions.Print | PdfPermissions.ExtractForAccessibility, PdfProfileResolver.Apply(accessible, profile).Encryption!.Permissions);

        PdfExportOptions rc4 = new() { Encryption = new PdfEncryptionOptions { Algorithm = PdfEncryptionAlgorithm.Rc4With128BitKey, EncryptMetadata = false } };
        profile = PdfProfileResolver.Resolve(rc4);
        Assert.AreEqual("EncryptMetadata", Changed(profile).Single().Setting);
        Assert.IsTrue(PdfProfileResolver.Apply(rc4, profile).Encryption!.EncryptMetadata);

        PdfExportOptions aes = new() { Encryption = new PdfEncryptionOptions { Algorithm = PdfEncryptionAlgorithm.Aes128, EncryptMetadata = false } };
        Assert.IsEmpty(Changed(PdfProfileResolver.Resolve(aes)));
    }

    [TestMethod]
    public void PdfA4f_WithoutFiles_IsPdfA4()
    {
        // With the MathML of formulas a file can still be embedded, so the end of the export decides (PdfA4ProfileTests).
        var options = new PdfExportOptions { Compliance = PdfCompliance.PdfA4f, Accessibility = new PdfAccessibilityOptions { MathMLForFormulas = false } };
        PdfProfile profile = PdfProfileResolver.Resolve(options);
        Assert.AreEqual(PdfAPart.A4, profile.PdfA);
        Assert.AreEqual("PdfA", Changed(profile).Single().Setting);

        Assert.AreEqual(PdfAPart.A4f, PdfProfileResolver.Resolve(options with { Attachments = new PdfAttachmentOptions { EmbedOleData = true } }).PdfA);
        Assert.AreEqual(PdfAPart.A4f, PdfProfileResolver.Resolve(options with { Accessibility = new PdfAccessibilityOptions() }).PdfA);
    }

    private static PdfExportOptions Encrypted(string compliance, PdfEncryptionAlgorithm algorithm)
    {
        return new PdfExportOptions { Compliance = PdfCompliance.Parse(compliance), Encryption = new PdfEncryptionOptions { Algorithm = algorithm } };
    }

    private static List<PdfProfileRule> Changed(PdfProfile profile)
    {
        return [.. profile.ForcedSettings.Concat(profile.DisabledFeatures).Where(static rule => rule.ChangesOption)];
    }
}
