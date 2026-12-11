// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>
/// Tests of <see cref="OdfResourceRegistry"/> (T23.01.03, FR-ODP-006, FR-ODP-008, FR-ODP-009): the pictures, media, fonts and objects of a package are
/// registered by path without a single payload byte being read (the blob counters and a counting source stream prove it), their ids are made on request
/// as package ranges or copies, the thumbnail is found, and RDF, <c>Configurations2/</c>, Basic, scripts, signatures and unknown files are kept with their
/// manifest entries. Archives are built byte by byte with <see cref="ZipBuilder"/>; expected ids are SHA-256 digests computed with the framework, and the
/// kinds, paths and media types are literals.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-006")]
public sealed class OdfResourceRegistryTests
{
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";
    private const string ManifestNs = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";

    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
    private static readonly byte[] s_jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9];
    private static readonly byte[] s_video = Enumerable.Range(0, 5000).Select(static i => (byte)(i % 251)).ToArray();

    /// <summary>A read-only stream over bytes that counts what it hands out.</summary>
    private sealed class CountingStream(byte[] data) : MemoryStream(data, writable: false)
    {
        public long BytesRead { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = base.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = base.Read(buffer);
            BytesRead += read;
            return read;
        }
    }

    private sealed class Run : IDisposable
    {
        public Run(byte[] archive, bool withSource = true, BlobStoreOptions? storage = null)
        {
            Archive = new CountingStream(archive);
            Blobs = new BlobStore(storage);
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Package = OdfPackage.Open(Archive, Scope);
            Package.GetManifest();
            Source = withSource ? PackageSource.Open(new MemoryStream(archive, writable: false), SourceAccess.KeepOpen, Blobs) : null;
        }

        public CountingStream Archive { get; }

        public BlobStore Blobs { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OdfPackage Package { get; }

        public PackageSource? Source { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public OdfResourceRegistry Create()
        {
            return OdfResourceRegistry.Create(Package, Blobs, Source);
        }

        public void Dispose()
        {
            Source?.Dispose();
            Package.Dispose();
            Scope.Dispose();
            Blobs.Dispose();
            Archive.Dispose();
        }
    }

    private static byte[] Utf8(string text)
    {
        return Encoding.UTF8.GetBytes(text);
    }

    private static string Sha256(byte[] data)
    {
        return Convert.ToHexStringLower(SHA256.HashData(data));
    }

    private static string Entry(string path, string mediaType)
    {
        return " <manifest:file-entry manifest:full-path=\"" + path + "\" manifest:media-type=\"" + mediaType + "\"/>\n";
    }

    private static string BuildManifest(string entries)
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<manifest:manifest xmlns:manifest=\"" + ManifestNs + "\" manifest:version=\"1.3\">\n"
            + Entry("/", Presentation).Replace("manifest:media-type", "manifest:version=\"1.3\" manifest:media-type", StringComparison.Ordinal)
            + Entry("content.xml", "text/xml")
            + Entry("styles.xml", "text/xml")
            + entries
            + "</manifest:manifest>";
    }

    private static string Document(string root)
    {
        return "<office:" + root + " xmlns:office=\"" + OfficeNs + "\" office:version=\"1.3\"/>";
    }

    private static ZipEntrySpec Deflated(string name, byte[] data)
    {
        return new ZipEntrySpec(name, data) { Method = ZipEntrySpec.MethodDeflate };
    }

    // A package as LibreOffice writes it: the stored mimetype first, the manifest, the core parts, then the files that the test gives.
    private static byte[] Package(string manifestEntries, params ZipEntrySpec[] files)
    {
        var builder = new ZipBuilder();
        builder.Add("mimetype", Utf8(Presentation));
        builder.Add("META-INF/manifest.xml", Utf8(BuildManifest(manifestEntries)));
        builder.Add("content.xml", Utf8(Document("document-content")));
        builder.Add("styles.xml", Utf8(Document("document-styles")));
        foreach (ZipEntrySpec file in files)
        {
            builder.Add(file);
        }

        return builder.Build();
    }

    private static ZipEntrySpec File(string name, byte[] data)
    {
        return new ZipEntrySpec(name, data);
    }

    private static string Paths(IEnumerable<OdfResource> resources)
    {
        return string.Join("|", resources.Select(static r => r.Path));
    }

    private static string Kinds(IEnumerable<OdfResource> resources)
    {
        return string.Join("|", resources.Select(static r => r.Kind.ToString()));
    }

    // ------------------------------------------------------------------ registration reads nothing

    [TestMethod]
    [Requirement("FR-ODP-006")]
    public void Create_RegistersResourcesByKindInArchiveOrder_WithoutReadingAnyPayload()
    {
        byte[] archive = Package(
            Entry("Pictures/a.png", "image/png") + Entry("Pictures/b.jpg", "image/jpeg") + Entry("Media/clip.mp4", "video/mp4")
            + Entry("Fonts/f.ttf", "font/ttf") + Entry("Object 1", "application/vnd.sun.star.oleobject")
            + Entry("ObjectReplacements/Object 1", "image/png"),
            File("Pictures/a.png", s_png),
            Deflated("Pictures/b.jpg", s_jpeg),
            File("Media/clip.mp4", s_video),
            File("Fonts/f.ttf", [0, 1, 0, 0, 5, 5]),
            File("Object 1", [0xD0, 0xCF, 0x11, 0xE0]),
            File("ObjectReplacements/Object 1", s_png));
        using var run = new Run(archive);
        long afterOpen = run.Archive.BytesRead;

        OdfResourceRegistry registry = run.Create();

        Assert.AreEqual(afterOpen, run.Archive.BytesRead, "Registering must not read from the archive.");
        Assert.AreEqual(0L, run.Blobs.Metrics.TotalBytesRead);
        Assert.AreEqual(0, run.Blobs.Count);
        Assert.AreEqual("Pictures/a.png|Pictures/b.jpg|Media/clip.mp4|Fonts/f.ttf|Object 1|ObjectReplacements/Object 1", Paths(registry.Resources));
        Assert.AreEqual("Picture|Picture|Media|Font|EmbeddedObject|ObjectReplacement", Kinds(registry.Resources));
        Assert.AreEqual((long)s_png.Length, registry.Resources[0].Length);
        Assert.AreEqual((long)s_jpeg.Length, registry.Resources[1].Length);
        Assert.AreEqual("image/png", registry.Resources[0].MediaType);
        Assert.AreEqual("video/mp4", registry.Resources[2].MediaType);
        Assert.IsTrue(registry.Resources.All(static r => !r.IsResolved && !r.IsPreserved && !r.IsEncrypted));
        Assert.IsEmpty(registry.PreservedFiles);
        Assert.IsEmpty(registry.PreservedDirectories);
        Assert.IsNull(registry.Thumbnail);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    [Requirement("FR-ODP-006")]
    public void Create_LeavesOutCorePartsManifestMimetypeAndSubdocumentContent()
    {
        string chart = "application/vnd.oasis.opendocument.chart";
        byte[] archive = Package(
            Entry("Object 2/", chart) + Entry("Object 2/content.xml", "text/xml") + Entry("Object 2/Pictures/x.png", "image/png") + Entry("Pictures/a.png", "image/png"),
            File("Object 2/content.xml", Utf8(Document("document-content"))),
            File("Object 2/Pictures/x.png", s_png),
            File("Pictures/a.png", s_png));
        using var run = new Run(archive);

        OdfResourceRegistry registry = run.Create();

        Assert.AreEqual("Pictures/a.png", Paths(registry.Resources));
        Assert.IsEmpty(registry.PreservedDirectories, "A subdocument directory is read on demand, not preserved.");
    }

    [TestMethod]
    [Requirement("FR-ODP-006")]
    public void Create_ListedSubdocumentWithEmptyMediaType_KeepsItsFilesAsPreservedUnknownFiles()
    {
        // The manifest gives the directory no OpenDocument type, so it is not a subdocument and nothing of it is read on demand: the files are kept.
        byte[] archive = Package(Entry("Extra/", string.Empty) + Entry("Extra/data.bin", "application/octet-stream"), File("Extra/data.bin", [1, 2, 3]));
        using var run = new Run(archive);

        OdfResourceRegistry registry = run.Create();

        Assert.AreEqual("Extra/data.bin", Paths(registry.PreservedFiles));
        Assert.AreEqual(OdfResourceKind.Other, registry.PreservedFiles[0].Kind);
        Assert.AreEqual("Extra/", string.Join("|", registry.PreservedDirectories.Select(static d => d.FullPath)));
    }

    // ------------------------------------------------------------------ preserved files

    [TestMethod]
    [Requirement("FR-ODP-009")]
    public void Create_PreservesConfigurationsBasicScriptsRdfSignaturesAndUnknownFilesWithTheirManifestEntries()
    {
        byte[] archive = Package(
            Entry("Configurations2/", "application/vnd.sun.xml.ui.configuration")
            + Entry("Configurations2/accelerator/", string.Empty)
            + Entry("Configurations2/accelerator/current.xml", "text/xml")
            + Entry("Basic/Standard/script-lc.xml", "text/xml")
            + Entry("Basic/Standard/", string.Empty)
            + Entry("Scripts/python/run.py", "application/x-python")
            + Entry("manifest.rdf", "application/rdf+xml")
            + Entry("Weird/unknown.dat", "application/x-weird")
            + Entry("Pictures/a.png", "image/png"),
            File("Configurations2/accelerator/current.xml", Utf8("<a/>")),
            File("Basic/Standard/script-lc.xml", Utf8("<b/>")),
            File("Scripts/python/run.py", Utf8("print(1)")),
            File("manifest.rdf", Utf8("<rdf/>")),
            File("Weird/unknown.dat", [7, 7]),
            File("Pictures/a.png", s_png),
            File("META-INF/documentsignatures.xml", Utf8("<sig/>")));
        using var run = new Run(archive);
        long afterOpen = run.Archive.BytesRead;

        OdfResourceRegistry registry = run.Create();

        Assert.AreEqual(afterOpen, run.Archive.BytesRead);
        Assert.AreEqual(
            "Configurations2/accelerator/current.xml|Basic/Standard/script-lc.xml|Scripts/python/run.py|manifest.rdf|Weird/unknown.dat|META-INF/documentsignatures.xml",
            Paths(registry.PreservedFiles));
        Assert.AreEqual("Configuration|Basic|Scripts|Rdf|Other|Signature", Kinds(registry.PreservedFiles));
        Assert.IsTrue(registry.PreservedFiles.All(static r => r.IsPreserved));

        // The manifest entries travel with the files; a file that the manifest does not list gets an inferred entry.
        Assert.AreEqual("text/xml", registry.PreservedFiles[0].Manifest.MediaType);
        Assert.IsFalse(registry.PreservedFiles[0].Manifest.IsInferred);
        Assert.AreEqual("application/rdf+xml", registry.PreservedFiles[3].Manifest.MediaType);
        Assert.AreEqual("application/x-weird", registry.PreservedFiles[4].Manifest.MediaType);
        Assert.IsTrue(registry.PreservedFiles[5].Manifest.IsInferred);
        Assert.AreEqual(string.Empty, registry.PreservedFiles[5].MediaType);

        // The directories of the manifest that belong to preserved areas, in manifest order; Pictures/ and the like are not among them.
        Assert.AreEqual(
            "Configurations2/|Configurations2/accelerator/|Basic/Standard/",
            string.Join("|", registry.PreservedDirectories.Select(static d => d.FullPath)));
        Assert.AreEqual("application/vnd.sun.xml.ui.configuration", registry.PreservedDirectories[0].MediaType);
        Assert.AreEqual(string.Empty, registry.PreservedDirectories[1].MediaType);
    }

    [TestMethod]
    [Requirement("FR-ODP-009")]
    public void PreservedFile_GetBlobId_StoresTheExactBytesOfTheFile()
    {
        byte[] config = Utf8("<config attr=\"1\"/>");
        byte[] archive = Package(Entry("Configurations2/accelerator/current.xml", "text/xml"), Deflated("Configurations2/accelerator/current.xml", config));
        using var run = new Run(archive);
        OdfResourceRegistry registry = run.Create();
        Assert.IsTrue(registry.TryGetResource("Configurations2/accelerator/current.xml", out OdfResource? file));

        BlobId id = registry.GetBlobId(file);

        Assert.AreEqual(Sha256(config), id.ToString());
        Assert.AreEqual(id, file.Id);
        Assert.IsTrue(file.IsResolved);
        using Stream stream = run.Blobs.Get(id).OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        CollectionAssert.AreEqual(config, copy.ToArray());
    }

    // ------------------------------------------------------------------ the thumbnail

    [TestMethod]
    [Requirement("FR-ODP-008")]
    public void Create_ThumbnailIsFoundAndHasAMediaTypeEvenWhenTheManifestLacksOne()
    {
        byte[] thumbnail = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 4, 4, 4];
        byte[] archive = Package(string.Empty, File("Thumbnails/thumbnail.png", thumbnail), File("Thumbnails/other.png", s_png));
        using var run = new Run(archive);

        OdfResourceRegistry registry = run.Create();

        Assert.IsNotNull(registry.Thumbnail);
        Assert.AreEqual("Thumbnails/thumbnail.png", registry.Thumbnail.Path);
        Assert.AreEqual(OdfResourceKind.Thumbnail, registry.Thumbnail.Kind);
        Assert.AreEqual("image/png", registry.Thumbnail.MediaType);
        Assert.IsFalse(registry.Thumbnail.IsPreserved, "The thumbnail maps to the model and is not preserved as a file.");
        Assert.AreEqual((long)thumbnail.Length, registry.Thumbnail.Length);
        // Another file in the folder is unknown content and is kept.
        Assert.AreEqual("Thumbnails/other.png", Paths(registry.PreservedFiles));
        Assert.AreEqual(Sha256(thumbnail), registry.GetBlobId(registry.Thumbnail).ToString());
    }

    // ------------------------------------------------------------------ ids on request

    [TestMethod]
    [Requirement("FR-ODP-006")]
    public void GetBlobId_StoredFile_BecomesARangeOfTheSourcePackageThatReadsOnDemand()
    {
        byte[] archive = Package(Entry("Media/clip.mp4", "video/mp4"), File("Media/clip.mp4", s_video));
        using var run = new Run(archive);
        OdfResourceRegistry registry = run.Create();
        OdfResource clip = registry.Resources.Single();

        BlobId id = registry.GetBlobId(clip);

        Assert.AreEqual(Sha256(s_video), id.ToString());
        Assert.IsTrue(run.Blobs.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.PackageRange, kind);
        Assert.AreEqual(0L, run.Blobs.Metrics.TotalBytesRead, "Registering the range after the id is known reads nothing from the store.");
        Assert.AreEqual(0L, run.Blobs.MemoryBytes);
        IBlobSource source = run.Blobs.Get(id);
        Assert.AreEqual((long)s_video.Length, source.Length);
        using (Stream stream = source.OpenRead())
        {
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            CollectionAssert.AreEqual(s_video, copy.ToArray());
        }

        Assert.AreEqual((long)s_video.Length, run.Blobs.Metrics.GetBytesRead(BlobBackingKind.PackageRange));
        Assert.AreEqual(id, registry.GetBlobId(clip), "A second request returns the same id.");
    }

    [TestMethod]
    [Requirement("FR-ODP-006")]
    public void GetBlobId_CompressedFile_IsCopiedIntoTheStoreWithTheHashOfItsDecompressedContent()
    {
        byte[] archive = Package(Entry("Pictures/b.jpg", "image/jpeg"), Deflated("Pictures/b.jpg", s_jpeg));
        using var run = new Run(archive);
        OdfResourceRegistry registry = run.Create();

        BlobId id = registry.GetBlobId(registry.Resources.Single());

        Assert.AreEqual(Sha256(s_jpeg), id.ToString());
        Assert.IsTrue(run.Blobs.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.Memory, kind);
        Assert.AreEqual((long)s_jpeg.Length, run.Blobs.MemoryBytes);
    }

    [TestMethod]
    [Requirement("FR-ODP-006")]
    public void GetBlobId_WithoutASource_CopiesAStoredFileIntoTheStore()
    {
        byte[] archive = Package(Entry("Pictures/a.png", "image/png"), File("Pictures/a.png", s_png));
        using var run = new Run(archive, withSource: false);
        OdfResourceRegistry registry = run.Create();

        BlobId id = registry.GetBlobId(registry.Resources.Single());

        Assert.AreEqual(Sha256(s_png), id.ToString());
        Assert.IsTrue(run.Blobs.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.Memory, kind);
    }

    [TestMethod]
    [Requirement("FR-ODP-006")]
    public void GetBlobId_FilesWithTheSameContent_ShareOneBlob()
    {
        byte[] archive = Package(
            Entry("Pictures/a.png", "image/png") + Entry("Pictures/copy.png", "image/png"),
            File("Pictures/a.png", s_png),
            Deflated("Pictures/copy.png", s_png));
        using var run = new Run(archive);
        OdfResourceRegistry registry = run.Create();

        BlobId first = registry.GetBlobId(registry.Resources[0]);
        BlobId second = registry.GetBlobId(registry.Resources[1]);

        Assert.AreEqual(first, second);
        Assert.AreEqual(1, run.Blobs.Count);
    }

    [TestMethod]
    [Requirement("FR-ODP-006")]
    public void GetBlobId_AnEmptyFile_HasTheDigestOfEmptyContent()
    {
        byte[] archive = Package(Entry("Pictures/empty.png", "image/png"), File("Pictures/empty.png", []));
        using var run = new Run(archive);
        OdfResourceRegistry registry = run.Create();

        BlobId id = registry.GetBlobId(registry.Resources.Single());

        Assert.AreEqual("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", id.ToString());
    }

    [TestMethod]
    [Requirement("FR-ODP-006")]
    public void GetBlobId_AFileWhoseCrcIsWrong_IsReportedByTheArchiveLayerAndStoredWithItsRealContent()
    {
        // The packaging layer reports a CRC-32 mismatch (PS0606) and goes on, as the verification mode of the operation says; the id is that of the bytes read.
        var damaged = new ZipEntrySpec("Pictures/a.png", s_png) { Crc32 = 0x12345678 };
        byte[] archive = Package(Entry("Pictures/a.png", "image/png"), damaged);
        using var run = new Run(archive);
        OdfResourceRegistry registry = run.Create();
        OdfResource picture = registry.Resources.Single();

        BlobId id = registry.GetBlobId(picture);

        Assert.AreEqual(Sha256(s_png), id.ToString());
        CollectionAssert.Contains(run.Codes, "PS0606");
    }
    [TestMethod]
    [Requirement("FR-ODP-006")]
    public void GetBlobId_AnEncryptedFile_IsRefusedUntilItIsDecrypted()
    {
        string encrypted = " <manifest:file-entry manifest:full-path=\"Pictures/a.png\" manifest:media-type=\"image/png\" manifest:size=\"20\">\n"
            + "  <manifest:encryption-data manifest:checksum-type=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha256-1k\" manifest:checksum=\"AQIDBA==\">\n"
            + "   <manifest:algorithm manifest:algorithm-name=\"http://www.w3.org/2001/04/xmlenc#aes256-cbc\" manifest:initialisation-vector=\"CgsMDQ4PEBESExQV\"/>\n"
            + "   <manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"32\" manifest:iteration-count=\"100000\" manifest:salt=\"AP+Afw==\"/>\n"
            + "  </manifest:encryption-data>\n"
            + " </manifest:file-entry>\n";
        byte[] archive = Package(encrypted, File("Pictures/a.png", [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20]));
        using var run = new Run(archive);
        OdfResourceRegistry registry = run.Create();
        OdfResource picture = registry.Resources.Single();

        Assert.IsTrue(picture.IsEncrypted);
        Assert.ThrowsExactly<InvalidOperationException>(() => registry.GetBlobId(picture));
        Assert.AreEqual(0, run.Blobs.Count);
    }

    [TestMethod]
    [Requirement("FR-ODP-006")]
    public void GetBlobId_AResourceOfAnotherRegistry_IsRefused()
    {
        byte[] archive = Package(Entry("Pictures/a.png", "image/png"), File("Pictures/a.png", s_png));
        using var run = new Run(archive);
        using var other = new Run(archive);
        OdfResource foreign = other.Create().Resources.Single();

        Assert.ThrowsExactly<ArgumentException>(() => run.Create().GetBlobId(foreign));
    }

    [TestMethod]
    [Requirement("FR-ODP-006")]
    public void TryGetResource_AcceptsTheDotSlashFormOfLinks()
    {
        byte[] archive = Package(Entry("Object 1", "application/vnd.sun.star.oleobject"), File("Object 1", [1, 2, 3]));
        using var run = new Run(archive);
        OdfResourceRegistry registry = run.Create();

        Assert.IsTrue(registry.TryGetResource("./Object 1", out OdfResource? linked));
        Assert.IsTrue(registry.TryGetResource("Object 1", out OdfResource? direct));
        Assert.AreSame(linked, direct);
        Assert.IsFalse(registry.TryGetResource("object 1", out _), "Names are case-sensitive.");
        Assert.IsFalse(registry.TryGetResource("Object 2", out _));
    }

    // ------------------------------------------------------------------ the rules of classification

    [TestMethod]
    [Requirement("FR-ODP-009")]
    [DataRow("Pictures/a.png", "Picture")]
    [DataRow("Pictures/TablePreview1.svm", "Picture")]
    [DataRow("Media/a.mp3", "Media")]
    [DataRow("Fonts/a.ttf", "Font")]
    [DataRow("ObjectReplacements/Object 1", "ObjectReplacement")]
    [DataRow("Object 12", "EmbeddedObject")]
    [DataRow("Object ", "Other")]
    [DataRow("Object 1a", "Other")]
    [DataRow("Object 1/", "Other")]
    [DataRow("Thumbnails/thumbnail.png", "Thumbnail")]
    [DataRow("Thumbnails/", "Thumbnail")]
    [DataRow("Thumbnails/Thumbnail.png", "Other")]
    [DataRow("manifest.rdf", "Rdf")]
    [DataRow("meta/extra.RDF", "Rdf")]
    [DataRow("Configurations2/statusbar/", "Configuration")]
    [DataRow("Basic/script-lc.xml", "Basic")]
    [DataRow("Scripts/a.py", "Scripts")]
    [DataRow("META-INF/documentsignatures.xml", "Signature")]
    [DataRow("META-INF/macrosignatures.xml", "Signature")]
    [DataRow("META-INF/other.xml", "Other")]
    [DataRow("pictures/a.png", "Other")]
    [DataRow("Dialogs/dialog.xml", "Other")]
    public void Classify_NamesTheKindOfAPath(string path, string expected)
    {
        Assert.AreEqual(expected, OdfResourceRegistry.Classify(path).ToString());
    }

    // ------------------------------------------------------------------ flat documents

    private static string FlatDocument(byte[] picture, byte[] font, byte[] ole)
    {
        string Binary(byte[] bytes)
        {
            return "<office:binary-data>" + Convert.ToBase64String(bytes) + "</office:binary-data>";
        }

        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<office:document"
            + " xmlns:office=\"" + OfficeNs + "\" xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\""
            + " xmlns:xlink=\"http://www.w3.org/1999/xlink\" xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\""
            + " xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\""
            + " office:version=\"1.3\" office:mimetype=\"" + Presentation + "\">"
            + "<office:font-face-decls><style:font-face style:name=\"F\"><svg:font-face-src><svg:font-face-uri xlink:type=\"simple\">" + Binary(font)
            + "</svg:font-face-uri></svg:font-face-src></style:font-face></office:font-face-decls>"
            + "<office:body><office:presentation><draw:page><draw:frame><draw:image>" + Binary(picture) + "</draw:image></draw:frame>"
            + "<draw:frame><draw:object-ole>" + Binary(ole) + "</draw:object-ole></draw:frame></draw:page></office:presentation></office:body>"
            + "</office:document>";
    }

    [TestMethod]
    [Requirement("FR-ODP-006")]
    public void CreateFromAFlatDocument_ListsTheInlineBinariesWithTheirIdsAndReadsNothing()
    {
        byte[] font = [0, 1, 0, 0, 9, 9, 9];
        byte[] ole = [0xD0, 0xCF, 0x11, 0xE0, 1, 2];
        using var blobs = new BlobStore();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var source = new MemoryStream(Utf8(FlatDocument(s_png, font, ole)));
        FlatOdfDocument document = FlatOdfReader.Read(source, blobs, scope);
        long readsAfterLoad = blobs.Metrics.TotalBytesRead;

        var registry = OdfResourceRegistry.Create(document);

        Assert.AreEqual(readsAfterLoad, blobs.Metrics.TotalBytesRead);
        Assert.AreEqual(string.Join("|", document.Resources.Select(static r => r.Path)), Paths(registry.Resources));
        Assert.HasCount(3, registry.Resources);
        OdfResource picture = registry.Resources.Single(static r => r.Kind == OdfResourceKind.Picture);
        OdfResource fontResource = registry.Resources.Single(static r => r.Kind == OdfResourceKind.Font);
        OdfResource oleResource = registry.Resources.Single(static r => r.Kind == OdfResourceKind.EmbeddedObject);
        Assert.AreEqual("Pictures/" + Sha256(s_png)[..16] + ".png", picture.Path);
        Assert.AreEqual("Fonts/" + Sha256(font)[..16] + ".ttf", fontResource.Path);
        Assert.AreEqual("Object 1", oleResource.Path);
        Assert.IsTrue(registry.Resources.All(static r => r.IsResolved && !r.IsPreserved));
        Assert.AreEqual(Sha256(s_png), picture.Id.ToString());
        Assert.AreEqual(Sha256(font), registry.GetBlobId(fontResource).ToString());
        Assert.AreEqual(Sha256(ole), registry.GetBlobId(oleResource).ToString());
        Assert.AreEqual((long)ole.Length, oleResource.Length);
        Assert.IsTrue(blobs.Contains(picture.Id));
        Assert.IsEmpty(registry.PreservedFiles);
        Assert.IsEmpty(registry.PreservedDirectories);
        Assert.IsNull(registry.Thumbnail);
    }

    [TestMethod]
    [Requirement("FR-ODP-006")]
    public void Create_RejectsNullArguments()
    {
        byte[] archive = Package(string.Empty);
        using var run = new Run(archive);

        Assert.ThrowsExactly<ArgumentNullException>(() => OdfResourceRegistry.Create((OdfPackage)null!, run.Blobs));
        Assert.ThrowsExactly<ArgumentNullException>(() => OdfResourceRegistry.Create(run.Package, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => OdfResourceRegistry.Create((FlatOdfDocument)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => OdfResourceRegistry.Classify(null!));
    }
}
