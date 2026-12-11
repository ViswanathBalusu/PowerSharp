// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Testing.Tests.Builders;

/// <summary>
/// Tests of <see cref="OpcBuilder"/>, <see cref="FlatOpcBuilder"/> and <see cref="OdfBuilder"/> (T36.21.02). Output is read back
/// independently with <c>ZipArchive</c> and <c>System.Xml.Linq</c> (System.IO.Packaging is not on the dependency allow-list),
/// and each omit or corrupt switch is compared with a valid baseline so that it must change exactly one thing.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-320")]
[Requirement("FR-TST-324")]
public sealed class OpcBuilderTests
{
    private const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string RelsType = "application/vnd.openxmlformats-package.relationships+xml";
    private const string DocumentRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string SlideRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    private const string ImageRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string HyperlinkRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    private const string PresentationXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:sldIdLst/></p:presentation>";
    private const string SlideXml = "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld/></p:sld>";
    private const string ContentTypesItem = "[Content_Types].xml";

    private static readonly XNamespace s_relationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace s_contentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";
    private static readonly XNamespace s_pkg = "http://schemas.microsoft.com/office/2006/xmlPackage";
    private static readonly XNamespace s_manifest = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";
    private static readonly string[] s_relationshipAttributes = ["Id", "Type", "Target", "TargetMode"];
    private static readonly byte[] s_image = [.. Enumerable.Range(0, 200).Select(static i => (byte)i)];

    // ---- Fixtures and independent readers ----

    private static T Populate<T>(T builder)
        where T : OpcPackageBuilder<T>
    {
        builder.AddPackageRelationship(DocumentRel, "ppt/presentation.xml");
        OpcPart presentation = new("/ppt/presentation.xml", PresentationType, PresentationXml);
        presentation.AddRelationship(SlideRel, "slides/slide1.xml");
        presentation.AddRelationship(HyperlinkRel, "https://example.com/?a=1&b=2", OpcTargetMode.External);
        OpcPart slide = new("/ppt/slides/slide1.xml", SlideType, SlideXml);
        slide.AddRelationship(ImageRel, "../media/image1.png");
        OpcPart image = new("/ppt/media/image1.png", "image/png", s_image) { Registration = OpcContentTypeRegistration.Default };
        return builder.AddPart(presentation).AddPart(slide).AddPart(image);
    }

    private static OpcBuilder CreateOpc()
    {
        return Populate(new OpcBuilder());
    }

    private static FlatOpcBuilder CreateFlat()
    {
        return Populate(new FlatOpcBuilder());
    }

    private static OpcPart PartOf<T>(OpcPackageBuilder<T> builder, string partName)
        where T : OpcPackageBuilder<T>
    {
        return builder.Parts.Single(p => p.PartName == partName);
    }

    private static List<(string Name, byte[] Data)> ReadItems(byte[] zip)
    {
        using ZipArchive archive = new(new MemoryStream(zip), ZipArchiveMode.Read);
        List<(string, byte[])> items = [];
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            using Stream stream = entry.Open();
            using MemoryStream copy = new();
            stream.CopyTo(copy);
            items.Add((entry.FullName, copy.ToArray()));
        }

