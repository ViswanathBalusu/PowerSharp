// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>
/// Tests of <see cref="OdfPackage"/> and <see cref="OdfFormatDetection"/> (T23.01.01, FR-ODP-001, FR-ODP-002, FR-ODP-005, FR-ODP-453): a normal
/// package, a compressed, misplaced or extra-field <c>mimetype</c>, a missing <c>mimetype</c> with and without a manifest, a missing
/// <c>styles.xml</c> and <c>content.xml</c>, and the media types that are not presentations. Archives are built byte by byte with
/// <see cref="ZipBuilder"/>; the expected media types, codes and part names are literals taken from the specification.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-001")]
public sealed class OdfPackageTests
{
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";
    private const string Template = "application/vnd.oasis.opendocument.presentation-template";
    private static readonly string[] s_expectedRoots = ["document-styles", "document-content", "document-meta", "document-settings"];

    private const string ContentXml = "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>";

    private sealed class Opened : IDisposable
    {
        public Opened(byte[] archive)
        {
            Source = new MemoryStream(archive, writable: false);
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public MemoryStream Source { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public OdfPackage Open()
        {
            return OdfPackage.Open(Source, Scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
            Source.Dispose();
        }
    }

    private static byte[] Ascii(string text)
    {
        return Encoding.ASCII.GetBytes(text);
    }

    private static string Manifest(string rootMediaType)
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\">\n"
            + " <manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\"/>\n"
            + " <manifest:file-entry manifest:full-path=\"/\" manifest:version=\"1.3\" manifest:media-type=\"" + rootMediaType + "\"/>\n"
            + "</manifest:manifest>";
    }

    // A package as LibreOffice writes it: the stored mimetype first, then the manifest and the four core parts.
    private static ZipBuilder Package(string? mimetype = Presentation, bool styles = true, bool content = true, string? manifest = Presentation)
    {
        var builder = new ZipBuilder();
        if (mimetype is not null)
        {
            builder.Add("mimetype", Ascii(mimetype));
        }

        if (manifest is not null)
        {
            builder.Add("META-INF/manifest.xml", Ascii(Manifest(manifest)));
        }

        if (content)
        {
            builder.Add("content.xml", Ascii(ContentXml));
        }

        if (styles)
        {
            builder.Add("styles.xml", Ascii(ContentXml.Replace("document-content", "document-styles", StringComparison.Ordinal)));
        }

        builder.Add("meta.xml", Ascii(ContentXml.Replace("document-content", "document-meta", StringComparison.Ordinal)));
        builder.Add("settings.xml", Ascii(ContentXml.Replace("document-content", "document-settings", StringComparison.Ordinal)));
        return builder;
    }

    private static void AssertNames(OdfPackage package, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, package.CoreParts.Select(static p => p.Name).ToArray());
    }

    private static void AssertCodes(Opened opened, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, opened.Codes);
    }

    [TestMethod]
    [Requirement("FR-ODP-001")]
    [Requirement("FR-ODP-005")]
    public void Open_NormalPackage_IsAPresentationWithItsCorePartsInDependencyOrder()
    {
        using var opened = new Opened(Package().Build());

        using OdfPackage package = opened.Open();

        Assert.AreEqual(DocumentFormat.Odp, package.Format);
        Assert.IsFalse(package.IsTemplate);
        Assert.AreEqual("application/vnd.oasis.opendocument.presentation", package.MediaType);
        Assert.AreEqual(OdfMediaTypeSource.MimetypeEntry, package.MediaTypeSource);
        AssertNames(package, "styles.xml", "content.xml", "meta.xml", "settings.xml");
        Assert.AreEqual("styles.xml", package.Styles?.Name);
        Assert.AreEqual("content.xml", package.Content.Name);
        Assert.AreEqual("meta.xml", package.Meta?.Name);
        Assert.AreEqual("settings.xml", package.Settings?.Name);
        Assert.AreEqual(0, opened.Codes.Length, "A conforming package reports nothing.");

        using Stream content = package.OpenPart(package.Content);
        Assert.AreEqual(ContentXml, new StreamReader(content, Encoding.ASCII).ReadToEnd());
    }

