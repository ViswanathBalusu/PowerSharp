// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Odf.Manifest;

/// <summary>
/// Tests of <see cref="ManifestReader"/> (T23.01.02, FR-ODP-003, FR-ODP-004, FR-ODP-007): every attribute of a file entry and of the encryption
/// data, subdocument directories by media type, a missing, malformed and foreign manifest reconstructed with PS2302, and a listed file that the
/// archive lacks or an archive file that is not listed reported with PS2303. Archives are built byte by byte with <see cref="ZipBuilder"/>; the
/// expected values (media types, decoded bytes, paths, codes) are literals taken from the specification and written by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-003")]
public sealed class ManifestReaderTests
{
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";
    private const string ManifestNs = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";

    private sealed class Opened : IDisposable
    {
        public Opened(ZipBuilder builder)
        {
            Source = new MemoryStream(builder.Build(), writable: false);
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Zip = ZipPackageReader.Open(Source, Scope);
        }

        public MemoryStream Source { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public ZipPackageReader Zip { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public OdfManifest Read()
        {
            return ManifestReader.Read(Zip, Scope, Presentation);
        }

        public OdfManifestParse Parse()
        {
            return ManifestReader.Parse(Zip, Scope);
        }

        // The part names of the diagnostics with a code, in the order they were reported.
        public string?[] Parts(string code)
        {
            return [.. Sink.Diagnostics.Where(d => d.Code.Value == code).Select(static d => d.Location?.PartName)];
        }

        public void Dispose()
        {
            Zip.Dispose();
            Scope.Dispose();
            Source.Dispose();
        }
    }

    private static byte[] Utf8(string text)
    {
        return Encoding.UTF8.GetBytes(text);
    }

    private static string BuildManifest(string entries, string rootAttributes = "manifest:version=\"1.3\"")
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<manifest:manifest xmlns:manifest=\"" + ManifestNs + "\" " + rootAttributes + ">\n"
            + entries
            + "</manifest:manifest>";
    }

    private static string RootEntry(string extra = "")
    {
        return " <manifest:file-entry manifest:full-path=\"/\" manifest:version=\"1.3\" manifest:media-type=\"" + Presentation + "\"" + extra + "/>\n";
    }

    private static string FileEntry(string path, string mediaType)
    {
        return " <manifest:file-entry manifest:full-path=\"" + path + "\" manifest:media-type=\"" + mediaType + "\"/>\n";
    }

    private static string DocumentXml(string rootName, string body = "")
    {
        return "<office:" + rootName + " xmlns:office=\"" + OfficeNs + "\" office:version=\"1.3\">" + body + "</office:" + rootName + ">";
    }

    private static ZipBuilder Package(string? manifest, params (string Name, string Text)[] files)
    {
        var builder = new ZipBuilder();
        builder.Add("mimetype", Utf8(Presentation));
        if (manifest is not null)
        {
            builder.Add("META-INF/manifest.xml", Utf8(manifest));
        }

        foreach ((string name, string text) in files)
        {
            builder.Add(name, Utf8(text));
        }

        return builder;
    }

    private static string[] Describe(OdfManifest manifest)
    {
        return [.. manifest.Entries.Select(static e => e.FullPath + "|" + e.MediaType + (e.IsInferred ? "|inferred" : string.Empty))];
    }

    [TestMethod]
    [Requirement("FR-ODP-003")]
    public void Parse_FileEntryAttributes_AreAllRead()
    {
        string manifest = BuildManifest(
            RootEntry(" manifest:preferred-view-mode=\"presentation-slide-show\"")
            + " <manifest:file-entry manifest:full-path=\"Pictures/a.png\" manifest:media-type=\"image/png\" manifest:version=\"1.2\" manifest:size=\"4096\" manifest:preferred-view-mode=\"read-only\"/>\n"
            + FileEntry("content.xml", "text/xml"),
            "manifest:version=\"1.4\"");
        using var opened = new Opened(Package(manifest, ("content.xml", DocumentXml("document-content"))));

        OdfManifestParse parse = opened.Parse();

        Assert.AreEqual(OdfManifestStatus.Parsed, parse.Status);
        Assert.AreEqual("1.4", parse.Version);
        Assert.AreEqual(3, parse.Entries.Length);

        ManifestEntry root = parse.Entries[0];
        Assert.AreEqual("/", root.FullPath);
        Assert.IsTrue(root.IsRoot);
        Assert.IsFalse(root.IsDirectory);
        Assert.AreEqual(Presentation, root.MediaType);
        Assert.AreEqual("1.3", root.Version);
        Assert.AreEqual("presentation-slide-show", root.PreferredViewMode);
        Assert.IsNull(root.Size);

        ManifestEntry picture = parse.Entries[1];
        Assert.AreEqual("Pictures/a.png", picture.FullPath);
        Assert.AreEqual("image/png", picture.MediaType);
        Assert.AreEqual("1.2", picture.Version);
        Assert.AreEqual(4096L, picture.Size);
        Assert.AreEqual("read-only", picture.PreferredViewMode);
        Assert.IsFalse(picture.IsEncrypted);
        Assert.IsFalse(picture.IsInferred);

        ManifestEntry content = parse.Entries[2];
        Assert.IsNull(content.Version);
        Assert.IsNull(content.Size);
        Assert.IsNull(content.PreferredViewMode);
        Assert.AreEqual(0, opened.Codes.Length);
        Assert.AreEqual(Presentation, parse.RootMediaType);
    }