        return items;
    }

    private static string[] Names(byte[] zip)
    {
        return [.. ReadItems(zip).Select(static i => i.Name)];
    }

    private static byte[] Item(byte[] zip, string name)
    {
        return ReadItems(zip).Single(i => i.Name == name).Data;
    }

    private static XDocument Xml(byte[] bytes)
    {
        return XDocument.Parse(Encoding.UTF8.GetString(bytes));
    }

    /// <summary>Lists what differs between two ZIP packages by item name: added, removed, changed or a different count of items with one name.</summary>
    private static string[] Diff(byte[] baseline, byte[] mutated)
    {
        Dictionary<string, List<string>> a = Group(baseline);
        Dictionary<string, List<string>> b = Group(mutated);
        List<string> result = [];
        foreach (string name in a.Keys.Union(b.Keys).Order(StringComparer.Ordinal))
        {
            List<string> left = a.GetValueOrDefault(name) ?? [];
            List<string> right = b.GetValueOrDefault(name) ?? [];
            if (left.Count == 0)
            {
                result.Add("added:" + name);
            }
            else if (right.Count == 0)
            {
                result.Add("removed:" + name);
            }
            else if (left.Count != right.Count)
            {
                result.Add("count:" + name + ":" + right.Count);
            }
            else if (!left.SequenceEqual(right))
            {
                result.Add("changed:" + name);
            }
        }

        return [.. result];

        static Dictionary<string, List<string>> Group(byte[] zip)
        {
            Dictionary<string, List<string>> groups = new(StringComparer.Ordinal);
            foreach ((string name, byte[] data) in ReadItems(zip))
            {
                if (!groups.TryGetValue(name, out List<string>? list))
                {
                    groups[name] = list = [];
                }

                list.Add(Convert.ToHexString(data));
            }

            return groups;
        }
    }

    private static string[] ContentTypes(byte[] zip)
    {
        return [.. Xml(Item(zip, ContentTypesItem)).Root!.Elements().Select(static e =>
            e.Name.LocalName + ":" + (e.Attribute("Extension") ?? e.Attribute("PartName"))?.Value + "=" + e.Attribute("ContentType")?.Value)];
    }

    private static string[] Relationships(byte[] zip, string item)
    {
        return [.. Xml(Item(zip, item)).Root!.Elements(s_relationships + "Relationship").Select(static e =>
            string.Join('|', s_relationshipAttributes.Select(n => (string?)e.Attribute(n) ?? "<none>")))];
    }

    private static string Resolve(string sourcePartName, string target)
    {
        return Uri.UnescapeDataString(new Uri(new Uri("http://package" + sourcePartName), target).AbsolutePath);
    }

    private static string[] DanglingTargets(byte[] zip)
    {
        List<(string Name, byte[] Data)> items = ReadItems(zip);
        HashSet<string> parts = [.. items.Select(static i => "/" + i.Name)];
        List<string> dangling = [];
        foreach ((string name, byte[] data) in items.Where(static i => i.Name.EndsWith(".rels", StringComparison.Ordinal)))
        {
            string source = name == "_rels/.rels" ? "/" : "/" + name.Replace("_rels/", string.Empty, StringComparison.Ordinal)[..^5];
            foreach (XElement relationship in Xml(data).Root!.Elements(s_relationships + "Relationship"))
            {
                if ((string?)relationship.Attribute("TargetMode") != "External"
                    && !parts.Contains(Resolve(source, (string)relationship.Attribute("Target")!)))
                {
                    dangling.Add(Resolve(source, (string)relationship.Attribute("Target")!));
                }
            }
        }

        return [.. dangling];
    }

    private static ushort U16(byte[] bytes, long offset)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)offset));
    }

    private static uint U32(byte[] bytes, long offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan((int)offset));
    }

    private static string[] Without(IEnumerable<string> source, string element)
    {
        return [.. source.Where(e => e != element)];
    }

    private static string[] Replace(IEnumerable<string> source, string oldValue, string newValue)
    {
        return [.. source.Select(e => e == oldValue ? newValue : e)];
    }

    private static void AreSequencesEqual(IEnumerable<string> expected, IEnumerable<string> actual)
    {
        CollectionAssert.AreEqual(expected.ToArray(), actual.ToArray());
    }

    // ================= OPC (ZIP) =================

    [TestMethod]
    public void Opc_Default_WritesTheItemsInAFixedOrder()
    {
        byte[] zip = CreateOpc().Build();

        AreSequencesEqual(
            [
                "[Content_Types].xml",
                "_rels/.rels",
                "ppt/presentation.xml",
                "ppt/_rels/presentation.xml.rels",
                "ppt/slides/slide1.xml",
                "ppt/slides/_rels/slide1.xml.rels",
                "ppt/media/image1.png",
            ],
            Names(zip));
    }

    [TestMethod]
    public void Opc_Default_ContentTypesListDefaultsThenOverrides()
    {
        AreSequencesEqual(
            [
                "Default:rels=" + RelsType,
                "Default:png=image/png",
                "Override:/ppt/presentation.xml=" + PresentationType,
                "Override:/ppt/slides/slide1.xml=" + SlideType,
            ],
            ContentTypes(CreateOpc().Build()));
    }

    [TestMethod]
    public void Opc_Default_ContentTypesUseTheOpcNamespaceAndNoByteOrderMark()
    {
        byte[] item = Item(CreateOpc().Build(), ContentTypesItem);

        Assert.AreEqual((byte)'<', item[0]);
        Assert.AreEqual(s_contentTypes + "Types", Xml(item).Root!.Name);
        Assert.IsTrue(Encoding.UTF8.GetString(item).StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Opc_Default_PackageRelationshipsAreInTheRootRelsPart()
    {
        AreSequencesEqual(["rId1|" + DocumentRel + "|ppt/presentation.xml|<none>"], Relationships(CreateOpc().Build(), "_rels/.rels"));
    }

    [TestMethod]
    public void Opc_Default_PartRelationshipsGetPositionalIdsAndExternalTargetMode()
    {
        AreSequencesEqual(
            [
                "rId1|" + SlideRel + "|slides/slide1.xml|<none>",
                "rId2|" + HyperlinkRel + "|https://example.com/?a=1&b=2|External",
            ],
            Relationships(CreateOpc().Build(), "ppt/_rels/presentation.xml.rels"));
    }

    [TestMethod]
    public void Opc_Default_PartContentIsWrittenByteForByte()
    {
        byte[] zip = CreateOpc().Build();

        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(PresentationXml), Item(zip, "ppt/presentation.xml"));
        CollectionAssert.AreEqual(s_image, Item(zip, "ppt/media/image1.png"));
    }

    [TestMethod]
    public void Opc_Default_EveryInternalRelationshipTargetsAnExistingPart()
    {
        Assert.IsEmpty(DanglingTargets(CreateOpc().Build()));
    }

    [TestMethod]
    public void Opc_Default_ItemsAreStoredWithTheFixedTimestamp()
    {
        ZipLayout layout = CreateOpc().BuildLayout();
        byte[] zip = layout.ToArray();

        foreach (ZipEntryLayout entry in layout.Entries)
        {
            Assert.AreEqual(0, U16(zip, entry.LocalHeaderOffset + 8), "method");
            Assert.AreEqual(0x0021, U16(zip, entry.LocalHeaderOffset + 12), "DOS date");
        }

        using ZipArchive archive = new(new MemoryStream(zip), ZipArchiveMode.Read);
        Assert.IsTrue(archive.Entries.All(static e => e.LastWriteTime.DateTime == new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Unspecified)));
    }

    [TestMethod]
    public void Opc_Build_IsByteIdenticalAcrossBuildersAndCalls()
    {
        OpcBuilder builder = CreateOpc();

        CollectionAssert.AreEqual(builder.Build(), builder.Build());
        CollectionAssert.AreEqual(builder.Build(), CreateOpc().Build());
    }

    [TestMethod]
    public void Opc_Build_MatchesAHandWrittenArchiveOfTheSameContent()
    {
        OpcBuilder builder = new();
        builder.AddPart("/a.xml", "text/xml", "<a/>");

        ZipBuilder expected = new();
        expected.Add(ContentTypesItem, Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\" /><Override PartName=\"/a.xml\" ContentType=\"text/xml\" /></Types>"));
        expected.Add("_rels/.rels", Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\" />"));
        expected.Add("a.xml", "<a/>"u8.ToArray());

        CollectionAssert.AreEqual(expected.Build(), builder.Build());
    }

    [TestMethod]
    public void Opc_AddPart_StringXmlIsKeptVerbatimAndBytesAreKept()
    {
        OpcPart xml = new("/a.xml", "text/xml", "<a>é</a>");
        OpcPart bytes = new("/b.bin", "application/octet-stream", [1, 2, 3]);

        Assert.AreEqual("<a>é</a>", xml.Xml);
        CollectionAssert.AreEqual(new byte[] { 0x3C, 0x61, 0x3E, 0xC3, 0xA9, 0x3C, 0x2F, 0x61, 0x3E }, xml.Data);
        Assert.IsNull(bytes.Xml);
    }

    [TestMethod]
    public void Opc_DefaultRegistration_WritesOneDefaultForAnExtensionShared()
    {
        OpcBuilder builder = new();
        builder.AddPart(new OpcPart("/m/a.png", "image/png", [1]) { Registration = OpcContentTypeRegistration.Default });
        builder.AddPart(new OpcPart("/m/b.PNG", "image/png", [2]) { Registration = OpcContentTypeRegistration.Default });

        AreSequencesEqual(["Default:rels=" + RelsType, "Default:png=image/png"], ContentTypes(builder.Build()));
    }

    [TestMethod]
    public void Opc_DefaultRegistration_WithADifferentTypeForTheSameExtensionThrows()
    {
        OpcBuilder builder = new();
        builder.AddPart(new OpcPart("/m/a.png", "image/png", [1]) { Registration = OpcContentTypeRegistration.Default });
        builder.AddPart(new OpcPart("/m/b.png", "image/x-other", [2]) { Registration = OpcContentTypeRegistration.Default });

        _ = Assert.Throws<InvalidOperationException>(() => builder.Build());
    }

    [TestMethod]
    public void Opc_DefaultRegistration_WithoutAnExtensionThrows()
    {
        OpcBuilder builder = new();
        builder.AddPart(new OpcPart("/m/noext", "image/png", [1]) { Registration = OpcContentTypeRegistration.Default });

        _ = Assert.Throws<InvalidOperationException>(() => builder.Build());
    }

    [TestMethod]
    public void Opc_DefaultRegistration_SkipsTheEntryWhenAnExtraDefaultCoversTheExtension()
    {
        OpcBuilder builder = new();
        builder.ExtraContentTypeEntries.Add(OpcContentTypeEntry.ForExtension("png", "image/png"));
        builder.AddPart(new OpcPart("/m/a.png", "image/png", [1]) { Registration = OpcContentTypeRegistration.Default });

        AreSequencesEqual(["Default:rels=" + RelsType, "Default:png=image/png"], ContentTypes(builder.Build()));
    }

    [TestMethod]
    [DataRow("/ppt/presentation.xml", "/ppt/_rels/presentation.xml.rels")]
    [DataRow("/a.xml", "/_rels/a.xml.rels")]
    [DataRow("/_rels/.rels", "/_rels/_rels/.rels.rels")]
    public void Opc_GetRelationshipsPartName_FollowsTheOpcConvention(string partName, string expected)
    {
        Assert.AreEqual(expected, OpcPart.GetRelationshipsPartName(partName));
    }

    // ---- OPC switches: content types ----

    [TestMethod]
    public void Opc_OmitContentTypes_RemovesOnlyTheContentTypesItem()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        builder.OmitContentTypes = true;

        AreSequencesEqual(["removed:" + ContentTypesItem], Diff(baseline, builder.Build()));
    }

    [TestMethod]
    public void Opc_ContentTypesLast_MovesOnlyTheItem()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        builder.ContentTypesLast = true;
        byte[] zip = builder.Build();

        Assert.IsEmpty(Diff(baseline, zip));
        AreSequencesEqual(Names(baseline).Skip(1).Append(ContentTypesItem), Names(zip));
    }

    [TestMethod]
    public void Opc_ContentTypesItemName_BuildsAWronglyNamedStream()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        builder.ContentTypesItemName = "[content_types].xml";

        AreSequencesEqual(["removed:" + ContentTypesItem, "added:[content_types].xml"], Diff(baseline, builder.Build()));
        CollectionAssert.AreEqual(Item(baseline, ContentTypesItem), Item(builder.Build(), "[content_types].xml"));
    }

    [TestMethod]
    public void Opc_ContentTypesNamespaceOverride_ChangesOnlyTheContentTypesNamespace()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        builder.ContentTypesNamespaceOverride = "urn:wrong";
        byte[] zip = builder.Build();

        AreSequencesEqual(["changed:" + ContentTypesItem], Diff(baseline, zip));
        Assert.AreEqual((XNamespace)"urn:wrong" + "Types", Xml(Item(zip, ContentTypesItem)).Root!.Name);
        Assert.IsTrue(Xml(Item(zip, ContentTypesItem)).Root!.Elements().All(static e => e.Name.NamespaceName == "urn:wrong"));
    }

    [TestMethod]
    public void Opc_RegistrationNone_OmitsExactlyThatOverride()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        PartOf(builder, "/ppt/slides/slide1.xml").Registration = OpcContentTypeRegistration.None;
        byte[] zip = builder.Build();

        AreSequencesEqual(["changed:" + ContentTypesItem], Diff(baseline, zip));
        AreSequencesEqual(Without(ContentTypes(baseline), "Override:/ppt/slides/slide1.xml=" + SlideType), ContentTypes(zip));
    }

    [TestMethod]
    public void Opc_RegistrationNone_OnADefaultPartOmitsTheDefault()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        PartOf(builder, "/ppt/media/image1.png").Registration = OpcContentTypeRegistration.None;

        AreSequencesEqual(Without(ContentTypes(baseline), "Default:png=image/png"), ContentTypes(builder.Build()));
        AreSequencesEqual(["changed:" + ContentTypesItem], Diff(baseline, builder.Build()));
    }

    [TestMethod]
    public void Opc_DuplicateContentTypeEntry_WritesTheOverrideTwice()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        PartOf(builder, "/ppt/presentation.xml").DuplicateContentTypeEntry = true;
        byte[] zip = builder.Build();

        AreSequencesEqual(["changed:" + ContentTypesItem], Diff(baseline, zip));
        Assert.AreEqual(2, ContentTypes(zip).Count(static e => e.StartsWith("Override:/ppt/presentation.xml=", StringComparison.Ordinal)));
        Assert.HasCount(ContentTypes(baseline).Length + 1, ContentTypes(zip));
    }

    [TestMethod]
    public void Opc_DuplicateContentTypeEntry_OnADefaultPartWritesTheDefaultTwice()
    {
        OpcBuilder builder = CreateOpc();
        PartOf(builder, "/ppt/media/image1.png").DuplicateContentTypeEntry = true;

        Assert.AreEqual(2, ContentTypes(builder.Build()).Count(static e => e == "Default:png=image/png"));
    }

    [TestMethod]
    public void Opc_DeclaredContentType_WritesAWrongTypeAndLeavesThePartAlone()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        PartOf(builder, "/ppt/slides/slide1.xml").DeclaredContentType = "text/plain";
        byte[] zip = builder.Build();

        AreSequencesEqual(["changed:" + ContentTypesItem], Diff(baseline, zip));
        AreSequencesEqual(Replace(ContentTypes(baseline), "Override:/ppt/slides/slide1.xml=" + SlideType, "Override:/ppt/slides/slide1.xml=text/plain"), ContentTypes(zip));
    }

    [TestMethod]
    public void Opc_RelationshipsContentType_NullOmitsTheRelsDefaultOnly()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        builder.RelationshipsContentType = null;
        byte[] zip = builder.Build();

        AreSequencesEqual(["changed:" + ContentTypesItem], Diff(baseline, zip));
        AreSequencesEqual(Without(ContentTypes(baseline), "Default:rels=" + RelsType), ContentTypes(zip));
    }

    [TestMethod]
    public void Opc_RelationshipsContentType_AnotherValueDeclaresAWrongType()
    {
        OpcBuilder builder = CreateOpc();
        builder.RelationshipsContentType = "application/xml";

        AreSequencesEqual(Replace(ContentTypes(CreateOpc().Build()), "Default:rels=" + RelsType, "Default:rels=application/xml"), ContentTypes(builder.Build()));
    }

    [TestMethod]
    public void Opc_ExtraContentTypeEntries_AreAppendedVerbatim()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        builder.ExtraContentTypeEntries.Add(OpcContentTypeEntry.ForExtension("jpg", "image/jpeg"));
        builder.ExtraContentTypeEntries.Add(OpcContentTypeEntry.ForExtension("jpg", "image/jpeg"));
        builder.ExtraContentTypeEntries.Add(OpcContentTypeEntry.ForPart("/ppt/missing.xml", SlideType));
        byte[] zip = builder.Build();

        AreSequencesEqual(["changed:" + ContentTypesItem], Diff(baseline, zip));
        AreSequencesEqual(
            ContentTypes(baseline).Concat(["Default:jpg=image/jpeg", "Default:jpg=image/jpeg", "Override:/ppt/missing.xml=" + SlideType]),
            ContentTypes(zip));
    }

    // ---- OPC switches: relationships ----

    [TestMethod]
    public void Opc_OmitPackageRelationships_RemovesOnlyTheRootRelsItem()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        builder.OmitPackageRelationships = true;

        AreSequencesEqual(["removed:_rels/.rels"], Diff(baseline, builder.Build()));
    }

    [TestMethod]
    public void Opc_PackageRelationshipsNameOverride_MisplacesTheRootRels()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        builder.PackageRelationshipsNameOverride = "_rels/.RELS";

        AreSequencesEqual(["added:_rels/.RELS", "removed:_rels/.rels"], Diff(baseline, builder.Build()));
    }

    [TestMethod]
    public void Opc_OmitRelationshipsPart_RemovesOnlyThatPartsRelsItem()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        PartOf(builder, "/ppt/slides/slide1.xml").OmitRelationshipsPart = true;

        AreSequencesEqual(["removed:ppt/slides/_rels/slide1.xml.rels"], Diff(baseline, builder.Build()));
    }

    [TestMethod]
    public void Opc_RelationshipsItemNameOverride_MisplacesThatRelsItem()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        PartOf(builder, "/ppt/slides/slide1.xml").RelationshipsItemNameOverride = "ppt/slides/slide1.xml.rels";

        AreSequencesEqual(["removed:ppt/slides/_rels/slide1.xml.rels", "added:ppt/slides/slide1.xml.rels"], Diff(baseline, builder.Build()));
    }

    [TestMethod]
    public void Opc_OmitPartItem_DanglesTheRelationshipAndKeepsTheDeclarations()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        PartOf(builder, "/ppt/media/image1.png").OmitPartItem = true;
        byte[] zip = builder.Build();

        AreSequencesEqual(["removed:ppt/media/image1.png"], Diff(baseline, zip));
        AreSequencesEqual(["/ppt/media/image1.png"], DanglingTargets(zip));
        AreSequencesEqual(ContentTypes(baseline), ContentTypes(zip));
    }

    [TestMethod]
    public void Opc_LiteralRelationshipTarget_CanPointAtAMissingPart()
    {
        OpcBuilder builder = CreateOpc();
        PartOf(builder, "/ppt/slides/slide1.xml").AddRelationship(ImageRel, "../media/missing.png");

        AreSequencesEqual(["/ppt/media/missing.png"], DanglingTargets(builder.Build()));
    }

    [TestMethod]
    public void Opc_TargetModeText_WritesAnyValueVerbatim()
    {
        OpcBuilder builder = new();
        builder.PackageRelationships.Add(new OpcRelationship(HyperlinkRel, "https://example.com/") { TargetModeText = "Remote" });
        builder.PackageRelationships.Add(new OpcRelationship(HyperlinkRel, "https://example.com/") { TargetModeText = "external" });
        builder.PackageRelationships.Add(new OpcRelationship(HyperlinkRel, "x.xml") { TargetModeText = "Internal" });
        builder.PackageRelationships.Add(new OpcRelationship(HyperlinkRel, "y.xml") { TargetMode = OpcTargetMode.Internal });
        builder.PackageRelationships.Add(new OpcRelationship(HyperlinkRel, "z.xml") { TargetMode = OpcTargetMode.External });

        AreSequencesEqual(
            [
                "rId1|" + HyperlinkRel + "|https://example.com/|Remote",
                "rId2|" + HyperlinkRel + "|https://example.com/|external",
                "rId3|" + HyperlinkRel + "|x.xml|Internal",
                "rId4|" + HyperlinkRel + "|y.xml|<none>",
                "rId5|" + HyperlinkRel + "|z.xml|External",
            ],
            Relationships(builder.Build(), "_rels/.rels"));
    }

    [TestMethod]
    public void Opc_RelationshipOmitSwitches_RemoveExactlyOneAttribute()
    {
        OpcBuilder builder = new();
        builder.PackageRelationships.Add(new OpcRelationship(DocumentRel, "a.xml") { OmitId = true });
        builder.PackageRelationships.Add(new OpcRelationship(DocumentRel, "b.xml") { OmitType = true });
        builder.PackageRelationships.Add(new OpcRelationship(DocumentRel, "c.xml") { OmitTarget = true });

        AreSequencesEqual(
            [
                "<none>|" + DocumentRel + "|a.xml|<none>",
                "rId2|<none>|b.xml|<none>",
                "rId3|" + DocumentRel + "|<none>|<none>",
            ],
            Relationships(builder.Build(), "_rels/.rels"));
    }

    [TestMethod]
    public void Opc_ExplicitRelationshipIds_CanRepeat()
    {
        OpcBuilder builder = new();
        builder.AddPackageRelationship(DocumentRel, "a.xml", id: "rIdX");
        builder.AddPackageRelationship(DocumentRel, "b.xml", id: "rIdX");

        AreSequencesEqual(
            ["rIdX|" + DocumentRel + "|a.xml|<none>", "rIdX|" + DocumentRel + "|b.xml|<none>"],
            Relationships(builder.Build(), "_rels/.rels"));
    }

    [TestMethod]
    public void Opc_RelationshipAttributes_AreEscaped()
    {
        OpcBuilder builder = new();
        builder.AddPackageRelationship(HyperlinkRel, "https://e.com/?q=\"a\"&r=<b>", OpcTargetMode.External);

        AreSequencesEqual(["rId1|" + HyperlinkRel + "|https://e.com/?q=\"a\"&r=<b>|External"], Relationships(builder.Build(), "_rels/.rels"));
    }

    // ---- OPC switches: parts and ZIP ----

    [TestMethod]
    public void Opc_ItemNameOverride_WritesThePartUnderAnotherName()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        PartOf(builder, "/ppt/slides/slide1.xml").ItemNameOverride = "PPT/Slides/slide1.xml";
        byte[] zip = builder.Build();

        AreSequencesEqual(["added:PPT/Slides/slide1.xml", "removed:ppt/slides/slide1.xml"], Diff(baseline, zip));
        AreSequencesEqual(ContentTypes(baseline), ContentTypes(zip));
    }

    [TestMethod]
    public void Opc_ItemNameOverride_CanHaveABackslash()
    {
        OpcBuilder builder = CreateOpc();
        PartOf(builder, "/ppt/slides/slide1.xml").ItemNameOverride = "ppt\\slides\\slide1.xml";

        CollectionAssert.Contains(Names(builder.Build()), "ppt\\slides\\slide1.xml");
    }

    [TestMethod]
    public void Opc_DuplicatePart_WritesTwoItemsWithOneName()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        PartOf(builder, "/ppt/slides/slide1.xml").DuplicatePart = true;
        byte[] zip = builder.Build();

        AreSequencesEqual(["count:ppt/slides/slide1.xml:2"], Diff(baseline, zip));
        Assert.AreEqual(2, Names(zip).Count(static n => n == "ppt/slides/slide1.xml"));
    }

    [TestMethod]
    public void Opc_ConfigureEntry_CanDeflateAnItemAndItReadsBack()
    {
        byte[] baseline = CreateOpc().Build();
        OpcBuilder builder = CreateOpc();
        builder.ConfigureEntry = static e =>
        {
            e.Method = ZipEntrySpec.MethodDeflate;
            e.DeflateMode = ZipDeflateMode.StoredBlocks;
        };

        Assert.IsEmpty(Diff(baseline, builder.Build()));
        Assert.AreNotEqual(baseline.Length, builder.Build().Length);
    }

    [TestMethod]
    public void Opc_ConfigureZip_CanAddAPrefixAndAComment()
    {
        OpcBuilder builder = CreateOpc();
        builder.ConfigureZip = static z =>
        {
            z.Prefix = [1, 2, 3];
            z.Comment = "c"u8.ToArray();
        };
        byte[] zip = builder.Build();

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, zip[..3]);
        Assert.IsEmpty(Diff(CreateOpc().Build(), zip));
    }

    [TestMethod]
    public void Opc_ToZipBuilder_ExposesTheSpecForFurtherPatches()
    {
        var zip = CreateOpc().ToZipBuilder();

        Assert.HasCount(7, zip.Entries);
        zip.Entries[0].OmitFromCentralDirectory = true;
        Assert.DoesNotContain(ContentTypesItem, Names(zip.Build()));
    }

    [TestMethod]
    public void Opc_NullArguments_Throw()
    {
        _ = Assert.Throws<ArgumentNullException>(() => new OpcBuilder().AddPart((OpcPart)null!));
        _ = Assert.Throws<ArgumentNullException>(() => new OpcPart(null!, "t", "x"));
        _ = Assert.Throws<ArgumentNullException>(() => new OpcPart("/a", null!, [1]));
        _ = Assert.Throws<ArgumentNullException>(() => new OpcPart("/a", "t", (byte[])null!));
        _ = Assert.Throws<ArgumentNullException>(() => new OpcRelationship(null!, "t"));
    }

    // ================= Flat OPC =================

    private static string[] Describe(byte[] flat)
    {
        return [.. Xml(flat).Root!.Elements(s_pkg + "part").Select(static p =>
        {
            XElement? data = p.Elements().FirstOrDefault();
            string content = data is null
                ? "<nodata>"
                : data.Name == s_pkg + "xmlData"
                    ? "xml:" + data.Elements().Single().ToString(SaveOptions.DisableFormatting)
                    : data.Name == s_pkg + "binaryData"
                        ? "bin:" + string.Concat(data.Value.Where(static c => !char.IsWhiteSpace(c)))
                        : "?:" + data.Name;
            return ((string?)p.Attribute(s_pkg + "name") ?? "<none>") + "|" + ((string?)p.Attribute(s_pkg + "contentType") ?? "<none>") + "|" + content;
        })];
    }

    private static string BinaryEntry(string name, string contentType, byte[] data)
    {
        return name + "|" + contentType + "|bin:" + Convert.ToBase64String(data);
    }

    [TestMethod]
    public void Flat_Default_WritesTheFlatOpcEnvelope()
    {
        byte[] flat = CreateFlat().Build();
        string text = Encoding.UTF8.GetString(flat);

        Assert.AreNotEqual(0xEF, flat[0]);
        Assert.IsTrue(text.StartsWith("<?xml version=\"1.0\" standalone=\"yes\"?>\n<?mso-application progid=\"PowerPoint.Show\"?>\n<pkg:package xmlns:pkg=\"http://schemas.microsoft.com/office/2006/xmlPackage\">", StringComparison.Ordinal));
        Assert.AreEqual(s_pkg + "package", Xml(flat).Root!.Name);
        Assert.IsTrue(Xml(flat).Root!.Elements().All(static e => e.Name == s_pkg + "part"));
        Assert.IsFalse(text.Contains("Content_Types", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Flat_Default_ListsPartsWithNamesTypesAndContent()
    {
        string[] parts = Describe(CreateFlat().Build());

        Assert.HasCount(6, parts);
        Assert.StartsWith("/_rels/.rels|" + RelsType + "|xml:<Relationships", parts[0], StringComparison.Ordinal);
        Assert.AreEqual("/ppt/presentation.xml|" + PresentationType + "|xml:<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:sldIdLst /></p:presentation>", parts[1]);
        Assert.StartsWith("/ppt/_rels/presentation.xml.rels|" + RelsType + "|xml:<Relationships", parts[2], StringComparison.Ordinal);
        Assert.AreEqual("/ppt/slides/slide1.xml|" + SlideType + "|xml:" + SlideXml.Replace("<p:cSld/>", "<p:cSld />", StringComparison.Ordinal), parts[3]);
        Assert.AreEqual("/ppt/slides/_rels/slide1.xml.rels|" + RelsType + "|xml:<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"" + ImageRel + "\" Target=\"../media/image1.png\" /></Relationships>", parts[4]);
        Assert.AreEqual(BinaryEntry("/ppt/media/image1.png", "image/png", s_image), parts[5]);
    }

    [TestMethod]
    public void Flat_Default_BinaryDataIsBase64InLinesOf76Characters()
    {
        XElement binary = Xml(CreateFlat().Build()).Root!.Elements(s_pkg + "part").Last().Element(s_pkg + "binaryData")!;
        string[] lines = binary.Value.Split('\n');

        Assert.HasCount(4, lines);
        Assert.IsTrue(lines.Take(3).All(static l => l.Length == 76));
        Assert.AreEqual(268 - (3 * 76), lines[3].Length);
        CollectionAssert.AreEqual(s_image, Convert.FromBase64String(string.Concat(lines)));
    }

    [TestMethod]
    public void Flat_Default_XmlDeclarationOfAPartIsNotEmbedded()
    {
        string text = Encoding.UTF8.GetString(CreateFlat().Build());

        Assert.AreEqual(1, text.Split("<?xml ").Length - 1);
    }

    [TestMethod]
    public void Flat_Build_IsByteIdenticalAcrossBuildersAndCalls()
    {
        FlatOpcBuilder builder = CreateFlat();

        CollectionAssert.AreEqual(builder.Build(), builder.Build());
        CollectionAssert.AreEqual(builder.Build(), CreateFlat().Build());
    }

    [TestMethod]
    public void Flat_And_Opc_DescribeTheSamePartsTypesAndContent()
    {
        byte[] zip = CreateOpc().Build();
        byte[] flat = CreateFlat().Build();
        Dictionary<string, string> defaults = [];
        Dictionary<string, string> overrides = [];
        foreach (XElement entry in Xml(Item(zip, ContentTypesItem)).Root!.Elements())
        {
            if (entry.Name.LocalName == "Default")
            {
                defaults[(string)entry.Attribute("Extension")!] = (string)entry.Attribute("ContentType")!;
            }
            else
            {
                overrides[(string)entry.Attribute("PartName")!] = (string)entry.Attribute("ContentType")!;
            }
        }

        List<(string Name, byte[] Data)> items = [.. ReadItems(zip).Where(static i => i.Name != ContentTypesItem)];
        XElement[] parts = [.. Xml(flat).Root!.Elements(s_pkg + "part")];

        Assert.HasCount(items.Count, parts);
        for (int i = 0; i < items.Count; i++)
        {
            string partName = "/" + items[i].Name;
            Assert.AreEqual(partName, (string)parts[i].Attribute(s_pkg + "name")!);
            string expectedType = overrides.TryGetValue(partName, out string? type) ? type : defaults[partName[(partName.LastIndexOf('.') + 1)..]];
            Assert.AreEqual(expectedType, (string)parts[i].Attribute(s_pkg + "contentType")!);
            XElement data = parts[i].Elements().Single();
            if (data.Name == s_pkg + "binaryData")
            {
                CollectionAssert.AreEqual(items[i].Data, Convert.FromBase64String(data.Value));
            }
            else
            {
                Assert.IsTrue(XNode.DeepEquals(Xml(items[i].Data).Root!, data.Elements().Single()), partName);
            }
        }
    }

    [TestMethod]
    public void Flat_AddPart_AcceptsTheSameModelAsOpc()
    {
        FlatOpcBuilder builder = new();
        _ = builder.AddPart("/a.xml", "text/xml", "<a/>").AddPart("/b.bin", "application/octet-stream", [9, 8, 7]);

        AreSequencesEqual(
            ["/a.xml|text/xml|xml:<a />", BinaryEntry("/b.bin", "application/octet-stream", [9, 8, 7])],
            Describe(builder.Build()).Skip(1));
    }

    // ---- Flat switches ----

    [TestMethod]
    public void Flat_OmitPackageRelationships_RemovesOnlyThatPart()
    {
        string[] baseline = Describe(CreateFlat().Build());
        FlatOpcBuilder builder = CreateFlat();
        builder.OmitPackageRelationships = true;

        AreSequencesEqual(baseline.Skip(1), Describe(builder.Build()));
    }

    [TestMethod]
    public void Flat_PackageRelationshipsNameOverride_RenamesThatPartOnly()
    {
        string[] baseline = Describe(CreateFlat().Build());
        FlatOpcBuilder builder = CreateFlat();
        builder.PackageRelationshipsNameOverride = "/rels.xml";

        AreSequencesEqual(Replace(baseline, baseline[0], baseline[0].Replace("/_rels/.rels|", "/rels.xml|", StringComparison.Ordinal)), Describe(builder.Build()));
    }

    [TestMethod]
    public void Flat_OmitRelationshipsPart_RemovesOnlyThatPart()
    {
        string[] baseline = Describe(CreateFlat().Build());
        FlatOpcBuilder builder = CreateFlat();
        PartOf(builder, "/ppt/slides/slide1.xml").OmitRelationshipsPart = true;

        AreSequencesEqual(baseline.Where(static e => !e.StartsWith("/ppt/slides/_rels/", StringComparison.Ordinal)), Describe(builder.Build()));
    }

    [TestMethod]
    public void Flat_OmitPartItem_RemovesThePartAndKeepsTheRelationship()
    {
        string[] baseline = Describe(CreateFlat().Build());
        FlatOpcBuilder builder = CreateFlat();
        PartOf(builder, "/ppt/media/image1.png").OmitPartItem = true;
        string[] parts = Describe(builder.Build());

        AreSequencesEqual(baseline.Take(5), parts);
        Assert.Contains("../media/image1.png", parts[4]);
    }

    [TestMethod]
    public void Flat_RegistrationNone_OmitsThePartsContentTypeAttribute()
    {
        string[] baseline = Describe(CreateFlat().Build());
        FlatOpcBuilder builder = CreateFlat();
        PartOf(builder, "/ppt/slides/slide1.xml").Registration = OpcContentTypeRegistration.None;

        AreSequencesEqual(Replace(baseline, baseline[3], baseline[3].Replace("|" + SlideType + "|", "|<none>|", StringComparison.Ordinal)), Describe(builder.Build()));
    }

    [TestMethod]
    public void Flat_DeclaredContentType_WritesAWrongType()
    {
        string[] baseline = Describe(CreateFlat().Build());
        FlatOpcBuilder builder = CreateFlat();
        PartOf(builder, "/ppt/slides/slide1.xml").DeclaredContentType = "text/plain";

        AreSequencesEqual(Replace(baseline, baseline[3], baseline[3].Replace("|" + SlideType + "|", "|text/plain|", StringComparison.Ordinal)), Describe(builder.Build()));
    }

    [TestMethod]
    public void Flat_RelationshipsContentType_NullOmitsTheAttributeOnRelsPartsOnly()
    {
        string[] baseline = Describe(CreateFlat().Build());
        FlatOpcBuilder builder = CreateFlat();
        builder.RelationshipsContentType = null;

        AreSequencesEqual(baseline.Select(static e => e.Replace("|" + RelsType + "|", "|<none>|", StringComparison.Ordinal)), Describe(builder.Build()));
    }

    [TestMethod]
    public void Flat_DuplicatePart_WritesThePartTwice()
    {
        string[] baseline = Describe(CreateFlat().Build());
        FlatOpcBuilder builder = CreateFlat();
        PartOf(builder, "/ppt/slides/slide1.xml").DuplicatePart = true;

        AreSequencesEqual(baseline.Take(4).Append(baseline[3]).Concat(baseline.Skip(4)), Describe(builder.Build()));
    }

    [TestMethod]
    public void Flat_ItemNameOverride_ChangesOnlyPkgName()
    {
        string[] baseline = Describe(CreateFlat().Build());
        FlatOpcBuilder builder = CreateFlat();
        PartOf(builder, "/ppt/slides/slide1.xml").ItemNameOverride = "ppt\\slides\\slide1.xml";

        AreSequencesEqual(Replace(baseline, baseline[3], baseline[3].Replace("/ppt/slides/slide1.xml|", "ppt\\slides\\slide1.xml|", StringComparison.Ordinal)), Describe(builder.Build()));
    }

    [TestMethod]
    public void Flat_OmitNameAndOmitData_RemoveOnlyThatAttributeOrChild()
    {
        string[] baseline = Describe(CreateFlat().Build());
        FlatOpcBuilder builder = CreateFlat();
        PartOf(builder, "/ppt/slides/slide1.xml").Flat.OmitName = true;
        PartOf(builder, "/ppt/media/image1.png").Flat.OmitData = true;
        string[] parts = Describe(builder.Build());

        Assert.AreEqual(baseline[3].Replace("/ppt/slides/slide1.xml|", "<none>|", StringComparison.Ordinal), parts[3]);
        Assert.AreEqual("/ppt/media/image1.png|image/png|<nodata>", parts[5]);
        AreSequencesEqual(baseline.Take(3), parts.Take(3));
    }

    [TestMethod]
    public void Flat_Encoding_BinaryDataStoresXmlAsBase64()
    {
        FlatOpcBuilder builder = CreateFlat();
        PartOf(builder, "/ppt/slides/slide1.xml").Flat.Encoding = FlatPartEncoding.BinaryData;

        AreSequencesEqual([BinaryEntry("/ppt/slides/slide1.xml", SlideType, Encoding.UTF8.GetBytes(SlideXml))], Describe(builder.Build()).Skip(3).Take(1));
    }

    [TestMethod]
    public void Flat_Encoding_XmlDataStoresBytesThatHoldXml()
    {
        FlatOpcBuilder builder = new();
        OpcPart part = new("/a.xml", "text/xml", "<a><b/></a>"u8.ToArray());
        part.Flat.Encoding = FlatPartEncoding.XmlData;
        _ = builder.AddPart(part);

        AreSequencesEqual(["/a.xml|text/xml|xml:<a><b /></a>"], Describe(builder.Build()).Skip(1));
    }

    [TestMethod]
    public void Flat_Encoding_XmlDataForNonXmlContentThrows()
    {
        FlatOpcBuilder builder = new();
        OpcPart part = new("/a.bin", "x/y", [0xFF, 0x00, 0x01]);
        part.Flat.Encoding = FlatPartEncoding.XmlData;
        _ = builder.AddPart(part);

        _ = Assert.Throws<System.Xml.XmlException>(() => builder.Build());
    }

    [TestMethod]
    public void Flat_CompressionAndPadding_AreWrittenAsPkgAttributes()
    {
        FlatOpcBuilder builder = CreateFlat();
        PartOf(builder, "/ppt/media/image1.png").Flat.Compression = "store";
        PartOf(builder, "/ppt/media/image1.png").Flat.Padding = 512;
        XElement part = Xml(builder.Build()).Root!.Elements(s_pkg + "part").Last();

        Assert.AreEqual("store", (string)part.Attribute(s_pkg + "compression")!);
        Assert.AreEqual("512", (string)part.Attribute(s_pkg + "padding")!);
    }

    [TestMethod]
    public void Flat_NamespaceOverride_ChangesTheNamespaceOfEveryPkgNode()
    {
        FlatOpcBuilder builder = CreateFlat();
        builder.NamespaceOverride = "urn:wrong";
        XElement root = Xml(builder.Build()).Root!;

        Assert.AreEqual((XNamespace)"urn:wrong" + "package", root.Name);
        Assert.IsTrue(root.Elements().All(static p => p.Name == (XNamespace)"urn:wrong" + "part" && p.Attribute((XNamespace)"urn:wrong" + "name") is not null));
    }

    [TestMethod]
    public void Flat_RootElementName_RenamesTheRoot()
    {
        FlatOpcBuilder builder = CreateFlat();
        builder.RootElementName = "packages";

        Assert.AreEqual(s_pkg + "packages", Xml(builder.Build()).Root!.Name);
    }

    [TestMethod]
    public void Flat_ApplicationProgId_CanBeChangedOrOmitted()
    {
        FlatOpcBuilder builder = CreateFlat();
        builder.ApplicationProgId = "Word.Document";
        Assert.Contains("<?mso-application progid=\"Word.Document\"?>", Encoding.UTF8.GetString(builder.Build()));

        builder.ApplicationProgId = null;
        Assert.DoesNotContain("mso-application", Encoding.UTF8.GetString(builder.Build()));
    }

    // ================= ODF =================

    private static OdfBuilder CreateOdf()
    {
        OdfBuilder builder = new();
        _ = builder.AddFile("content.xml", "text/xml", "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>");
        _ = builder.AddFile("styles.xml", "text/xml", "<office:document-styles xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>");
        _ = builder.AddDirectory("Pictures/");
        _ = builder.AddFile("Pictures/image1.png", "image/png", s_image);
        return builder;
    }

    private static OdfFile FileOf(OdfBuilder builder, string path)
    {
        return builder.Files.Single(f => f.FullPath == path);
    }

    private static string[] ManifestEntries(byte[] zip)
    {
        return [.. Xml(Item(zip, "META-INF/manifest.xml")).Root!.Elements(s_manifest + "file-entry").Select(static e =>
            string.Join('|', ((string?)e.Attribute(s_manifest + "full-path") ?? "<none>"), ((string?)e.Attribute(s_manifest + "media-type") ?? "<none>"), ((string?)e.Attribute(s_manifest + "version") ?? "<none>")))];
    }

    private static string? ManifestVersionOf(byte[] zip)
    {
        return (string?)Xml(Item(zip, "META-INF/manifest.xml")).Root!.Attribute(s_manifest + "version");
    }

    private static string RootEntry(string mediaType, string version)
    {
        return "/|" + mediaType + "|" + version;
    }

    [TestMethod]
    public void Odf_Default_WritesMimetypeFirstThenTheFilesThenTheManifest()
    {
        AreSequencesEqual(
            ["mimetype", "content.xml", "styles.xml", "Pictures/image1.png", "META-INF/manifest.xml"],
            Names(CreateOdf().Build()));
    }

    [TestMethod]
    public void Odf_Default_MimetypeIsFirstStoredWithNoExtraFieldAndNoDescriptor()
    {
        ZipLayout layout = CreateOdf().BuildLayout();
        byte[] zip = layout.ToArray();
        ZipEntryLayout mimetype = layout.Entries[0];

        Assert.AreEqual(0L, mimetype.LocalHeaderOffset);
        Assert.AreEqual(0x04034B50u, U32(zip, 0));
        Assert.AreEqual(0, U16(zip, 6), "flags");
        Assert.AreEqual(0, U16(zip, 8), "method");
        Assert.AreEqual(8, U16(zip, 26), "name length");
        Assert.AreEqual(0, U16(zip, 28), "extra length");
        Assert.AreEqual("mimetype", Encoding.ASCII.GetString(zip, 30, 8));
        Assert.AreEqual(38L, mimetype.DataOffset);
        Assert.AreEqual(OdfBuilder.PresentationMediaType, Encoding.ASCII.GetString(zip, 38, OdfBuilder.PresentationMediaType.Length));
        Assert.AreEqual(-1L, mimetype.DescriptorOffset);
        Assert.AreEqual(0, U16(zip, mimetype.CentralHeaderOffset + 30), "central extra length");
    }

    [TestMethod]
    public void Odf_Default_MimetypeHasNoTrailingNewlineOrByteOrderMark()
    {
        byte[] content = Item(CreateOdf().Build(), "mimetype");

        CollectionAssert.AreEqual(Encoding.ASCII.GetBytes(OdfBuilder.PresentationMediaType), content);
    }

    [TestMethod]
    public void Odf_Default_ManifestHasTheRootEntryAndOneEntryPerFile()
    {
        byte[] zip = CreateOdf().Build();
        XElement root = Xml(Item(zip, "META-INF/manifest.xml")).Root!;

        Assert.AreEqual(s_manifest + "manifest", root.Name);
        Assert.AreEqual("1.3", ManifestVersionOf(zip));
        AreSequencesEqual(
            [
                RootEntry(OdfBuilder.PresentationMediaType, "1.3"),
                "content.xml|text/xml|<none>",
                "styles.xml|text/xml|<none>",
                "Pictures/||<none>",
                "Pictures/image1.png|image/png|<none>",
            ],
            ManifestEntries(zip));
    }

    [TestMethod]
    public void Odf_Default_ManifestDoesNotListMimetypeOrItself()
    {
        string[] entries = ManifestEntries(CreateOdf().Build());

        Assert.IsFalse(entries.Any(static e => e.StartsWith("mimetype|", StringComparison.Ordinal) || e.StartsWith("META-INF/", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Odf_Default_DirectoriesAreListedButHaveNoZipEntry()
    {
        byte[] zip = CreateOdf().Build();

        Assert.DoesNotContain("Pictures/", Names(zip));
        Assert.Contains("Pictures/||<none>", ManifestEntries(zip));
    }

    [TestMethod]
    public void Odf_WriteDirectoryEntry_AddsAnEmptyStoredEntry()
    {
        byte[] baseline = CreateOdf().Build();
        OdfBuilder builder = CreateOdf();
        FileOf(builder, "Pictures/").WriteDirectoryEntry = true;
        byte[] zip = builder.Build();

        AreSequencesEqual(["added:Pictures/"], Diff(baseline, zip));
        Assert.IsEmpty(Item(zip, "Pictures/"));
    }

    [TestMethod]
    public void Odf_Default_FilesAreWrittenByteForByte()
    {
        byte[] zip = CreateOdf().Build();

        CollectionAssert.AreEqual(s_image, Item(zip, "Pictures/image1.png"));
        Assert.StartsWith("<office:document-content", Encoding.UTF8.GetString(Item(zip, "content.xml")), StringComparison.Ordinal);
    }

    [TestMethod]
    public void Odf_Build_IsByteIdenticalAcrossBuildersAndCalls()
    {
        OdfBuilder builder = CreateOdf();

        CollectionAssert.AreEqual(builder.Build(), builder.Build());
        CollectionAssert.AreEqual(builder.Build(), CreateOdf().Build());
        using ZipArchive archive = new(new MemoryStream(builder.Build()), ZipArchiveMode.Read);
        Assert.IsTrue(archive.Entries.All(static e => e.LastWriteTime.DateTime == new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Unspecified)));
    }

    [TestMethod]
    public void Odf_Version14_WritesTheVersionToTheManifestAndTheRootEntry()
    {
        OdfBuilder builder = CreateOdf();
        builder.Version = OdfBuilder.Version14;
        byte[] zip = builder.Build();

        Assert.AreEqual("1.4", ManifestVersionOf(zip));
        Assert.AreEqual(RootEntry(OdfBuilder.PresentationMediaType, "1.4"), ManifestEntries(zip)[0]);
        AreSequencesEqual(["changed:META-INF/manifest.xml"], Diff(CreateOdf().Build(), zip));
    }

    [TestMethod]
    public void Odf_MediaType_TemplateChangesMimetypeAndRootEntry()
    {
        OdfBuilder builder = CreateOdf();
        builder.MediaType = OdfBuilder.PresentationTemplateMediaType;
        byte[] zip = builder.Build();

        Assert.AreEqual(OdfBuilder.PresentationTemplateMediaType, Encoding.ASCII.GetString(Item(zip, "mimetype")));
        Assert.AreEqual(RootEntry(OdfBuilder.PresentationTemplateMediaType, "1.3"), ManifestEntries(zip)[0]);
    }

    [TestMethod]
    public void Odf_AddDirectory_WithoutATrailingSlashThrows()
    {
        _ = Assert.Throws<ArgumentException>(() => new OdfBuilder().AddDirectory("Pictures"));
    }

    // ---- ODF switches: mimetype ----

    [TestMethod]
    public void Odf_OmitMimetype_RemovesOnlyMimetype()
    {
        byte[] baseline = CreateOdf().Build();
        OdfBuilder builder = CreateOdf();
        builder.OmitMimetype = true;

        AreSequencesEqual(["removed:mimetype"], Diff(baseline, builder.Build()));
        Assert.AreEqual("content.xml", Names(builder.Build())[0]);
    }

    [TestMethod]
    public void Odf_MimetypeNotFirst_MovesOnlyMimetypeToTheEnd()
    {
        byte[] baseline = CreateOdf().Build();
        OdfBuilder builder = CreateOdf();
        builder.MimetypeNotFirst = true;
        byte[] zip = builder.Build();

        Assert.IsEmpty(Diff(baseline, zip));
        AreSequencesEqual(Names(baseline).Skip(1).Append("mimetype"), Names(zip));
    }

    [TestMethod]
    public void Odf_MimetypeCompressed_UsesMethod8AndTheContentReadsBack()
    {
        OdfBuilder builder = CreateOdf();
        builder.MimetypeCompressed = true;
        ZipLayout layout = builder.BuildLayout();
        byte[] zip = layout.ToArray();

        Assert.AreEqual(8, U16(zip, 8));
        Assert.AreEqual(8, U16(zip, layout.Entries[0].CentralHeaderOffset + 10));
        Assert.IsEmpty(Diff(CreateOdf().Build(), zip));
    }

    [TestMethod]
    public void Odf_MimetypeExtraField_AddsAnExtraFieldToBothHeaders()
    {
        OdfBuilder builder = CreateOdf();
        builder.MimetypeExtraField = new ZipExtraField(0xCAFE, [1, 2, 3, 4]);
        ZipLayout layout = builder.BuildLayout();
        byte[] zip = layout.ToArray();

        Assert.AreEqual(8, U16(zip, 28), "local extra length");
        Assert.AreEqual(0xCAFE, U16(zip, 30 + 8));
        Assert.AreEqual(8, U16(zip, layout.Entries[0].CentralHeaderOffset + 30), "central extra length");
        Assert.IsEmpty(Diff(CreateOdf().Build(), zip));
    }

    [TestMethod]
    public void Odf_MimetypeDataDescriptor_SetsBit3AndWritesADescriptor()
    {
        OdfBuilder builder = CreateOdf();
        builder.MimetypeDataDescriptor = true;
        ZipLayout layout = builder.BuildLayout();
        byte[] zip = layout.ToArray();

        Assert.AreEqual(8, U16(zip, 6) & 8);
        Assert.AreNotEqual(-1L, layout.Entries[0].DescriptorOffset);
        Assert.IsEmpty(Diff(CreateOdf().Build(), zip));
    }

    [TestMethod]
    public void Odf_MimetypeContent_WritesAnyContent()
    {
        byte[] baseline = CreateOdf().Build();
        OdfBuilder builder = CreateOdf();
        builder.MimetypeContent = OdfBuilder.PresentationMediaType + "\n";
        byte[] zip = builder.Build();

        AreSequencesEqual(["changed:mimetype"], Diff(baseline, zip));
        Assert.AreEqual(OdfBuilder.PresentationMediaType + "\n", Encoding.ASCII.GetString(Item(zip, "mimetype")));
        AreSequencesEqual(ManifestEntries(baseline), ManifestEntries(zip));
    }

    [TestMethod]
    public void Odf_MimetypeItemName_RenamesOnlyMimetype()
    {
        AreSequencesEqual(
            ["added:MIMETYPE", "removed:mimetype"],
            Diff(CreateOdf().Build(), WithMimetypeName("MIMETYPE")));

        static byte[] WithMimetypeName(string name)
        {
            OdfBuilder builder = CreateOdf();
            builder.MimetypeItemName = name;
            return builder.Build();
        }
    }

    // ---- ODF switches: manifest ----

    [TestMethod]
    public void Odf_OmitManifest_RemovesOnlyTheManifest()
    {
        OdfBuilder builder = CreateOdf();
        builder.OmitManifest = true;

        AreSequencesEqual(["removed:META-INF/manifest.xml"], Diff(CreateOdf().Build(), builder.Build()));
    }

    [TestMethod]
    public void Odf_ManifestItemName_MisplacesTheManifest()
    {
        OdfBuilder builder = CreateOdf();
        builder.ManifestItemName = "META-INF/Manifest.xml";

        AreSequencesEqual(["added:META-INF/Manifest.xml", "removed:META-INF/manifest.xml"], Diff(CreateOdf().Build(), builder.Build()));
    }

    [TestMethod]
    public void Odf_ManifestNamespaceOverride_ChangesTheNamespaceOnly()
    {
        OdfBuilder builder = CreateOdf();
        builder.ManifestNamespaceOverride = "urn:wrong";
        byte[] zip = builder.Build();

        AreSequencesEqual(["changed:META-INF/manifest.xml"], Diff(CreateOdf().Build(), zip));
        Assert.AreEqual((XNamespace)"urn:wrong" + "manifest", Xml(Item(zip, "META-INF/manifest.xml")).Root!.Name);
    }

    [TestMethod]
    public void Odf_ManifestVersion_OverridesOrOmitsOnlyTheManifestElementAttribute()
    {
        OdfBuilder builder = CreateOdf();
        builder.ManifestVersion = "1.2";
        Assert.AreEqual("1.2", ManifestVersionOf(builder.Build()));
        AreSequencesEqual(ManifestEntries(CreateOdf().Build()), ManifestEntries(builder.Build()));

        builder.OmitManifestVersion = true;
        Assert.IsNull(ManifestVersionOf(builder.Build()));
        AreSequencesEqual(ManifestEntries(CreateOdf().Build()), ManifestEntries(builder.Build()));
    }

    [TestMethod]
    public void Odf_OmitRootEntry_RemovesOnlyTheRootEntry()
    {
        byte[] baseline = CreateOdf().Build();
        OdfBuilder builder = CreateOdf();
        builder.OmitRootEntry = true;

        AreSequencesEqual(ManifestEntries(baseline).Skip(1), ManifestEntries(builder.Build()));
        AreSequencesEqual(["changed:META-INF/manifest.xml"], Diff(baseline, builder.Build()));
    }

    [TestMethod]
    public void Odf_RootMediaType_WritesAWrongRootMediaTypeOnly()
    {
        byte[] baseline = CreateOdf().Build();
        OdfBuilder builder = CreateOdf();
        builder.RootMediaType = "application/vnd.oasis.opendocument.text";
        string[] entries = ManifestEntries(builder.Build());

        Assert.AreEqual(RootEntry("application/vnd.oasis.opendocument.text", "1.3"), entries[0]);
        AreSequencesEqual(ManifestEntries(baseline).Skip(1), entries.Skip(1));
        AreSequencesEqual(["changed:META-INF/manifest.xml"], Diff(baseline, builder.Build()));
    }

    [TestMethod]
    public void Odf_OmitRootMediaType_RemovesOnlyThatAttribute()
    {
        OdfBuilder builder = CreateOdf();
        builder.OmitRootMediaType = true;

        Assert.AreEqual("/|<none>|1.3", ManifestEntries(builder.Build())[0]);
    }

    [TestMethod]
    public void Odf_RootEntryVersion_OverridesOrOmitsOnlyTheRootEntryAttribute()
    {
        OdfBuilder builder = CreateOdf();
        builder.RootEntryVersion = "1.0";
        Assert.AreEqual(RootEntry(OdfBuilder.PresentationMediaType, "1.0"), ManifestEntries(builder.Build())[0]);
        Assert.AreEqual("1.3", ManifestVersionOf(builder.Build()));

        builder.OmitRootEntryVersion = true;
        Assert.AreEqual(RootEntry(OdfBuilder.PresentationMediaType, "<none>"), ManifestEntries(builder.Build())[0]);
        Assert.AreEqual("1.3", ManifestVersionOf(builder.Build()));
    }

    [TestMethod]
    public void Odf_OmitManifestEntry_RemovesOneEntryAndKeepsTheFile()
    {
        byte[] baseline = CreateOdf().Build();
        OdfBuilder builder = CreateOdf();
        FileOf(builder, "styles.xml").OmitManifestEntry = true;
        byte[] zip = builder.Build();

        AreSequencesEqual(Without(ManifestEntries(baseline), "styles.xml|text/xml|<none>"), ManifestEntries(zip));
        AreSequencesEqual(["changed:META-INF/manifest.xml"], Diff(baseline, zip));
    }

    [TestMethod]
    public void Odf_DeclaredMediaType_WritesAWrongMediaTypeForOneEntry()
    {
        byte[] baseline = CreateOdf().Build();
        OdfBuilder builder = CreateOdf();
        FileOf(builder, "Pictures/image1.png").DeclaredMediaType = "image/jpeg";
        byte[] zip = builder.Build();

        AreSequencesEqual(Replace(ManifestEntries(baseline), "Pictures/image1.png|image/png|<none>", "Pictures/image1.png|image/jpeg|<none>"), ManifestEntries(zip));
        AreSequencesEqual(["changed:META-INF/manifest.xml"], Diff(baseline, zip));
    }

    [TestMethod]
    public void Odf_OmitManifestMediaType_RemovesOnlyThatAttribute()
    {
        OdfBuilder builder = CreateOdf();
        FileOf(builder, "content.xml").OmitManifestMediaType = true;

        AreSequencesEqual(
            Replace(ManifestEntries(CreateOdf().Build()), "content.xml|text/xml|<none>", "content.xml|<none>|<none>"),
            ManifestEntries(builder.Build()));
    }

    [TestMethod]
    public void Odf_OmitFromPackage_DanglesTheManifestEntry()
    {
        byte[] baseline = CreateOdf().Build();
        OdfBuilder builder = CreateOdf();
        FileOf(builder, "Pictures/image1.png").OmitFromPackage = true;
        byte[] zip = builder.Build();

        AreSequencesEqual(["removed:Pictures/image1.png"], Diff(baseline, zip));
        AreSequencesEqual(ManifestEntries(baseline), ManifestEntries(zip));
    }

    [TestMethod]
    public void Odf_ManifestPathOverride_WritesAWrongPathForOneEntry()
    {
        OdfBuilder builder = CreateOdf();
        FileOf(builder, "content.xml").ManifestPathOverride = "Content.xml";

        AreSequencesEqual(
            Replace(ManifestEntries(CreateOdf().Build()), "content.xml|text/xml|<none>", "Content.xml|text/xml|<none>"),
            ManifestEntries(builder.Build()));
        AreSequencesEqual(["changed:META-INF/manifest.xml"], Diff(CreateOdf().Build(), builder.Build()));
    }

    [TestMethod]
    public void Odf_ConfigureZip_AndConfigureEntry_ReachTheArchive()
    {
        OdfBuilder builder = CreateOdf();
        builder.ConfigureZip = static z => z.Comment = "x"u8.ToArray();
        builder.ConfigureEntry = static e => e.DosTime = 0x1234;
        byte[] zip = builder.Build();

        Assert.IsEmpty(Diff(CreateOdf().Build(), zip));
        Assert.AreEqual(0x1234, U16(zip, 10));
        Assert.AreEqual((byte)'x', zip[^1]);
    }

    [TestMethod]
    public void Odf_NullArguments_Throw()
    {
        _ = Assert.Throws<ArgumentNullException>(() => new OdfBuilder().AddFile((OdfFile)null!));
        _ = Assert.Throws<ArgumentNullException>(() => new OdfFile(null!, "t", [1]));
        _ = Assert.Throws<ArgumentNullException>(() => new OdfFile("a", null!, [1]));
        _ = Assert.Throws<ArgumentNullException>(() => new OdfFile("a", "t", (byte[])null!));
    }
}
