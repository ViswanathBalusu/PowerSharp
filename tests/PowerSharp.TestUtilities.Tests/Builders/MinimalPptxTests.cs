// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Testing.Tests.Builders;

/// <summary>
/// Tests of <see cref="MinimalPptx"/> (T36.21.04, FR-TST-323). The packages are read back independently with
/// <c>ZipArchive</c> and <c>System.Xml.Linq</c> (never with a PowerSharp reader, FR-TST-324). The XSD files of ECMA-376 are
/// not in the repository (docs/standards/cache holds only the Ecma landing page) and nothing may be downloaded, so XSD
/// validation of the parts waits for the schema harness of S36.05; until then these tests check what the schemas require of
/// the parts directly: the package structure of Part 2, root elements and namespaces, the sequence and the required members
/// of the PresentationML and DrawingML types the templates use, identifier ranges and placeholder inheritance.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-323")]
[Requirement("FR-TST-324")]
public sealed class MinimalPptxTests
{
    private const string ContentTypesItem = "[Content_Types].xml";
    private const string PackageRelationshipsItem = "_rels/.rels";
    private const string RelsContentType = "application/vnd.openxmlformats-package.relationships+xml";
    private const string XmlDeclaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";
    private const long FirstMasterOrLayoutId = 2147483648;

    private static readonly XNamespace s_relationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace s_contentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";
    private static readonly XNamespace s_coreProperties = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
    private static readonly XNamespace s_dcterms = "http://purl.org/dc/terms/";
    private static readonly XNamespace s_xsi = "http://www.w3.org/2001/XMLSchema-instance";

    private static readonly Regex s_transitionalDomainNamespace =
        new(@"^http://schemas\.openxmlformats\.org/(drawingml|presentationml|officeDocument)/2006/", RegexOptions.CultureInvariant);