    [TestMethod]
    [Requirement("FR-ODP-003")]
    public void Parse_AttributesWithoutNamespace_AreAccepted()
    {
        string manifest = "<manifest:manifest xmlns:manifest=\"" + ManifestNs + "\" version=\"1.2\">"
            + "<manifest:file-entry full-path=\"/\" media-type=\"" + Presentation + "\"/>"
            + "<manifest:file-entry full-path=\"Media/clip.mp4\" media-type=\"video/mp4\" size=\"77\"/>"
            + "</manifest:manifest>";
        using var opened = new Opened(Package(manifest));

        OdfManifestParse parse = opened.Parse();

        Assert.AreEqual("1.2", parse.Version);
        Assert.AreEqual("Media/clip.mp4", parse.Entries[1].FullPath);
        Assert.AreEqual(77L, parse.Entries[1].Size);
        Assert.AreEqual(Presentation, parse.RootMediaType);
    }

    [TestMethod]
    [Requirement("FR-ODP-003")]
    public void Parse_Aes256EncryptionData_ReadsEveryAttribute()
    {
        // Base64 of the bytes 01 02 03 04 | 0A 0B 0C 0D 0E 0F 10 11 12 13 14 15 | 00 FF 80 7F.
        string manifest = BuildManifest(
            RootEntry()
            + " <manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\" manifest:size=\"2048\">\n"
            + "  <manifest:encryption-data manifest:checksum-type=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha256-1k\" manifest:checksum=\"AQIDBA==\">\n"
            + "   <manifest:algorithm manifest:algorithm-name=\"http://www.w3.org/2001/04/xmlenc#aes256-cbc\" manifest:initialisation-vector=\"CgsMDQ4PEBESExQV\"/>\n"
            + "   <manifest:start-key-generation manifest:start-key-generation-name=\"http://www.w3.org/2001/04/xmlenc#sha256\" manifest:key-size=\"32\"/>\n"
            + "   <manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"32\" manifest:iteration-count=\"100000\" manifest:salt=\"AP+Afw==\"/>\n"
            + "  </manifest:encryption-data>\n"
            + " </manifest:file-entry>\n");
        using var opened = new Opened(Package(manifest, ("content.xml", "x")));

        OdfManifestParse parse = opened.Parse();

        ManifestEntry entry = parse.Entries[1];
        Assert.IsTrue(entry.IsEncrypted);
        Assert.AreEqual(2048L, entry.Size);
        OdfEncryptionData data = entry.Encryption!;
        Assert.AreEqual("urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha256-1k", data.ChecksumType);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, data.Checksum.ToArray());
        Assert.AreEqual("http://www.w3.org/2001/04/xmlenc#aes256-cbc", data.AlgorithmName);
        CollectionAssert.AreEqual(new byte[] { 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10, 0x11, 0x12, 0x13, 0x14, 0x15 }, data.InitialisationVector.ToArray());
        Assert.AreEqual("http://www.w3.org/2001/04/xmlenc#sha256", data.StartKeyGenerationName);
        Assert.AreEqual(32, data.StartKeySize);
        Assert.AreEqual("PBKDF2", data.KeyDerivationName);
        Assert.AreEqual(32, data.KeySize);
        Assert.AreEqual(100000, data.IterationCount);
        CollectionAssert.AreEqual(new byte[] { 0x00, 0xFF, 0x80, 0x7F }, data.Salt.ToArray());
        Assert.IsFalse(data.HasKeyInfo);
        Assert.AreEqual(0, opened.Codes.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-003")]
    public void Parse_LegacyEncryptionDataWithoutStartKeyGeneration_LeavesTheImpliedValuesNull()
    {
        string manifest = BuildManifest(
            RootEntry()
            + " <manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\" manifest:size=\"10\">\n"
            + "  <manifest:encryption-data manifest:checksum-type=\"SHA1/1K\" manifest:checksum=\"AQ==\">\n"
            + "   <manifest:algorithm manifest:algorithm-name=\"Blowfish CFB\" manifest:initialisation-vector=\"AAECAwQFBgc=\"/>\n"
            + "   <manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"16\" manifest:iteration-count=\"1024\" manifest:salt=\"AAAA\"/>\n"
            + "  </manifest:encryption-data>\n"
            + " </manifest:file-entry>\n");
        using var opened = new Opened(Package(manifest, ("content.xml", "x")));

        OdfEncryptionData data = opened.Parse().Entries[1].Encryption!;

        Assert.AreEqual("SHA1/1K", data.ChecksumType);
        Assert.AreEqual("Blowfish CFB", data.AlgorithmName);
        CollectionAssert.AreEqual(new byte[] { 0, 1, 2, 3, 4, 5, 6, 7 }, data.InitialisationVector.ToArray());
        Assert.IsNull(data.StartKeyGenerationName);
        Assert.IsNull(data.StartKeySize);
        Assert.AreEqual(16, data.KeySize);
        Assert.AreEqual(1024, data.IterationCount);
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0 }, data.Salt.ToArray());
    }

