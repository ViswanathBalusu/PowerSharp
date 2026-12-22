// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Xml.Linq;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Metadata;

/// <summary>
/// Tests of the export extension hook (T27.14.05, FR-PDF-286): one call after the last page and before the metadata, additions limited to
/// associated files and XMP properties, <c>PS2726</c> for additions the profile forbids, and a content digest over the bytes written so far.
/// The expected digest is computed here from the bytes of the exported file.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ExtensionHookTests
{
    private const string ExampleNamespace = "https://example.test/ns/provenance/1.0/";
    private static readonly byte[] s_digestPlaceholder = new byte[32];

    private static PdfExtensionContext Context(PdfExtensionPolicy policy, DiagnosticsReporter? reporter = null)
    {
        return new PdfExtensionContext(policy, s_digestPlaceholder, reporter);
    }

    private static XmpMetadata Pdfa(int part, string? conformance, int revision = 0)
    {
        return new XmpMetadata { Identification = new XmpIdentification { PdfAPart = part, PdfAConformance = conformance, PdfARevision = revision } };
    }

    private static PdfExtensionPolicy PolicyOf(int part, string? conformance)
    {
        return PdfExtensionPolicy.For(Pdfa(part, conformance).Identification, xmpWritten: true);
    }

    // Calls -------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void Export_CallsTheExtensionOnceAfterTheLastPageAndBeforeTheMetadata()
    {
        int pagesAtCall = -1;
        long bytesAtCall = -1;
        PdfDocumentWriter? writer = null;
        CallbackExtension extension = new(_ =>
        {
            pagesAtCall = writer!.PageCount;
            bytesAtCall = writer.BytesWritten;
        });
        using MemoryStream output = new();
        writer = new PdfDocumentWriter(output, ExportedPdf.PlainClassic with { Xmp = new XmpMetadata(), Extension = extension });
        using (writer)
        {
            BackendRunner.Render(writer, DocumentInfo.Default, [MetadataFiles.Scene(), MetadataFiles.Scene(), MetadataFiles.Scene()]);
        }

        Assert.AreEqual(1, extension.Calls);
        Assert.AreEqual(3, pagesAtCall, "Every page is written before the hook runs.");
        byte[] file = output.ToArray();
        string text = ExportedPdf.Latin1(file);

        // The metadata stream starts after the bytes that were written when the hook ran.
        int metadata = text.IndexOf("/Type/Metadata", StringComparison.Ordinal);
        Assert.IsGreaterThan(bytesAtCall, metadata);
        Assert.IsLessThan(text.IndexOf("\n1 0 obj", StringComparison.Ordinal), metadata, "The catalog is written after the metadata.");
        Assert.IsFalse(text.AsSpan(0, (int)bytesAtCall).Contains("/Type/Metadata", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void Export_WithoutXmp_StillCallsTheExtensionOnce()
    {
        CallbackExtension extension = new(static _ => { });

        _ = ExportedPdf.Export([MetadataFiles.Scene()], ExportedPdf.PlainClassic with { Extension = extension });

        Assert.AreEqual(1, extension.Calls);
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void Export_WithAnExtensionThatAddsNothing_IsByteIdenticalToExportWithout()
    {
        DisplayList scene = MetadataFiles.Scene();
        PdfDocumentWriterSettings plain = ExportedPdf.Packed with { Xmp = new XmpMetadata(), Information = new PdfInformation { Title = "T" } };

        byte[] without = ExportedPdf.Export([scene], plain);
        byte[] with = ExportedPdf.Export([scene], plain with { Extension = new CallbackExtension(static _ => { }) });

        CollectionAssert.AreEqual(without, with);
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void Export_WhenTheExtensionThrows_PropagatesAndAbandonsTheDocument()
    {
        using MemoryStream output = new();
        using PdfDocumentWriter writer = new(output, ExportedPdf.PlainClassic with { Xmp = new XmpMetadata(), Extension = new CallbackExtension(static _ => throw new InvalidOperationException("boom")) });

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => BackendRunner.Render(writer, DocumentInfo.Default, [MetadataFiles.Scene()]));

        Assert.AreEqual("boom", exception.Message);
    }

    // Digest ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void ContentDigest_IsTheSha256OfTheBytesWrittenSoFar()
    {
        byte[]? seen = null;
        long bytesAtCall = -1;
        PdfDocumentWriter? writer = null;
        CallbackExtension extension = new(context =>
        {
            seen = context.ContentDigestSha256.ToArray();
            bytesAtCall = writer!.BytesWritten;
        });
        using MemoryStream output = new();
        writer = new PdfDocumentWriter(output, ExportedPdf.Packed with { Xmp = new XmpMetadata(), Extension = extension });
        using (writer)
        {
            BackendRunner.Render(writer, DocumentInfo.Default, [MetadataFiles.Scene(), MetadataFiles.Scene(1)]);
        }

        byte[] file = output.ToArray();

        Assert.IsNotNull(seen);
        Assert.HasCount(32, seen);
        Assert.IsGreaterThan(0, bytesAtCall);
        CollectionAssert.AreEqual(SHA256.HashData(file.AsSpan(0, (int)bytesAtCall)), seen);
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void ContentDigest_ChangesWithTheContentAndIsStableOnRepeat()
    {
        byte[] Digest(DisplayList scene)
        {
            byte[]? seen = null;
            _ = ExportedPdf.Export([scene], ExportedPdf.Packed with { Extension = new CallbackExtension(context => seen = context.ContentDigestSha256.ToArray()) });
            return seen!;
        }

        byte[] first = Digest(MetadataFiles.Scene(0));

        CollectionAssert.AreEqual(first, Digest(MetadataFiles.Scene(0)));
        CollectionAssert.AreNotEqual(first, Digest(MetadataFiles.Scene(1)));
    }

    // XMP properties ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void AddedXmpProperties_AreWrittenAfterTheFixedSchemasInOrder()
    {
        CallbackExtension extension = new(static context =>
        {
            context.AddXmpProperty(ExampleNamespace, "prov", "Signer", "Example Corp");
            context.AddXmpProperty(ExampleNamespace, "prov", "Hash", "ab12");
        });
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with
        {
            Xmp = new XmpMetadata { Identification = new XmpIdentification { PdfUaPart = 1 } },
            Extension = extension,
        };

        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], settings);

        XElement description = MetadataFiles.Description(file);
        XNamespace prov = ExampleNamespace;
        List<string> names = [.. description.Elements().Select(static e => e.Name.LocalName)];
        Assert.AreEqual("Example Corp", description.Element(prov + "Signer")?.Value);
        Assert.AreEqual("ab12", description.Element(prov + "Hash")?.Value);
        Assert.IsLessThan(names.IndexOf("Signer"), names.IndexOf("part"), "The properties follow the identification.");
        Assert.AreEqual(names.IndexOf("Signer") + 1, names.IndexOf("Hash"));
        Assert.IsNull(description.Element(MetadataFiles.PdfaExtension + "schemas"), "Outside PDF/A there is no extension schema container.");
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    [Requirement("FR-PDF-299")]
    [DataRow(1, "B")]
    [DataRow(2, "U")]
    [DataRow(3, "B")]
    public void AddedXmpProperties_UnderPdfA1To3_AreDeclaredInTheExtensionSchemaContainer(int part, string conformance)
    {
        CallbackExtension extension = new(static context =>
        {
            context.AddXmpProperty(ExampleNamespace, "prov", "Signer", "Example Corp");
            context.AddXmpProperty("https://example.test/ns/other/", "oth", "Flag", "yes");
        });
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with { Xmp = Pdfa(part, conformance), Extension = extension };

        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], settings);

        XElement description = MetadataFiles.Description(file);
        List<XElement> schemas = [.. description.Element(MetadataFiles.PdfaExtension + "schemas")!.Descendants(MetadataFiles.Rdf + "li").Where(static li => li.Element(MetadataFiles.PdfaSchema + "namespaceURI") is not null)];
        Assert.AreEqual(
            ExampleNamespace + "|https://example.test/ns/other/",
            string.Join("|", schemas.Select(static s => (string)s.Element(MetadataFiles.PdfaSchema + "namespaceURI")!.Attribute(MetadataFiles.Rdf + "resource")!)));
        XElement property = schemas[0].Descendants(MetadataFiles.Rdf + "li").Single(static li => li.Element(MetadataFiles.PdfaProperty + "name") is not null);
        Assert.AreEqual("Signer", property.Element(MetadataFiles.PdfaProperty + "name")!.Value);
        Assert.AreEqual("Text", property.Element(MetadataFiles.PdfaProperty + "valueType")!.Value);
        Assert.AreEqual("external", property.Element(MetadataFiles.PdfaProperty + "category")!.Value);
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void AddedXmpProperties_ComeAfterTheCustomPropertiesAndTheirDeclarations()
    {
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with
        {
            Xmp = Pdfa(2, "B"),
            CustomProperties = [PdfCustomProperty.FromText("Department", "Sales")],
            Extension = new CallbackExtension(static context => context.AddXmpProperty(ExampleNamespace, "prov", "Signer", "S")),
        };

        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], settings);

        XElement description = MetadataFiles.Description(file);
        List<string> names = [.. description.Elements().Select(static e => e.Name.LocalName)];
        Assert.IsLessThan(names.IndexOf("Signer"), names.IndexOf("Department"));
        string declared = string.Join("|", description.Descendants(MetadataFiles.PdfaSchema + "namespaceURI").Select(static e => (string)e.Attribute(MetadataFiles.Rdf + "resource")!));
        Assert.AreEqual("http://schemas.powersharp.dev/2026/pdf/custom-properties/|" + ExampleNamespace, declared);
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    [Requirement("FR-PDF-280")]
    public void AddedXmpProperty_WithAControlCharacter_IsCleanedAndReportedOnce()
    {
        CollectingDiagnosticsSink sink = new();
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with
        {
            Xmp = new XmpMetadata(),
            Diagnostics = new DiagnosticsReporter(sink),
            Extension = new CallbackExtension(static context => context.AddXmpProperty(ExampleNamespace, "prov", "Note", "a\u0002b")),
        };

        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], settings);

        Assert.AreEqual("ab", MetadataFiles.Description(file).Element(XNamespace.Get(ExampleNamespace) + "Note")?.Value);
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => string.Equals(d.Code.ToString(), "PS2725", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void AddXmpProperty_WithInvalidOrReservedNames_ThrowsArgumentException()
    {
        PdfExtensionContext context = Context(PdfExtensionPolicy.Unrestricted);

        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddXmpProperty(ExampleNamespace, "dc", "title", "v"), "A prefix of the fixed schemas.");
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddXmpProperty("http://purl.org/dc/elements/1.1/", "dcx", "title", "v"), "A namespace of the fixed schemas.");
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddXmpProperty("http://schemas.powersharp.dev/2026/pdf/custom-properties/", "cp", "n", "v"), "The custom-properties namespace.");
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddXmpProperty(ExampleNamespace, "powersharp", "n", "v"), "The custom-properties prefix.");
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddXmpProperty(ExampleNamespace, "a:b", "n", "v"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddXmpProperty(ExampleNamespace, "ok", "1n", "v"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddXmpProperty(string.Empty, "ok", "n", "v"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => context.AddXmpProperty(ExampleNamespace, "ok", "n", null!));
        Assert.IsEmpty(context.XmpProperties);
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void AddXmpProperty_RepeatedOrWithAPrefixOfAnotherNamespace_ThrowsArgumentException()
    {
        PdfExtensionContext context = Context(PdfExtensionPolicy.Unrestricted);
        context.AddXmpProperty(ExampleNamespace, "prov", "Signer", "a");

        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddXmpProperty(ExampleNamespace, "prov", "Signer", "b"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddXmpProperty("https://example.test/ns/other/", "prov", "Flag", "b"));
        context.AddXmpProperty(ExampleNamespace, "prov", "Other", "c");
        Assert.HasCount(2, context.XmpProperties);
    }

    // Associated files ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-286")]
    [DataRow(0, null)]
    [DataRow(3, "B")]
    [DataRow(3, "A")]
    [DataRow(4, "F")]
    public void AddAssociatedFile_WhereTheProfileAllowsIt_KeepsAPrivateCopy(int part, string? conformance)
    {
        byte[] data = [1, 2, 3];
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with
        {
            Xmp = part == 0 ? new XmpMetadata() : Pdfa(part, conformance, part == 4 ? 2020 : 0),
            Tagged = conformance == "A",
            Language = "en",
            Extension = new CallbackExtension(context =>
            {
                context.AddAssociatedFile("manifest.json", "application/json", data, PdfAfRelationship.Supplement, "The manifest");
                data[0] = 9;
            }),
        };
        using MemoryStream output = new();
        using PdfDocumentWriter writer = new(output, settings);
        BackendRunner.Render(writer, DocumentInfo.Default, [MetadataFiles.Scene()]);

        PdfAssociatedFileRequest file = writer.ExtensionAssociatedFiles.Single();

        Assert.AreEqual("manifest.json", file.FileName);
        Assert.AreEqual("application/json", file.MediaType);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, file.Data);
        Assert.AreEqual(PdfAfRelationship.Supplement, file.Relationship);
        Assert.AreEqual("The manifest", file.Description);
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void AddAssociatedFile_WithoutAnXmpPacket_IsAllowed()
    {
        PdfExtensionContext context = Context(PdfExtensionPolicy.For(null, xmpWritten: false));

        context.AddAssociatedFile("a.bin", "application/octet-stream", new byte[] { 1 }, PdfAfRelationship.Data);

        Assert.HasCount(1, context.AssociatedFiles);
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    [DataRow(1, "A", "PDF/A-1a")]
    [DataRow(1, "B", "PDF/A-1b")]
    [DataRow(2, "B", "PDF/A-2b")]
    [DataRow(2, "U", "PDF/A-2u")]
    [DataRow(4, null, "PDF/A-4")]
    [DataRow(4, "E", "PDF/A-4e")]
    public void AddAssociatedFile_WhereTheProfileForbidsIt_FailsWithPs2726(int part, string? conformance, string profile)
    {
        CollectingDiagnosticsSink sink = new();
        PdfExtensionContext context = Context(PolicyOf(part, conformance), new DiagnosticsReporter(sink));

        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(
            () => context.AddAssociatedFile("manifest.json", "application/json", new byte[] { 1 }, PdfAfRelationship.Supplement));

        Assert.AreEqual("PS2726", exception.Code.ToString());
        Assert.IsTrue(exception.Message.Contains(profile, StringComparison.Ordinal), exception.Message);
        Assert.IsTrue(exception.Message.Contains("manifest.json", StringComparison.Ordinal), exception.Message);
        Diagnostic reported = sink.Diagnostics.Single();
        Assert.AreEqual("PS2726", reported.Code.ToString());
        Assert.AreEqual(DiagnosticSeverity.Error, reported.Severity);
        Assert.IsEmpty(context.AssociatedFiles);
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void Export_WhenTheExtensionAddsAForbiddenFile_FailsWithPs2726()
    {
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with
        {
            Xmp = Pdfa(2, "B"),
            Extension = new CallbackExtension(static context => context.AddAssociatedFile("m.json", "application/json", default, PdfAfRelationship.Source)),
        };
        using MemoryStream output = new();
        using PdfDocumentWriter writer = new(output, settings);

        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => BackendRunner.Render(writer, DocumentInfo.Default, [MetadataFiles.Scene()]));

        Assert.AreEqual("PS2726", exception.Code.ToString());
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void AddXmpProperty_WhenTheExportWritesNoXmp_FailsWithPs2726()
    {
        CollectingDiagnosticsSink sink = new();
        PdfExtensionContext context = Context(PdfExtensionPolicy.For(null, xmpWritten: false), new DiagnosticsReporter(sink));

        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => context.AddXmpProperty(ExampleNamespace, "prov", "Signer", "v"));

        Assert.AreEqual("PS2726", exception.Code.ToString());
        Assert.AreEqual("PS2726", sink.Diagnostics.Single().Code.ToString());
        Assert.IsEmpty(context.XmpProperties);
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void AddAssociatedFile_WithInvalidArguments_ThrowsBeforeTheProfileIsAsked()
    {
        PdfExtensionContext context = Context(PdfExtensionPolicy.Unrestricted);
        byte[] data = [1];

        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddAssociatedFile(string.Empty, "text/plain", data, PdfAfRelationship.Data));
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddAssociatedFile("dir/a.txt", "text/plain", data, PdfAfRelationship.Data));
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddAssociatedFile("dir\\a.txt", "text/plain", data, PdfAfRelationship.Data));
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddAssociatedFile("a\nb.txt", "text/plain", data, PdfAfRelationship.Data));
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddAssociatedFile(new string('n', 256), "text/plain", data, PdfAfRelationship.Data));
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddAssociatedFile("a.txt", "text", data, PdfAfRelationship.Data));
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddAssociatedFile("a.txt", "text/", data, PdfAfRelationship.Data));
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddAssociatedFile("a.txt", "/plain", data, PdfAfRelationship.Data));
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddAssociatedFile("a.txt", "text/plain/x", data, PdfAfRelationship.Data));
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddAssociatedFile("a.txt", "text/pl ain", data, PdfAfRelationship.Data));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.AddAssociatedFile("a.txt", "text/plain", data, (PdfAfRelationship)99));
        Assert.IsEmpty(context.AssociatedFiles);
        context.AddAssociatedFile("a.txt", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", data, PdfAfRelationship.Alternative);
        context.AddAssociatedFile("b.txt", "image/svg+xml", default, PdfAfRelationship.Unspecified);
        Assert.HasCount(2, context.AssociatedFiles);
    }

    // Context life ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void Context_AfterTheHookReturned_RefusesAdditions()
    {
        PdfExtensionContext? kept = null;
        _ = ExportedPdf.Export([MetadataFiles.Scene()], ExportedPdf.PlainClassic with { Xmp = new XmpMetadata(), Extension = new CallbackExtension(context => kept = context) });

        Assert.IsNotNull(kept);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => kept.AddXmpProperty(ExampleNamespace, "prov", "Signer", "v"));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => kept.AddAssociatedFile("a.txt", "text/plain", default, PdfAfRelationship.Data));
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void Policy_IsDerivedFromTheIdentification()
    {
        Assert.IsTrue(PolicyOf(0, null).AllowAssociatedFiles);
        Assert.IsTrue(PolicyOf(3, "A").AllowAssociatedFiles);
        Assert.IsTrue(PolicyOf(4, "F").AllowAssociatedFiles);
        Assert.IsFalse(PolicyOf(1, "B").AllowAssociatedFiles);
        Assert.IsFalse(PolicyOf(2, "B").AllowAssociatedFiles);
        Assert.IsFalse(PolicyOf(4, null).AllowAssociatedFiles);
        Assert.IsFalse(PolicyOf(4, "E").AllowAssociatedFiles);
        Assert.IsTrue(PdfExtensionPolicy.For(null, xmpWritten: true).AllowXmpProperties);
        Assert.IsFalse(PdfExtensionPolicy.For(null, xmpWritten: false).AllowXmpProperties);
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void PublicSurface_OffersNothingBeyondFilesPropertiesAndTheDigest()
    {
        string methods = string.Join("|", typeof(PdfExtensionContext).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly)
            .Select(static m => m.Name).Order(StringComparer.Ordinal));

        Assert.AreEqual("AddAssociatedFile|AddXmpProperty|get_ContentDigestSha256", methods);
        Assert.IsEmpty(typeof(PdfExtensionContext).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).Where(static p => p.Name != "ContentDigestSha256").ToArray());
    }
}
