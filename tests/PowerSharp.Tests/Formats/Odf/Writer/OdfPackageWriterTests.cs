// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>
/// Tests of <see cref="OdfPackageWriter"/> and <see cref="OdfPackageNames"/> (T23.16.01, FR-ODP-010, FR-ODP-011, FR-ODP-012, FR-ODP-370, FR-ODP-394):
/// the order and the storage of the entries, the manifest the writer produces, the names of the resources, the namespaces and versions of the parts
/// and byte-identical repeated saves. The archive is inspected byte by byte (local and central headers are parsed here, not by the writer's own
/// reader) and read back through <see cref="OdfPackage"/>; the expected names, media types, versions, digests and bytes are literals or computed with
/// the framework.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-010")]
public sealed class OdfPackageWriterTests
{
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string TextNs = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private const string DrawNs = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";
    private const string PresentationTemplate = "application/vnd.oasis.opendocument.presentation-template";

    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
    private static readonly string[] s_readOrder = ["styles.xml", "content.xml", "meta.xml", "settings.xml"];
    private static readonly string[] s_manifestOrder = ["content.xml", "styles.xml", "meta.xml", "settings.xml", "Object 2/", "Pictures/a.png", "Pictures/z.png"];
    private static readonly byte[] s_jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9];

    private sealed class Run : IDisposable
    {
        public Run(ResourceLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Blobs = new BlobStore();
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public BlobStore Blobs { get; }

        public IBlobSource Blob(byte[] content)
        {
            return Blobs.Get(Blobs.Add(content));
        }

        public OdfPackageWriter Writer(OdfVersion version = OdfVersion.Odf13, bool template = false)
        {
            var writer = new OdfPackageWriter(version, template, Scope);
            SetCore(writer);
            return writer;
        }

        public void Dispose()
        {
            Blobs.Dispose();
            Scope.Dispose();
        }
    }

    private sealed record CentralEntry(string Name, ushort Flags, ushort Method, ushort Time, ushort Date, uint LocalOffset);

    // A stream that cannot seek, to prove that the archive is written forward only.
    private sealed class ForwardOnlyStream(Stream inner) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
            inner.Flush();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count);
        }
    }

    private static void SetCore(OdfPackageWriter writer)
    {
        writer.SetPart(OdfRootKind.Content, static xml =>
        {
            xml.WriteStartElement("office", "body", OfficeNs);
            xml.WriteStartElement("office", "presentation", OfficeNs);
            xml.WriteStartElement("draw", "page", DrawNs);
            xml.WriteAttributeString("draw", "name", DrawNs, "page1");
            xml.WriteStartElement("text", "p", TextNs);
            xml.WriteString("Hello");
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();
        });
        writer.SetPart(OdfRootKind.Styles, static xml =>
        {
            xml.WriteStartElement("office", "styles", OfficeNs);
            xml.WriteEndElement();
        });
        writer.SetPart(OdfRootKind.Meta, static xml =>
        {
            xml.WriteStartElement("office", "meta", OfficeNs);
            xml.WriteEndElement();
        });
        writer.SetPart(OdfRootKind.Settings, static xml =>
        {
            xml.WriteStartElement("office", "settings", OfficeNs);
            xml.WriteEndElement();
        });
    }

    private static byte[] Save(OdfPackageWriter writer)
    {
        using var output = new MemoryStream();
        writer.Write(output);
        return output.ToArray();
    }

    private static List<CentralEntry> Central(byte[] zip)
    {
        int end = zip.AsSpan().LastIndexOf(new byte[] { 0x50, 0x4B, 0x05, 0x06 });
        int count = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(end + 10));
        int position = (int)BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(end + 16));
        var entries = new List<CentralEntry>();
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> header = zip.AsSpan(position);
            Assert.AreEqual(0x02014B50u, BinaryPrimitives.ReadUInt32LittleEndian(header), "central header signature");
            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
            int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(header[30..]);
            int commentLength = BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
            entries.Add(new CentralEntry(
                Encoding.UTF8.GetString(header.Slice(46, nameLength)),
                BinaryPrimitives.ReadUInt16LittleEndian(header[8..]),
                BinaryPrimitives.ReadUInt16LittleEndian(header[10..]),
                BinaryPrimitives.ReadUInt16LittleEndian(header[12..]),
                BinaryPrimitives.ReadUInt16LittleEndian(header[14..]),
                BinaryPrimitives.ReadUInt32LittleEndian(header[42..])));
            position += 46 + nameLength + extraLength + commentLength;
        }

        return entries;
    }

    private static string[] Names(byte[] zip)
    {
        return [.. Central(zip).Select(static e => e.Name)];
    }

    private static byte[] ReadEntry(byte[] zip, string name)
    {
        using var stream = new MemoryStream(zip, writable: false);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        using Stream entry = archive.GetEntry(name)!.Open();
        using var copy = new MemoryStream();
        entry.CopyTo(copy);
        return copy.ToArray();
    }

    private static string ReadText(byte[] zip, string name)
    {
        return Encoding.UTF8.GetString(ReadEntry(zip, name));
    }

    [TestMethod]
    [Requirement("FR-ODP-010")]
    public void Write_PutsMimetypeFirstThenManifestCorePartsAndResourcesSortedByPath()
    {
        using var run = new Run();
        OdfPackageWriter writer = run.Writer();

        // Added in a different order than they are written.
        writer.AddFile("Pictures/b.png", "image/png", run.Blob(s_png));
        writer.AddFile("Thumbnails/thumbnail.png", "image/png", run.Blob(s_png));
        writer.AddDirectory("Object 1/", "application/vnd.oasis.opendocument.chart");
        writer.AddFile("Object 1/content.xml", "text/xml", run.Blob("<a/>"u8.ToArray()));
        writer.AddFile("META-INF/documentsignatures.xml", "", run.Blob("<s/>"u8.ToArray()));
        writer.AddFile("Fonts/f.ttf", "font/ttf", run.Blob([0, 1, 0, 0, 7]));
        writer.AddFile("Pictures/a.jpg", "image/jpeg", run.Blob(s_jpeg));
        byte[] zip = Save(writer);

        string[] expected =
        [
            "mimetype",
            "META-INF/manifest.xml",
            "content.xml",
            "styles.xml",
            "meta.xml",
            "settings.xml",
            "Fonts/f.ttf",
            "META-INF/documentsignatures.xml",
            "Object 1/content.xml",
            "Pictures/a.jpg",
            "Pictures/b.png",
            "Thumbnails/thumbnail.png",
        ];
        CollectionAssert.AreEqual(expected, Names(zip));
    }

    [TestMethod]
    [Requirement("FR-ODP-010")]
    public void Write_StoresMimetypeFirstWithoutExtraFieldOrDescriptorAndWithTheMediaTypeOnly()
    {
        using var run = new Run();
        byte[] zip = Save(run.Writer());

        // Local header of the first entry at offset 0 (APPNOTE 4.3.7): signature, flags at 6, method at 8, sizes at 18 and 22, name and extra lengths at 26 and 28.
        Assert.AreEqual(0x04034B50u, BinaryPrimitives.ReadUInt32LittleEndian(zip));
        Assert.AreEqual(0, BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(6)), "no flags: no data descriptor, no UTF-8 name");
        Assert.AreEqual(0, BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(8)), "stored");
        Assert.AreEqual((uint)Presentation.Length, BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(18)));
        Assert.AreEqual((uint)Presentation.Length, BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(22)));
        Assert.AreEqual(8, BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(26)));
        Assert.AreEqual(0, BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(28)), "no extra field");
        Assert.AreEqual("mimetype", Encoding.ASCII.GetString(zip, 30, 8));
        Assert.AreEqual(Presentation, Encoding.ASCII.GetString(zip, 38, Presentation.Length), "the media type directly follows the name, without a line break");

        Assert.AreEqual(Presentation, ReadText(zip, "mimetype"));
    }

    [TestMethod]
    [Requirement("FR-ODP-024")]
    public void Write_ATemplateWritesTheTemplateMediaTypeToMimetypeAndTheManifestRoot()
    {
        using var run = new Run();
        byte[] zip = Save(run.Writer(template: true));

        Assert.AreEqual(PresentationTemplate, ReadText(zip, "mimetype"));
        StringAssert.Contains(
            ReadText(zip, "META-INF/manifest.xml"),
            "<manifest:file-entry manifest:full-path=\"/\" manifest:version=\"1.3\" manifest:media-type=\"" + PresentationTemplate + "\" />");

        using var source = new MemoryStream(zip, writable: false);
        using var package = OdfPackage.Open(source, run.Scope);
        Assert.AreEqual(DocumentFormat.Otp, package.Format);
    }

    [TestMethod]
    [Requirement("FR-ODP-010")]
    public void Write_TheArchiveIsReadBackAsAPackageWithoutAnyDiagnostic()
    {
        using var run = new Run();
        OdfPackageWriter writer = run.Writer();
        writer.AddFile("Pictures/a.png", "image/png", run.Blob(s_png));
        byte[] zip = Save(writer);

        using var source = new MemoryStream(zip, writable: false);
        using var package = OdfPackage.Open(source, run.Scope);
        OdfManifest manifest = package.GetManifest();

        Assert.AreEqual(DocumentFormat.Odp, package.Format);
        Assert.AreEqual(OdfMediaTypeSource.MimetypeEntry, package.MediaTypeSource);
        CollectionAssert.AreEqual(s_readOrder, package.CoreParts.Select(static p => p.Name).ToArray());
        Assert.IsFalse(manifest.IsReconstructed);
        Assert.AreEqual(0, manifest.AbsentPaths.Length);
        Assert.AreEqual(0, run.Sink.Diagnostics.Count, string.Join(",", run.Sink.Diagnostics.Select(static d => d.Code.Value)));
        Assert.IsFalse(manifest.Entries.Any(static e => e.IsInferred), "every file of the archive is listed");
    }

    [TestMethod]
    [Requirement("FR-ODP-011")]
    public void Write_ListsEveryFileAndSubdocumentDirectoryWithItsMediaTypeAndTheRootWithTheWrittenVersion()
    {
        using var run = new Run();
        OdfPackageWriter writer = run.Writer(OdfVersion.Odf14);
        writer.AddFile("Pictures/b.png", "image/png", run.Blob(s_png));
        writer.AddFile("Media/c.mp4", "video/mp4", run.Blob([1, 2, 3]));
        writer.AddDirectory("Object 1/", "application/vnd.oasis.opendocument.chart");
        writer.AddFile("Object 1/content.xml", "text/xml", run.Blob("<a/>"u8.ToArray()));
        writer.AddFile("ObjectReplacements/Object 1", "image/png", run.Blob(s_png));
        writer.AddFile("Configurations2/x.bin", "", run.Blob([9]));
        writer.AddFile("META-INF/documentsignatures.xml", "", run.Blob("<s/>"u8.ToArray()));
        byte[] zip = Save(writer);

        // The manifest as written: literal text, with the quirks of the XML writer (CRLF after the declaration, a space before "/>").
        string expected = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n"
            + "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.4\">"
            + "<manifest:file-entry manifest:full-path=\"/\" manifest:version=\"1.4\" manifest:media-type=\"" + Presentation + "\" />"
            + "<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\" />"
            + "<manifest:file-entry manifest:full-path=\"styles.xml\" manifest:media-type=\"text/xml\" />"
            + "<manifest:file-entry manifest:full-path=\"meta.xml\" manifest:media-type=\"text/xml\" />"
            + "<manifest:file-entry manifest:full-path=\"settings.xml\" manifest:media-type=\"text/xml\" />"
            + "<manifest:file-entry manifest:full-path=\"Configurations2/x.bin\" manifest:media-type=\"\" />"
            + "<manifest:file-entry manifest:full-path=\"Media/c.mp4\" manifest:media-type=\"video/mp4\" />"
            + "<manifest:file-entry manifest:full-path=\"Object 1/\" manifest:version=\"1.4\" manifest:media-type=\"application/vnd.oasis.opendocument.chart\" />"
            + "<manifest:file-entry manifest:full-path=\"Object 1/content.xml\" manifest:media-type=\"text/xml\" />"
            + "<manifest:file-entry manifest:full-path=\"ObjectReplacements/Object 1\" manifest:media-type=\"image/png\" />"
            + "<manifest:file-entry manifest:full-path=\"Pictures/b.png\" manifest:media-type=\"image/png\" />"
            + "</manifest:manifest>";
        Assert.AreEqual(expected, ReadText(zip, "META-INF/manifest.xml"));

        // Read back by the manifest reader: every entry parsed, the subdocument recognized, the signature file (outside the manifest) not listed.
        using var source = new MemoryStream(zip, writable: false);
        using var package = OdfPackage.Open(source, run.Scope);
        OdfManifest manifest = package.GetManifest();
        Assert.AreEqual("1.4", manifest.Version);
        Assert.AreEqual("1.4", manifest.Root.Version);
        Assert.AreEqual(Presentation, manifest.Root.MediaType);
        Assert.AreEqual(1, manifest.Subdocuments.Length);
        Assert.AreEqual(OdfSubdocumentKind.Chart, manifest.Subdocuments[0].SubdocumentKind);
        Assert.IsFalse(manifest.TryGetEntry("META-INF/documentsignatures.xml", out _));
        Assert.IsFalse(manifest.TryGetEntry("mimetype", out _));
        Assert.IsFalse(manifest.TryGetEntry("META-INF/manifest.xml", out _));
    }

    [TestMethod]
    [Requirement("FR-ODP-011")]
    public void GetManifestEntries_ReturnsTheEntriesBelowTheRootInWriteOrder()
    {
        using var run = new Run();
        OdfPackageWriter writer = run.Writer();
        writer.AddFile("Pictures/z.png", "image/png", run.Blob(s_png));
        writer.AddDirectory("Object 2/", "application/vnd.oasis.opendocument.chart");
        writer.AddFile("Pictures/a.png", "image/png", run.Blob(s_png));

        string[] paths = [.. writer.GetManifestEntries().Select(static e => e.FullPath)];

        CollectionAssert.AreEqual(s_manifestOrder, paths);
    }

    [TestMethod]
    [Requirement("FR-ODP-011")]
    public void Write_AnEncryptedFileIsStoredAndTheManifestCarriesItsSizeAndEncryptionData()
    {
        using var run = new Run();
        byte[] ciphertext = [.. Enumerable.Range(0, 4096).Select(static i => (byte)(i % 7))];
        var data = new OdfEncryptionData(
            "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha256-1k",
            [1, 2, 3, 4],
            OdfEncryptionData.Aes256CbcName,
            [10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25],
            "http://www.w3.org/2000/09/xmldsig#sha256",
            32,
            "PBKDF2",
            32,
            100000,
            [200, 201, 202, 203],
            false);
        OdfPackageWriter writer = run.Writer();
        writer.AddFile("Pictures/secret.xml", "text/xml", run.Blob(ciphertext), data, size: 5000);
        byte[] zip = Save(writer);

        CentralEntry entry = Central(zip).Single(static e => e.Name == "Pictures/secret.xml");
        Assert.AreEqual(0, entry.Method, "ciphertext is not deflated again");
        CollectionAssert.AreEqual(ciphertext, ReadEntry(zip, "Pictures/secret.xml"));

        string manifest = ReadText(zip, "META-INF/manifest.xml");
        StringAssert.Contains(
            manifest,
            "<manifest:file-entry manifest:full-path=\"Pictures/secret.xml\" manifest:media-type=\"text/xml\" manifest:size=\"5000\">"
            + "<manifest:encryption-data manifest:checksum-type=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha256-1k\" manifest:checksum=\"AQIDBA==\">"
            + "<manifest:algorithm manifest:algorithm-name=\"http://www.w3.org/2001/04/xmlenc#aes256-cbc\" manifest:initialisation-vector=\"CgsMDQ4PEBESExQVFhcYGQ==\" />"
            + "<manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"32\" manifest:iteration-count=\"100000\" manifest:salt=\"yMnKyw==\" />"
            + "<manifest:start-key-generation manifest:start-key-generation-name=\"http://www.w3.org/2000/09/xmldsig#sha256\" manifest:key-size=\"32\" />"
            + "</manifest:encryption-data></manifest:file-entry>");

        // The reader recovers what the writer wrote.
        using var source = new MemoryStream(zip, writable: false);
        using var package = OdfPackage.Open(source, run.Scope);
        Assert.IsTrue(package.GetManifest().TryGetEntry("Pictures/secret.xml", out ManifestEntry? read));
        Assert.AreEqual(5000L, read.Size);
        Assert.IsNotNull(read.Encryption);
        CollectionAssert.AreEqual(new byte[] { 200, 201, 202, 203 }, read.Encryption.Salt.ToArray());
        Assert.AreEqual(100000, read.Encryption.IterationCount);
        Assert.IsTrue(package.GetManifest().IsEncrypted);
    }

    [TestMethod]
    [Requirement("FR-ODP-011")]
    public void AddFile_AnEncryptedFileWithoutItsSizeIsRefused()
    {
        using var run = new Run();
        OdfPackageWriter writer = run.Writer();
        var data = new OdfEncryptionData(null, [], null, [], null, null, null, null, null, [], false);

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => writer.AddFile("Pictures/a.bin", "", run.Blob([1]), data));

        Assert.AreEqual("size", exception.ParamName);
    }

    [TestMethod]
    [Requirement("FR-ODP-010")]
    public void Write_StoresAlreadyCompressedMediaAndDeflatesTextAndUnknownContent()
    {
        using var run = new Run();
        OdfPackageWriter writer = run.Writer();
        byte[] text = [.. Enumerable.Repeat((byte)'a', 4000)];
        writer.AddFile("Pictures/a.png", "image/png", run.Blob([.. s_png, .. text]));
        writer.AddFile("Pictures/b.svg", "image/svg+xml", run.Blob(text));
        writer.AddFile("Basic/script.xml", "text/xml", run.Blob(text));
        byte[] zip = Save(writer);

        var entries = Central(zip).ToDictionary(static e => e.Name);
        Assert.AreEqual(0, entries["Pictures/a.png"].Method, "a PNG is stored");
        Assert.AreEqual(8, entries["Pictures/b.svg"].Method, "SVG is deflated");
        Assert.AreEqual(8, entries["Basic/script.xml"].Method);
        Assert.AreEqual(8, entries["content.xml"].Method);
        Assert.AreEqual(8, entries["META-INF/manifest.xml"].Method);
        CollectionAssert.AreEqual(text, ReadEntry(zip, "Basic/script.xml"));
    }

    [TestMethod]
    [Requirement("FR-ODP-394")]
    public void Write_RepeatedSavesAreByteIdenticalWhateverTheOrderOfTheCalls()
    {
        // One operation per save, as in a real save; the same content added in a different order.
        static byte[] First()
        {
            using var run = new Run();
            OdfPackageWriter writer = run.Writer();
            writer.AddFile("Pictures/a.png", "image/png", run.Blob(s_png));
            writer.AddDirectory("Object 1/", "application/vnd.oasis.opendocument.chart");
            writer.AddFile("Object 1/content.xml", "text/xml", run.Blob("<a/>"u8.ToArray()));
            writer.AddFile("Media/x.mp4", "video/mp4", run.Blob([4, 5, 6]));
            return Save(writer);
        }

        static byte[] Second()
        {
            using var run = new Run();
            OdfPackageWriter writer = run.Writer();
            writer.AddFile("Media/x.mp4", "video/mp4", run.Blob([4, 5, 6]));
            writer.AddFile("Object 1/content.xml", "text/xml", run.Blob("<a/>"u8.ToArray()));
            writer.AddDirectory("Object 1/", "application/vnd.oasis.opendocument.chart");
            writer.AddFile("Pictures/a.png", "image/png", run.Blob(s_png));
            return Save(writer);
        }

        byte[] one = First();
        CollectionAssert.AreEqual(one, First());
        CollectionAssert.AreEqual(one, Second());
    }

    [TestMethod]
    [Requirement("FR-ODP-394")]
    public void Write_UsesTheFixedZipTimestampOfTheDeterministicRules()
    {
        using var run = new Run();
        byte[] zip = Save(run.Writer());

        foreach (CentralEntry entry in Central(zip))
        {
            Assert.AreEqual(0x0000, entry.Time, entry.Name);
            Assert.AreEqual(0x0021, entry.Date, entry.Name + " is dated 1980-01-01");
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-394")]
    public void Write_IsCultureInvariant()
    {
        using var first = new Run();
        byte[] invariant = Save(first.Writer());

        // The invariant culture with the number and date conventions changed, since the test host may run without ICU.
        var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        odd.NumberFormat.NegativeSign = "~";
        odd.NumberFormat.NumberDecimalSeparator = ",";
        odd.NumberFormat.NumberGroupSeparator = "'";
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = odd;
            using var second = new Run();
            CollectionAssert.AreEqual(invariant, Save(second.Writer()));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-010")]
    public void Write_NeedsNoSeekableOutput()
    {
        using var first = new Run();
        using var inner = new MemoryStream();
        first.Writer().Write(new ForwardOnlyStream(inner));

        using var second = new Run();
        CollectionAssert.AreEqual(Save(second.Writer()), inner.ToArray());
    }

    [TestMethod]
    [Requirement("FR-ODP-370")]
    [DataRow(OdfVersion.Odf12, "1.2")]
    [DataRow(OdfVersion.Odf13, "1.3")]
    [DataRow(OdfVersion.Odf14, "1.4")]
    public void Write_EveryCorePartAndTheManifestCarryTheTargetVersion(OdfVersion version, string text)
    {
        using var run = new Run();
        byte[] zip = Save(run.Writer(version));

        foreach ((string name, string root) in new[] { ("content.xml", "document-content"), ("styles.xml", "document-styles"), ("meta.xml", "document-meta"), ("settings.xml", "document-settings") })
        {
            using var reader = XmlReader.Create(new MemoryStream(ReadEntry(zip, name)), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            Assert.AreEqual(XmlNodeType.Element, reader.MoveToContent(), name);
            Assert.AreEqual(root, reader.LocalName, name);
            Assert.AreEqual(OfficeNs, reader.NamespaceURI, name);
            Assert.AreEqual(text, reader.GetAttribute("version", OfficeNs), name + " office:version");
        }

        string manifest = ReadText(zip, "META-INF/manifest.xml");
        StringAssert.Contains(manifest, "manifest:version=\"" + text + "\">");
        StringAssert.Contains(manifest, "manifest:full-path=\"/\" manifest:version=\"" + text + "\"");
    }

    [TestMethod]
    [Requirement("FR-ODP-370")]
    public void Write_AFreshWriterWithOnlyOfficeContentDeclaresOnlyTheOfficeNamespace()
    {
        using var run = new Run();
        byte[] zip = Save(run.Writer());

        string styles = ReadText(zip, "styles.xml");
        Assert.AreEqual(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<office:document-styles xmlns:office=\"" + OfficeNs + "\" office:version=\"1.3\"><office:styles /></office:document-styles>",
            styles);
    }

    [TestMethod]
    [Requirement("FR-ODP-370")]
    public void Write_ContentDeclaresTheUsedNamespacesInTheFixedOrderOfTheTableAndNothingElse()
    {
        using var run = new Run();
        byte[] zip = Save(run.Writer());

        // text comes before draw in the table although the page is the first element that uses draw; style, fo, svg and the rest are not declared.
        string content = ReadText(zip, "content.xml");
        Assert.AreEqual(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n"
            + "<office:document-content xmlns:office=\"" + OfficeNs + "\" xmlns:text=\"" + TextNs + "\" xmlns:draw=\"" + DrawNs + "\" office:version=\"1.3\">"
            + "<office:body><office:presentation><draw:page draw:name=\"page1\"><text:p>Hello</text:p></draw:page></office:presentation></office:body>"
            + "</office:document-content>",
            content);
    }

    [TestMethod]
    [Requirement("FR-ODP-370")]
    public void Write_ANamespaceUsedOnlyByAnAttributeIsDeclaredAtTheRootAndAForeignOneStaysWhereItWasDeclared()
    {
        using var run = new Run();
        OdfPackageWriter writer = run.Writer();
        writer.SetPart(OdfRootKind.Content, static xml =>
        {
            xml.WriteStartElement("office", "body", OfficeNs);
            xml.WriteStartElement("draw", "frame", DrawNs);
            xml.WriteAttributeString("fo", "margin", "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0", "0cm");
            xml.WriteStartElement("ext", "note", "urn:example:foreign");
            xml.WriteString("x");
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();
        });
        byte[] zip = Save(writer);

        Assert.AreEqual(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n"
            + "<office:document-content xmlns:office=\"" + OfficeNs + "\" xmlns:draw=\"" + DrawNs + "\" xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" office:version=\"1.3\">"
            + "<office:body><draw:frame fo:margin=\"0cm\"><ext:note xmlns:ext=\"urn:example:foreign\">x</ext:note></draw:frame></office:body>"
            + "</office:document-content>",
            ReadText(zip, "content.xml"));
    }

    [TestMethod]
    [Requirement("FR-ODP-370")]
    public void Write_AlsoDeclareAddsANamespaceThatNoNameUses()
    {
        using var run = new Run();
        OdfPackageWriter writer = run.Writer();
        writer.SetPart(
            OdfRootKind.Content,
            static xml =>
            {
                xml.WriteStartElement("office", "body", OfficeNs);
                xml.WriteEndElement();
            },
            [OdfNamespace.OpenFormula, OdfNamespace.Xml, OdfNamespace.Unknown]);
        byte[] zip = Save(writer);

        StringAssert.Contains(ReadText(zip, "content.xml"), "<office:document-content xmlns:office=\"" + OfficeNs + "\" xmlns:of=\"urn:oasis:names:tc:opendocument:xmlns:of:1.2\" office:version=\"1.3\">");
    }

    [TestMethod]
    [Requirement("FR-ODP-370")]
    public void Write_TextWithMarkupCharactersSurvivesTheTrip()
    {
        using var run = new Run();
        OdfPackageWriter writer = run.Writer();
        const string Tricky = "a & b < c > d \"q\" 'a' \u00e9\u4e2d\U0001F600 \r\n\t end";
        writer.SetPart(OdfRootKind.Content, static xml =>
        {
            xml.WriteStartElement("office", "body", OfficeNs);
            xml.WriteStartElement("text", "p", TextNs);
            xml.WriteAttributeString("text", "style-name", TextNs, Tricky);
            xml.WriteString(Tricky);
            xml.WriteEndElement();
            xml.WriteEndElement();
        });
        byte[] zip = Save(writer);

        using var reader = XmlReader.Create(new MemoryStream(ReadEntry(zip, "content.xml")), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        Assert.IsTrue(reader.ReadToDescendant("p", TextNs));
        Assert.AreEqual(Tricky, reader.GetAttribute("style-name", TextNs));
        Assert.AreEqual(Tricky, reader.ReadElementContentAsString());
    }

    [TestMethod]
    [Requirement("FR-ODP-370")]
    public void Write_APartLargerThanMaxXmlPartBytesFailsWithPS0511()
    {
        using var run = new Run(ResourceLimits.Server with { MaxXmlPartBytes = 2000 });
        OdfPackageWriter writer = run.Writer();
        writer.SetPart(OdfRootKind.Content, static xml =>
        {
            xml.WriteStartElement("office", "body", OfficeNs);
            xml.WriteString(new string('x', 5000));
            xml.WriteEndElement();
        });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Save(writer));

        Assert.AreEqual(LimitIds.MaxXmlPartBytes, exception.LimitId);
        Assert.AreEqual("content.xml", exception.Location?.PartName);
        Assert.AreEqual("PS0511", exception.Code.Value);
    }

    [TestMethod]
    [Requirement("FR-ODP-010")]
    public void Write_WithoutAllFourCorePartsFailsAndWritesNothing()
    {
        using var run = new Run();
        var writer = new OdfPackageWriter(OdfVersion.Odf13, template: false, run.Scope);
        writer.SetPart(OdfRootKind.Content, static xml => xml.WriteStartElement("office", "body", OfficeNs));
        using var output = new MemoryStream();

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => writer.Write(output));

        StringAssert.Contains(exception.Message, "styles.xml");
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-010")]
    [DataRow("/Pictures/a.png")]
    [DataRow("Pictures\\a.png")]
    [DataRow("Pictures//a.png")]
    [DataRow("Pictures/../a.png")]
    [DataRow("./a.png")]
    [DataRow("Pictures/")]
    [DataRow("")]
    [DataRow("Pictures/a\u0001.png")]
    public void AddFile_RefusesAPathThatIsNotARelativeFilePath(string path)
    {
        using var run = new Run();
        OdfPackageWriter writer = run.Writer();

        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.AddFile(path, "image/png", run.Blob(s_png)));
    }

    [TestMethod]
    [Requirement("FR-ODP-010")]
    [DataRow("Object 1")]
    [DataRow("/")]
    [DataRow("Object 1//")]
    [DataRow("")]
    public void AddDirectory_RefusesAPathThatIsNotARelativeDirectoryPath(string path)
    {
        using var run = new Run();
        OdfPackageWriter writer = run.Writer();

        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.AddDirectory(path, "application/vnd.oasis.opendocument.chart"));
    }

    [TestMethod]
    [Requirement("FR-ODP-010")]
    [DataRow("mimetype")]
    [DataRow("META-INF/manifest.xml")]
    [DataRow("content.xml")]
    [DataRow("styles.xml")]
    [DataRow("meta.xml")]
    [DataRow("settings.xml")]
    [DataRow("CONTENT.XML")]
    public void AddFile_RefusesTheReservedNames(string path)
    {
        using var run = new Run();
        OdfPackageWriter writer = run.Writer();

        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.AddFile(path, "text/xml", run.Blob([1])));
    }

    [TestMethod]
    [Requirement("FR-ODP-010")]
    public void AddFile_RefusesAPathThatRepeatsOneEvenInAnotherCase()
    {
        using var run = new Run();
        OdfPackageWriter writer = run.Writer();
        writer.AddFile("Pictures/a.png", "image/png", run.Blob(s_png));

        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.AddFile("Pictures/a.png", "image/png", run.Blob(s_png)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.AddFile("Pictures/A.png", "image/png", run.Blob(s_png)));
        writer.AddDirectory("Object 1/", "application/vnd.oasis.opendocument.chart");
        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.AddDirectory("Object 1/", ""));
    }

    [TestMethod]
    [Requirement("FR-ODP-010")]
    public void Constructor_RefusesAnUndefinedVersionAndNullArguments()
    {
        using var run = new Run();

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new OdfPackageWriter((OdfVersion)7, template: false, run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new OdfPackageWriter(OdfVersion.Odf13, template: false, null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new OdfPackageWriter(OdfVersion.Odf13, template: false, run.Scope, ZipWriteOptions.Default with { CompressionLevel = 12 }));
    }

    [TestMethod]
    [Requirement("FR-ODP-012")]
    public void PicturePath_IsTheFirst16HexDigitsOfTheSha256AndTheExtensionOfTheContent()
    {
        byte[] content = Encoding.ASCII.GetBytes("abc");
        var id = BlobId.Compute(content);

        // SHA-256("abc") = ba7816bf 8f01cfea 414140de 5dae2223 b00361a3 96177a9c b410ff61 f20015ad (FIPS 180-2 appendix B.1).
        Assert.AreEqual("ba7816bf8f01cfea", Convert.ToHexStringLower(SHA256.HashData(content))[..16]);
        Assert.AreEqual("Pictures/ba7816bf8f01cfea.png", OdfPackageNames.PicturePath(id, s_png));
        Assert.AreEqual("Pictures/ba7816bf8f01cfea.jpg", OdfPackageNames.PicturePath(id, s_jpeg));
        Assert.AreEqual("Pictures/ba7816bf8f01cfea.bin", OdfPackageNames.PicturePath(id, [1, 2, 3]));
        Assert.AreEqual("Pictures/ba7816bf8f01cfea414140de.png", OdfPackageNames.PicturePath(id, s_png, digits: 24));
        Assert.AreEqual("Fonts/ba7816bf8f01cfea.ttf", OdfPackageNames.FontPath(id, [0, 1, 0, 0]));
    }

    [TestMethod]
    [Requirement("FR-ODP-012")]
    public void MediaPathAndObjectNamesFollowTheNumberingOfTheDocument()
    {
        var id = BlobId.Compute("abc"u8);

        Assert.AreEqual("Media/ba7816bf8f01cfea.mp4", OdfPackageNames.MediaPath(id, "mp4"));
        Assert.AreEqual("Object 1/", OdfPackageNames.ObjectDirectory(1));
        Assert.AreEqual("Object 12/", OdfPackageNames.ObjectDirectory(12));
        Assert.AreEqual("ObjectReplacements/Object 3", OdfPackageNames.ObjectReplacementPath(3));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OdfPackageNames.ObjectDirectory(0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OdfPackageNames.ObjectReplacementPath(0));
        _ = Assert.ThrowsExactly<ArgumentException>(() => OdfPackageNames.MediaPath(id, "MP4"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => OdfPackageNames.MediaPath(id, ""));
        _ = Assert.ThrowsExactly<ArgumentException>(() => OdfPackageNames.MediaPath(id, "mp.4"));
    }

    [TestMethod]
    [Requirement("FR-ODP-012")]
    public void ANamedResourceIsWrittenAtItsPathAndReadBackByteForByte()
    {
        using var run = new Run();
        OdfPackageWriter writer = run.Writer();
        BlobId id = run.Blobs.Add(s_png);
        string path = OdfPackageNames.PicturePath(id, s_png);
        writer.AddFile(path, "image/png", run.Blobs.Get(id));
        byte[] zip = Save(writer);

        string expected = "Pictures/" + Convert.ToHexStringLower(SHA256.HashData(s_png))[..16] + ".png";
        Assert.AreEqual(expected, path);
        CollectionAssert.AreEqual(s_png, ReadEntry(zip, expected));
    }
}