    [TestMethod]
    [Requirement("FR-ODP-454")]
    public void Parse_ASecondEncryptionData_IsSkipped()
    {
        // The fuzz target odf-manifest found it: the reader stayed on the second element for ever.
        string manifest = BuildManifest(
            RootEntry()
            + " <manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\" manifest:size=\"10\">\n"
            + "  <manifest:encryption-data manifest:checksum-type=\"SHA1/1K\"/>\n"
            + "  <manifest:encryption-data manifest:checksum-type=\"other\"><manifest:algorithm/></manifest:encryption-data>\n"
            + " </manifest:file-entry>\n"
            + " <manifest:file-entry manifest:full-path=\"styles.xml\" manifest:media-type=\"text/xml\"/>\n");
        using var opened = new Opened(Package(manifest, ("content.xml", "x"), ("styles.xml", "x")));

        OdfManifestParse parse = opened.Parse();

        Assert.HasCount(3, parse.Entries);
        Assert.AreEqual("SHA1/1K", parse.Entries[1].Encryption!.ChecksumType);
    }

    [TestMethod]
    [Requirement("FR-ODP-003")]
    public void Parse_KeyInfoChild_IsFlagged()
    {
        string manifest = BuildManifest(
            RootEntry()
            + " <manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\" manifest:size=\"10\">\n"
            + "  <manifest:encryption-data manifest:checksum-type=\"SHA1/1K\" manifest:checksum=\"AQ==\">\n"
            + "   <manifest:algorithm manifest:algorithm-name=\"http://www.w3.org/2001/04/xmlenc#aes256-cbc\" manifest:initialisation-vector=\"AAECAw==\"/>\n"
            + "   <manifest:keyinfo><manifest:encrypted-key><manifest:encryption-method manifest:algorithm=\"x\"/></manifest:encrypted-key></manifest:keyinfo>\n"
            + "  </manifest:encryption-data>\n"
            + " </manifest:file-entry>\n"
            + FileEntry("styles.xml", "text/xml"));
        using var opened = new Opened(Package(manifest, ("content.xml", "x"), ("styles.xml", "x")));

        OdfManifestParse parse = opened.Parse();

        Assert.IsTrue(parse.Entries[1].Encryption!.HasKeyInfo);
        Assert.AreEqual("styles.xml", parse.Entries[2].FullPath, "The entry after the key information is still read.");
    }

    [TestMethod]
    [Requirement("FR-ODP-003")]
    public void Read_EncryptedEntry_MarksTheManifestEncrypted()
    {
        string encrypted = " <manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\" manifest:size=\"1\">"
            + "<manifest:encryption-data manifest:checksum-type=\"SHA1/1K\" manifest:checksum=\"AQ==\"/></manifest:file-entry>\n";
        using var encryptedPackage = new Opened(Package(BuildManifest(RootEntry() + encrypted), ("content.xml", "x")));
        using var plainPackage = new Opened(Package(BuildManifest(RootEntry() + FileEntry("content.xml", "text/xml")), ("content.xml", "x")));

        Assert.IsTrue(encryptedPackage.Read().IsEncrypted);
        Assert.IsFalse(plainPackage.Read().IsEncrypted);
    }

