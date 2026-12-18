// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Metadata;

/// <summary>
/// Tests of the document and instance identifiers (T27.14.03, FR-PDF-279). Every expected UUID was computed outside the code under test
/// with the algorithm of RFC 9562 section 5.5 (Python's <c>hashlib.sha1</c> over the namespace bytes and the name, version and variant
/// bits set); the RFC's own example <c>www.example.com</c> in the DNS namespace is the anchor of the algorithm.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XmpIdentifiersTests
{
    private static readonly Guid s_namespace = new("3952d597-4cda-5b83-9f00-a9bb45af9ae7");

    // Algorithm ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void CreateNameBased_MatchesTheKnownVersion5ExampleOfTheDnsNamespace()
    {
        Guid id = XmpIdentifiers.CreateNameBased(XmpIdentifiers.DnsNamespace, "www.example.com"u8);

        Assert.AreEqual(new Guid("2ed6657d-e927-568b-95e1-2665a8aea6a2"), id);
    }

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void Namespace_IsTheVersion5IdentifierOfTheDnsNameOfTheExporter()
    {
        Assert.AreEqual(s_namespace, XmpIdentifiers.Namespace);
    }

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void Identifiers_CarryTheVersion5AndTheRfcVariantBits()
    {
        Guid id = XmpIdentifiers.DocumentIdFromProperty("anything");

        string text = id.ToString("D", CultureInfo.InvariantCulture);
        Assert.AreEqual('5', text[14], text);
        Assert.IsTrue(text[19] is '8' or '9' or 'a' or 'b', text);
        Assert.AreEqual(text.ToLowerInvariant(), text);
    }

    // Document identifier -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void DocumentIdFromProperty_IsTheUuidOfTheUtf8BytesInTheExporterNamespace()
    {
        Assert.AreEqual(new Guid("cb7767e2-78f5-5d57-84c3-6a5510f2fb65"), XmpIdentifiers.DocumentIdFromProperty("urn:isbn:1234"));
        Assert.AreEqual(new Guid("ab3b6cdd-bb6c-5924-b999-79cf13de7863"), XmpIdentifiers.DocumentIdFromProperty("\u00DCn\u00EF \u2603"));
    }

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void DocumentIdFromProperty_WithAnEmptyValue_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => XmpIdentifiers.DocumentIdFromProperty(string.Empty));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XmpIdentifiers.DocumentIdFromProperty(null!));
    }

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void DocumentIdFromContent_IsTheUuidOfTheDigestBytes()
    {
        byte[] digest = Convert.FromHexString("59BB3AAFEE9EED4BE9B5C2C7EFCFD6B2A1311B038A56DA871176E49411D5EE19");

        Assert.AreEqual(new Guid("0435266d-20eb-5bad-837a-da48ade09b63"), XmpIdentifiers.DocumentIdFromContent(digest));
        _ = Assert.ThrowsExactly<ArgumentException>(() => XmpIdentifiers.DocumentIdFromContent(new byte[31]));
    }

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void ResolveDocumentId_PrefersTheExplicitIdentifierThenTheProperty_ThenTheContent()
    {
        byte[] digest = Convert.FromHexString("59BB3AAFEE9EED4BE9B5C2C7EFCFD6B2A1311B038A56DA871176E49411D5EE19");
        Guid explicitId = new("0F1E2D3C-4B5A-6978-8796-A5B4C3D2E1F0");

        Assert.AreEqual(explicitId, XmpIdentifiers.ResolveDocumentId(explicitId, "urn:isbn:1234", digest));
        Assert.AreEqual(new Guid("cb7767e2-78f5-5d57-84c3-6a5510f2fb65"), XmpIdentifiers.ResolveDocumentId(null, "urn:isbn:1234", digest));
        Assert.AreEqual(new Guid("0435266d-20eb-5bad-837a-da48ade09b63"), XmpIdentifiers.ResolveDocumentId(null, null, digest));
        Assert.AreEqual(new Guid("0435266d-20eb-5bad-837a-da48ade09b63"), XmpIdentifiers.ResolveDocumentId(null, string.Empty, digest));
    }

    // Instance identifier -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void InstanceId_IsTheUuidOfTheSixteenIdentifierBytes()
    {
        byte[] identifier = [.. Enumerable.Range(0, 16).Select(static i => (byte)i)];

        Assert.AreEqual(new Guid("862b71a4-d68c-5b60-b102-15a14d5b1b0a"), XmpIdentifiers.InstanceId(identifier));
        _ = Assert.ThrowsExactly<ArgumentException>(() => XmpIdentifiers.InstanceId(new byte[15]));
    }

    // Content digest ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void ContentDigest_IsTheSha256OfTheConcatenationAndKeepsRunning()
    {
        using XmpIdentifiers.ContentDigest digest = new();
        byte[] first = new byte[32];
        byte[] second = new byte[32];

        digest.Append("a"u8);
        digest.Append("bc"u8);
        digest.GetDigest(first);
        digest.GetDigest(second);

        // SHA-256("abc") from FIPS 180-4 appendix B.1.
        Assert.AreEqual("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD", Convert.ToHexString(first));
        CollectionAssert.AreEqual(first, second);
        digest.Append("d"u8);
        digest.GetDigest(second);
        Assert.AreEqual("88D4266FD4E6338D13B845FCF289579D209C897823B9217DA3E161936F031589", Convert.ToHexString(second));
        _ = Assert.ThrowsExactly<ArgumentException>(() => digest.GetDigest(new byte[31]));
    }

    // In a file ----------------------------------------------------------------------------------------------------------------------------

    private static XmpMetadata Xmp()
    {
        return new XmpMetadata { Language = "en" };
    }

    private static (string? Document, string? Instance) Identifiers(byte[] file)
    {
        XElement description = MetadataFiles.Description(file);
        return (description.Element(MetadataFiles.Mm + "DocumentID")?.Value, description.Element(MetadataFiles.Mm + "InstanceID")?.Value);
    }

    private static PdfDocumentWriterSettings Derived(string? documentIdentifier = null)
    {
        return ExportedPdf.PlainClassic with { Xmp = Xmp(), DeriveXmpIdentifiers = true, DocumentIdentifier = documentIdentifier };
    }

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void File_WithoutDeriving_WritesNoIdentifiers()
    {
        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], ExportedPdf.PlainClassic with { Xmp = Xmp() });

        (string? document, string? instance) = Identifiers(file);

        Assert.IsNull(document);
        Assert.IsNull(instance);
    }

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void File_WithADocumentIdentifierProperty_WritesItsNameBasedUuid()
    {
        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], Derived("urn:isbn:1234"));

        (string? document, _) = Identifiers(file);

        Assert.AreEqual("uuid:cb7767e2-78f5-5d57-84c3-6a5510f2fb65", document);
    }

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void File_WithoutAnIdentifierProperty_DerivesTheDocumentIdFromTheSha256OfThePageContentStreams()
    {
        DisplayList scene = MetadataFiles.Scene();
        byte[] file = ExportedPdf.Export([scene, scene], Derived());

        // Expected: SHA-256 over the two decoded content streams in page order, then the UUID of those 32 bytes, computed here from the file.
        byte[] content = [.. ExportedPdf.ContentStreams(file).SelectMany(static s => Encoding.ASCII.GetBytes(s))];
        byte[] digest = SHA256.HashData(content);
        Guid expected = XmpIdentifiers.CreateNameBased(s_namespace, digest);

        (string? document, _) = Identifiers(file);

        Assert.AreEqual("uuid:" + expected.ToString("D", CultureInfo.InvariantCulture), document);
    }

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void File_WithAnExplicitDocumentId_KeepsItAndStillDerivesTheInstanceId()
    {
        Guid explicitId = new("0F1E2D3C-4B5A-6978-8796-A5B4C3D2E1F0");
        PdfDocumentWriterSettings settings = Derived("urn:isbn:1234") with { Xmp = Xmp() with { DocumentId = explicitId } };

        (string? document, string? instance) = Identifiers(ExportedPdf.Export([MetadataFiles.Scene()], settings));

        Assert.AreEqual("uuid:0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0", document);
        Assert.IsNotNull(instance);
    }

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void File_WithAnExplicitInstanceId_KeepsIt()
    {
        Guid explicitId = new("00112233-4455-6677-8899-AABBCCDDEEFF");
        PdfDocumentWriterSettings settings = Derived() with { Xmp = Xmp() with { InstanceId = explicitId } };

        (_, string? instance) = Identifiers(ExportedPdf.Export([MetadataFiles.Scene()], settings));

        Assert.AreEqual("uuid:00112233-4455-6677-8899-aabbccddeeff", instance);
    }

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void InstanceId_IsTheUuidOfTheIdentifierOfTheBytesBeforeThePacket()
    {
        // The extension hook runs right before the packet is built, so the bytes written at that moment are exactly the bytes before it.
        long before = -1;
        PdfDocumentWriter? writer = null;
        PdfDocumentWriterSettings settings = Derived("urn:isbn:1234") with { Extension = new CallbackExtension(_ => before = writer!.BytesWritten) };
        using MemoryStream output = new();
        writer = new PdfDocumentWriter(output, settings);
        using (writer)
        {
            BackendRunner.Render(writer, DocumentInfo.Default, [MetadataFiles.Scene()]);
        }

        byte[] file = output.ToArray();
#pragma warning disable CA5351 // The identifier of the file is an MD5 digest by FR-PDF-029; it is not a security control.
        byte[] identifier = MD5.HashData(file.AsSpan(0, (int)before));
#pragma warning restore CA5351
        Guid expected = XmpIdentifiers.CreateNameBased(s_namespace, identifier);

        (_, string? instance) = Identifiers(file);

        Assert.AreEqual("uuid:" + expected.ToString("D", CultureInfo.InvariantCulture), instance);
    }

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void Export_RepeatedWithTheSameInput_KeepsBothIdentifiersAndTheBytes()
    {
        PdfDocumentWriterSettings settings = Derived();
        DisplayList scene = MetadataFiles.Scene();

        byte[] first = ExportedPdf.Export([scene], settings);
        byte[] second = ExportedPdf.Export([scene], settings);

        CollectionAssert.AreEqual(first, second);
        (string? document, string? instance) = Identifiers(first);
        Assert.IsNotNull(document);
        Assert.IsNotNull(instance);
        Assert.AreNotEqual(document, instance);
    }

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void Export_WithAnotherFileStructureButTheSamePages_KeepsTheDocumentIdAndChangesTheInstanceId()
    {
        DisplayList scene = MetadataFiles.Scene();

        // The document identifier follows the page content only; the instance identifier follows the bytes, which object streams change.
        byte[] plain = ExportedPdf.Export([scene], Derived());
        byte[] compressed = ExportedPdf.Export([scene], Derived() with { ObjectStreams = true });

        (string? plainDocument, string? plainInstance) = Identifiers(plain);
        (string? compressedDocument, string? compressedInstance) = Identifiers(compressed);
        Assert.AreEqual(plainDocument, compressedDocument);
        Assert.AreNotEqual(plainInstance, compressedInstance);
    }

    [TestMethod]
    [Requirement("FR-PDF-279")]
    public void Export_WithOtherPages_ChangesBothIdentifiers()
    {
        byte[] first = ExportedPdf.Export([MetadataFiles.Scene(0)], Derived());
        byte[] second = ExportedPdf.Export([MetadataFiles.Scene(1)], Derived());

        Assert.AreNotEqual(ExportedPdf.ContentStreams(first)[0], ExportedPdf.ContentStreams(second)[0], "The two scenes must differ for this test to mean anything.");
        (string? firstDocument, string? firstInstance) = Identifiers(first);
        (string? secondDocument, string? secondInstance) = Identifiers(second);
        Assert.AreNotEqual(firstDocument, secondDocument);
        Assert.AreNotEqual(firstInstance, secondInstance);
    }
}

/// <summary>An export extension that calls a delegate and adds nothing.</summary>
internal sealed class CallbackExtension(Action<PdfExtensionContext> callback) : IPdfExportExtension
{
    public int Calls { get; private set; }

    public void OnFinishDocument(PdfExtensionContext context)
    {
        Calls++;
        callback(context);
    }
}
