// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats.Ole;
using SourcePropertySetBuilder = PowerSharp.Formats.Ppt.Writer.PropertySetBuilder;

namespace PowerSharp.Tests.Security.Labels;

/// <summary>
/// The labels of PPT and ODF documents (T32.10.04, FR-SEC-186, FR-SEC-187, spec 32 section 6.5): the <c>MSIP_Label_*</c> properties of the user-defined section of the PPT document summary
/// stream, and the <c>MSIP_Label_*</c> <c>meta:user-defined</c> elements of ODF <c>meta.xml</c>, become labels without a label metadata part and without loading a slide, and are written
/// back as the same properties. The PPT streams are written byte by byte by <see cref="PropertySetBuilder"/> and the ODF packages are assembled from literal XML; the expected labels are
/// literals, and there are no files that Microsoft 365 or LibreOffice produced in the repository (see the report of T32.10.02), so the fixtures are the property sets and meta parts that
/// such files hold.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-186")]
[Requirement("FR-SEC-187")]
[Requirement("FR-SEC-188")]
public sealed class BinaryLabelMapperTests
{
    private const string IdA = "3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23";
    private const string IdB = "c1a47e90-2f6b-4d38-9e05-6a8b3f1d7c24";
    private const string SiteA = "9b6e2d41-5c83-4a07-8f1e-b3d0a7c4e592";
    private const string SiteB = "74a0c5e3-91d2-4b68-a3f7-0e2d8c6b1f49";
    private const string Action = "5e1d0c7a-2b94-4f36-8a71-c6d3e9f04b58";
    private const string Prefix = "MSIP_Label_";

    private const uint PlainToken = 0xE391C05F;
    private const uint EncryptedToken = 0xF3D1C4DF;
    private const string DocumentSummaryName = "\u0005DocumentSummaryInformation";
    private const string OdfPresentation = "application/vnd.oasis.opendocument.presentation";
    private const string Sentinel = "PSSLIDE-SENTINEL-7Q4Z-NOT-FOR-INSPECT";

    // 2024-01-01T00:00:00Z as a FILETIME: 116444736000000000 for 1970-01-01 plus 19723 days of 864000000000.
    private const long NewYear2024 = 133_485_408_000_000_000L;

    private const string AesOdf =
        "<manifest:encryption-data manifest:checksum-type=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha256-1k\" manifest:checksum=\"AQIDBA==\">"
        + "<manifest:algorithm manifest:algorithm-name=\"http://www.w3.org/2001/04/xmlenc#aes256-cbc\" manifest:initialisation-vector=\"CgsMDQ4PEBESExQV\"/>"
        + "<manifest:start-key-generation manifest:start-key-generation-name=\"http://www.w3.org/2001/04/xmlenc#sha256\" manifest:key-size=\"32\"/>"
        + "<manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"32\" manifest:iteration-count=\"100000\" manifest:salt=\"AP+Afw==\"/>"
        + "</manifest:encryption-data>";

    private static readonly string[] s_threeMalformed = ["PS3212", "PS3212", "PS3212"];
    private static readonly string[] s_oneMalformed = ["PS3212"];
    private static readonly string[] s_unreadable = ["PS2103"];
    private static readonly string[] s_project = ["Project"];
    private static readonly Guid s_idA = new(IdA);
    private static readonly Guid s_idB = new(IdB);
    private static readonly Guid s_siteA = new(SiteA);
    private static readonly Guid s_siteB = new(SiteB);
    private static readonly Guid s_action = new(Action);
    private static readonly Guid s_userDefined = new("D5CDD505-2E9C-101B-9397-08002B2CF9AE");
    private static readonly Guid s_documentSummary = new("D5CDD502-2E9C-101B-9397-08002B2CF9AE");

    // The label of group A below: every property as a string.
    private static readonly InspectedLabel s_labelA = new(
        s_idA,
        s_siteA,
        Enabled: true,
        Removed: false,
        LabelAssignmentMethod.Privileged,
        ContentMarkings.Header | ContentMarkings.Watermark,
        "Confidential",
        new DateTimeOffset(2021, 3, 4, 5, 6, 7, TimeSpan.Zero),
        s_action);