    [TestMethod]
    [Requirement("FR-ODP-007")]
    public void Read_SubdocumentDirectories_AreIdentifiedByTheirMediaType()
    {
        string manifest = BuildManifest(
            RootEntry()
            + FileEntry("Object 1/", "application/vnd.oasis.opendocument.chart")
            + FileEntry("Object 2/", "application/vnd.oasis.opendocument.formula")
            + FileEntry("Object 3/", "application/vnd.oasis.opendocument.text")
            + FileEntry("Object 4/", "application/vnd.oasis.opendocument.spreadsheet")
            + FileEntry("Object 5/", "application/vnd.oasis.opendocument.graphics")
            + FileEntry("Object 6/", "application/vnd.oasis.opendocument.presentation")
            + FileEntry("Object 7/", "Application/Vnd.Oasis.OpenDocument.Chart")
            + FileEntry("Object 8/", "application/vnd.oasis.opendocument.chart-template")
            + FileEntry("Object 9/", "application/vnd.oasis.opendocument.database")
            + FileEntry("Pictures/", string.Empty)
            + FileEntry("Configurations2/", "application/vnd.sun.xml.ui.configuration")
            + FileEntry("Object 10", "application/vnd.oasis.opendocument.chart"));
        ZipBuilder builder = Package(manifest);
        foreach (string folder in new[] { "Object 1/", "Object 2/", "Object 3/", "Object 4/", "Object 5/", "Object 6/", "Object 7/", "Object 8/", "Object 9/", "Pictures/", "Configurations2/" })
        {
            builder.Add(folder, []);
        }

        builder.Add("Object 10", Utf8("x"));
        using var opened = new Opened(builder);

        OdfManifest read = opened.Read();

        OdfSubdocumentKind[] expected =
        [
            OdfSubdocumentKind.Chart,
            OdfSubdocumentKind.Formula,
            OdfSubdocumentKind.Text,
            OdfSubdocumentKind.Spreadsheet,
            OdfSubdocumentKind.Drawing,
            OdfSubdocumentKind.Presentation,
            OdfSubdocumentKind.Chart,
            OdfSubdocumentKind.Chart,
            OdfSubdocumentKind.OtherOdf,
        ];
        CollectionAssert.AreEqual(expected, read.Subdocuments.Select(static e => e.SubdocumentKind).ToArray());
        AssertItems(read.Subdocuments.Select(static e => e.FullPath).ToArray(), "Object 1/", "Object 2/", "Object 3/", "Object 4/", "Object 5/", "Object 6/", "Object 7/", "Object 8/", "Object 9/");
        Assert.IsTrue(read.TryGetEntry("Object 1/", out ManifestEntry? chart));
        Assert.IsTrue(chart.IsDirectory);
        Assert.AreEqual(OdfSubdocumentKind.None, read.Root.SubdocumentKind);
        Assert.IsTrue(read.TryGetEntry("Pictures/", out ManifestEntry? pictures));
        Assert.AreEqual(OdfSubdocumentKind.None, pictures.SubdocumentKind);
        Assert.IsTrue(read.TryGetEntry("Object 10", out ManifestEntry? file));
        Assert.AreEqual(OdfSubdocumentKind.None, file.SubdocumentKind, "A file is not a subdocument directory, whatever its media type.");
        Assert.AreEqual(0, opened.Codes.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-004")]
    public void Read_CompleteManifest_ReportsNothingAndKeepsTheOrder()
    {
        string manifest = BuildManifest(
            FileEntry("content.xml", "text/xml")
            + RootEntry()
            + FileEntry("Pictures/a.png", "image/png")
            + FileEntry("Pictures/", string.Empty)
            + FileEntry("Object 1/", "application/vnd.oasis.opendocument.chart")
            + FileEntry("Object 1/content.xml", "text/xml"));
        using var opened = new Opened(Package(
            manifest,
            ("content.xml", DocumentXml("document-content")),
            ("Pictures/a.png", "png"),
            ("Object 1/content.xml", DocumentXml("document-content"))));

        OdfManifest read = opened.Read();

        Assert.IsFalse(read.IsReconstructed);
        Assert.AreEqual("1.3", read.Version);
        AssertItems(Describe(read), "content.xml|text/xml", "/|" + Presentation, "Pictures/a.png|image/png", "Pictures/|", "Object 1/|application/vnd.oasis.opendocument.chart", "Object 1/content.xml|text/xml");
        Assert.AreEqual(0, read.AbsentPaths.Length);
        Assert.AreEqual(0, opened.Codes.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-004")]
    public void Read_MissingManifest_IsReconstructedFromTheArchiveWithPs2302()
    {
        string chart = DocumentXml("document-content", "<office:font-face-decls/><office:body><office:chart/></office:body>");
        string formula = "<math:math xmlns:math=\"http://www.w3.org/1998/Math/MathML\"/>";
        string text = DocumentXml("document-content", "<office:automatic-styles><x/></office:automatic-styles><office:body><office:text/></office:body>");
        ZipBuilder builder = Package(
            null,
            ("content.xml", DocumentXml("document-content")),
            ("styles.xml", DocumentXml("document-styles")),
            ("meta.xml", DocumentXml("document-meta")),
            ("settings.xml", DocumentXml("document-settings")),
            ("manifest.rdf", "<rdf/>"),
            ("Pictures/a.PNG", "x"),
            ("Pictures/b.jpeg", "x"),
            ("Pictures/c.svg", "x"),
            ("Media/m.mp4", "x"),
            ("Thumbnails/thumbnail.png", "x"),
            ("Fonts/f.ttf", "x"),
            ("Object 1/content.xml", chart),
            ("Object 1/styles.xml", DocumentXml("document-styles")),
            ("Object 2/content.xml", formula),
            ("Object 3/content.xml", text),
            ("Object 4/content.xml", DocumentXml("document-content", "<office:body><office:unknown/></office:body>")),
            ("Basic/Standard/script-lb.xml", "<x/>"),
            ("Configurations2/accelerator/current.xml", "<x/>"),
            ("ObjectReplacements/Object 1", "x"),
            ("Scripts/run.py", "x"),
            ("noextension", "x"),
            ("META-INF/documentsignatures.xml", "<x/>"));
        builder.Add("Pictures/", []);
        using var opened = new Opened(builder);

        OdfManifest read = opened.Read();

        Assert.IsTrue(read.IsReconstructed);
        Assert.IsNull(read.Version);
        AssertCodes(opened, "PS2302");
        Assert.AreEqual("META-INF/manifest.xml", opened.Sink.Diagnostics[0].Location?.PartName);
        AssertItems(Describe(read), "/|" + Presentation + "|inferred",
                "content.xml|text/xml|inferred",
                "styles.xml|text/xml|inferred",
                "meta.xml|text/xml|inferred",
                "settings.xml|text/xml|inferred",
                "manifest.rdf|application/rdf+xml|inferred",
                "Pictures/a.PNG|image/png|inferred",
                "Pictures/b.jpeg|image/jpeg|inferred",
                "Pictures/c.svg|image/svg+xml|inferred",
                "Media/m.mp4|video/mp4|inferred",
                "Thumbnails/thumbnail.png|image/png|inferred",
                "Fonts/f.ttf|font/ttf|inferred",
                "Object 1/|application/vnd.oasis.opendocument.chart|inferred",
                "Object 1/content.xml|text/xml|inferred",
                "Object 1/styles.xml|text/xml|inferred",
                "Object 2/|application/vnd.oasis.opendocument.formula|inferred",
                "Object 2/content.xml|text/xml|inferred",
                "Object 3/|application/vnd.oasis.opendocument.text|inferred",
                "Object 3/content.xml|text/xml|inferred",
                "Object 4/content.xml|text/xml|inferred",
                "Basic/Standard/script-lb.xml|text/xml|inferred",
                "Configurations2/accelerator/current.xml|text/xml|inferred",
                "ObjectReplacements/Object 1||inferred",
                "Scripts/run.py||inferred",
                "noextension||inferred");
        Assert.IsTrue(read.Root.IsInferred);
        OdfSubdocumentKind[] expectedKinds = [OdfSubdocumentKind.Chart, OdfSubdocumentKind.Formula, OdfSubdocumentKind.Text];
        CollectionAssert.AreEqual(expectedKinds, read.Subdocuments.Select(static e => e.SubdocumentKind).ToArray());
    }

    [TestMethod]
    [Requirement("FR-ODP-004")]
    public void Read_NestedSubdocument_IsFoundBelowItsParent()
    {
        ZipBuilder builder = Package(
            null,
            ("content.xml", DocumentXml("document-content")),
            ("Object 1/content.xml", DocumentXml("document-content", "<office:body><office:spreadsheet/></office:body>")),
            ("Object 1/Object 2/content.xml", DocumentXml("document-content", "<office:body><office:drawing/></office:body>")));
        using var opened = new Opened(builder);

        OdfManifest read = opened.Read();

        AssertItems(read.Subdocuments.Select(static e => e.FullPath).ToArray(), "Object 1/", "Object 1/Object 2/");
        OdfSubdocumentKind[] expectedKinds = [OdfSubdocumentKind.Spreadsheet, OdfSubdocumentKind.Drawing];
        CollectionAssert.AreEqual(expectedKinds, read.Subdocuments.Select(static e => e.SubdocumentKind).ToArray());
    }

    [TestMethod]
    [Requirement("FR-ODP-004")]
    public void Read_SubdocumentWithDamagedContent_GetsNoMediaTypeButItsFilesAreKept()
    {
        ZipBuilder builder = Package(
            null,
            ("content.xml", DocumentXml("document-content")),
            ("Object 1/content.xml", "<office:document-content xmlns:office=\"" + OfficeNs + "\"><office:body>"));
        using var opened = new Opened(builder);

        OdfManifest read = opened.Read();

        Assert.AreEqual(0, read.Subdocuments.Length);
        CollectionAssert.Contains(Describe(read), "Object 1/content.xml|text/xml|inferred");
    }

    [TestMethod]
    [Requirement("FR-ODP-004")]
    public void Read_MalformedManifest_IsReconstructedWithPs2302AtTheDamage()
    {
        string manifest = "<manifest:manifest xmlns:manifest=\"" + ManifestNs + "\">\n"
            + FileEntry("/", Presentation)
            + "<manifest:file-entry manifest:full-path=\"content.xml\"";
        using var opened = new Opened(Package(manifest, ("content.xml", DocumentXml("document-content")), ("Pictures/p.gif", "x")));

        OdfManifestParse parse = opened.Parse();
        Assert.AreEqual(OdfManifestStatus.Malformed, parse.Status);
        Assert.AreEqual(Presentation, parse.RootMediaType, "The root entry before the damage is still usable for the media type fallback.");
        Assert.IsNotNull(parse.ErrorLine);

        OdfManifest read = ManifestReader.Reconcile(opened.Zip, opened.Scope, parse, Presentation);

        Assert.IsTrue(read.IsReconstructed);
        AssertCodes(opened, "PS2302");
        DiagnosticLocation location = opened.Sink.Diagnostics[0].Location!;
        Assert.AreEqual("META-INF/manifest.xml", location.PartName);
        Assert.AreEqual(3, location.Line, "The manifest ends inside the third line.");
        AssertItems(Describe(read), "/|" + Presentation + "|inferred", "content.xml|text/xml|inferred", "Pictures/p.gif|image/gif|inferred");
    }

    [TestMethod]
    [Requirement("FR-ODP-004")]
    public void Read_ManifestWithAnotherRootElement_IsReconstructed()
    {
        using var opened = new Opened(Package("<other xmlns=\"urn:x\"><file-entry/></other>", ("content.xml", DocumentXml("document-content"))));

        OdfManifest read = opened.Read();

        Assert.IsTrue(read.IsReconstructed);
        AssertCodes(opened, "PS2302");
        Assert.AreEqual(OdfManifestStatus.Malformed, opened.Parse().Status);
    }

    [TestMethod]
    [Requirement("FR-ODP-004")]
    public void Read_ListedFileThatTheArchiveLacks_IsReportedWithPs2303AndDropped()
    {
        string manifest = BuildManifest(
            RootEntry()
            + FileEntry("content.xml", "text/xml")
            + FileEntry("Pictures/gone.png", "image/png")
            + FileEntry("Object 7/", "application/vnd.oasis.opendocument.chart")
            + FileEntry("Object 7/content.xml", "text/xml")
            + FileEntry("Media/", string.Empty));
        using var opened = new Opened(Package(manifest, ("content.xml", DocumentXml("document-content"))));

        OdfManifest read = opened.Read();

        Assert.IsFalse(read.IsReconstructed);
        AssertCodes(opened, "PS2303", "PS2303", "PS2303", "PS2303");
        AssertItems(opened.Parts("PS2303"), "Pictures/gone.png", "Object 7/", "Object 7/content.xml", "Media/");
        AssertItems(read.AbsentPaths.ToArray(), "Pictures/gone.png", "Object 7/", "Object 7/content.xml", "Media/");
        AssertItems(Describe(read), "/|" + Presentation, "content.xml|text/xml");
        Assert.AreEqual(0, read.Subdocuments.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-004")]
    public void Read_ArchiveFileThatTheManifestDoesNotList_IsReportedWithPs2303AndKept()
    {
        string manifest = BuildManifest(RootEntry() + FileEntry("content.xml", "text/xml"));
        ZipBuilder builder = Package(
            manifest,
            ("content.xml", DocumentXml("document-content")),
            ("Pictures/extra.jpg", "x"),
            ("custom/data.bin", "x"),
            ("Object 1/content.xml", DocumentXml("document-content", "<office:body><office:presentation/></office:body>")));
        builder.Add("empty-folder/", []);
        using var opened = new Opened(builder);

        OdfManifest read = opened.Read();

        AssertCodes(opened, "PS2303", "PS2303", "PS2303");
        AssertItems(opened.Parts("PS2303"), "Pictures/extra.jpg", "custom/data.bin", "Object 1/content.xml");
        AssertItems(Describe(read), "/|" + Presentation,
                "content.xml|text/xml",
                "Pictures/extra.jpg|image/jpeg|inferred",
                "custom/data.bin||inferred",
                "Object 1/|application/vnd.oasis.opendocument.presentation|inferred",
                "Object 1/content.xml|text/xml|inferred");
        Assert.AreEqual(0, read.AbsentPaths.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-004")]
    public void Read_BothDirectionsAtOnce_ReportEachPathOnce()
    {
        string manifest = BuildManifest(RootEntry() + FileEntry("content.xml", "text/xml") + FileEntry("Pictures/gone.png", "image/png"));
        using var opened = new Opened(Package(manifest, ("content.xml", DocumentXml("document-content")), ("styles.xml", DocumentXml("document-styles"))));

        OdfManifest read = opened.Read();

        AssertItems(opened.Parts("PS2303"), "Pictures/gone.png", "styles.xml");
        AssertItems(Describe(read), "/|" + Presentation, "content.xml|text/xml", "styles.xml|text/xml|inferred");
        AssertItems(read.AbsentPaths.ToArray(), "Pictures/gone.png");
    }

    [TestMethod]
    [Requirement("FR-ODP-004")]
    public void Read_MimetypeManifestAndSignatureFiles_NeedNoEntry()
    {
        string manifest = BuildManifest(RootEntry() + FileEntry("content.xml", "text/xml"));
        using var opened = new Opened(Package(
            manifest,
            ("content.xml", DocumentXml("document-content")),
            ("META-INF/documentsignatures.xml", "<x/>"),
            ("META-INF/macrosignatures.xml", "<x/>")));

        OdfManifest read = opened.Read();

        Assert.AreEqual(0, opened.Codes.Length);
        Assert.AreEqual(2, read.Entries.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-004")]
    public void Read_ManifestWithoutRootEntry_GetsAnInferredRootFirst()
    {
        string manifest = BuildManifest(FileEntry("content.xml", "text/xml"), "manifest:version=\"1.2\"");
        using var opened = new Opened(Package(manifest, ("content.xml", DocumentXml("document-content"))));

        OdfManifest read = opened.Read();

        Assert.AreEqual(0, opened.Codes.Length);
        AssertItems(Describe(read), "/|" + Presentation + "|inferred", "content.xml|text/xml");
        Assert.AreEqual("1.2", read.Root.Version);
    }

    [TestMethod]
    [Requirement("FR-ODP-003")]
    public void Parse_InvalidAttributeValues_AreIgnoredWithPs2308()
    {
        string manifest = BuildManifest(
            RootEntry()
            + " <manifest:file-entry manifest:full-path=\"a.bin\" manifest:media-type=\"x\" manifest:size=\"abc\"/>\n"
            + " <manifest:file-entry manifest:full-path=\"b.bin\" manifest:media-type=\"x\" manifest:size=\"-5\"/>\n"
            + " <manifest:file-entry manifest:full-path=\"c.bin\" manifest:media-type=\"x\" manifest:size=\"99999999999999999999\"/>\n"
            + " <manifest:file-entry manifest:full-path=\"d.bin\" manifest:media-type=\"x\" manifest:size=\"0\"/>\n"
            + " <manifest:file-entry manifest:full-path=\"e.bin\" manifest:media-type=\"x\" manifest:size=\"1\">\n"
            + "  <manifest:encryption-data manifest:checksum=\"***\">\n"
            + "   <manifest:algorithm manifest:initialisation-vector=\"" + new string('A', 2052) + "\"/>\n"
            + "   <manifest:start-key-generation manifest:key-size=\"0\"/>\n"
            + "   <manifest:key-derivation manifest:key-size=\"-1\" manifest:iteration-count=\"99999999999\" manifest:salt=\"%%%%\"/>\n"
            + "  </manifest:encryption-data>\n"
            + " </manifest:file-entry>\n"
            + " <manifest:file-entry manifest:media-type=\"x\"/>\n");
        using var opened = new Opened(Package(manifest));

        OdfManifestParse parse = opened.Parse();

        Assert.AreEqual(OdfManifestStatus.Parsed, parse.Status);
        Assert.AreEqual(6, parse.Entries.Length, "The entry without a full-path is dropped.");
        Assert.IsNull(parse.Entries[1].Size);
        Assert.IsNull(parse.Entries[2].Size);
        Assert.IsNull(parse.Entries[3].Size);
        Assert.AreEqual(0L, parse.Entries[4].Size);
        OdfEncryptionData data = parse.Entries[5].Encryption!;
        Assert.AreEqual(0, data.Checksum.Length);
        Assert.AreEqual(0, data.InitialisationVector.Length);
        Assert.AreEqual(0, data.Salt.Length);
        Assert.IsNull(data.StartKeySize);
        Assert.IsNull(data.KeySize);
        Assert.IsNull(data.IterationCount);
        // size (a, b, c), checksum, initialisation-vector, key-size of the start key, key-size and iteration-count and salt of the derivation, full-path.
        Assert.AreEqual(10, opened.Codes.Count(static c => c == "PS2308"));
        Assert.IsTrue(opened.Sink.Diagnostics.All(static d => d.Location?.PartName == "META-INF/manifest.xml" && d.Location!.Line is > 0));
    }

    [TestMethod]
    [Requirement("FR-ODP-003")]
    public void Parse_RepeatedPath_KeepsTheFirstEntryWithPs2306()
    {
        string manifest = BuildManifest(
            RootEntry()
            + FileEntry("content.xml", "text/xml")
            + FileEntry("content.xml", "application/other"));
        using var opened = new Opened(Package(manifest, ("content.xml", "x")));

        OdfManifest read = opened.Read();

        AssertCodes(opened, "PS2306");
        Assert.AreEqual(2, read.Entries.Length);
        Assert.IsTrue(read.TryGetEntry("content.xml", out ManifestEntry? entry));
        Assert.AreEqual("text/xml", entry.MediaType);
    }

    [TestMethod]
    [Requirement("FR-ODP-003")]
    public void Parse_UnknownElementsAndAttributes_AreSkipped()
    {
        string manifest = BuildManifest(
            "<!-- comment -->\n"
            + "<other:thing xmlns:other=\"urn:other\"><manifest:file-entry manifest:full-path=\"hidden\" manifest:media-type=\"x\"/></other:thing>\n"
            + RootEntry(" other:flag=\"1\" xmlns:other=\"urn:other\"")
            + " <manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\"><manifest:unknown/><other:x xmlns:other=\"urn:other\"/></manifest:file-entry>\n");
        using var opened = new Opened(Package(manifest, ("content.xml", "x")));

        OdfManifestParse parse = opened.Parse();

        AssertItems(parse.Entries.Select(static e => e.FullPath).ToArray(), "/", "content.xml");
        Assert.AreEqual(0, opened.Codes.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-003")]
    public void Parse_PackageWithoutManifest_IsMissing()
    {
        using var opened = new Opened(Package(null, ("content.xml", "x")));

        OdfManifestParse parse = opened.Parse();

        Assert.AreEqual(OdfManifestStatus.Missing, parse.Status);
        Assert.AreEqual(0, parse.Entries.Length);
        Assert.IsNull(parse.RootMediaType);
        Assert.AreEqual(0, opened.Codes.Length, "Parsing alone reports nothing about a missing manifest.");
    }

    [TestMethod]
    [Requirement("FR-ODP-003")]
    public void Parse_EmptyManifestRoot_HasNoEntries()
    {
        using var opened = new Opened(Package("<manifest:manifest xmlns:manifest=\"" + ManifestNs + "\" manifest:version=\"1.3\"/>"));

        OdfManifestParse parse = opened.Parse();

        Assert.AreEqual(OdfManifestStatus.Parsed, parse.Status);
        Assert.AreEqual("1.3", parse.Version);
        Assert.AreEqual(0, parse.Entries.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-004")]
    public void Package_GetManifest_ReadsOnceAndReportsOnce()
    {
        string manifest = BuildManifest(RootEntry() + FileEntry("content.xml", "text/xml") + FileEntry("gone.xml", "text/xml"));
        using var opened = new Opened(Package(manifest, ("content.xml", DocumentXml("document-content"))));
        using var package = OdfPackage.Open(opened.Source, opened.Scope);
        Assert.AreEqual(0, opened.Codes.Length, "Opening the package does not compare the manifest with the archive.");

        OdfManifest first = package.GetManifest();
        OdfManifest second = package.GetManifest();

        Assert.AreSame(first, second);
        AssertCodes(opened, "PS2303");
        Assert.AreEqual("gone.xml", opened.Sink.Diagnostics[0].Location?.PartName);
    }

    [TestMethod]
    [Requirement("FR-ODP-002")]
    [Requirement("FR-ODP-004")]
    public void Package_MissingMimetype_UsesTheManifestRootAndKeepsItsEntries()
    {
        var builder = new ZipBuilder();
        builder.Add("META-INF/manifest.xml", Utf8(BuildManifest(RootEntry() + FileEntry("content.xml", "text/xml"))));
        builder.Add("content.xml", Utf8(DocumentXml("document-content")));
        using var opened = new Opened(builder);
        using var package = OdfPackage.Open(opened.Source, opened.Scope);

        OdfManifest read = package.GetManifest();

        Assert.AreEqual(OdfMediaTypeSource.Manifest, package.MediaTypeSource);
        AssertCodes(opened, "PS2301");
        Assert.IsFalse(read.IsReconstructed);
        Assert.IsFalse(read.Root.IsInferred);
        Assert.AreEqual(Presentation, read.Root.MediaType);
    }

    [TestMethod]
    [Requirement("FR-ODP-004")]
    public void Package_PackageWithoutManifest_GetsAReconstructedOneWithThePackageMediaType()
    {
        using var opened = new Opened(Package(null, ("content.xml", DocumentXml("document-content"))));
        using var package = OdfPackage.Open(opened.Source, opened.Scope);

        OdfManifest read = package.GetManifest();

        Assert.IsTrue(read.IsReconstructed);
        Assert.AreEqual(Presentation, read.Root.MediaType);
        AssertCodes(opened, "PS2302");
    }

    private static void AssertItems(IEnumerable<string?> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static void AssertCodes(Opened opened, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, opened.Codes);
    }
}