    private static readonly string[] s_themeColorSlots =
        ["dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];

    private static readonly string[] s_expectedProblems =
    [
        "part /ppt/theme/theme1.xml has no content type",
        "content type Override for missing part /ppt/slides/slide1.xml",
        "relationship rId2 of /ppt/presentation.xml targets missing part /ppt/slides/slide1.xml",
    ];

    private static readonly string[] s_slidePlaceholders = ["title/0", "body/1"];

    private static readonly string[] s_slideTexts = ["Title", "Body text"];

    private static readonly string[] s_clrMapAttributes =
        ["bg1", "tx1", "bg2", "tx2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];

    // ---- Independent readers ----

    private readonly record struct Relationship(string Source, string Id, string Type, string Target, bool External);

    private static Dictionary<string, byte[]> ReadItems(byte[] zip)
    {
        using ZipArchive archive = new(new MemoryStream(zip), ZipArchiveMode.Read);
        Dictionary<string, byte[]> items = new(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            using Stream stream = entry.Open();
            using MemoryStream copy = new();
            stream.CopyTo(copy);
            items.Add(entry.FullName, copy.ToArray());
        }

        return items;
    }

    private static XDocument Parse(byte[] data)
    {
        using MemoryStream stream = new(data);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XDocument.Load(reader);
    }

    private static XDocument ParsePart(Dictionary<string, byte[]> items, string partName)
    {
        return Parse(items[partName[1..]]);
    }

    private static string? ContentTypeOf(XElement types, string partName)
    {
        XElement? over = types.Elements(s_contentTypes + "Override").SingleOrDefault(e => (string?)e.Attribute("PartName") == partName);
        if (over is not null)
        {
            return (string?)over.Attribute("ContentType");
        }

        string segment = partName[(partName.LastIndexOf('/') + 1)..];
        string extension = segment[(segment.LastIndexOf('.') + 1)..];
        return types.Elements(s_contentTypes + "Default")
            .SingleOrDefault(e => string.Equals((string?)e.Attribute("Extension"), extension, StringComparison.OrdinalIgnoreCase))
            ?.Attribute("ContentType")?.Value;
    }

    /// <summary>The source part of a relationships item: <c>/</c> for the package, otherwise the part the item belongs to.</summary>
    private static string SourceOf(string relsItem)
    {
        if (relsItem == PackageRelationshipsItem)
        {
            return "/";
        }

        int rels = relsItem.LastIndexOf("_rels/", StringComparison.Ordinal);
        return "/" + relsItem[..rels] + relsItem[(rels + "_rels/".Length)..^".rels".Length];
    }

    private static string ResolveTarget(string source, string target)
    {
        if (target.StartsWith('/'))
        {
            return target;
        }

        List<string> segments = [.. source[..(source.LastIndexOf('/') + 1)].Split('/', StringSplitOptions.RemoveEmptyEntries)];
        foreach (string segment in target.Split('/'))
        {
            if (segment == "..")
            {
                segments.RemoveAt(segments.Count - 1);
            }
            else if (segment != ".")
            {
                segments.Add(segment);
            }
        }

        return "/" + string.Join('/', segments);
    }

    /// <summary>Reads every relationship of the package with its target resolved to a part name (or the external target text).</summary>
    private static List<Relationship> ReadRelationships(Dictionary<string, byte[]> items)
    {
        List<Relationship> result = [];
        foreach ((string name, byte[] data) in items.Where(i => i.Key.EndsWith(".rels", StringComparison.Ordinal)))
        {
            string source = SourceOf(name);
            XElement root = Parse(data).Root!;
            Assert.AreEqual(s_relationships + "Relationships", root.Name, name);
            foreach (XElement rel in root.Elements())
            {
                Assert.AreEqual(s_relationships + "Relationship", rel.Name, name);
                string target = (string)rel.Attribute("Target")!;
                bool external = (string?)rel.Attribute("TargetMode") == "External";
                result.Add(new Relationship(source, (string)rel.Attribute("Id")!, (string)rel.Attribute("Type")!, external ? target : ResolveTarget(source, target), external));
            }
        }

        return result;
    }

    /// <summary>Checks the structure of an OPC package and returns the problems, so a negative test can use the same check.</summary>
    private static List<string> CheckPackage(byte[] zip)
    {
        List<string> problems = [];
        Dictionary<string, byte[]> items = ReadItems(zip);
        if (!items.TryGetValue(ContentTypesItem, out byte[]? contentTypesData))
        {
            return ["no [Content_Types].xml"];
        }

        XElement types = Parse(contentTypesData).Root!;
        HashSet<string> partNames = [.. items.Keys.Where(k => k != ContentTypesItem).Select(static k => "/" + k)];

        foreach (string partName in partNames)
        {
            if (ContentTypeOf(types, partName) is null)
            {
                problems.Add($"part {partName} has no content type");
            }
        }

        foreach (XElement over in types.Elements(s_contentTypes + "Override"))
        {
            string name = (string)over.Attribute("PartName")!;
            if (!partNames.Contains(name))
            {
                problems.Add($"content type Override for missing part {name}");
            }
        }

        if (!items.ContainsKey(PackageRelationshipsItem))
        {
            problems.Add("no package relationships");
        }

        foreach (Relationship rel in ReadRelationships(items))
        {
            if (!rel.External && !partNames.Contains(rel.Target))
            {
                problems.Add($"relationship {rel.Id} of {rel.Source} targets missing part {rel.Target}");
            }
        }

        return problems;
    }

    private static string Type(MinimalPptxVariant variant, string name)
    {
        return MinimalPptx.GetRelationshipBase(variant) + "/" + name;
    }

    private static XNamespace P(MinimalPptxVariant variant)
    {
        return MinimalPptx.GetPresentationMlNamespace(variant);
    }

    private static XNamespace A(MinimalPptxVariant variant)
    {
        return MinimalPptx.GetDrawingMlNamespace(variant);
    }

    private static XNamespace R(MinimalPptxVariant variant)
    {
        return MinimalPptx.GetRelationshipBase(variant);
    }

    private static void AssertChildren(XElement element, params string[] localNames)
    {
        CollectionAssert.AreEqual(localNames, element.Elements().Select(static e => e.Name.LocalName).ToArray(), element.Name.LocalName);
    }

    private static IEnumerable<string> NamespacesOf(XDocument document)
    {
        foreach (XElement element in document.Descendants())
        {
            yield return element.Name.NamespaceName;
            foreach (XAttribute attribute in element.Attributes())
            {
                if (attribute.IsNamespaceDeclaration)
                {
                    yield return attribute.Value;
                }
                else
                {
                    yield return attribute.Name.NamespaceName;
                }
            }
        }
    }

    // ---- Package structure (ECMA-376 Part 2) ----

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void Package_HasEveryRequiredPart(MinimalPptxVariant variant)
    {
        Dictionary<string, byte[]> items = ReadItems(MinimalPptx.Build(variant));

        string[] expected =
        [
            ContentTypesItem,
            PackageRelationshipsItem,
            "ppt/presentation.xml",
            "ppt/_rels/presentation.xml.rels",
            "ppt/slideMasters/slideMaster1.xml",
            "ppt/slideMasters/_rels/slideMaster1.xml.rels",
            "ppt/slideLayouts/slideLayout1.xml",
            "ppt/slideLayouts/_rels/slideLayout1.xml.rels",
            "ppt/slides/slide1.xml",
            "ppt/slides/_rels/slide1.xml.rels",
            "ppt/theme/theme1.xml",
            "ppt/presProps.xml",
            "ppt/viewProps.xml",
            "ppt/tableStyles.xml",
            "docProps/core.xml",
            "docProps/app.xml",
        ];
        CollectionAssert.AreEquivalent(expected, items.Keys.ToArray());
        Assert.HasCount(MinimalPptx.PartNames.Count, items.Keys.Where(k => k != ContentTypesItem && !k.EndsWith(".rels", StringComparison.Ordinal)).ToArray());
        foreach (string partName in MinimalPptx.PartNames)
        {
            Assert.IsTrue(items.ContainsKey(partName[1..]), partName);
        }
    }

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void Package_EveryPartHasAContentTypeAndEveryRelationshipTargetExists(MinimalPptxVariant variant)
    {
        Assert.IsEmpty(CheckPackage(MinimalPptx.Build(variant)));
    }

    [TestMethod]
    public void CheckPackage_ReportsAMissingTargetAndAMissingContentType()
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        builder.Parts.Single(p => p.PartName == MinimalPptx.SlidePartName).OmitPartItem = true;
        builder.Parts.Single(p => p.PartName == MinimalPptx.ThemePartName).Registration = OpcContentTypeRegistration.None;

        List<string> problems = CheckPackage(builder.Build());

        CollectionAssert.AreEquivalent(s_expectedProblems, problems);
    }

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void Package_ContentTypesAreTheStandardOnes(MinimalPptxVariant variant)
    {
        XElement types = Parse(ReadItems(MinimalPptx.Build(variant))[ContentTypesItem]).Root!;

        Assert.AreEqual(s_contentTypes + "Types", types.Name);
        Assert.AreEqual(RelsContentType, ContentTypeOf(types, "/_rels/.rels"));
        Assert.AreEqual(RelsContentType, ContentTypeOf(types, "/ppt/_rels/presentation.xml.rels"));
        Assert.AreEqual("application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml", ContentTypeOf(types, "/ppt/presentation.xml"));
        Assert.AreEqual("application/vnd.openxmlformats-officedocument.presentationml.slideMaster+xml", ContentTypeOf(types, "/ppt/slideMasters/slideMaster1.xml"));
        Assert.AreEqual("application/vnd.openxmlformats-officedocument.presentationml.slideLayout+xml", ContentTypeOf(types, "/ppt/slideLayouts/slideLayout1.xml"));
        Assert.AreEqual("application/vnd.openxmlformats-officedocument.presentationml.slide+xml", ContentTypeOf(types, "/ppt/slides/slide1.xml"));
        Assert.AreEqual("application/vnd.openxmlformats-officedocument.presentationml.presProps+xml", ContentTypeOf(types, "/ppt/presProps.xml"));
        Assert.AreEqual("application/vnd.openxmlformats-officedocument.presentationml.viewProps+xml", ContentTypeOf(types, "/ppt/viewProps.xml"));
        Assert.AreEqual("application/vnd.openxmlformats-officedocument.presentationml.tableStyles+xml", ContentTypeOf(types, "/ppt/tableStyles.xml"));
        Assert.AreEqual("application/vnd.openxmlformats-officedocument.theme+xml", ContentTypeOf(types, "/ppt/theme/theme1.xml"));
        Assert.AreEqual("application/vnd.openxmlformats-package.core-properties+xml", ContentTypeOf(types, "/docProps/core.xml"));
        Assert.AreEqual("application/vnd.openxmlformats-officedocument.extended-properties+xml", ContentTypeOf(types, "/docProps/app.xml"));

        string?[] keys = [.. types.Elements().Select(static e => (string?)(e.Attribute("PartName") ?? e.Attribute("Extension")))];
        Assert.HasCount(keys.Distinct(StringComparer.OrdinalIgnoreCase).Count(), keys, "content type entries are unique");
    }

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void Relationships_HaveTheTypesOfTheVariantAndMatchTheContentTypeOfTheirTarget(MinimalPptxVariant variant)
    {
        Dictionary<string, byte[]> items = ReadItems(MinimalPptx.Build(variant));
        XElement types = Parse(items[ContentTypesItem]).Root!;
        List<Relationship> relationships = ReadRelationships(items);

        Assert.HasCount(3 + 6 + 2 + 1 + 1, relationships);
        foreach (Relationship rel in relationships)
        {
            Assert.IsFalse(rel.External, rel.Id);
            string suffix = rel.Type[(rel.Type.LastIndexOf('/') + 1)..];
            string expectedBase = suffix == "core-properties"
                ? "http://schemas.openxmlformats.org/package/2006/relationships/metadata"
                : MinimalPptx.GetRelationshipBase(variant);
            Assert.AreEqual(expectedBase + "/" + suffix, rel.Type);

            string? contentType = ContentTypeOf(types, rel.Target);
            string expectedContentType = suffix switch
            {
                "officeDocument" => "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml",
                "core-properties" => "application/vnd.openxmlformats-package.core-properties+xml",
                "extendedProperties" or "extended-properties" => "application/vnd.openxmlformats-officedocument.extended-properties+xml",
                "theme" => "application/vnd.openxmlformats-officedocument.theme+xml",
                _ => $"application/vnd.openxmlformats-officedocument.presentationml.{suffix}+xml",
            };
            Assert.AreEqual(expectedContentType, contentType, $"{rel.Source} {rel.Id} -> {rel.Target}");
        }

        foreach (IGrouping<string, Relationship> group in relationships.GroupBy(static r => r.Source))
        {
            Assert.HasCount(group.Select(static r => r.Id).Distinct().Count(), group.ToArray(), "ids of " + group.Key);
        }

        Assert.AreEqual("/ppt/presentation.xml", relationships.Single(r => r.Source == "/" && r.Type == Type(variant, "officeDocument")).Target);
    }

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void Presentation_RelationshipIdsInTheMarkupResolveToTheRightParts(MinimalPptxVariant variant)
    {
        Dictionary<string, byte[]> items = ReadItems(MinimalPptx.Build(variant));
        List<Relationship> relationships = ReadRelationships(items);
        XNamespace p = P(variant);
        XNamespace r = R(variant);
        XElement presentation = ParsePart(items, MinimalPptx.PresentationPartName).Root!;
        XElement master = ParsePart(items, MinimalPptx.SlideMasterPartName).Root!;

        Relationship Find(string source, string id)
        {
            return relationships.Single(rel => rel.Source == source && rel.Id == id);
        }

        Relationship masterRel = Find(MinimalPptx.PresentationPartName, (string)presentation.Element(p + "sldMasterIdLst")!.Element(p + "sldMasterId")!.Attribute(r + "id")!);
        Assert.AreEqual(Type(variant, "slideMaster"), masterRel.Type);
        Assert.AreEqual(MinimalPptx.SlideMasterPartName, masterRel.Target);

        Relationship slideRel = Find(MinimalPptx.PresentationPartName, (string)presentation.Element(p + "sldIdLst")!.Element(p + "sldId")!.Attribute(r + "id")!);
        Assert.AreEqual(Type(variant, "slide"), slideRel.Type);
        Assert.AreEqual(MinimalPptx.SlidePartName, slideRel.Target);

        Relationship layoutRel = Find(MinimalPptx.SlideMasterPartName, (string)master.Element(p + "sldLayoutIdLst")!.Element(p + "sldLayoutId")!.Attribute(r + "id")!);
        Assert.AreEqual(Type(variant, "slideLayout"), layoutRel.Type);
        Assert.AreEqual(MinimalPptx.SlideLayoutPartName, layoutRel.Target);

        Assert.AreEqual(MinimalPptx.SlideMasterPartName, relationships.Single(rel => rel.Source == MinimalPptx.SlideLayoutPartName && rel.Type == Type(variant, "slideMaster")).Target);
        Assert.AreEqual(MinimalPptx.SlideLayoutPartName, relationships.Single(rel => rel.Source == MinimalPptx.SlidePartName && rel.Type == Type(variant, "slideLayout")).Target);
        Assert.AreEqual(MinimalPptx.ThemePartName, relationships.Single(rel => rel.Source == MinimalPptx.SlideMasterPartName && rel.Type == Type(variant, "theme")).Target);
        Assert.AreEqual(MinimalPptx.ThemePartName, relationships.Single(rel => rel.Source == MinimalPptx.PresentationPartName && rel.Type == Type(variant, "theme")).Target);
    }

    // ---- XML well-formedness and namespaces ----

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void Parts_AreWellFormedUtf8WithoutByteOrderMarkAndStartWithTheDeclaration(MinimalPptxVariant variant)
    {
        Dictionary<string, byte[]> items = ReadItems(MinimalPptx.Build(variant));

        foreach ((string name, byte[] data) in items)
        {
            Assert.IsFalse(data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF, name + " has a byte order mark");
            string text = new System.Text.UTF8Encoding(false, true).GetString(data);
            Assert.IsTrue(text.StartsWith(XmlDeclaration, StringComparison.Ordinal), name);
            Assert.IsFalse(text.Contains('\r', StringComparison.Ordinal), name + " has a carriage return");
            if (MinimalPptx.PartNames.Contains("/" + name))
            {
                Assert.IsTrue(text.EndsWith('\n'), name + " lacks the final line end"); // the templates; OpcBuilder writes its own structures without one
            }

            Assert.IsNotNull(Parse(data).Root, name);
        }
    }

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void Parts_HaveTheRootElementsOfTheirType(MinimalPptxVariant variant)
    {
        Dictionary<string, byte[]> items = ReadItems(MinimalPptx.Build(variant));
        XNamespace p = P(variant);
        XNamespace a = A(variant);
        string extended = variant == MinimalPptxVariant.Strict
            ? "http://purl.oclc.org/ooxml/officeDocument/extendedProperties"
            : "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties";

        Assert.AreEqual(p + "presentation", ParsePart(items, MinimalPptx.PresentationPartName).Root!.Name);
        Assert.AreEqual(p + "presentationPr", ParsePart(items, MinimalPptx.PresentationPropertiesPartName).Root!.Name);
        Assert.AreEqual(p + "viewPr", ParsePart(items, MinimalPptx.ViewPropertiesPartName).Root!.Name);
        Assert.AreEqual(a + "tblStyleLst", ParsePart(items, MinimalPptx.TableStylesPartName).Root!.Name);
        Assert.AreEqual(p + "sldMaster", ParsePart(items, MinimalPptx.SlideMasterPartName).Root!.Name);
        Assert.AreEqual(p + "sldLayout", ParsePart(items, MinimalPptx.SlideLayoutPartName).Root!.Name);
        Assert.AreEqual(p + "sld", ParsePart(items, MinimalPptx.SlidePartName).Root!.Name);
        Assert.AreEqual(a + "theme", ParsePart(items, MinimalPptx.ThemePartName).Root!.Name);
        Assert.AreEqual(s_coreProperties + "coreProperties", ParsePart(items, MinimalPptx.CorePropertiesPartName).Root!.Name);
        Assert.AreEqual((XNamespace)extended + "Properties", ParsePart(items, MinimalPptx.ExtendedPropertiesPartName).Root!.Name);
    }

    [TestMethod]
    public void Transitional_UsesNoStrictNamespaceOrRelationshipType()
    {
        Dictionary<string, byte[]> items = ReadItems(MinimalPptx.Transitional());

        foreach ((string name, byte[] data) in items)
        {
            string text = System.Text.Encoding.UTF8.GetString(data);
            Assert.IsFalse(text.Contains("purl.oclc.org/ooxml", StringComparison.Ordinal), name);
        }

        Assert.IsTrue(NamespacesOf(ParsePart(items, MinimalPptx.PresentationPartName)).Contains("http://schemas.openxmlformats.org/presentationml/2006/main"));
        Assert.IsTrue(NamespacesOf(ParsePart(items, MinimalPptx.ThemePartName)).Contains("http://schemas.openxmlformats.org/drawingml/2006/main"));
    }

    [TestMethod]
    public void Strict_UsesNoTransitionalNamespaceOrRelationshipType()
    {
        Dictionary<string, byte[]> items = ReadItems(MinimalPptx.Strict());

        foreach ((string name, byte[] data) in items)
        {
            string text = System.Text.Encoding.UTF8.GetString(data);
            MatchCollection matches = s_transitionalDomainNamespace.Matches(text.Replace("\"", "\n", StringComparison.Ordinal).Replace("'", "\n", StringComparison.Ordinal));
            Assert.IsEmpty(matches, name);
            foreach (string ns in NamespacesOf(Parse(data)).Where(static n => n.Length > 0))
            {
                Assert.IsFalse(s_transitionalDomainNamespace.IsMatch(ns), $"{name}: {ns}");
            }
        }

        foreach (Relationship rel in ReadRelationships(items))
        {
            Assert.IsFalse(s_transitionalDomainNamespace.IsMatch(rel.Type), rel.Type);
        }

        Assert.IsTrue(NamespacesOf(ParsePart(items, MinimalPptx.PresentationPartName)).Contains("http://purl.oclc.org/ooxml/presentationml/main"));
        Assert.IsTrue(NamespacesOf(ParsePart(items, MinimalPptx.PresentationPartName)).Contains("http://purl.oclc.org/ooxml/officeDocument/relationships"));
        Assert.IsTrue(NamespacesOf(ParsePart(items, MinimalPptx.ThemePartName)).Contains("http://purl.oclc.org/ooxml/drawingml/main"));
        Assert.IsTrue(NamespacesOf(ParsePart(items, MinimalPptx.ExtendedPropertiesPartName)).Contains("http://purl.oclc.org/ooxml/officeDocument/extendedProperties"));
    }

    [TestMethod]
    public void PackageLevelMarkup_IsTheSameInBothVariants()
    {
        Dictionary<string, byte[]> transitional = ReadItems(MinimalPptx.Transitional());
        Dictionary<string, byte[]> strict = ReadItems(MinimalPptx.Strict());

        CollectionAssert.AreEqual(transitional[ContentTypesItem], strict[ContentTypesItem]);
        CollectionAssert.AreEqual(transitional["docProps/core.xml"], strict["docProps/core.xml"]);
    }

    [TestMethod]
    public void Variants_DifferOnlyInTheNamespaceNames()
    {
        foreach (string partName in MinimalPptx.PartNames)
        {
            string strict = MinimalPptx.GetPartXml(MinimalPptxVariant.Strict, partName)
                .Replace("http://purl.oclc.org/ooxml/drawingml/main", "http://schemas.openxmlformats.org/drawingml/2006/main", StringComparison.Ordinal)
                .Replace("http://purl.oclc.org/ooxml/presentationml/main", "http://schemas.openxmlformats.org/presentationml/2006/main", StringComparison.Ordinal)
                .Replace("http://purl.oclc.org/ooxml/officeDocument/relationships", "http://schemas.openxmlformats.org/officeDocument/2006/relationships", StringComparison.Ordinal)
                .Replace("http://purl.oclc.org/ooxml/officeDocument/extendedProperties", "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties", StringComparison.Ordinal)
                .Replace("http://purl.oclc.org/ooxml/officeDocument/docPropsVTypes", "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes", StringComparison.Ordinal);

            Assert.AreEqual(MinimalPptx.GetPartXml(MinimalPptxVariant.Transitional, partName), strict, partName);
        }
    }

    // ---- Structure of the parts (what the schemas require) ----

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void Presentation_HasTheSequenceOfCtPresentationAndValidIds(MinimalPptxVariant variant)
    {
        XNamespace p = P(variant);
        XElement presentation = Parse(Encode(MinimalPptx.GetPartXml(variant, MinimalPptx.PresentationPartName))).Root!;

        AssertChildren(presentation, "sldMasterIdLst", "sldIdLst", "sldSz", "notesSz", "defaultTextStyle");
        long masterId = long.Parse((string)presentation.Element(p + "sldMasterIdLst")!.Element(p + "sldMasterId")!.Attribute("id")!, CultureInfo.InvariantCulture);
        long slideId = long.Parse((string)presentation.Element(p + "sldIdLst")!.Element(p + "sldId")!.Attribute("id")!, CultureInfo.InvariantCulture);
        long layoutId = long.Parse(
            (string)Parse(Encode(MinimalPptx.GetPartXml(variant, MinimalPptx.SlideMasterPartName))).Root!.Element(p + "sldLayoutIdLst")!.Element(p + "sldLayoutId")!.Attribute("id")!,
            CultureInfo.InvariantCulture);

        Assert.IsGreaterThanOrEqualTo(FirstMasterOrLayoutId, masterId);
        Assert.IsGreaterThanOrEqualTo(FirstMasterOrLayoutId, layoutId);
        Assert.AreNotEqual(masterId, layoutId);
        Assert.IsTrue(slideId is >= 256 and < FirstMasterOrLayoutId);

        XElement size = presentation.Element(p + "sldSz")!;
        Assert.IsGreaterThan(0, int.Parse((string)size.Attribute("cx")!, CultureInfo.InvariantCulture));
        Assert.IsGreaterThan(0, int.Parse((string)size.Attribute("cy")!, CultureInfo.InvariantCulture));
        XElement notes = presentation.Element(p + "notesSz")!;
        Assert.IsGreaterThan(0, int.Parse((string)notes.Attribute("cx")!, CultureInfo.InvariantCulture));
        Assert.IsGreaterThan(0, int.Parse((string)notes.Attribute("cy")!, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void SlideMaster_HasTheSequenceOfCtSlideMasterAndTextStyles(MinimalPptxVariant variant)
    {
        XNamespace p = P(variant);
        XElement master = Parse(Encode(MinimalPptx.GetPartXml(variant, MinimalPptx.SlideMasterPartName))).Root!;

        AssertChildren(master, "cSld", "clrMap", "sldLayoutIdLst", "txStyles");
        AssertChildren(master.Element(p + "txStyles")!, "titleStyle", "bodyStyle", "otherStyle");
        foreach (XElement style in master.Element(p + "txStyles")!.Elements())
        {
            Assert.IsNotNull(style.Element(A(variant) + "lvl1pPr"), style.Name.LocalName);
        }

        XElement cSld = master.Element(p + "cSld")!;
        AssertChildren(cSld, "bg", "spTree");
        XElement bgRef = cSld.Element(p + "bg")!.Element(p + "bgRef")!;
        Assert.AreEqual("1001", (string)bgRef.Attribute("idx")!);
        Assert.IsNotNull(bgRef.Elements().Single());
    }

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void SlideMaster_ColorMapNamesEveryThemeSlot(MinimalPptxVariant variant)
    {
        XElement clrMap = Parse(Encode(MinimalPptx.GetPartXml(variant, MinimalPptx.SlideMasterPartName))).Root!.Element(P(variant) + "clrMap")!;

        CollectionAssert.AreEquivalent(s_clrMapAttributes, clrMap.Attributes().Select(static a => a.Name.LocalName).ToArray());
        foreach (XAttribute attribute in clrMap.Attributes())
        {
            Assert.Contains(attribute.Value, s_themeColorSlots, attribute.Name.LocalName);
        }
    }

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void Theme_HasEveryRequiredElementOfTheThemeElements(MinimalPptxVariant variant)
    {
        XNamespace a = A(variant);
        XElement theme = Parse(Encode(MinimalPptx.GetPartXml(variant, MinimalPptx.ThemePartName))).Root!;

        Assert.IsNotNull(theme.Attribute("name"));
        AssertChildren(theme, "themeElements", "objectDefaults", "extraClrSchemeLst");
        XElement elements = theme.Element(a + "themeElements")!;
        AssertChildren(elements, "clrScheme", "fontScheme", "fmtScheme");

        XElement colors = elements.Element(a + "clrScheme")!;
        Assert.IsNotNull(colors.Attribute("name"));
        AssertChildren(colors, s_themeColorSlots);
        foreach (XElement slot in colors.Elements())
        {
            XElement color = slot.Elements().Single();
            Assert.IsTrue(color.Name.LocalName is "srgbClr" or "sysClr", slot.Name.LocalName);
            if (color.Name.LocalName == "srgbClr")
            {
                Assert.IsTrue(Regex.IsMatch((string)color.Attribute("val")!, "^[0-9A-F]{6}$", RegexOptions.CultureInvariant), slot.Name.LocalName);
            }
            else
            {
                Assert.IsNotNull(color.Attribute("val"));
                Assert.IsTrue(Regex.IsMatch((string)color.Attribute("lastClr")!, "^[0-9A-F]{6}$", RegexOptions.CultureInvariant), slot.Name.LocalName);
            }
        }

        XElement fonts = elements.Element(a + "fontScheme")!;
        Assert.IsNotNull(fonts.Attribute("name"));
        AssertChildren(fonts, "majorFont", "minorFont");
        foreach (XElement font in fonts.Elements())
        {
            AssertChildren(font, "latin", "ea", "cs");
            foreach (XElement face in font.Elements())
            {
                Assert.IsNotNull(face.Attribute("typeface"), font.Name.LocalName + "/" + face.Name.LocalName);
            }

            Assert.IsGreaterThan(0, ((string)font.Element(a + "latin")!.Attribute("typeface")!).Length);
        }

        XElement formats = elements.Element(a + "fmtScheme")!;
        Assert.IsNotNull(formats.Attribute("name"));
        AssertChildren(formats, "fillStyleLst", "lnStyleLst", "effectStyleLst", "bgFillStyleLst");
        foreach (XElement list in formats.Elements())
        {
            Assert.IsGreaterThanOrEqualTo(3, list.Elements().Count(), list.Name.LocalName);
        }

        foreach (XElement line in formats.Element(a + "lnStyleLst")!.Elements())
        {
            Assert.AreEqual("ln", line.Name.LocalName);
        }

        foreach (XElement effect in formats.Element(a + "effectStyleLst")!.Elements())
        {
            AssertChildren(effect, "effectLst");
        }
    }

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void Slide_HasATitleAndABodyPlaceholderThatTheLayoutAndTheMasterDefine(MinimalPptxVariant variant)
    {
        XNamespace p = P(variant);
        XElement slide = Parse(Encode(MinimalPptx.GetPartXml(variant, MinimalPptx.SlidePartName))).Root!;
        XElement layout = Parse(Encode(MinimalPptx.GetPartXml(variant, MinimalPptx.SlideLayoutPartName))).Root!;
        XElement master = Parse(Encode(MinimalPptx.GetPartXml(variant, MinimalPptx.SlideMasterPartName))).Root!;

        AssertChildren(slide, "cSld", "clrMapOvr");
        AssertChildren(layout, "cSld", "clrMapOvr");
        Assert.AreEqual("tx", (string)layout.Attribute("type")!);

        string[] slideKeys = PlaceholderKeys(slide, p);
        CollectionAssert.AreEqual(s_slidePlaceholders, slideKeys);
        CollectionAssert.AreEqual(slideKeys, PlaceholderKeys(layout, p));
        CollectionAssert.AreEqual(slideKeys, PlaceholderKeys(master, p));

        foreach (XElement root in new[] { slide, layout, master })
        {
            XElement tree = root.Element(p + "cSld")!.Element(p + "spTree")!;
            Assert.AreEqual(p + "nvGrpSpPr", tree.Elements().First().Name);
            Assert.AreEqual(p + "grpSpPr", tree.Elements().Skip(1).First().Name);
            string[] ids = [.. tree.Descendants(p + "cNvPr").Select(static e => (string)e.Attribute("id")!)];
            Assert.HasCount(ids.Distinct().Count(), ids, root.Name.LocalName + " shape ids are unique");
            Assert.AreEqual("1", ids[0]);
            foreach (XElement shape in tree.Elements(p + "sp"))
            {
                AssertChildren(shape, "nvSpPr", "spPr", "txBody");
                AssertChildren(shape.Element(p + "txBody")!, "bodyPr", "lstStyle", "p");
            }
        }

        string[] texts = [.. slide.Descendants(A(variant) + "t").Select(static t => t.Value)];
        CollectionAssert.AreEqual(s_slideTexts, texts);
    }

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void Master_PlaceholdersCarryTheGeometryThatTheLayoutAndSlideInherit(MinimalPptxVariant variant)
    {
        XNamespace p = P(variant);
        XNamespace a = A(variant);
        XElement master = Parse(Encode(MinimalPptx.GetPartXml(variant, MinimalPptx.SlideMasterPartName))).Root!;

        foreach (XElement shape in master.Descendants(p + "sp"))
        {
            XElement transform = shape.Element(p + "spPr")!.Element(a + "xfrm")!;
            Assert.IsNotNull(transform.Element(a + "off"));
            Assert.IsGreaterThan(0, int.Parse((string)transform.Element(a + "ext")!.Attribute("cx")!, CultureInfo.InvariantCulture));
            Assert.IsGreaterThan(0, int.Parse((string)transform.Element(a + "ext")!.Attribute("cy")!, CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void DocumentProperties_HaveFixedDatesAndTheSlideCount(MinimalPptxVariant variant)
    {
        XElement core = Parse(Encode(MinimalPptx.GetPartXml(variant, MinimalPptx.CorePropertiesPartName))).Root!;
        DateTimeOffset expected = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        foreach (string name in new[] { "created", "modified" })
        {
            XElement date = core.Element(s_dcterms + name)!;
            Assert.AreEqual("dcterms:W3CDTF", (string)date.Attribute(s_xsi + "type")!);
            Assert.AreEqual(expected, DateTimeOffset.Parse(date.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal));
        }

        XElement app = Parse(Encode(MinimalPptx.GetPartXml(variant, MinimalPptx.ExtendedPropertiesPartName))).Root!;
        Assert.AreEqual("1", app.Elements().Single(static e => e.Name.LocalName == "Slides").Value);
    }

    // ---- Determinism, independence, API ----

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void Build_IsDeterministic(MinimalPptxVariant variant)
    {
        byte[] first = MinimalPptx.Build(variant);
        byte[] second = MinimalPptx.Build(variant);

        CollectionAssert.AreEqual(first, second);
        CollectionAssert.AreEqual(first, MinimalPptx.CreateBuilder(variant).Build());
    }

    [TestMethod]
    public void TransitionalAndStrict_AreTheVariantsOfBuild()
    {
        CollectionAssert.AreEqual(MinimalPptx.Build(MinimalPptxVariant.Transitional), MinimalPptx.Transitional());
        CollectionAssert.AreEqual(MinimalPptx.Build(MinimalPptxVariant.Strict), MinimalPptx.Strict());
        CollectionAssert.AreNotEqual(MinimalPptx.Transitional(), MinimalPptx.Strict());
        CollectionAssert.AreEqual(MinimalPptx.Build(MinimalPptxVariant.Transitional), MinimalPptx.CreateBuilder().Build());
    }

    [TestMethod]
    public void CreateBuilder_ReturnsAnIndependentBuilderWhosePartsAFixtureCanModify()
    {
        byte[] baseline = MinimalPptx.Transitional();

        OpcBuilder builder = MinimalPptx.CreateBuilder();
        CollectionAssert.AreEqual(MinimalPptx.PartNames.ToArray(), builder.Parts.Select(static p => p.PartName).ToArray());
        builder.Parts.Single(p => p.PartName == MinimalPptx.SlidePartName).Relationships.Add(
            new OpcRelationship(Type(MinimalPptxVariant.Transitional, "hyperlink"), "https://example.com/") { Id = "rId9", TargetMode = OpcTargetMode.External });
        byte[] modified = builder.Build();

        CollectionAssert.AreNotEqual(baseline, modified);
        CollectionAssert.AreEqual(baseline, MinimalPptx.Transitional());
        Relationship extra = ReadRelationships(ReadItems(modified)).Single(static r => r.External);
        Assert.AreEqual("rId9", extra.Id);
        Assert.AreEqual("/ppt/slides/slide1.xml", extra.Source);
        Assert.IsEmpty(CheckPackage(modified));
    }

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void GetPartXml_ReturnsTheEmbeddedTextOfEveryPart(MinimalPptxVariant variant)
    {
        Dictionary<string, byte[]> items = ReadItems(MinimalPptx.Build(variant));

        foreach (string partName in MinimalPptx.PartNames)
        {
            string xml = MinimalPptx.GetPartXml(variant, partName);
            Assert.IsTrue(xml.StartsWith(XmlDeclaration, StringComparison.Ordinal), partName);
            Assert.AreEqual(xml, System.Text.Encoding.UTF8.GetString(items[partName[1..]]), partName);
        }
    }

    [TestMethod]
    public void GetPartXml_RejectsAPartThatIsNotInTheDeck()
    {
        Assert.ThrowsExactly<ArgumentException>(() => MinimalPptx.GetPartXml(MinimalPptxVariant.Transitional, "/ppt/slides/slide2.xml"));
        Assert.ThrowsExactly<ArgumentNullException>(() => MinimalPptx.GetPartXml(MinimalPptxVariant.Transitional, null!));
    }

    private static byte[] Encode(string xml)
    {
        return new System.Text.UTF8Encoding(false).GetBytes(xml);
    }

    private static string[] PlaceholderKeys(XElement root, XNamespace p)
    {
        return
        [
            .. root.Descendants(p + "ph").Select(static ph =>
                ((string?)ph.Attribute("type") ?? "obj") + "/" + ((string?)ph.Attribute("idx") ?? "0")),
        ];
    }
}