    [TestMethod]
    [Requirement("FR-ODP-001")]
    [Requirement("FR-ODP-024")]
    public void Open_TemplatePackage_IsAnOtp()
    {
        using var opened = new Opened(Package(Template, manifest: Template).Build());

        using OdfPackage package = opened.Open();

        Assert.AreEqual(DocumentFormat.Otp, package.Format);
        Assert.IsTrue(package.IsTemplate);
        Assert.AreEqual(0, opened.Codes.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-002")]
    public void Open_CompressedMimetype_IsAcceptedWithPs2301()
    {
        ZipBuilder builder = Package();
        builder.Entries[0].Method = ZipEntrySpec.MethodDeflate;
        using var opened = new Opened(builder.Build());

        using OdfPackage package = opened.Open();

        Assert.AreEqual(DocumentFormat.Odp, package.Format);
        Assert.AreEqual(OdfMediaTypeSource.MimetypeEntry, package.MediaTypeSource);
        AssertCodes(opened, "PS2301");
        Assert.AreEqual("mimetype", opened.Sink.Diagnostics[0].Location?.PartName);
    }

    [TestMethod]
    [Requirement("FR-ODP-002")]
    public void Open_MimetypeThatIsNotTheFirstEntry_IsAcceptedWithPs2301()
    {
        var builder = new ZipBuilder();
        builder.Add("content.xml", Ascii(ContentXml));
        builder.Add("mimetype", Ascii(Presentation));
        using var opened = new Opened(builder.Build());

        using OdfPackage package = opened.Open();

        Assert.AreEqual(DocumentFormat.Odp, package.Format);
        AssertCodes(opened, "PS2301");
    }

    [TestMethod]
    [Requirement("FR-ODP-002")]
    public void Open_MimetypeFirstInTheFileButLastInTheDirectory_IsAcceptedWithoutDiagnostics()
    {
        // "First" is the order of the local headers, which is what a streaming consumer sees, not the order of the central directory.
        ZipBuilder builder = Package();
        builder.CentralDirectoryOrder = [1, 2, 3, 4, 5, 0];
        using var opened = new Opened(builder.Build());

        using OdfPackage package = opened.Open();

        Assert.AreEqual(DocumentFormat.Odp, package.Format);
        Assert.AreEqual(0, opened.Codes.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-002")]
    public void Open_MimetypeWithAnExtraField_IsAcceptedWithPs2301()
    {
        ZipBuilder builder = Package();
        builder.Entries[0].LocalExtraFields.Add(new ZipExtraField(0xCAFE, [1, 2, 3, 4]));
        using var opened = new Opened(builder.Build());

        using OdfPackage package = opened.Open();

        Assert.AreEqual(DocumentFormat.Odp, package.Format);
        AssertCodes(opened, "PS2301");
    }

    [TestMethod]
    [Requirement("FR-ODP-002")]
    public void Open_MimetypeWithTrailingNewlineAndDifferentCase_IsTolerated()
    {
        using var opened = new Opened(Package("Application/VND.Oasis.OpenDocument.Presentation\r\n").Build());

        using OdfPackage package = opened.Open();

        Assert.AreEqual(DocumentFormat.Odp, package.Format);
        Assert.AreEqual(0, opened.Codes.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-002")]
    public void Open_MissingMimetype_FallsBackToTheManifestRootWithPs2301()
    {
        using var opened = new Opened(Package(mimetype: null, manifest: Presentation).Build());

        using OdfPackage package = opened.Open();

        Assert.AreEqual(DocumentFormat.Odp, package.Format);
        Assert.AreEqual(OdfMediaTypeSource.Manifest, package.MediaTypeSource);
        AssertCodes(opened, "PS2301");
    }

    [TestMethod]
    [Requirement("FR-ODP-002")]
    public void Open_MissingMimetypeAndTemplateManifest_IsAnOtp()
    {
        using var opened = new Opened(Package(mimetype: null, manifest: Template).Build());

        using OdfPackage package = opened.Open();

        Assert.AreEqual(DocumentFormat.Otp, package.Format);
        AssertCodes(opened, "PS2301");
    }

    [TestMethod]
    [Requirement("FR-ODP-002")]
    [DataRow("", DisplayName = "empty")]
    [DataRow("application/vnd.oasisé", DisplayName = "non-ASCII")]
    [DataRow("application/vnd oasis.opendocument.presentation", DisplayName = "inner space")]
    public void Open_UnusableMimetypeContent_IsTreatedAsMissing(string content)
    {
        ZipBuilder builder = Package(manifest: Presentation);
        builder.Entries[0].Data = Encoding.UTF8.GetBytes(content);
        using var opened = new Opened(builder.Build());

        using OdfPackage package = opened.Open();

        Assert.AreEqual(OdfMediaTypeSource.Manifest, package.MediaTypeSource);
        Assert.AreEqual(DocumentFormat.Odp, package.Format);
        AssertCodes(opened, "PS2301");
    }

    [TestMethod]
    [Requirement("FR-ODP-002")]
    public void Open_MimetypeThatExpandsToMegabytes_IsTreatedAsMissingWithoutReadingItAll()
    {
        ZipBuilder builder = Package(manifest: Presentation);
        builder.Entries[0].Data = [.. Enumerable.Repeat((byte)'a', 3_000_000)];
        builder.Entries[0].Method = ZipEntrySpec.MethodDeflate;
        using var opened = new Opened(builder.Build());

        using OdfPackage package = opened.Open();

        Assert.AreEqual(OdfMediaTypeSource.Manifest, package.MediaTypeSource);
        Assert.IsTrue(opened.Codes.Contains("PS2301"));
    }

    [TestMethod]
    [Requirement("FR-ODP-002")]
    public void Open_MissingMimetypeAndMissingManifest_IsNotRecognized()
    {
        using var opened = new Opened(Package(mimetype: null, manifest: null).Build());

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => opened.Open());

        StringAssert.Contains(exception.Message, "not an OpenDocument presentation", StringComparison.Ordinal);
        AssertCodes(opened, "PS2301", "PSA3102");
    }

    [TestMethod]
    [Requirement("FR-ODP-002")]
    public void Open_MissingMimetypeAndMalformedManifest_IsNotRecognized()
    {
        ZipBuilder builder = Package(mimetype: null, manifest: null);
        builder.Add("META-INF/manifest.xml", Ascii("<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\"><oops"));
        using var opened = new Opened(builder.Build());

        Assert.ThrowsExactly<UnsupportedFormatException>(() => opened.Open());
        Assert.IsTrue(opened.Codes.Contains("PS2301"));
    }

    [TestMethod]
    [Requirement("FR-ODP-001")]
    public void Open_MimetypeOfAnotherOpenDocumentKind_IsUnsupported()
    {
        // The manifest says presentation, but the mimetype entry is the authority when it is usable.
        using var opened = new Opened(Package("application/vnd.oasis.opendocument.text", manifest: Presentation).Build());

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => opened.Open());

        StringAssert.Contains(exception.Message, "not a presentation", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "application/vnd.oasis.opendocument.text", StringComparison.Ordinal);
        Assert.AreEqual("mimetype", exception.Location?.PartName);
    }

    [TestMethod]
    [Requirement("FR-ODP-453")]
    public void Open_OpenOfficeOneDotXPackage_IsUnsupported()
    {
        using var opened = new Opened(Package("application/vnd.sun.xml.impress", manifest: null).Build());

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => opened.Open());

        StringAssert.Contains(exception.Message, "OpenOffice.org 1.x", StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-ODP-001")]
    public void Open_MimetypeOfAnotherFormat_IsUnsupported()
    {
        using var opened = new Opened(Package("application/zip", manifest: null).Build());

        Assert.ThrowsExactly<UnsupportedFormatException>(() => opened.Open());
    }

    [TestMethod]
    [Requirement("FR-ODP-005")]
    public void Open_MissingStylesPart_OpensWithoutIt()
    {
        using var opened = new Opened(Package(styles: false).Build());

        using OdfPackage package = opened.Open();

        Assert.IsNull(package.Styles);
        AssertNames(package, "content.xml", "meta.xml", "settings.xml");
        Assert.AreEqual(0, opened.Codes.Length, "styles.xml is optional.");
    }

    [TestMethod]
    [Requirement("FR-ODP-005")]
    public void Open_OnlyContentPart_OpensWithTheOptionalPartsAbsent()
    {
        var builder = new ZipBuilder();
        builder.Add("mimetype", Ascii(Presentation));
        builder.Add("content.xml", Ascii(ContentXml));
        using var opened = new Opened(builder.Build());

        using OdfPackage package = opened.Open();

        AssertNames(package, "content.xml");
        Assert.IsNull(package.Meta);
        Assert.IsNull(package.Settings);
    }

    [TestMethod]
    [Requirement("FR-ODP-453")]
    public void Open_MissingContentPart_IsCorrupt()
    {
        using var opened = new Opened(Package(content: false).Build());

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => opened.Open());

        Assert.AreEqual("content.xml", exception.PartName);
        Assert.AreEqual("PS0610", exception.Code.Value);
        AssertCodes(opened, "PS0610");
    }

    [TestMethod]
    [Requirement("FR-ODP-005")]
    public void Open_PartNamesAreCaseSensitive()
    {
        var builder = new ZipBuilder();
        builder.Add("mimetype", Ascii(Presentation));
        builder.Add("Content.xml", Ascii(ContentXml));
        using var opened = new Opened(builder.Build());

        Assert.ThrowsExactly<CorruptDocumentException>(() => opened.Open());
    }

    [TestMethod]
    [Requirement("FR-ODP-001")]
    public void Open_NotAZipArchive_IsCorrupt()
    {
        using var opened = new Opened(Ascii("this is not a ZIP archive, just some text of a bit more than twenty-two bytes"));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => opened.Open());

        Assert.AreEqual("PS0610", exception.Code.Value);
    }

    [TestMethod]
    [Requirement("FR-ODP-001")]
    public void Open_DoesNotCloseTheSource_AndFindsEntriesByExactName()
    {
        ZipBuilder builder = Package();
        builder.Add("Pictures/image1.png", [1, 2, 3]);
        using var opened = new Opened(builder.Build());

        using (OdfPackage package = opened.Open())
        {
            Assert.IsTrue(package.TryGetEntry("Pictures/image1.png", out ZipPackageEntry? picture));
            Assert.AreEqual(3, picture.UncompressedSize);
            Assert.IsFalse(package.TryGetEntry("pictures/image1.png", out _));
        }

        Assert.IsTrue(opened.Source.CanRead, "The package does not own the source.");
    }

    [TestMethod]
    [Requirement("FR-ODP-005")]
    [Requirement("FR-ODP-453")]
    public void CreateXmlReader_IgnoresADocumentTypeAndExpandsNoEntity()
    {
        // ODF allows a document type declaration; the safe reader skips it and never expands the entity that it declares.
        string content = "<?xml version=\"1.0\"?><!DOCTYPE office:document-content [<!ENTITY bomb \"aaaaaaaaaaaaaaaaaaaa\">]>"
            + "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>";
        ZipBuilder builder = Package();
        builder.Entries[2].Data = Ascii(content);
        using var opened = new Opened(builder.Build());
        using OdfPackage package = opened.Open();

        using XmlReader reader = package.CreateXmlReader(package.Content);

        Assert.IsTrue(reader.Read(), "The document type declaration is skipped.");
        Assert.AreEqual(XmlNodeType.Element, reader.MoveToContent());
        Assert.AreEqual("document-content", reader.LocalName);
        Assert.AreEqual("urn:oasis:names:tc:opendocument:xmlns:office:1.0", reader.NamespaceURI);
    }

    [TestMethod]
    [Requirement("FR-ODP-005")]
    public void CreateXmlReader_ReadsEveryCorePart()
    {
        using var opened = new Opened(Package().Build());
        using OdfPackage package = opened.Open();

        string[] roots = [.. package.CoreParts.Select(part =>
        {
            using XmlReader reader = package.CreateXmlReader(part);
            reader.MoveToContent();
            return reader.LocalName;
        })];

        CollectionAssert.AreEqual(s_expectedRoots, roots);
    }

    // ---- OdfFormatDetection ----

    [TestMethod]
    [Requirement("FR-ODP-001")]
    [DataRow("application/vnd.oasis.opendocument.presentation", "Presentation")]
    [DataRow("application/vnd.oasis.opendocument.presentation-template", "PresentationTemplate")]
    [DataRow("APPLICATION/VND.OASIS.OPENDOCUMENT.PRESENTATION", "Presentation")]
    [DataRow("application/vnd.oasis.opendocument.text", "OtherOdf")]
    [DataRow("application/vnd.oasis.opendocument.spreadsheet-template", "OtherOdf")]
    [DataRow("application/vnd.oasis.opendocument.presentation-flat-xml", "OtherOdf")]
    [DataRow("application/vnd.sun.xml.impress", "LegacyOpenOffice")]
    [DataRow("application/vnd.sun.xml.impress.template", "LegacyOpenOffice")]
    [DataRow("application/zip", "NotOdf")]
    [DataRow("", "NotOdf")]
    public void Classify_TellsTheKindOfAMediaType(string mediaType, string expected)
    {
        Assert.AreEqual(expected, OdfFormatDetection.Classify(mediaType).ToString());
    }

    [TestMethod]
    [Requirement("FR-ODP-001")]
    public void Classify_Null_IsNotOdf()
    {
        Assert.AreEqual(OdfMediaKind.NotOdf, OdfFormatDetection.Classify(null));
    }

    [TestMethod]
    [Requirement("FR-ODP-001")]
    public void ToFormat_MapsOnlyPresentationKinds()
    {
        Assert.AreEqual(DocumentFormat.Odp, OdfFormatDetection.ToFormat(OdfMediaKind.Presentation));
        Assert.AreEqual(DocumentFormat.Otp, OdfFormatDetection.ToFormat(OdfMediaKind.PresentationTemplate));
        Assert.IsNull(OdfFormatDetection.ToFormat(OdfMediaKind.OtherOdf));
        Assert.IsNull(OdfFormatDetection.ToFormat(OdfMediaKind.LegacyOpenOffice));
        Assert.IsNull(OdfFormatDetection.ToFormat(OdfMediaKind.NotOdf));
    }

    [TestMethod]
    [Requirement("FR-ODP-002")]
    public void DecodeMimetype_AcceptsBomAndPadding_AndRejectsWhatIsNotAMediaType()
    {
        Assert.AreEqual("text/xml", OdfFormatDetection.DecodeMimetype("text/xml"u8));
        Assert.AreEqual("text/xml", OdfFormatDetection.DecodeMimetype([0xEF, 0xBB, 0xBF, .. "text/xml\n"u8]));
        Assert.AreEqual("text/xml", OdfFormatDetection.DecodeMimetype([0x20, 0x09, (byte)'t', (byte)'e', (byte)'x', (byte)'t', (byte)'/', (byte)'x', (byte)'m', (byte)'l', 0x0D, 0x0A, 0x00]));
        Assert.IsNull(OdfFormatDetection.DecodeMimetype([]));
        Assert.IsNull(OdfFormatDetection.DecodeMimetype([0x20, 0x0A]));
        Assert.IsNull(OdfFormatDetection.DecodeMimetype([(byte)'a', 0x01, (byte)'b']));
        Assert.IsNull(OdfFormatDetection.DecodeMimetype([(byte)'a', 0xC3, 0xA9]));
        Assert.IsNull(OdfFormatDetection.DecodeMimetype([(byte)'a', (byte)' ', (byte)'b']));
        Assert.IsNull(OdfFormatDetection.DecodeMimetype(new byte[OdfFormatDetection.MaxMimetypeBytes + 1].Select(static _ => (byte)'a').ToArray()));
        Assert.AreEqual(OdfFormatDetection.MaxMimetypeBytes, OdfFormatDetection.DecodeMimetype(new byte[OdfFormatDetection.MaxMimetypeBytes].Select(static _ => (byte)'a').ToArray())!.Length);
    }

    private static string? ReadRoot(string manifest)
    {
        using var reader = XmlReader.Create(new StringReader(manifest));
        return OdfFormatDetection.ReadManifestRootMediaType(reader);
    }

    [TestMethod]
    [Requirement("FR-ODP-002")]
    public void ReadManifestRootMediaType_FindsTheSlashEntryWhereverItIs()
    {
        Assert.AreEqual(Presentation, ReadRoot(Manifest(Presentation)));

        const string Unqualified = "<m:manifest xmlns:m=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\">"
            + "<m:file-entry full-path=\"/\" media-type=\"application/vnd.oasis.opendocument.presentation-template\"/></m:manifest>";
        Assert.AreEqual(Template, ReadRoot(Unqualified));
    }

    [TestMethod]
    [Requirement("FR-ODP-002")]
    public void ReadManifestRootMediaType_IgnoresOtherEntriesAndOtherNamespaces()
    {
        const string NoRoot = "<m:manifest xmlns:m=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\">"
            + "<m:file-entry m:full-path=\"content.xml\" m:media-type=\"text/xml\"/></m:manifest>";
        Assert.IsNull(ReadRoot(NoRoot));

        const string Foreign = "<m:manifest xmlns:m=\"urn:example\"><m:file-entry m:full-path=\"/\" m:media-type=\"application/vnd.oasis.opendocument.presentation\"/></m:manifest>";
        Assert.IsNull(ReadRoot(Foreign));

        const string NoMediaType = "<m:manifest xmlns:m=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\"><m:file-entry m:full-path=\"/\" m:version=\"1.3\"/></m:manifest>";
        Assert.IsNull(ReadRoot(NoMediaType));
    }
}
