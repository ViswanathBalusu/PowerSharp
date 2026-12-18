// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using System.Xml;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the exceptions of the PPTX reader and writer (spec 21 FR-PPTX-222 to FR-PPTX-224, T21.09.03): every unrecoverable condition throws
/// <see cref="CorruptDocumentException"/> with the part, the line or offset, the reason and the registered code; a package of another kind of document throws
/// <see cref="UnsupportedFormatException"/> that names the content type; a failing save leaves the target as it was. The packages are built with the independent
/// <see cref="OpcBuilder"/>; the expected parts, lines, codes and content types are written out by hand from the spec and from the text of each package.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-222")]
[Requirement("FR-PPTX-223")]
[Requirement("FR-PPTX-224")]
[Requirement("FR-DIA-112")]
public sealed class PptxExceptionTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string OdrStrict = "http://purl.oclc.org/ooxml/officeDocument/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string PresentationType = Pml + "presentation.main+xml";
    private const string PmlNamespace = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string PmlStrictNamespace = "http://purl.oclc.org/ooxml/presentationml/main";
    private const string Main = "/ppt/presentation.xml";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";
    private const string ValidMain = Declaration + "<p:presentation xmlns:p=\"" + PmlNamespace + "\"/>";
    private const string Original = "the file as it was before the save";

    private static readonly string[] s_targetOnly = ["deck.pptx"];

    // ---- broken ZIP structure and content types (the package layer's failures, with the format added) ---------------------------------------

    [TestMethod]
    public void OpenPackage_BytesThatAreNoZipArchive_ThrowCorruptDocumentWithTheZipStructureCode()
    {
        // Not a ZIP signature anywhere: there is no end record to find and nothing to recover.
        byte[] garbage = Encoding.ASCII.GetBytes("This is a text file, not a ZIP archive. It is long enough to hold an end record, but it has none.");
        using var run = Run.Of(garbage);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Open());

        Assert.AreEqual("PS0610", exception.Code.ToString());
        Assert.IsFalse(string.IsNullOrEmpty(exception.Reason));
        Assert.AreEqual(DocumentFormat.Pptx, PptxReader.GetFormat(exception));
        run.Sink.Only("PS0610");
    }

    [TestMethod]
    public void OpenPackage_EmptyInput_ThrowsCorruptDocument()
    {
        using var run = Run.Of([]);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Open());

        Assert.AreEqual("PS0610", exception.Code.ToString());
    }

    [TestMethod]
    public void OpenPackage_ArchiveWithoutContentTypesAndNoRecovery_ThrowsCorruptDocumentWithPs0626()
    {
        // [Content_Types].xml is omitted and the package layer may not infer the types: the package cannot be read (spec 06 PS0626, an error).
        OpcBuilder builder = Deck(ValidMain);
        builder.OmitContentTypes = true;
        using var run = Run.Of(builder.Build());

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => PptxReader.OpenPackage(run.Source, PackageReadOptions.Default with { Recovery = ZipRecoveryMode.Off }, run.Scope));

        Assert.AreEqual("PS0626", exception.Code.ToString());
        Assert.AreEqual(DocumentFormat.Pptx, PptxReader.GetFormat(exception));
        run.Sink.Only("PS0626");
    }

    [TestMethod]
    public void OpenPackage_ArchiveWithoutContentTypesWithRecovery_InfersTheTypesAndTheMainPartStillHasNoVariant()
    {
        // The default options recover: the types are inferred from the extensions with a warning (PS0626), the main part is application/xml, which names no
        // variant, and dispatch by relationship type repairs that later (FR-PPTX-022).
        OpcBuilder builder = Deck(ValidMain);
        builder.OmitContentTypes = true;
        using var run = Run.Of(builder.Build());

        using OpcPackage package = run.Open();
        OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);

        Assert.AreEqual(Main, main.Name.Value);
        Assert.IsNull(PptxReader.CheckMainContentType(main, run.Scope.Diagnostics));
        Assert.AreEqual(DiagnosticSeverity.Warning, run.Sink.Only("PS0626").Severity);
    }

    [TestMethod]
    public void OpenPackage_FormatArgument_IsTheFormatOfTheException()
    {
        using var run = Run.Of(Encoding.ASCII.GetBytes("not a package, and not long enough to hold an end record"));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => PptxReader.OpenPackage(run.Source, PackageReadOptions.Default, run.Scope, DocumentFormat.Potm));

        Assert.AreEqual(DocumentFormat.Potm, PptxReader.GetFormat(exception));
    }

    // ---- no main part ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void FindMainPart_PackageWithoutOfficeDocumentRelationship_ThrowsCorruptDocumentNamingThePackageRelationships()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "thumbnail", "docProps/thumbnail.jpeg");
        builder.AddPart("/docProps/thumbnail.jpeg", "image/jpeg", [0xFF, 0xD8, 0xFF, 0xD9]);
        using var run = Run.Of(builder.Build());
        using OpcPackage package = run.Open();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => PptxReader.FindMainPart(package, run.Scope.Diagnostics));

        Assert.AreEqual("PS0610", exception.Code.ToString());
        Assert.AreEqual("/_rels/.rels", exception.PartName);
        Assert.Contains("officeDocument", exception.Reason);
        Assert.AreEqual(DocumentFormat.Pptx, PptxReader.GetFormat(exception));
        AssertReported(run, "PS0610", exception);
    }

    [TestMethod]
    public void FindMainPart_PackageWithoutPackageRelationshipsPart_ThrowsCorruptDocument()
    {
        OpcBuilder builder = Deck(ValidMain);
        builder.OmitPackageRelationships = true;
        using var run = Run.Of(builder.Build());
        using OpcPackage package = run.Open();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => PptxReader.FindMainPart(package, run.Scope.Diagnostics));

        Assert.AreEqual("PS0610", exception.Code.ToString());
        Assert.AreEqual("/_rels/.rels", exception.PartName);
    }

    [TestMethod]
    public void FindMainPart_ExternalOfficeDocumentRelationship_ThrowsCorruptDocument()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "https://example.com/presentation.xml", OpcTargetMode.External);
        using var run = Run.Of(builder.Build());
        using OpcPackage package = run.Open();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => PptxReader.FindMainPart(package, run.Scope.Diagnostics));

        Assert.AreEqual("PS0610", exception.Code.ToString());
        Assert.Contains("external", exception.Reason);
        Assert.AreEqual("/_rels/.rels", exception.PartName);
    }

    [TestMethod]
    public void FindMainPart_TargetThatIsNotInThePackage_ThrowsCorruptDocumentNamingTheMissingPart()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart("/ppt/other.xml", PresentationType, ValidMain);
        using var run = Run.Of(builder.Build());
        using OpcPackage package = run.Open();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => PptxReader.FindMainPart(package, run.Scope.Diagnostics));

        Assert.AreEqual("PS0610", exception.Code.ToString());
        Assert.AreEqual(Main, exception.PartName);
        Assert.Contains(Main, exception.Message);
    }

    [TestMethod]
    public void FindMainPart_TargetThatLeavesThePackage_ThrowsCorruptDocument()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "../outside.xml");
        using var run = Run.Of(builder.Build());
        using OpcPackage package = run.Open();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => PptxReader.FindMainPart(package, run.Scope.Diagnostics));

        Assert.AreEqual("PS0610", exception.Code.ToString());
        Assert.AreEqual("/_rels/.rels", exception.PartName);
    }

    [TestMethod]
    public void FindMainPart_TransitionalAndStrictRelationshipTypes_BothFindTheMainPart()
    {
        foreach (string type in new[] { Odr + "officeDocument", OdrStrict + "officeDocument" })
        {
            var builder = new OpcBuilder();
            builder.AddPackageRelationship(type, "ppt/presentation.xml");
            builder.AddPart(Main, PresentationType, ValidMain);
            using var run = Run.Of(builder.Build());
            using OpcPackage package = run.Open();

            OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);

            Assert.AreEqual(Main, main.Name.Value, type);
        }
    }

    [TestMethod]
    public void FindMainPart_SeveralOfficeDocumentRelationships_TakesTheFirst()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/first.xml");
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/second.xml");
        builder.AddPart("/ppt/first.xml", PresentationType, ValidMain);
        builder.AddPart("/ppt/second.xml", PresentationType, ValidMain);
        using var run = Run.Of(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual("/ppt/first.xml", PptxReader.FindMainPart(package, run.Scope.Diagnostics).Name.Value);
    }

    [TestMethod]
    public void FindMainPart_FoundMainPart_ReportsNothing()
    {
        using var run = Run.Of(Deck(ValidMain).Build());
        using OpcPackage package = run.Open();
        run.Sink.Clear();

        PptxReader.FindMainPart(package, run.Scope.Diagnostics);

        run.Sink.AssertNone();
    }

    // ---- another kind of document (FR-PPTX-223) -------------------------------------------------------------------------------------

    [TestMethod]
    public void CheckMainContentType_WordProcessingDocument_ThrowsUnsupportedFormatNamingTheContentType()
    {
        const string WordDocument = "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "word/document.xml");
        builder.AddPart("/word/document.xml", WordDocument, "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"/>");
        using var run = Run.Of(builder.Build());
        using OpcPackage package = run.Open();
        OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => PptxReader.CheckMainContentType(main, run.Scope.Diagnostics));

        Assert.Contains(WordDocument, exception.Message);
        Assert.AreEqual("PSA3102", exception.Code.ToString());
        Assert.AreEqual("/word/document.xml", exception.Location?.PartName);
        Assert.AreEqual(DocumentFormat.Pptx, PptxReader.GetFormat(exception));
        AssertReported(run, "PSA3102", exception);
    }

    [TestMethod]
    public void CheckMainContentType_OtherKindsOfDocument_ThrowUnsupportedFormatNamingTheContentType()
    {
        string[] others =
        [
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.template.main+xml",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.template.main+xml",
            "application/vnd.ms-word.document.macroEnabled.main+xml",
            "application/vnd.ms-excel.sheet.macroEnabled.main+xml",
            "application/vnd.ms-excel.sheet.binary.macroEnabled.main",
            "application/vnd.ms-visio.drawing.main+xml",
            "application/vnd.ms-powerpoint.addin.macroEnabled.main+xml",
        ];
        foreach (string contentType in others)
        {
            var builder = new OpcBuilder();
            builder.AddPackageRelationship(Odr + "officeDocument", "main/main.xml");
            builder.AddPart("/main/main.xml", contentType, "<x/>");
            using var run = Run.Of(builder.Build());
            using OpcPackage package = run.Open();
            OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);

            UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => PptxReader.CheckMainContentType(main, run.Scope.Diagnostics), contentType);

            Assert.Contains(contentType, exception.Message, contentType);
        }
    }

    [TestMethod]
    public void CheckMainContentType_ContentTypeSpelling_IgnoresCaseAndParameters()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "main/main.xml");
        builder.AddPart("/main/main.xml", "Application/VND.OpenXMLFormats-OfficeDocument.SpreadsheetML.Sheet.Main+XML; charset=utf-8", "<x/>");
        using var run = Run.Of(builder.Build());
        using OpcPackage package = run.Open();
        OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);

        Assert.ThrowsExactly<UnsupportedFormatException>(() => PptxReader.CheckMainContentType(main, run.Scope.Diagnostics));
    }

    [TestMethod]
    public void CheckMainContentType_SixVariants_ReturnTheirVariantAndReportNothing()
    {
        (string ContentType, DocumentFormat Format)[] table =
        [
            ("application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml", DocumentFormat.Pptx),
            ("application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml", DocumentFormat.Pptm),
            ("application/vnd.openxmlformats-officedocument.presentationml.slideshow.main+xml", DocumentFormat.Ppsx),
            ("application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml", DocumentFormat.Ppsm),
            ("application/vnd.openxmlformats-officedocument.presentationml.template.main+xml", DocumentFormat.Potx),
            ("application/vnd.ms-powerpoint.template.macroEnabled.main+xml", DocumentFormat.Potm),
        ];
        foreach ((string contentType, DocumentFormat format) in table)
        {
            var builder = new OpcBuilder();
            builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
            builder.AddPart(Main, contentType, ValidMain);
            using var run = Run.Of(builder.Build());
            using OpcPackage package = run.Open();
            OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);
            run.Sink.Clear();

            PptxVariant? variant = PptxReader.CheckMainContentType(main, run.Scope.Diagnostics);

            Assert.IsNotNull(variant, contentType);
            Assert.AreEqual(format, variant.Format, contentType);
            run.Sink.AssertNone();
        }
    }

    [TestMethod]
    public void CheckMainContentType_ContentTypesThatDispatchRepairs_ReturnNullWithoutThrowing()
    {
        // A generic type, a presentation part that is not the main part, and the parts of other documents that are not main parts: none of them is another kind of
        // document, and the relationship type with the root element decide (PS2101, PS2102, PS2108).
        string[] types =
        [
            "application/xml",
            "application/octet-stream",
            Pml + "slide+xml",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml",
            "text/plain",
        ];
        foreach (string contentType in types)
        {
            var builder = new OpcBuilder();
            builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
            builder.AddPart(Main, contentType, ValidMain);
            using var run = Run.Of(builder.Build());
            using OpcPackage package = run.Open();
            OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);

            Assert.IsNull(PptxReader.CheckMainContentType(main, run.Scope.Diagnostics), contentType);
        }
    }

    // ---- a main part that is not a presentation --------------------------------------------------------------------------------------

    [TestMethod]
    public void OpenMainPart_RootIsASlide_ThrowsCorruptDocumentWithUnexpectedRootCodeAndPosition()
    {
        string xml = Declaration + "<p:sld xmlns:p=\"" + PmlNamespace + "\"/>";
        using var run = Run.Of(Deck(xml).Build());
        using OpcPackage package = run.Open();
        OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);
        var context = new PptxReadContext(run.Scope);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => PptxReader.OpenMainPart(context, main));

        Assert.AreEqual("PS2108", exception.Code.ToString());
        Assert.AreEqual(Main, exception.PartName);
        Assert.AreEqual(2, exception.Location?.Line, "The root element is on the second line, after the declaration.");
        Assert.IsNotNull(exception.Location?.Column);
        Assert.Contains("sld", exception.Reason);
        Assert.AreEqual(DocumentFormat.Pptx, PptxReader.GetFormat(exception));
        AssertReported(run, "PS2108", exception);
    }

    [TestMethod]
    public void OpenMainPart_RootInAnotherNamespace_ThrowsCorruptDocument()
    {
        string xml = Declaration + "<p:presentation xmlns:p=\"urn:example:not-presentationml\"/>";
        using var run = Run.Of(Deck(xml).Build());
        using OpcPackage package = run.Open();
        OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);
        var context = new PptxReadContext(run.Scope);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => PptxReader.OpenMainPart(context, main));

        Assert.AreEqual("PS2108", exception.Code.ToString());
        Assert.AreEqual(Main, exception.PartName);
    }

    [TestMethod]
    public void OpenMainPart_RootIsAWordProcessingDocumentInAPresentationPackage_ThrowsCorruptDocument()
    {
        // The content type says presentation, the content says word-processing document: the package is damaged, not another kind of document.
        string xml = Declaration + "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"/>";
        using var run = Run.Of(Deck(xml).Build());
        using OpcPackage package = run.Open();
        OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);
        Assert.IsNotNull(PptxReader.CheckMainContentType(main, run.Scope.Diagnostics));
        var context = new PptxReadContext(run.Scope);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => PptxReader.OpenMainPart(context, main));

        Assert.AreEqual("PS2108", exception.Code.ToString());
    }

    [TestMethod]
    public void OpenMainPart_TransitionalAndStrictPresentation_ReturnReaderOnTheRoot()
    {
        foreach (string ns in new[] { PmlNamespace, PmlStrictNamespace })
        {
            string xml = Declaration + "<p:presentation xmlns:p=\"" + ns + "\" saveSubsetFonts=\"1\"><p:sldIdLst/></p:presentation>";
            using var run = Run.Of(Deck(xml).Build());
            using OpcPackage package = run.Open();
            OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);
            var context = new PptxReadContext(run.Scope);

            using PptxPartReader reader = PptxReader.OpenMainPart(context, main);

            Assert.AreEqual(XmlNodeType.Element, reader.NodeType, ns);
            Assert.AreEqual("presentation", reader.LocalName, ns);
            Assert.AreEqual(PmlNamespace, reader.NamespaceURI, "Strict is translated to Transitional: " + ns);
            Assert.AreEqual("1", reader.GetAttribute("saveSubsetFonts"), ns);
        }
    }

    [TestMethod]
    public void OpenMainPart_EmptyPart_ThrowsCorruptDocumentAtLineOne()
    {
        using var run = Run.Of(Deck(string.Empty).Build());
        using OpcPackage package = run.Open();
        OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);
        var context = new PptxReadContext(run.Scope);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => PptxReader.OpenMainPart(context, main));

        Assert.AreEqual(Main, exception.PartName);
        Assert.AreEqual(DocumentFormat.Pptx, PptxReader.GetFormat(exception));
        AssertReported(run, exception.Code.ToString(), exception);
    }

    // ---- malformed XML in the main part ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ReadMainPart_MismatchedEndTag_ThrowsCorruptDocumentWithTheLineOfTheMistake()
    {
        // Line 1 is the declaration, line 2 the root, line 3 opens p:sldIdLst, and line 4 closes p:presentation while p:sldIdLst is still open.
        string xml = Declaration + "<p:presentation xmlns:p=\"" + PmlNamespace + "\">\n  <p:sldIdLst>\n</p:presentation>";
        using var run = Run.Of(Deck(xml).Build());
        using OpcPackage package = run.Open();
        OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);
        var context = new PptxReadContext(run.Scope);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => PptxReader.ReadMainPart(context, main, static _ => { }));

        Assert.AreEqual("PSA3102", exception.Code.ToString());
        Assert.AreEqual(Main, exception.PartName);
        Assert.AreEqual(4, exception.Location?.Line);
        Assert.IsGreaterThan(0, exception.Location?.Column ?? 0);
        Assert.IsInstanceOfType<XmlException>(exception.InnerException);
        Assert.Contains("line 4", exception.Reason);
        Assert.AreEqual(DocumentFormat.Pptx, PptxReader.GetFormat(exception));
        AssertReported(run, "PSA3102", exception);
    }

    [TestMethod]
    public void ReadMainPart_TextThatIsNotXml_ThrowsCorruptDocumentAtLineOne()
    {
        using var run = Run.Of(Deck("this is not XML").Build());
        using OpcPackage package = run.Open();
        OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);
        var context = new PptxReadContext(run.Scope);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => PptxReader.ReadMainPart(context, main, static _ => { }));

        Assert.AreEqual("PSA3102", exception.Code.ToString());
        Assert.AreEqual(Main, exception.PartName);
        Assert.AreEqual(1, exception.Location?.Line);
    }

    [TestMethod]
    public void ReadMainPart_DocumentTypeDeclaration_ThrowsCorruptDocumentWithoutALine()
    {
        // No entity or DTD processing (spec 21 section 8.3): the declaration is refused by the XML reader, and that is a failure of the main part. The framework reader
        // gives no position for it, so the location is the part alone.
        string xml = Declaration + "<!DOCTYPE p:presentation [<!ENTITY e \"x\">]>\n<p:presentation xmlns:p=\"" + PmlNamespace + "\">&e;</p:presentation>";
        using var run = Run.Of(Deck(xml).Build());
        using OpcPackage package = run.Open();
        OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);
        var context = new PptxReadContext(run.Scope);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => PptxReader.ReadMainPart(context, main, static _ => { }));

        Assert.AreEqual(Main, exception.PartName);
        XmlException cause = Assert.IsInstanceOfType<XmlException>(exception.InnerException);
        Assert.Contains("DTD", cause.Message, "The framework reader names the declaration that it refuses.");
    }

    [TestMethod]
    public void ReadMainPart_CallbackSeesTheRootAndTheRestIsReadAfterIt()
    {
        string xml = Declaration + "<p:presentation xmlns:p=\"" + PmlNamespace + "\"><p:sldIdLst/></p:presentation>";
        using var run = Run.Of(Deck(xml).Build());
        using OpcPackage package = run.Open();
        OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);
        var context = new PptxReadContext(run.Scope);
        string? seen = null;

        PptxReader.ReadMainPart(context, main, reader => seen = reader.LocalName);

        Assert.AreEqual("presentation", seen);
    }

    [TestMethod]
    public void ReadMainPart_FailureInsideTheCallback_PassesThroughWhenItIsNotXml()
    {
        using var run = Run.Of(Deck(ValidMain).Build());
        using OpcPackage package = run.Open();
        OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);
        var context = new PptxReadContext(run.Scope);

        Assert.ThrowsExactly<InvalidOperationException>(() => PptxReader.ReadMainPart(context, main, static _ => throw new InvalidOperationException("from the mapper")));
    }

    // ---- the whole front, in the order of the reader pipeline -------------------------------------------------------------------------

    [TestMethod]
    public void Front_WordProcessingPackage_IsUnsupportedNotCorrupt()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "word/document.xml");
        builder.AddPart("/word/document.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml", "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"/>");
        using var run = Run.Of(builder.Build());

        PowerSharpException exception = Assert.Throws<PowerSharpException>(() => Front(run));

        Assert.IsInstanceOfType<UnsupportedFormatException>(exception);
    }

    [TestMethod]
    public void Front_WellFormedDeck_ReturnsTheMainPartAndVariantWithoutDiagnostics()
    {
        using var run = Run.Of(Deck(ValidMain).Build());

        PptxVariant? variant = Front(run);

        Assert.AreEqual(DocumentFormat.Pptx, variant?.Format);
        run.Sink.AssertNone();
    }

    // ---- writer failures keep the target (FR-PPTX-224) ---------------------------------------------------------------------------------

    [TestMethod]
    public void Save_TimeBudgetExceededMidSave_ThrowsResourceLimitExceededAndLeavesTheTargetUnchanged()
    {
        var clock = new TestClock();
        using var directory = new TestTempDirectory();
        string target = directory.WriteAllText("deck.pptx", Original);
        var content = new AdvancingContent(clock, TimeSpan.FromSeconds(5), "/ppt/slides/slide1.xml");
        using var scope = new OperationScope(new ResourceLimits { MaxDuration = TimeSpan.FromSeconds(2) }, new DiagnosticsReporter(new RecordingDiagnosticsSink()), null, clock);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => PptxWriter.Save(target, PartPlan.Build(null, SmallDeck(), PackageRelationships()), content, null, ZipEntryOrderer.CreateWriteOptions(new DateTime(1980, 1, 1)), scope));

        Assert.AreEqual("MaxDuration", exception.LimitId.Name);
        Assert.AreEqual(Original, File.ReadAllText(target));
        CollectionAssert.AreEqual(s_targetOnly, Directory.GetFiles(directory.Path).Select(static f => Path.GetFileName(f)).ToArray());
    }

    [TestMethod]
    public void Save_CancelledMidSave_ThrowsOperationCanceledAndLeavesTheTargetUnchanged()
    {
        using var cancellation = new CancellationTokenSource();
        using var directory = new TestTempDirectory();
        string target = directory.WriteAllText("deck.pptx", Original);
        var content = new CancellingContent(cancellation, "/ppt/slides/slide1.xml");
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()), cancellation: cancellation.Token);

        Assert.ThrowsExactly<OperationCanceledException>(
            () => PptxWriter.Save(target, PartPlan.Build(null, SmallDeck(), PackageRelationships()), content, null, ZipEntryOrderer.CreateWriteOptions(new DateTime(1980, 1, 1)), scope));

        Assert.AreEqual(Original, File.ReadAllText(target));
        CollectionAssert.AreEqual(s_targetOnly, Directory.GetFiles(directory.Path).Select(static f => Path.GetFileName(f)).ToArray());
    }

    [TestMethod]
    public void Save_MissingDirectoryOfTheTarget_FailsWithAnIoExceptionAndCreatesNothing()
    {
        using var directory = new TestTempDirectory();
        string target = Path.Combine(directory.Path, "no-such-folder", "deck.pptx");
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));

        Assert.Throws<DirectoryNotFoundException>(
            () => PptxWriter.Save(target, PartPlan.Build(null, SmallDeck(), PackageRelationships()), new PlainContent(), null, ZipEntryOrderer.CreateWriteOptions(new DateTime(1980, 1, 1)), scope));

        Assert.IsEmpty(Directory.GetFileSystemEntries(directory.Path));
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------------------------------

    // The front of the reader in pipeline order: open, find the main part, check its content type, check its root.
    private static PptxVariant? Front(Run run)
    {
        using OpcPackage package = run.Open();
        OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);
        PptxVariant? variant = PptxReader.CheckMainContentType(main, run.Scope.Diagnostics);
        var context = new PptxReadContext(run.Scope);
        PptxReader.ReadMainPart(context, main, static _ => { });
        return variant;
    }

    // A package with the main part under the officeDocument relationship and the content type of a presentation.
    private static OpcBuilder Deck(string mainXml)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(new BuilderPart(Main, PresentationType, mainXml));
        return builder;
    }

    // Every failure is also reported through the reporter of the operation as an error with the code of the exception and the same location (FR-DIA-112).
    private static void AssertReported(Run run, string code, PowerSharpException exception)
    {
        Diagnostic diagnostic = run.Sink.Only(code);
        Assert.AreEqual(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.AreEqual(code, exception.Code.ToString());
        Assert.AreEqual(exception.Location?.PartName, diagnostic.Location?.PartName);
        Assert.AreEqual(exception.Location?.Line, diagnostic.Location?.Line);
    }

    private static ImmutableArray<Relationship> PackageRelationships()
    {
        return [new Relationship("rId1", Odr + "officeDocument", Main, TargetMode.Internal) { ResolvedTarget = PartName.Parse(Main) }];
    }

    private static PartPlanEntry Entry(string name, string contentType, PartKind kind, params Relationship[] relationships)
    {
        return new PartPlanEntry(new PlannedPart(PartName.Parse(name), contentType, [.. relationships]), kind);
    }

    private static Relationship R(string id, string type, string target)
    {
        return new Relationship(id, Odr + type, target, TargetMode.Internal) { ResolvedTarget = PartName.Parse(target) };
    }

    // A master with one layout and one slide, none of them loaded.
    private static List<PartPlanEntry> SmallDeck()
    {
        return
        [
            Entry(Main, PresentationType, PartKind.Presentation, R("rId1", "slideMaster", "/ppt/slideMasters/slideMaster1.xml"), R("rId2", "slide", "/ppt/slides/slide1.xml")),
            Entry("/ppt/slideMasters/slideMaster1.xml", Pml + "slideMaster+xml", PartKind.SlideMaster, R("rId1", "slideLayout", "/ppt/slideLayouts/slideLayout1.xml")),
            Entry("/ppt/slideLayouts/slideLayout1.xml", Pml + "slideLayout+xml", PartKind.SlideLayout, R("rId1", "slideMaster", "/ppt/slideMasters/slideMaster1.xml")),
            Entry("/ppt/slides/slide1.xml", Pml + "slide+xml", PartKind.Slide, R("rId1", "slideLayout", "/ppt/slideLayouts/slideLayout1.xml")),
        ];
    }

    /// <summary>The content of the model: a marker for every part.</summary>
    private class PlainContent : IPptxPartContent
    {
        public virtual void WritePart(PartPlanEntry entry, Stream output)
        {
            output.Write(Encoding.UTF8.GetBytes("<p:part name=\"" + entry.Name.Value + "\"/>"));
        }

        public IBlobSource GetBlob(PartPlanEntry entry)
        {
            throw new NotSupportedException("The deck has no blobs.");
        }
    }

    /// <summary>Content that moves the clock of the operation while it writes one part, so that the time budget is over at the next entry.</summary>
    private sealed class AdvancingContent(TestClock clock, TimeSpan by, string partName) : PlainContent
    {
        public override void WritePart(PartPlanEntry entry, Stream output)
        {
            if (entry.Name.Value == partName)
            {
                clock.Advance(by);
            }

            base.WritePart(entry, output);
        }
    }

    /// <summary>Content that cancels the operation while it writes one part.</summary>
    private sealed class CancellingContent(CancellationTokenSource cancellation, string partName) : PlainContent
    {
        public override void WritePart(PartPlanEntry entry, Stream output)
        {
            if (entry.Name.Value == partName)
            {
                cancellation.Cancel();
            }

            base.WritePart(entry, output);
        }
    }

    /// <summary>One package in memory, opened through the PPTX reader with a recording sink.</summary>
    private sealed class Run : IDisposable
    {
        private readonly MemoryStream _source;

        private Run(byte[] bytes)
        {
            _source = new MemoryStream(bytes);
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public Stream Source => _source;

        public static Run Of(byte[] bytes)
        {
            return new Run(bytes);
        }

        public OpcPackage Open()
        {
            return PptxReader.OpenPackage(_source, PackageReadOptions.Default, Scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
            _source.Dispose();
        }
    }
}
