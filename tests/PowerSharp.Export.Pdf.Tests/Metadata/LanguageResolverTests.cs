// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Metadata;

/// <summary>
/// Tests of the document language (T27.14.04, FR-PDF-277, SR-PDF-006): the order of the sources, the BCP 47 well-formedness rules of
/// RFC 5646 section 2.1 (the valid and invalid tags below are examples of that section and of its appendix A), <c>PS2724</c> before any
/// byte is written, and <c>/Lang</c> and <c>dc:language</c> in the file.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LanguageResolverTests
{
    // Resolution order -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("SR-PDF-006")]
    [Requirement("FR-PDF-277")]
    public void Resolve_TakesTheOptionFirstThenTheDefaultTextStyleThenTheFirstRun()
    {
        Assert.AreEqual("de-CH", LanguageResolver.Resolve("de-CH", "fr", "it"));
        Assert.AreEqual("fr", LanguageResolver.Resolve(null, "fr", "it"));
        Assert.AreEqual("fr", LanguageResolver.Resolve(string.Empty, "fr", "it"));
        Assert.AreEqual("it", LanguageResolver.Resolve(null, null, "it"));
        Assert.AreEqual("it", LanguageResolver.Resolve("  ", string.Empty, "it"));
        Assert.IsNull(LanguageResolver.Resolve(null, null, null));
    }

    [TestMethod]
    [Requirement("SR-PDF-006")]
    public void Resolve_TrimsWhiteSpaceAndKeepsTheCaseOfTheTag()
    {
        Assert.AreEqual("zh-Hant-TW", LanguageResolver.Resolve("  zh-Hant-TW ", null, null));
        Assert.AreEqual("en-us", LanguageResolver.Resolve(null, " en-us", null));
    }

    [TestMethod]
    [Requirement("SR-PDF-006")]
    [DataRow("und")]
    [DataRow("UND")]
    [DataRow("x-none")]
    [DataRow("X-None")]
    [DataRow("not a tag")]
    [DataRow("en_US")]
    public void Resolve_SkipsDocumentLanguagesThatSayNothingOrAreNotTags(string unusable)
    {
        Assert.AreEqual("it", LanguageResolver.Resolve(null, unusable, "it"));
        Assert.IsNull(LanguageResolver.Resolve(null, unusable, unusable));
    }

    [TestMethod]
    [Requirement("SR-PDF-006")]
    public void Resolve_WithAnExplicitPlaceholder_MeansNoLanguageWithoutAskingTheDocument()
    {
        Assert.IsNull(LanguageResolver.Resolve("und", "fr", "it"));
        Assert.IsNull(LanguageResolver.Resolve("x-none", "fr", "it"));
    }

    [TestMethod]
    [Requirement("SR-PDF-006")]
    public void Resolve_WithAMalformedOption_ThrowsAnArgumentException()
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => LanguageResolver.Resolve("en_US", "fr", null));

        Assert.AreEqual("optionLanguage", exception.ParamName);
    }

    // BCP 47 ----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("SR-PDF-006")]
    [DataRow("en")]
    [DataRow("de")]
    [DataRow("fil")]
    [DataRow("mn-Cyrl")]
    [DataRow("de-CH")]
    [DataRow("EN-us")]
    [DataRow("es-419")]
    [DataRow("zh-Hant")]
    [DataRow("zh-Hant-TW")]
    [DataRow("zh-cmn-Hans-CN")]
    [DataRow("sr-Latn-RS")]
    [DataRow("de-CH-1901")]
    [DataRow("sl-rozaj")]
    [DataRow("sl-rozaj-biske")]
    [DataRow("sl-IT-nedis")]
    [DataRow("de-DE-u-co-phonebk")]
    [DataRow("en-a-bbb-x-a-ccc")]
    [DataRow("en-US-u-islamcal")]
    [DataRow("x-whatever")]
    [DataRow("qaa-Qaaa-QM-x-southern")]
    [DataRow("de-Qaaa")]
    [DataRow("i-klingon")]
    [DataRow("en-GB-oed")]
    [DataRow("sgn-CH-DE")]
    [DataRow("art-lojban")]
    [DataRow("abcdefgh")]
    public void IsWellFormed_AcceptsTheTagsOfRfc5646(string tag)
    {
        Assert.IsTrue(LanguageResolver.IsWellFormed(tag), tag);
    }

    [TestMethod]
    [Requirement("SR-PDF-006")]
    [DataRow("")]
    [DataRow("e")]
    [DataRow("en_US")]
    [DataRow("en-")]
    [DataRow("-en")]
    [DataRow("en--US")]
    [DataRow("abcdefghi")]
    [DataRow("en-US-")]
    [DataRow("x")]
    [DataRow("x-")]
    [DataRow("en-x")]
    [DataRow("en-a")]
    [DataRow("en-a-x-private")]
    [DataRow("123")]
    [DataRow("12-en")]
    [DataRow("en-US-US")]
    [DataRow("de-419-DE")]
    [DataRow("a-DE")]
    [DataRow("en US")]
    [DataRow("en-\u00E9")]
    [DataRow("en-abcdefghi")]
    public void IsWellFormed_RejectsTextThatIsNotATag(string tag)
    {
        Assert.IsFalse(LanguageResolver.IsWellFormed(tag), tag);
    }

    [TestMethod]
    [Requirement("SR-PDF-006")]
    public void IsWellFormed_WithNull_IsFalse()
    {
        Assert.IsFalse(LanguageResolver.IsWellFormed(null));
    }

    // PS2724 -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-277")]
    public void Resolve_WhenTheProfileNeedsALanguageAndNoneIsKnown_ReportsPs2724AndThrows()
    {
        CollectingDiagnosticsSink sink = new();
        DiagnosticsReporter reporter = new(sink);

        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => LanguageResolver.Resolve(null, "x-none", null, true, "PDF/UA-1", reporter));

        Assert.AreEqual("PS2724", exception.Code.ToString());
        Assert.IsTrue(exception.Message.Contains("PDF/UA-1", StringComparison.Ordinal), exception.Message);
        Diagnostic reported = sink.Diagnostics.Single();
        Assert.AreEqual("PS2724", reported.Code.ToString());
        Assert.AreEqual(DiagnosticSeverity.Error, reported.Severity);
    }

    [TestMethod]
    [Requirement("FR-PDF-277")]
    public void Resolve_WhenTheProfileNeedsALanguageAndOneIsKnown_ReturnsIt()
    {
        Assert.AreEqual("en", LanguageResolver.Resolve(null, null, "en", true, "PDF/A-1a", null));
    }

    [TestMethod]
    [Requirement("FR-PDF-277")]
    public void Resolve_WhenTheProfileNeedsNoLanguage_ReturnsNullWithoutFailing()
    {
        Assert.IsNull(LanguageResolver.Resolve(null, null, null, false, "PDF/A-1b", null));
    }

    [TestMethod]
    [Requirement("FR-PDF-277")]
    public void Resolve_WithoutAReporter_StillThrowsPs2724()
    {
        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => LanguageResolver.Resolve(null, null, null, true, "WTPDF", null));

        Assert.AreEqual("PS2724", exception.Code.ToString());
    }

    // In a file -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-277")]
    public void BeginDocument_WhenALanguageIsRequiredAndMissing_FailsBeforeAnyByteIsWritten()
    {
        CollectingDiagnosticsSink sink = new();
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with
        {
            RequireLanguage = true,
            ProfileName = "PDF/UA-1",
            Diagnostics = new DiagnosticsReporter(sink),
        };
        using MemoryStream output = new();
        using PdfDocumentWriter writer = new(output, settings);

        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => writer.BeginDocument(DocumentInfo.Default));

        Assert.AreEqual("PS2724", exception.Code.ToString());
        Assert.AreEqual(0, output.Length, "Nothing may be written before the failure.");
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => string.Equals(d.Code.ToString(), "PS2724", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-PDF-277")]
    public void File_WithALanguage_WritesLangInTheCatalogAndDcLanguageInXmp()
    {
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with { Language = " en-US ", RequireLanguage = true, Xmp = new XmpMetadata() };

        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], settings);

        Assert.IsTrue(Regex.IsMatch(ExportedPdf.ObjectBody(file, 1), @"/Lang\(en-US\)", RegexOptions.CultureInvariant), ExportedPdf.ObjectBody(file, 1));
        XElement language = MetadataFiles.Description(file).Element(MetadataFiles.Dc + "language")!;
        Assert.AreEqual("en-US", language.Descendants(MetadataFiles.Rdf + "li").Single().Value);
        Assert.AreEqual("Bag", language.Elements().Single().Name.LocalName);
    }

    [TestMethod]
    [Requirement("FR-PDF-277")]
    public void File_WhereTheXmpNamesALanguage_KeepsItInXmpAndWritesTheSettingInTheCatalog()
    {
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with { Language = "en", Xmp = new XmpMetadata { Language = "en-GB" } };

        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], settings);

        Assert.IsTrue(ExportedPdf.ObjectBody(file, 1).Contains("/Lang(en)", StringComparison.Ordinal));
        Assert.AreEqual("en-GB", MetadataFiles.Description(file).Element(MetadataFiles.Dc + "language")!.Descendants(MetadataFiles.Rdf + "li").Single().Value);
    }

    [TestMethod]
    [Requirement("FR-PDF-277")]
    public void File_WithoutALanguage_HasNoLangEntry()
    {
        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], ExportedPdf.PlainClassic with { Xmp = new XmpMetadata() });

        Assert.IsFalse(ExportedPdf.ObjectBody(file, 1).Contains("/Lang", StringComparison.Ordinal));
        Assert.IsNull(MetadataFiles.Description(file).Element(MetadataFiles.Dc + "language"));
    }

    [TestMethod]
    [Requirement("FR-PDF-277")]
    public void BeginDocument_WithAMalformedLanguage_ThrowsAnArgumentException()
    {
        using MemoryStream output = new();
        using PdfDocumentWriter writer = new(output, ExportedPdf.PlainClassic with { Language = "en_US" });

        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.BeginDocument(DocumentInfo.Default));
        Assert.AreEqual(0, output.Length);
    }
}