    // The label of group B: native types, braces around the site, no name and no action.
    private static readonly InspectedLabel s_labelB = new(
        s_idB,
        s_siteB,
        Enabled: false,
        Removed: false,
        LabelAssignmentMethod.Standard,
        ContentMarkings.Footer | ContentMarkings.Encryption,
        null,
        new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero),
        null);

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public SecurityInspection Inspect(byte[] bytes, string? fileName = null)
        {
            using var stream = new MemoryStream(bytes, writable: false);
            return SecurityInspector.Inspect(stream, Scope, fileName, new EncryptionServices());
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private static string Name(string id, string suffix)
    {
        return Prefix + id + "_" + suffix;
    }

    // The user-defined section of a document summary stream, with a document summary section before it as PowerPoint writes it.
    private static byte[] SummaryStream(Action<SectionBuilder> userDefined, int codePage = 1252)
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_documentSummary, 1252).Add(2, Typed.LpStr("Business"));
        userDefined(builder.AddSection(s_userDefined, codePage));
        return builder.ToArray();
    }

    // Group A as seven strings, group B as native types: a Boolean, a FILETIME, text and a 32-bit integer.
    private static byte[] TwoLabels()
    {
        return SummaryStream(section =>
        {
            section.Dictionary(
                (2, Name(IdA, "Enabled")),
                (3, Name(IdA, "SetDate")),
                (4, Name(IdA, "Method")),
                (5, Name(IdA, "Name")),
                (6, Name(IdA, "SiteId")),
                (7, Name(IdA, "ActionId")),
                (8, Name(IdA, "ContentBits")),
                (9, "Project"),
                (10, Name(IdB, "Enabled")),
                (11, Name(IdB, "SetDate")),
                (12, Name(IdB, "Method")),
                (13, Name(IdB, "SiteId")),
                (14, Name(IdB, "ContentBits")));
            section.Add(2, Typed.LpStr("true"))
                .Add(3, Typed.LpStr("2021-03-04T05:06:07Z"))
                .Add(4, Typed.LpStr("Privileged"))
                .Add(5, Typed.LpStr("Confidential"))
                .Add(6, Typed.LpStr(SiteA))
                .Add(7, Typed.LpStr(Action))
                .Add(8, Typed.LpStr("5"))
                .Add(9, Typed.LpStr("Atlas"))
                .Add(10, Typed.Bool(false))
                .Add(11, Typed.FileTime(NewYear2024))
                .Add(12, Typed.LpStr("Standard"))
                .Add(13, Typed.LpStr("{" + SiteB.ToUpperInvariant() + "}"))
                .Add(14, Typed.I4(10));
        });
    }

    private static byte[] CurrentUser(uint token)
    {
        byte[] bytes = new byte[40];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 0x0FF6);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 32);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), 0x14);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), token);
        return bytes;
    }

    private static byte[] Ppt(byte[]? summary, uint token = PlainToken, byte[]? powerPointDocument = null, bool encryptedSummary = false)
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("PowerPoint Document", powerPointDocument ?? new byte[6000]);
        builder.Root.AddStream("Current User", CurrentUser(token));
        if (summary is not null)
        {
            builder.Root.AddStream(DocumentSummaryName, summary);
        }

        if (encryptedSummary)
        {
            builder.Root.AddStream("EncryptedSummary", new byte[600]);
        }

        return builder.Build();
    }

    private static string UserDefined(string name, string type, string value)
    {
        return "<meta:user-defined meta:name=\"" + name + "\"" + (type.Length == 0 ? string.Empty : " meta:value-type=\"" + type + "\"") + ">" + value + "</meta:user-defined>";
    }

    private static string Meta(string content)
    {
        return "<office:document-meta xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:meta=\"urn:oasis:names:tc:opendocument:xmlns:meta:1.0\""
            + " xmlns:dc=\"http://purl.org/dc/elements/1.1/\" office:version=\"1.3\"><office:meta><dc:title>Deck</dc:title>" + content + "</office:meta></office:document-meta>";
    }

    // Group A as strings, group B as typed values: a Boolean, a date without a zone, a float and a text with a site in braces.
    private static string TwoLabelsMeta()
    {
        return Meta(
            UserDefined("Project", "string", "Atlas")
            + UserDefined(Name(IdA, "Enabled"), "string", "true")
            + UserDefined(Name(IdA, "SetDate"), "string", "2021-03-04T05:06:07Z")
            + UserDefined(Name(IdA, "Method"), "string", "Privileged")
            + UserDefined(Name(IdA, "Name"), "string", "Confidential")
            + UserDefined(Name(IdA, "SiteId"), "string", SiteA)
            + UserDefined(Name(IdA, "ActionId"), "string", Action)
            + UserDefined(Name(IdA, "ContentBits"), "string", "5")
            + UserDefined(Name(IdB, "Enabled"), "boolean", "false")
            + UserDefined(Name(IdB, "SetDate"), "date", "2024-01-01T00:00:00")
            + UserDefined(Name(IdB, "Method"), "string", "Standard")
            + UserDefined(Name(IdB, "SiteId"), "string", "{" + SiteB + "}")
            + UserDefined(Name(IdB, "ContentBits"), "float", "10"));
    }

    private static byte[] Odf(string meta, string? contentEncryption = null, string? metaEncryption = null)
    {
        string manifest = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\">\n"
            + ManifestEntry("/", OdfPresentation)
            + ManifestEntry("content.xml", "text/xml", contentEncryption)
            + ManifestEntry("meta.xml", "text/xml", metaEncryption)
            + "</manifest:manifest>";
        const string Content = "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>";
        byte[] cipherBytes = [.. Enumerable.Range(0, 64).Select(static i => (byte)((i * 11) + 3))];
        var builder = new ZipBuilder();
        builder.Add("mimetype", Encoding.ASCII.GetBytes(OdfPresentation));
        builder.Add("META-INF/manifest.xml", Encoding.UTF8.GetBytes(manifest));
        builder.Add("content.xml", contentEncryption is null ? Encoding.ASCII.GetBytes(Content) : cipherBytes);
        builder.Add("meta.xml", metaEncryption is null ? Encoding.UTF8.GetBytes(meta) : cipherBytes);
        return builder.Build();
    }

    private static string ManifestEntry(string path, string mediaType, string? encryption = null)
    {
        string open = "<manifest:file-entry manifest:full-path=\"" + path + "\" manifest:media-type=\"" + mediaType + "\"";
        return encryption is null ? open + "/>\n" : open + " manifest:size=\"2048\">" + encryption + "</manifest:file-entry>\n";
    }

    private static IReadOnlyList<InspectedLabel> ReadMeta(string meta, Run run)
    {
        using var reader = XmlReader.Create(new StringReader(meta));
        return BinaryLabelMapper.ReadOdfMeta(reader, run.Scope);
    }

    // ---- PPT: the user-defined section ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ReadPpt_MapsTheGroupsOfTheUserDefinedSection_ToLabels_WithoutALabelPart()
    {
        using var run = new Run();

        IReadOnlyList<InspectedLabel> labels = BinaryLabelMapper.ReadPptStream(TwoLabels(), run.Scope);

        Assert.AreEqual(2, labels.Count);
        Assert.AreEqual(s_labelA, labels[0], "Seven string properties.");
        Assert.AreEqual(s_labelB, labels[1], "Boolean, FILETIME, text and integer values, a site in braces and capitals, and no name or action.");
        run.Sink.AssertNone();
    }

    [TestMethod]
    public void ReadPpt_ReadsTheGroupsOfAUnicodeSection()
    {
        using var run = new Run();
        byte[] stream = SummaryStream(
            section =>
            {
                section.Dictionary((2, Name(IdA, "Enabled")), (3, Name(IdA, "Name")), (4, Name(IdA, "SiteId")));
                section.Add(2, Typed.LpWStr("1")).Add(3, Typed.LpWStr("Vertraulich \u00FC\u4E2D")).Add(4, Typed.LpWStr(SiteA));
            },
            codePage: 1200);

        IReadOnlyList<InspectedLabel> labels = BinaryLabelMapper.ReadPptStream(stream, run.Scope);

        Assert.AreEqual(1, labels.Count);
        Assert.AreEqual(new InspectedLabel(s_idA, s_siteA, true, false, LabelAssignmentMethod.Standard, ContentMarkings.None, "Vertraulich \u00FC\u4E2D", null, null), labels[0]);
        run.Sink.AssertNone();
    }

    [TestMethod]
    public void ReadPpt_TakesNothingFromAGroupWithoutASite_AndReportsItOnce()
    {
        using var run = new Run();
        byte[] stream = SummaryStream(section =>
        {
            section.Dictionary(
                (2, Name(IdA, "Enabled")),
                (3, Name(IdA, "Name")),
                (4, Name("not-a-guid", "Enabled")),
                (5, Name(IdB, "Enabled")),
                (6, Name(IdB, "SiteId")),
                (7, Name(IdB, "Method")));
            section.Add(2, Typed.LpStr("true"))
                .Add(3, Typed.LpStr("No tenant"))
                .Add(4, Typed.LpStr("true"))
                .Add(5, Typed.LpStr("true"))
                .Add(6, Typed.LpStr(SiteB))
                .Add(7, Typed.LpStr("Sometimes"));
        });

        IReadOnlyList<InspectedLabel> labels = BinaryLabelMapper.ReadPptStream(stream, run.Scope);

        Assert.AreEqual(0, labels.Count, "A group without a site, one with a name that is no GUID and one with a method that is no method are not labels.");
        CollectionAssert.AreEqual(s_threeMalformed, run.Sink.Codes.ToArray());
    }

    [TestMethod]
    public void ReadPpt_ReadsNoLabel_FromAFileWithoutTheStream_OrWithAnEmptyOne()
    {
        using var run = new Run();

        Assert.AreEqual(0, BinaryLabelMapper.ReadPptStream(ReadOnlyMemory<byte>.Empty, run.Scope).Count);
        using var compound = CompoundFile.Open(new MemoryStream(Ppt(summary: null), writable: false), run.Scope);
        Assert.AreEqual(0, BinaryLabelMapper.ReadPpt(compound, run.Scope).Count);
        run.Sink.AssertNone();
    }

    [TestMethod]
    public void ReadPpt_ReadsTheStreamOfACompoundFile()
    {
        using var run = new Run();
        using var compound = CompoundFile.Open(new MemoryStream(Ppt(TwoLabels()), writable: false), run.Scope);

        IReadOnlyList<InspectedLabel> labels = BinaryLabelMapper.ReadPpt(compound, run.Scope);

        CollectionAssert.AreEqual(new[] { s_labelA, s_labelB }, labels.ToArray());
    }

    [TestMethod]
    public void ReadPpt_ToleratesCustomPropertiesThatAreNotLabels()
    {
        using var run = new Run();
        byte[] stream = SummaryStream(section =>
        {
            section.Dictionary((2, "MSIP_Label_"), (3, "msip_label_" + IdA + "_enabled"), (4, "MSIP_Label_" + IdA + "_Other"), (5, Name(IdA, "SiteId")));
            section.Add(2, Typed.LpStr("x")).Add(3, Typed.LpStr("TRUE")).Add(4, Typed.LpStr("y")).Add(5, Typed.LpStr(SiteA));
        });

        IReadOnlyList<InspectedLabel> labels = BinaryLabelMapper.ReadPptStream(stream, run.Scope);

        Assert.AreEqual(1, labels.Count, "The names are compared ignoring case; a name without an identifier or with another suffix is no property of a group.");
        Assert.IsTrue(labels[0].Enabled);
        run.Sink.AssertNone();
    }

    // ---- ODF: meta:user-defined -------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ReadOdfMeta_MapsTheUserDefinedProperties_ToLabels_ByTheirValueTypes()
    {
        using var run = new Run();

        IReadOnlyList<InspectedLabel> labels = ReadMeta(TwoLabelsMeta(), run);

        CollectionAssert.AreEqual(new[] { s_labelA, s_labelB }, labels.ToArray(), "The date without a zone is UTC, the float 10 reads as the content bits 10.");
        run.Sink.AssertNone();
    }

    [TestMethod]
    public void ReadOdfMeta_ReadsADateWithAnOffset_AndAValueTypeThatIsMissing()
    {
        using var run = new Run();
        string meta = Meta(
            UserDefined(Name(IdA, "SiteId"), string.Empty, SiteA)
            + UserDefined(Name(IdA, "Enabled"), string.Empty, "1")
            + UserDefined(Name(IdA, "SetDate"), "date", "2021-03-04T07:06:07+02:00")
            + UserDefined(Name(IdA, "ContentBits"), "percentage", "3")
            + UserDefined(Name(IdA, "Name"), "time", "PT1H"));

        IReadOnlyList<InspectedLabel> labels = ReadMeta(meta, run);

        Assert.AreEqual(1, labels.Count);
        Assert.AreEqual(
            new InspectedLabel(s_idA, s_siteA, true, false, LabelAssignmentMethod.Standard, ContentMarkings.Header | ContentMarkings.Footer, "PT1H", new DateTimeOffset(2021, 3, 4, 5, 6, 7, TimeSpan.Zero), null),
            labels[0]);
        run.Sink.AssertNone();
    }

    [TestMethod]
    public void ReadOdfMeta_SkipsPropertiesThatAreNotLabelsAndValuesThatAreNotOfTheirType()
    {
        using var run = new Run();
        string meta = Meta(
            UserDefined("Project", "string", "Atlas")
            + "<meta:keyword>MSIP_Label</meta:keyword>"
            + UserDefined(Name(IdA, "SiteId"), "string", SiteA)
            + UserDefined(Name(IdA, "Enabled"), "boolean", "perhaps")
            + UserDefined(Name(IdB, "SiteId"), "string", SiteB)
            + UserDefined(Name(IdB, "Enabled"), "boolean", "true")
            + UserDefined(Name(IdB, "Enabled"), "string", "false"));

        IReadOnlyList<InspectedLabel> labels = ReadMeta(meta, run);

        Assert.AreEqual(1, labels.Count, "Group A has an enabled flag that is no Boolean, so it is not a label.");
        Assert.AreEqual(s_idB, labels[0].Id);
        Assert.IsTrue(labels[0].Enabled, "The first property of a name is the property.");
        CollectionAssert.AreEqual(s_oneMalformed, run.Sink.Codes.ToArray());
    }

    [TestMethod]
    public void ReadOdfMeta_ReadsNothing_FromAPartThatIsNotAMetaPart_OrHasNoProperty()
    {
        using var run = new Run();

        Assert.AreEqual(0, ReadMeta("<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>", run).Count);
        Assert.AreEqual(0, ReadMeta(Meta(string.Empty), run).Count);
        Assert.AreEqual(0, ReadMeta("<office:document-meta xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>", run).Count);
        Assert.AreEqual(0, ReadMeta("<office:document-meta xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"><office:meta/></office:document-meta>", run).Count);
        run.Sink.AssertNone();
    }

    // ---- Inspect ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Inspect_ListsTheLabelsOfAPpt_WithoutReadingThePresentationStream()
    {
        using var run = new Run();
        string filler = new('x', 150_000);
        byte[] presentation = Encoding.ASCII.GetBytes(filler + Sentinel + filler);
        byte[] bytes = Ppt(TwoLabels(), powerPointDocument: presentation);
        byte[] needle = Encoding.ASCII.GetBytes(Sentinel);
        int offset = bytes.AsSpan().IndexOf(needle);
        Assert.IsTrue(offset > 0, "The stream is stored in a regular stream, so its text is visible in the bytes.");
        using var recording = new RecordingStream(bytes);

        SecurityInspection inspection = SecurityInspector.Inspect(recording, run.Scope, "deck.ppt", new EncryptionServices());

        Assert.AreEqual(true, inspection.HasSensitivityLabels);
        CollectionAssert.AreEqual(new[] { s_labelA, s_labelB }, inspection.Labels!.ToArray());
        Assert.IsFalse(inspection.IsEncrypted);
        Assert.IsFalse(recording.Touches(offset, needle.Length), "No byte of the presentation stream may be read.");
        Assert.IsTrue(recording.BytesRead < bytes.Length / 4, $"Inspect read {recording.BytesRead} of {bytes.Length} bytes; the presentation stream is most of them.");
        run.Sink.AssertNone();
    }

    [TestMethod]
    public void Inspect_ReportsAPptWithoutLabels_AndOneWithoutTheStream()
    {
        using var run = new Run();
        byte[] plain = SummaryStream(section =>
        {
            section.Dictionary((2, "Project"));
            section.Add(2, Typed.LpStr("Atlas"));
        });

        SecurityInspection none = run.Inspect(Ppt(plain), "deck.ppt");
        SecurityInspection missing = run.Inspect(Ppt(summary: null), "deck.ppt");

        Assert.AreEqual(false, none.HasSensitivityLabels);
        Assert.AreEqual(0, none.Labels!.Count);
        Assert.AreEqual(false, missing.HasSensitivityLabels);
        Assert.AreEqual(0, missing.Labels!.Count);
    }

    [TestMethod]
    public void Inspect_ListsTheLabelsOfAnEncryptedPpt_WhenItsPropertySetsAreNotEncrypted()
    {
        using var run = new Run();

        SecurityInspection open = run.Inspect(Ppt(TwoLabels(), EncryptedToken), "deck.ppt");
        SecurityInspection hidden = run.Inspect(Ppt(summary: null, EncryptedToken, encryptedSummary: true), "deck.ppt");

        Assert.IsTrue(open.IsEncrypted);
        Assert.IsTrue(open.PropertiesReadable);
        CollectionAssert.AreEqual(new[] { s_labelA, s_labelB }, open.Labels!.ToArray());
        Assert.IsFalse(hidden.PropertiesReadable);
        Assert.IsNull(hidden.HasSensitivityLabels, "The property sets are inside the EncryptedSummary stream.");
        Assert.IsNull(hidden.Labels);
    }

    [TestMethod]
    public void Inspect_ListsTheLabelsOfAnOdp_WithoutAPassword()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Odf(TwoLabelsMeta()));

        Assert.IsFalse(inspection.IsEncrypted);
        Assert.AreEqual(true, inspection.HasSensitivityLabels);
        CollectionAssert.AreEqual(new[] { s_labelA, s_labelB }, inspection.Labels!.ToArray());
        run.Sink.AssertNone();
    }

    [TestMethod]
    public void Inspect_ReportsAnOdpWithoutLabels()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Odf(Meta(UserDefined("Project", "string", "Atlas"))));

        Assert.AreEqual(false, inspection.HasSensitivityLabels);
        Assert.AreEqual(0, inspection.Labels!.Count);
    }

    [TestMethod]
    public void Inspect_ListsTheLabelsOfAnEncryptedOdp_WhenItsMetaEntryIsNotEncrypted()
    {
        using var run = new Run();

        SecurityInspection open = run.Inspect(Odf(TwoLabelsMeta(), contentEncryption: AesOdf));
        SecurityInspection hidden = run.Inspect(Odf(TwoLabelsMeta(), contentEncryption: AesOdf, metaEncryption: AesOdf));

        Assert.IsTrue(open.IsEncrypted);
        CollectionAssert.AreEqual(new[] { s_labelA, s_labelB }, open.Labels!.ToArray());
        Assert.IsFalse(hidden.PropertiesReadable);
        Assert.IsNull(hidden.HasSensitivityLabels);
        Assert.IsNull(hidden.Labels);
    }

    [TestMethod]
    public void Inspect_ReportsAnOdpWhoseMetaIsNotWellFormed_WithNoLabelsAndPS2103()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Odf(TwoLabelsMeta().Replace("</office:meta>", "</office:oops>", StringComparison.Ordinal)));

        Assert.AreEqual(false, inspection.HasSensitivityLabels);
        Assert.AreEqual(0, inspection.Labels!.Count);
        CollectionAssert.AreEqual(s_unreadable, run.Sink.Codes.ToArray());
    }

    // ---- load and save ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Apply_GivesTheLabelsOfTheGroups_ToTheSettingsOfALoad()
    {
        using var run = new Run();
        var properties = new DocumentProperties();
        _ = properties.Custom.Set(Name(IdA, "SiteId"), PropertyValue.From(SiteA));
        _ = properties.Custom.Set(Name(IdA, "Enabled"), PropertyValue.From("true"));
        _ = properties.Custom.Set(Name(IdA, "Name"), PropertyValue.From("Confidential"));
        var settings = new SecuritySettings();

        MsipReadResult result = BinaryLabelMapper.Apply(settings, properties.Custom, run.Scope.Diagnostics);

        Assert.AreEqual(new MsipReadResult(Created: 1, Merged: 1, Malformed: 0), result);
        SensitivityLabel label = settings.SensitivityLabels.Single();
        Assert.AreEqual(s_idA, label.Id);
        Assert.AreEqual(s_siteA, label.SiteId);
        Assert.IsTrue(label.Enabled);
        Assert.AreEqual("Confidential", label.Name);
        Assert.AreEqual(3, properties.Custom.Count, "The properties stay as they were read.");
    }

    [TestMethod]
    public void PrepareSave_WritesTheSevenProperties_WhateverTheOptionsOfTheOoxmlSaveSay()
    {
        var settings = new SecuritySettings();
        SensitivityLabel label = settings.SensitivityLabels.AddLoaded(s_idA, s_siteA, enabled: true, removed: false, LabelAssignmentMethod.Privileged, ContentMarkings.Header | ContentMarkings.Watermark)!;
        label.Name = "Confidential";
        label.SetDate = new DateTimeOffset(2021, 3, 4, 5, 6, 7, TimeSpan.Zero);
        label.ActionId = s_action;
        var properties = new DocumentProperties();

        bool changed = BinaryLabelMapper.PrepareSave(settings, properties.Custom);
        bool again = BinaryLabelMapper.PrepareSave(settings, properties.Custom);

        Assert.IsTrue(changed);
        Assert.IsFalse(again, "Writing the same labels again changes nothing.");
        string[] expected =
        [
            Name(IdA, "Enabled") + "=true",
            Name(IdA, "SetDate") + "=2021-03-04T05:06:07Z",
            Name(IdA, "Method") + "=Privileged",
            Name(IdA, "Name") + "=Confidential",
            Name(IdA, "SiteId") + "=" + SiteA,
            Name(IdA, "ActionId") + "=" + Action,
            Name(IdA, "ContentBits") + "=5",
        ];
        string[] actual = [.. properties.Custom.Select(static p => p.Name + "=" + (p.Value.TryGet(out string? text) ? text : "(not a string)"))];
        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void PrepareSave_RemovesThePropertiesOfALabelThatWasRemoved()
    {
        using var run = new Run();
        var settings = new SecuritySettings();
        var properties = new DocumentProperties();
        _ = properties.Custom.Set(Name(IdA, "SiteId"), PropertyValue.From(SiteA));
        _ = properties.Custom.Set(Name(IdA, "Enabled"), PropertyValue.From("true"));
        _ = properties.Custom.Set("Project", PropertyValue.From("Atlas"));
        _ = BinaryLabelMapper.Apply(settings, properties.Custom, run.Scope.Diagnostics);
        settings.SensitivityLabels.Single().Removed = true;

        bool changed = BinaryLabelMapper.PrepareSave(settings, properties.Custom);

        Assert.IsTrue(changed);
        CollectionAssert.AreEqual(s_project, properties.Custom.Select(static p => p.Name).ToArray());
    }

    [TestMethod]
    public void RoundTrip_ThroughThePptWriterAndReader_KeepsTheLabels()
    {
        using var run = new Run();
        var settings = new SecuritySettings();
        SensitivityLabel first = settings.SensitivityLabels.AddLoaded(s_idA, s_siteA, enabled: true, removed: false, LabelAssignmentMethod.Privileged, ContentMarkings.Header | ContentMarkings.Watermark)!;
        first.Name = "Confidential";
        first.SetDate = new DateTimeOffset(2021, 3, 4, 5, 6, 7, TimeSpan.Zero);
        first.ActionId = s_action;
        _ = settings.SensitivityLabels.AddLoaded(s_idB, s_siteB, enabled: false, removed: false, LabelAssignmentMethod.Standard, ContentMarkings.Footer);
        var properties = new DocumentProperties();
        _ = BinaryLabelMapper.PrepareSave(settings, properties.Custom);

        byte[] stream = SourcePropertySetBuilder.Build(properties, 1252, writeThumbnail: false, thumbnail: null, run.Scope.Diagnostics).DocumentSummaryInformation;
        IReadOnlyList<InspectedLabel> labels = BinaryLabelMapper.ReadPptStream(stream, run.Scope);

        Assert.AreEqual(2, labels.Count);
        Assert.AreEqual(s_labelA, labels[0]);
        Assert.AreEqual(new InspectedLabel(s_idB, s_siteB, false, false, LabelAssignmentMethod.Standard, ContentMarkings.Footer, null, null, null), labels[1]);
        run.Sink.AssertNone();
    }

    [TestMethod]
    public void RoundTrip_ThroughTheOdfWriterAndReader_KeepsTheLabels()
    {
        using var run = new Run();
        var settings = new SecuritySettings();
        SensitivityLabel first = settings.SensitivityLabels.AddLoaded(s_idA, s_siteA, enabled: true, removed: false, LabelAssignmentMethod.Privileged, ContentMarkings.Header | ContentMarkings.Watermark)!;
        first.Name = "Confidential";
        first.SetDate = new DateTimeOffset(2021, 3, 4, 5, 6, 7, TimeSpan.Zero);
        first.ActionId = s_action;
        _ = settings.SensitivityLabels.AddLoaded(s_idB, s_siteB, enabled: false, removed: false, LabelAssignmentMethod.Standard, ContentMarkings.Footer);
        var properties = new DocumentProperties();
        _ = BinaryLabelMapper.PrepareSave(settings, properties.Custom);
        var profile = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip);
        using var buffer = new MemoryStream();
        OdfXmlPartWriter.Write(buffer, OdfRootKind.Meta, profile.Version, xml => OdfMetaWriter.Write(xml, properties, profile, run.Scope), run.Scope);

        using var reader = XmlReader.Create(new MemoryStream(buffer.ToArray(), writable: false));
        IReadOnlyList<InspectedLabel> labels = BinaryLabelMapper.ReadOdfMeta(reader, run.Scope);

        Assert.AreEqual(2, labels.Count);
        Assert.AreEqual(s_labelA, labels[0]);
        Assert.AreEqual(new InspectedLabel(s_idB, s_siteB, false, false, LabelAssignmentMethod.Standard, ContentMarkings.Footer, null, null, null), labels[1]);
        run.Sink.AssertNone();
    }

    // A stream that remembers which bytes were read.
    private sealed class RecordingStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        public List<(long Start, int Count)> Reads { get; } = [];

        // The number of different bytes that were read: the container is searched from both ends more than once, and a repeated read of the directory is no more of the file.
        public long BytesRead
        {
            get
            {
                long total = 0;
                long end = 0;
                foreach ((long start, int count) in Reads.Where(static read => read.Count > 0).OrderBy(static read => read.Start))
                {
                    long from = Math.Max(start, end);
                    long to = start + count;
                    if (to > from)
                    {
                        total += to - from;
                        end = to;
                    }
                }

                return total;
            }
        }

        public bool Touches(long offset, int length)
        {
            return Reads.Any(read => read.Start < offset + length && offset < read.Start + read.Count);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            long start = Position;
            int read = base.Read(buffer, offset, count);
            Reads.Add((start, read));
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            long start = Position;
            int read = base.Read(buffer);
            Reads.Add((start, read));
            return read;
        }

        public override int ReadByte()
        {
            long start = Position;
            int value = base.ReadByte();
            if (value >= 0)
            {
                Reads.Add((start, 1));
            }

            return value;
        }
    }
}
