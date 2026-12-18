// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>
/// Tests of <see cref="OdfErrors"/> and of the places that raise through it (T23.23.02, FR-ODP-453): an unrecoverable structure raises
/// <see cref="CorruptDocumentException"/> or <see cref="UnsupportedFormatException"/> that names the format, the entry path, and for XML the line and
/// position. Archives are built byte by byte with <see cref="ZipBuilder"/>; the expected codes, names, lines and formats are literals, and the
/// position of an XML error is the one the framework's <see cref="XmlException"/> reports for the same bytes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-453")]
public sealed class OdfErrorsTests
{
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";
    private const string Template = "application/vnd.oasis.opendocument.presentation-template";
    private const string OfficeUri = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string Root = "<office:document-content xmlns:office=\"" + OfficeUri + "\"/>";

    private static readonly string[] s_ps0610 = ["PS0610"];
    private static readonly string[] s_psa3102 = ["PSA3102"];

    // The mismatched end tag is on line 3.
    private const string Malformed = "<office:document-content xmlns:office=\"" + OfficeUri + "\">\n<office:body>\n</office:presentation></office:document-content>";

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private static byte[] Ascii(string text)
    {
        return Encoding.ASCII.GetBytes(text);
    }

    private static byte[] Package(string mimetype, string? content, string? styles = null)
    {
        var builder = new ZipBuilder();
        builder.Add("mimetype", Ascii(mimetype));
        if (content is not null)
        {
            builder.Add("content.xml", Ascii(content));
        }

        if (styles is not null)
        {
            builder.Add("styles.xml", Ascii(styles));
        }

        return builder.Build();
    }

    // Reads the part to its end the way a mapping stage does and hands a failure of the XML reader to OdfErrors.
    private static void ReadPart(OdfPackage package, OdfPart part, DiagnosticsReporter reporter)
    {
        using XmlReader reader = package.CreateXmlReader(part);
        try
        {
            while (reader.Read())
            {
            }
        }
        catch (XmlException exception)
        {
            OdfErrors.ThrowMalformedXml(reporter, package.Format, part.Name, exception);
        }
    }

    private static XmlException FrameworkError(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml));
        return Assert.ThrowsExactly<XmlException>(() =>
        {
            while (reader.Read())
            {
            }
        });
    }

    // ---- missing content.xml

    [TestMethod]
    public void Open_MissingContentXml_IsCorruptWithFormatPartAndCode()
    {
        using var run = new Run();
        using var source = new MemoryStream(Package(Presentation, content: null, styles: Root));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => OdfPackage.Open(source, run.Scope));

        Assert.AreEqual(DocumentFormat.Odp, OdfErrors.GetFormat(exception));
        Assert.AreEqual("content.xml", exception.PartName);
        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.AreEqual("content.xml", exception.Location!.PartName);
        CollectionAssert.AreEqual(s_ps0610, run.Codes);
        Assert.AreEqual(DiagnosticSeverity.Error, run.Sink.Diagnostics[0].Severity);
        Assert.AreEqual("content.xml", run.Sink.Diagnostics[0].Location!.PartName);
    }

    [TestMethod]
    public void Open_MissingContentXmlOfATemplate_NamesTheTemplateFormat()
    {
        using var run = new Run();
        using var source = new MemoryStream(Package(Template, content: null));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => OdfPackage.Open(source, run.Scope));

        Assert.AreEqual(DocumentFormat.Otp, OdfErrors.GetFormat(exception));
    }

    [TestMethod]
    public void Open_NotAZipArchive_CarriesTheFormatToo()
    {
        using var run = new Run();
        using var source = new MemoryStream(Ascii("this is not a ZIP archive, just some text of a bit more than twenty-two bytes"));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => OdfPackage.Open(source, run.Scope));

        Assert.AreEqual(DocumentFormat.Odp, OdfErrors.GetFormat(exception));
        Assert.AreEqual("PS0610", exception.Code.Value);
    }

    // ---- malformed XML

    [TestMethod]
    [DataRow("content.xml")]
    [DataRow("styles.xml")]
    public void ThrowMalformedXml_OfAPartOfAPackage_NamesTheEntryTheLineAndThePosition(string name)
    {
        using var run = new Run();
        byte[] archive = name == "content.xml" ? Package(Presentation, Malformed) : Package(Presentation, Root, Malformed);
        using var source = new MemoryStream(archive);
        using var package = OdfPackage.Open(source, run.Scope);
        OdfPart part = package.CoreParts.Single(p => p.Name == name);
        XmlException expected = FrameworkError(Malformed);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => ReadPart(package, part, run.Scope.Diagnostics));

        Assert.AreEqual(DocumentFormat.Odp, OdfErrors.GetFormat(exception));
        Assert.AreEqual(name, exception.PartName);
        Assert.AreEqual("PSA3102", exception.Code.Value);
        Assert.AreEqual(3, expected.LineNumber, "the fixture has its error on line 3");
        Assert.AreEqual(3, exception.Location!.Line);
        Assert.AreEqual(expected.LinePosition, exception.Location.Column);
        Assert.IsGreaterThan(0, exception.Location.Column!.Value);
        Assert.IsInstanceOfType<XmlException>(exception.InnerException);
        StringAssert.Contains(exception.Message, "line 3", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, name, StringComparison.Ordinal);
        CollectionAssert.AreEqual(s_psa3102, run.Codes);
        Assert.AreEqual(name, run.Sink.Diagnostics[0].Location!.PartName);
        Assert.AreEqual(3, run.Sink.Diagnostics[0].Location!.Line);
    }

    [TestMethod]
    public void ThrowMalformedXml_WithoutALine_KeepsThePartNameOnly()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => OdfErrors.ThrowMalformedXml(reporter, DocumentFormat.Odp, "content.xml", new XmlException("no position")));

        Assert.AreEqual("content.xml", exception.PartName);
        Assert.IsNull(exception.Location!.Line);
        Assert.IsNull(exception.Location.Column);
        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    public void ReadingMalformedContentThroughOpenPart_RaisesTheXmlExceptionForTheCallerToMap()
    {
        using var run = new Run();
        using var stream = new MemoryStream(Ascii(Malformed));

        using XmlReader reader = OdfXmlReaderFactory.OpenPart(stream, run.Scope, "content.xml", out _);

        Assert.ThrowsExactly<XmlException>(() =>
        {
            while (reader.Read())
            {
            }
        });
    }

    // ---- unsupported structures

    [TestMethod]
    [DataRow("application/vnd.oasis.opendocument.text")]
    [DataRow("application/vnd.sun.xml.impress")]
    [DataRow("text/plain")]
    public void Open_PackageThatIsNotAPresentation_IsUnsupportedWithTheFormatAndTheMimetypeEntry(string mediaType)
    {
        using var run = new Run();
        using var source = new MemoryStream(Package(mediaType, Root));

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => OdfPackage.Open(source, run.Scope));

        Assert.AreEqual(DocumentFormat.Odp, OdfErrors.GetFormat(exception));
        Assert.AreEqual("mimetype", exception.Location!.PartName);
        Assert.AreEqual("PSA3102", exception.Code.Value);
    }

    [TestMethod]
    public void OpenPart_OfAnOpenOfficeOrg1Root_IsUnsupportedWithTheLineAndPosition()
    {
        using var run = new Run();
        using var stream = new MemoryStream(Ascii("<?xml version=\"1.0\"?>\n  <office:document-content xmlns:office=\"http://openoffice.org/2000/office\"/>"));

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => OdfXmlReaderFactory.OpenPart(stream, run.Scope, "content.xml", out _));

        Assert.AreEqual(DocumentFormat.Odp, OdfErrors.GetFormat(exception));
        Assert.AreEqual("content.xml", exception.Location!.PartName);
        Assert.AreEqual(2, exception.Location.Line);
        Assert.IsGreaterThan(0, exception.Location.Column!.Value);
        CollectionAssert.AreEqual(s_psa3102, run.Codes);
    }

    // ---- flat files

    private static void ReadFlat(string xml, OperationScope scope)
    {
        using var blobs = new BlobStore();
        using var source = new MemoryStream(new UTF8Encoding(false).GetBytes(xml));
        FlatOdfReader.Read(source, blobs, scope);
    }

    [TestMethod]
    public void ReadFlat_MalformedXml_IsCorruptFodpWithTheLine()
    {
        using var run = new Run();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => ReadFlat("<office:document xmlns:office=\"" + OfficeUri + "\">\n<office:body>\n</office:document>", run.Scope));

        Assert.AreEqual(DocumentFormat.Fodp, OdfErrors.GetFormat(exception));
        Assert.AreEqual(3, exception.Location!.Line);
        Assert.IsGreaterThan(0, exception.Location.Column!.Value);
        Assert.IsNull(exception.PartName);
        Assert.AreEqual("PSA3102", exception.Code.Value);
    }

    [TestMethod]
    public void ReadFlat_WithoutABody_IsCorruptFodp()
    {
        using var run = new Run();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => ReadFlat("<office:document xmlns:office=\"" + OfficeUri + "\" office:mimetype=\"" + Presentation + "\"/>", run.Scope));

        Assert.AreEqual(DocumentFormat.Fodp, OdfErrors.GetFormat(exception));
        Assert.AreEqual("content.xml", exception.PartName);
    }

    [TestMethod]
    public void ReadFlat_OtherDocumentKind_IsUnsupportedFodp()
    {
        using var run = new Run();

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => ReadFlat("<office:document xmlns:office=\"" + OfficeUri + "\" office:mimetype=\"application/vnd.oasis.opendocument.text\"><office:body/></office:document>", run.Scope));

        Assert.AreEqual(DocumentFormat.Fodp, OdfErrors.GetFormat(exception));
    }

    // ---- the helpers

    [TestMethod]
    public void GetFormat_OfAnExceptionThatOdfErrorsDidNotRaise_IsNull()
    {
        Assert.IsNull(OdfErrors.GetFormat(new InvalidDataException("not ours")));
    }

    [TestMethod]
    public void Tag_SetsTheFormatOnceAndNeverCatches()
    {
        var exception = new InvalidDataException("lower layer");

        Assert.IsFalse(OdfErrors.Tag(exception, DocumentFormat.Odp));
        Assert.IsFalse(OdfErrors.Tag(exception, DocumentFormat.Fodp));

        Assert.AreEqual(DocumentFormat.Odp, OdfErrors.GetFormat(exception));
    }

    [TestMethod]
    public void The_FormatDataKey_IsTheOneThePptReaderUses()
    {
        Assert.AreEqual("PowerSharp.Format", OdfErrors.FormatDataKey);
    }

    [TestMethod]
    [DataRow(null, 0, 0, false, null, null)]
    [DataRow("content.xml", 0, 0, true, null, null)]
    [DataRow(null, 4, 0, true, 4, null)]
    [DataRow("styles.xml", 4, 9, true, 4, 9)]
    [DataRow("styles.xml", 0, 9, true, null, null)]
    public void Locate_KeepsWhatIsKnown(string? part, int line, int position, bool expectedLocation, int? expectedLine, int? expectedColumn)
    {
        DiagnosticLocation? location = OdfErrors.Locate(part, line, position);

        Assert.AreEqual(expectedLocation, location is not null);
        Assert.AreEqual(part, location?.PartName);
        Assert.AreEqual(expectedLine, location?.Line);
        Assert.AreEqual(expectedColumn, location?.Column);
    }

    [TestMethod]
    public void ThrowCorrupt_ReportsOneErrorBeforeItThrows()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => OdfErrors.ThrowCorrupt(reporter, DocumentFormat.Otp, OdfErrors.ReadCode, "damaged", new DiagnosticLocation(PartName: "styles.xml", Line: 7, Column: 2)));

        Assert.AreEqual(DocumentFormat.Otp, OdfErrors.GetFormat(exception));
        Assert.AreEqual("damaged", exception.Reason);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual(DiagnosticSeverity.Error, sink.Diagnostics[0].Severity);
        Assert.AreEqual(7, sink.Diagnostics[0].Location!.Line);
    }
}
