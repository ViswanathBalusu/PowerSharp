// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Harness;
using PowerSharp.Testing.Reporting;
using XmlLoadOptions = System.Xml.Linq.LoadOptions;
using XmlSaveOptions = System.Xml.Linq.SaveOptions;

namespace PowerSharp.Conformance.Tests;

/// <summary>
/// T36.03.04 (TR-TST-007): the harness over fixture pairs that are identical, differ only by normalization rules, or have a real change in each kind of part, and over subjects that do
/// one kind of damage each. The packages are built in memory.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-TST-007")]
public sealed class RoundTripHarnessTests
{
    private const string Slide = "ppt/slides/slide1.xml";
    private const string SlideRelationships = "ppt/slides/_rels/slide1.xml.rels";
    private const string ContentTypes = "[Content_Types].xml";
    private const string OfficeRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    // The files of the corpus store that hold a PPTX package which is not encrypted. The subsets have no members yet, so they are named here.
    private static readonly string[] s_storeFiles =
    [
        "team-authored/artistic-effect-picture",
        "team-authored/placeholder-index-match",
        "team-authored/placeholder-master-without-body-footer",
        "team-authored/placeholder-notes-master-without-header-footer",
        "team-authored/placeholder-orphan",
        "team-authored/placeholder-patched-cameo",
        "team-authored/placeholder-patched-first-in-z-order",
        "team-authored/placeholder-patched-layout-header-slide-image",
        "team-authored/placeholder-patched-type-fallback",
        "team-authored/svg-picture",
        "team-authored/svg-picture-link",
    ];

    private static readonly Lazy<byte[]> s_deck = new(BuildDeck);

    private static byte[] Deck => s_deck.Value;

    // The minimal presentation with two pictures on its slide and a part of each kind that is not in it. The bytes of the media only have to be bytes.
    private static byte[] BuildDeck()
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        OpcPart slide = builder.Parts.Single(static p => p.PartName == MinimalPptx.SlidePartName);
        const string Picture = "<p:pic><p:nvPicPr><p:cNvPr id=\"{0}\" name=\"Picture {0}\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rId{0}\"/></p:blipFill>"
            + "<p:spPr><a:xfrm><a:off x=\"{0}\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm></p:spPr></p:pic>";
        string xml = slide.Xml!.Replace(
            "</p:spTree>",
            Picture.Replace("{0}", "11", StringComparison.Ordinal) + Picture.Replace("{0}", "12", StringComparison.Ordinal) + "</p:spTree>",
            StringComparison.Ordinal);
        OpcPart pictures = new(slide.PartName, slide.ContentType, xml);
        foreach (OpcRelationship relationship in slide.Relationships)
        {
            pictures.Relationships.Add(relationship);
        }

        pictures.AddRelationship(OfficeRelationships + "image", "../media/image1.png", id: "rId11");
        pictures.AddRelationship(OfficeRelationships + "image", "../media/image2.png", id: "rId12");
        pictures.AddRelationship(OfficeRelationships + "image", "../media/logo.svg", id: "rId13");
        pictures.AddRelationship(OfficeRelationships + "vmlDrawing", "../drawings/vmlDrawing1.vml", id: "rId14");
        pictures.AddRelationship(OfficeRelationships + "oleObject", "../embeddings/oleObject1.bin", id: "rId15");
        pictures.AddRelationship(OfficeRelationships + "hyperlink", "https://example.com/", OpcTargetMode.External, "rId16");
        builder.Parts[builder.Parts.IndexOf(slide)] = pictures;
        builder.AddPart("/ppt/media/image1.png", "image/png", [1, 2, 3, 4, 5, 6, 7, 8]);
        builder.AddPart("/ppt/media/image2.png", "image/png", [8, 7, 6, 5, 4, 3, 2, 1]);
        builder.AddPart("/ppt/media/logo.svg", "image/svg+xml", "<svg xmlns=\"http://www.w3.org/2000/svg\"><path d=\"M0 0\"/></svg>");
        builder.AddPart("/ppt/drawings/vmlDrawing1.vml", "application/vnd.openxmlformats-officedocument.vmlDrawing", "<xml xmlns:v=\"urn:schemas-microsoft-com:vml\"><v:shape id=\"s1\"><v:fill on=\"t\"/></v:shape></xml>");
        builder.AddPart("/ppt/embeddings/oleObject1.bin", "application/vnd.openxmlformats-officedocument.oleObject", [0, 1, 0, 1]);
        builder.AddPart("/customXml/item1.xml", "application/xml", "<root xmlns=\"urn:custom\"><item/></root>");
        builder.AddPackageRelationship(OfficeRelationships + "customXml", "customXml/item1.xml", id: "rIdCustom");
        return builder.Build();
    }

    // ---- editing a package ------------------------------------------------------------------------------------------------------------------

    private static byte[] Rezip(byte[] package, Action<List<(string Name, byte[] Data)>> edit, CompressionLevel level = CompressionLevel.NoCompression, int year = 1980, string? comment = null)
    {
        List<(string Name, byte[] Data)> entries = [];
        using (ZipArchive source = new(new MemoryStream(package), ZipArchiveMode.Read))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                using MemoryStream data = new();
                using Stream stream = entry.Open();
                stream.CopyTo(data);
                entries.Add((entry.FullName, data.ToArray()));
            }
        }

        edit(entries);
        using MemoryStream output = new();
        using (ZipArchive target = new(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, byte[] data) in entries)
            {
                ZipArchiveEntry entry = target.CreateEntry(name, level);
                entry.LastWriteTime = new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using Stream stream = entry.Open();
                stream.Write(data);
            }

            target.Comment = comment ?? string.Empty;
        }

        return output.ToArray();
    }

    private static byte[] EditBytes(byte[] package, string entry, Func<byte[], byte[]> edit)
    {
        return Rezip(package, entries =>
        {
            int index = entries.FindIndex(e => e.Name == entry);
            entries[index] = (entry, edit(entries[index].Data));
        });
    }

    private static byte[] EditText(byte[] package, string entry, string find, string replace)
    {
        return EditBytes(package, entry, data =>
        {
            string text = Encoding.UTF8.GetString(data);
            Assert.AreEqual(1, text.Split(find).Length - 1, "The fixture must have '" + find + "' once in " + entry + ".");
            return Encoding.UTF8.GetBytes(text.Replace(find, replace, StringComparison.Ordinal));
        });
    }

    private static string[] Summary(IEnumerable<RoundTripFinding> findings)
    {
        return [.. findings.Select(static f => f.RuleId + " " + f.Part + " " + (f.Path is null ? string.Empty : f.Path + " ") + f.Kind)];
    }

    private static PackageComparison CompareWithDeck(byte[] actual, params string[] failures)
    {
        PackageComparison comparison = PackageComparer.Compare(Deck, actual);
        CollectionAssert.AreEqual(failures, Summary(comparison.Failures), string.Join('\n', comparison.Failures));
        return comparison;
    }

    private static IRoundTripSubject Subject(Func<byte[], byte[]> save)
    {
        return RoundTripSubject.Create(
            "pptx",
            static input =>
            {
                using MemoryStream data = new();
                input.CopyTo(data);
                return data.ToArray();
            },
            (document, output) => output.Write(save(document)));
    }

    // ---- identical and normalization-only pairs ------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-TST-090")]
    public void RunFile_SubjectThatChangesNothing_PassesWithoutAnyDifference()
    {
        RoundTripFileResult result = new RoundTripHarness(Subject(static data => data)).RunFile("deck", Deck);

        Assert.AreEqual(RoundTripOutcome.Passed, result.Outcome);
        Assert.IsEmpty(result.Failures);
        Assert.IsEmpty(result.Accepted);
    }

    [TestMethod]
    [Requirement("FR-TST-092")]
    public void RunFile_SubjectThatOnlyNormalizes_PassesAndCitesTheRules()
    {
        // Everything a correct writer may do at once: other IDs (the two pictures exchange theirs), another order of relationships and entries, deflate and times, a default content
        // type, other prefixes, attribute order, lexical forms and an explicit default.
        byte[] normalized = Normalize(Deck);
        Assert.IsFalse(normalized.AsSpan().SequenceEqual(Deck));

        RoundTripFileResult result = new RoundTripHarness(Subject(data => data.AsSpan().SequenceEqual(normalized) ? data : Normalize(data))).RunFile("deck", Deck);

        Assert.AreEqual(RoundTripOutcome.Passed, result.Outcome, string.Join('\n', result.Failures));
        Assert.AreEqual("NR-36-01 NR-36-02 NR-36-03 NR-36-04 NR-36-05 NR-36-08 NR-36-09 NR-36-10 NR-36-11 NR-36-12", string.Join(' ', result.AcceptedCounts.Keys));
    }

    private static byte[] Normalize(byte[] package)
    {
        byte[] edited = EditText(package, SlideRelationships, "rId11", "rIdX");
        edited = EditText(edited, SlideRelationships, "rId12", "rId11");
        edited = EditText(edited, SlideRelationships, "rIdX", "rId12");
        edited = EditText(edited, Slide, "r:embed=\"rId11\"", "r:embed=\"rIdX\"");
        edited = EditText(edited, Slide, "r:embed=\"rId12\"", "r:embed=\"rId11\"");
        edited = EditText(edited, Slide, "r:embed=\"rIdX\"", "r:embed=\"rId12\"");
        edited = EditText(edited, Slide, "<a:off x=\"11\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/>", "<q:off xmlns:q=\"http://schemas.openxmlformats.org/drawingml/2006/main\" y=\"02\" x=\"11\"/>\n<a:ext cx=\"3\" cy=\"4\"/><!-- c -->");
        edited = EditText(edited, Slide, "<p:cNvPr id=\"12\" name=\"Picture 12\"/>", "<p:cNvPr id=\"12\" name=\"Picture 12\" hidden=\"0\"/>");
        edited = EditBytes(edited, SlideRelationships, static data =>
        {
            var root = XElement.Parse(Encoding.UTF8.GetString(data));
            root.ReplaceNodes(root.Elements().Reverse().ToArray());
            return Encoding.UTF8.GetBytes(root.ToString());
        });
        edited = EditBytes(edited, ContentTypes, static data =>
        {
            var root = XElement.Parse(Encoding.UTF8.GetString(data));
            root.Elements().Where(static e => (string?)e.Attribute("PartName") == "/customXml/item1.xml").Remove();
            root.Elements().Where(static e => (string?)e.Attribute("Extension") == "xml").Remove();
            root.Add(new XElement(root.Name.Namespace + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")));
            return Encoding.UTF8.GetBytes(root.ToString());
        });
        return Rezip(edited, static entries => entries.Reverse(1, entries.Count - 1), CompressionLevel.Optimal, year: 2020);
    }

    [TestMethod]
    [DataRow("NR-36-05", "PSH-RT-003")]
    [DataRow("NR-36-10", "PSH-RT-010")]
    [DataRow("NR-36-11", "PSH-RT-002")]
    [DataRow("NR-36-12", "PSH-RT-003")]
    [Requirement("FR-TST-092")]
    public void Compare_PackageRuleIsRemoved_TheDifferenceIsAFailure(string rule, string finding)
    {
        PackageComparison comparison = PackageComparer.Compare(Deck, Normalize(Deck), NormalizationProfile.Default.Without(rule));

        Assert.IsNotEmpty(comparison.Failures);
        Assert.IsTrue(comparison.Failures.Any(f => f.RuleId == finding), string.Join('\n', comparison.Failures));
    }

    [TestMethod]
    [Requirement("FR-TST-091")]
    public void Compare_RelationshipTargetIsSpelledAbsolute_IsTheSameTarget()
    {
        PackageComparison comparison = CompareWithDeck(EditText(Deck, SlideRelationships, "../media/image1.png", "/ppt/media/image1.png"));

        Assert.AreEqual("NR-36-05", comparison.Accepted.Single(static f => f.Kind == "RelationshipSpelling").AcceptedByRule);
    }

    // ---- a real change in each kind of part ------------------------------------------------------------------------------------------------------

    /// <summary>Kind of part, entry, text to replace, new text, and the failures.</summary>
    public static IEnumerable<(string Kind, string Entry, string Find, string Replace, string Failures)> XmlChanges()
    {
        yield return ("slide", Slide, "name=\"Picture 12\"", "name=\"Picture 13\"", "PSH-RT-004 /ppt/slides/slide1.xml /p:sld/p:cSld/p:spTree/p:pic[2]/p:nvPicPr/p:cNvPr@name AttributeValue");
        yield return ("slide, a picture shows another image", Slide, "r:embed=\"rId11\"", "r:embed=\"rId12\"", "PSH-RT-004 /ppt/slides/slide1.xml /p:sld/p:cSld/p:spTree/p:pic[1]/p:blipFill/a:blip@r:embed AttributeValue");
        yield return ("custom XML, whitespace", "customXml/item1.xml", "<item/>", " <item/>", "PSH-RT-004 /customXml/item1.xml /Q{urn:custom}root/text() Text");
        yield return ("VML", "ppt/drawings/vmlDrawing1.vml", "on=\"t\"", "on=\"f\"", "PSH-RT-004 /ppt/drawings/vmlDrawing1.vml /xml/v:shape/v:fill@on AttributeValue");
        yield return ("SVG image, compared by its bytes", "ppt/media/logo.svg", "/></svg>", " /></svg>", "PSH-RT-005 /ppt/media/logo.svg Bytes");
        yield return (
            "a relationship target",
            SlideRelationships,
            "../media/image2.png",
            "../media/image1.png",
            "PSH-RT-003 /ppt/slides/slide1.xml MissingRelationship;PSH-RT-003 /ppt/slides/slide1.xml UnexpectedRelationship;PSH-RT-004 /ppt/slides/slide1.xml /p:sld/p:cSld/p:spTree/p:pic[2]/p:blipFill/a:blip@r:embed AttributeValue");
        yield return ("an external target", SlideRelationships, "https://example.com/", "https://example.com", "PSH-RT-003 /ppt/slides/slide1.xml MissingRelationship;PSH-RT-003 /ppt/slides/slide1.xml UnexpectedRelationship");
        yield return ("a content type", ContentTypes, "application/vnd.openxmlformats-officedocument.oleObject", "application/octet-stream", "PSH-RT-002 /ppt/embeddings/oleObject1.bin ContentType");
    }

    [TestMethod]
    [DynamicData(nameof(XmlChanges))]
    [Requirement("FR-TST-091")]
    [Requirement("FR-TST-116")]
    public void Compare_OneChangeInAPart_IsReportedAtItsPlaceAndNowhereElse(string kind, string entry, string find, string replace, string failures)
    {
        Assert.IsNotNull(kind);
        CompareWithDeck(EditText(Deck, entry, find, replace), failures.Split(';'));
    }

    /// <summary>Every entry of the fixture, so that no kind of part is forgotten.</summary>
    public static IEnumerable<object[]> Entries()
    {
        using ZipArchive archive = new(new MemoryStream(BuildDeck()), ZipArchiveMode.Read);
        return [.. archive.Entries.Select(static e => new object[] { e.FullName })];
    }

    [TestMethod]
    [DynamicData(nameof(Entries))]
    [Requirement("FR-TST-090")]
    [Requirement("FR-TST-091")]
    public void Compare_AnyEntryIsRemovedOrRenamed_Fails(string entry)
    {
        byte[] removed = Rezip(Deck, entries => entries.RemoveAll(e => e.Name == entry));
        byte[] renamed = Rezip(Deck, entries =>
        {
            int index = entries.FindIndex(e => e.Name == entry);
            entries[index] = (entry + "x", entries[index].Data);
        });

        Assert.IsNotEmpty(PackageComparer.Compare(Deck, removed).Failures);
        Assert.IsNotEmpty(PackageComparer.Compare(Deck, renamed).Failures);
        Assert.IsNotEmpty(PackageComparer.Compare(removed, Deck).Failures, "In the other direction.");
    }

    [TestMethod]
    [DynamicData(nameof(Entries))]
    [Requirement("FR-TST-090")]
    public void Compare_OneByteOfAnyEntryIsChanged_Fails(string entry)
    {
        // The last letter or digit before the end: in XML that is the end tag, so the part is damaged, and elsewhere a byte of the data.
        byte[] damaged = EditBytes(Deck, entry, static data =>
        {
            byte[] copy = [.. data];
            int index = Math.Max(0, Array.FindLastIndex(copy, static b => char.IsAsciiLetterOrDigit((char)b)));
            copy[index] ^= 2;
            return copy;
        });

        Assert.HasCount(1, PackageComparer.Compare(Deck, damaged).Failures);
    }

    [TestMethod]
    [Requirement("FR-TST-091")]
    public void Compare_APartMoreOrLess_IsNamed()
    {
        byte[] more = Rezip(Deck, static entries => entries.Add(("ppt/media/image3.png", [1])));

        CompareWithDeck(more, "PSH-RT-001 /ppt/media/image3.png UnexpectedPart");
        Assert.AreEqual("PSH-RT-001 /ppt/media/image3.png MissingPart", Summary(PackageComparer.Compare(more, Deck).Failures).Single());
        CompareWithDeck(Rezip(Deck, static entries => entries.Add(("ppt/media/_rels/image1.png.rels", Encoding.UTF8.GetBytes("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>")))), "PSH-RT-001 /ppt/media/_rels/image1.png.rels UnexpectedPart");
    }

    [TestMethod]
    [Requirement("FR-TST-091")]
    public void Compare_ASecondRelationshipToTheSameTarget_IsReported()
    {
        byte[] twice = EditText(Deck, SlideRelationships, "</Relationships>", "<Relationship Id=\"rId99\" Type=\"" + OfficeRelationships + "image\" Target=\"../media/image1.png\"/></Relationships>");

        CompareWithDeck(twice, "PSH-RT-003 /ppt/slides/slide1.xml UnexpectedRelationship");
    }

    [TestMethod]
    public void Compare_FolderEntriesAndArchiveComment_AreReported()
    {
        CompareWithDeck(Rezip(Deck, static entries => entries.Add(("ppt/", [])), comment: "x"), "PSH-RT-010 (package) ArchiveComment", "PSH-RT-010 (package) FolderEntries");
    }

    [TestMethod]
    [Requirement("FR-TST-091")]
    public void Compare_AmbiguousOrUnreadablePackage_IsAFailureAndNoException()
    {
        CompareWithDeck([], "PSH-RT-009 (package) OutputUnreadable");
        CompareWithDeck(Deck[..^30], "PSH-RT-009 (package) OutputUnreadable");
        CompareWithDeck(Rezip(Deck, static entries => entries.Add((Slide, entries.Find(static e => e.Name == Slide).Data))), "PSH-RT-009 (package) OutputUnreadable");
        CompareWithDeck(Rezip(Deck, static entries => entries.Add((Slide.ToUpperInvariant(), []))), "PSH-RT-009 (package) OutputUnreadable");
        CompareWithDeck(EditText(Deck, SlideRelationships, "rId12", "rId11"), "PSH-RT-009 (package) OutputUnreadable");
        CompareWithDeck(EditText(Deck, SlideRelationships, "</Relationships>", "<x/></Relationships>"), "PSH-RT-009 (package) OutputUnreadable");
        Assert.AreEqual("PSH-RT-009 (package) InputUnreadable", Summary(PackageComparer.Compare([], Deck).Failures).Single());
    }

    [TestMethod]
    [Requirement("FR-TST-116")]
    public void Compare_DiagramDataNamesARelationshipOfItsSlide_IsComparedThroughTheSlide()
    {
        // [MS-ODRAWXML] dataModelExt: the drawing of a diagram is named in the data part by a relationship of the slide that shows it.
        static byte[] WithDiagram(string drawingId, string namedId)
        {
            byte[] deck = EditText(
                Deck,
                SlideRelationships,
                "</Relationships>",
                "<Relationship Id=\"rId30\" Type=\"" + OfficeRelationships + "diagramData\" Target=\"../diagrams/data1.xml\"/><Relationship Id=\"" + drawingId + "\" Type=\"urn:drawing\" Target=\"../diagrams/drawing1.xml\"/></Relationships>");
            deck = EditText(deck, ContentTypes, "</Types>", "<Override PartName=\"/ppt/diagrams/data1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.drawingml.diagramData+xml\"/></Types>");
            string data = "<dsp:dataModelExt xmlns:dsp=\"http://schemas.microsoft.com/office/drawing/2008/diagram\" relId=\"" + namedId + "\"/>";
            return Rezip(deck, entries => entries.AddRange([("ppt/diagrams/data1.xml", Encoding.UTF8.GetBytes(data)), ("ppt/diagrams/drawing1.xml", Encoding.UTF8.GetBytes("<d/>"))]));
        }

        byte[] expected = WithDiagram("rId31", "rId31");

        Assert.AreEqual(string.Empty, string.Join('\n', PackageComparer.Compare(expected, WithDiagram("rId40", "rId40")).Failures));
        Assert.AreEqual(
            "PSH-RT-004 /ppt/diagrams/data1.xml /dsp:dataModelExt@relId AttributeValue",
            Summary(PackageComparer.Compare(expected, WithDiagram("rId40", "rId31")).Failures).Single(),
            "The bytes of the part are the same, but its ID leads nowhere.");
    }

    // ---- subjects that do damage -------------------------------------------------------------------------------------------------------------------

    /// <summary>The damage, what it does to a saved package, and the failures of the comparison.</summary>
    public static IEnumerable<(string Damage, Func<byte[], byte[]> Save, string Failure)> Damages()
    {
        yield return (
            "drops an attribute",
            static data => Replace(data, Slide, " name=\"Picture 12\"", string.Empty),
            "PSH-RT-004 /ppt/slides/slide1.xml /p:sld/p:cSld/p:spTree/p:pic[2]/p:nvPicPr/p:cNvPr@name MissingAttribute");
        yield return (
            "reorders children",
            static data => Replace(data, Slide, "<a:off x=\"11\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/>", "<a:ext cx=\"3\" cy=\"4\"/><a:off x=\"11\" y=\"2\"/>"),
            "PSH-RT-004 /ppt/slides/slide1.xml /p:sld/p:cSld/p:spTree/p:pic[1]/p:spPr/a:xfrm/a:off ChildOrder");
        yield return ("changes a relationship target", static data => Replace(data, SlideRelationships, "../media/logo.svg", "../media/image1.png"), "PSH-RT-003 /ppt/slides/slide1.xml MissingRelationship");
        yield return (
            "duplicates an element",
            static data => Replace(data, Slide, "<a:off x=\"12\" y=\"2\"/>", "<a:off x=\"12\" y=\"2\"/><a:off x=\"12\" y=\"2\"/>"),
            "PSH-RT-004 /ppt/slides/slide1.xml /p:sld/p:cSld/p:spTree/p:pic[2]/p:spPr/a:xfrm/a:off[2] UnexpectedElement");
        yield return ("changes one byte of an image", static data => EditBytes(data, "ppt/media/image1.png", static image => [.. image[..3], 99, .. image[4..]]), "PSH-RT-005 /ppt/media/image1.png Bytes");

        // Without the check of EditText that the text is there: the second pass gets a package that is damaged already.
        static byte[] Replace(byte[] package, string entry, string find, string replace)
        {
            return EditBytes(package, entry, data => Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(data).Replace(find, replace, StringComparison.Ordinal)));
        }
    }

    [TestMethod]
    [DynamicData(nameof(Damages))]
    [Requirement("FR-TST-092")]
    public void RunFile_SubjectThatDoesDamage_FailsWithTheDamage(string damage, Func<byte[], byte[]> save, string failure)
    {
        RoundTripFileResult result = new RoundTripHarness(Subject(save)).RunFile("deck", Deck);

        Assert.AreEqual(RoundTripOutcome.Failed, result.Outcome, damage);
        CollectionAssert.Contains(Summary(result.Failures), failure, string.Join('\n', result.Failures));
        Assert.IsTrue(result.Failures.All(static f => HarnessRules.RoundTrip.Any(r => r.Id == f.RuleId)), "Every finding cites a rule of the harness.");
    }

    [TestMethod]
    [Requirement("FR-TST-093")]
    public void RunFile_SecondSaveDiffersInAnAcceptedWay_FailsStill()
    {
        // Each save puts another comment into the slide: no semantic difference, but the outputs are not the same bytes.
        int saves = 0;
        byte[] Save(byte[] data)
        {
            return EditBytes(data, Slide, slide => [.. slide, .. Encoding.UTF8.GetBytes("<!-- " + ++saves + " -->")]);
        }

        RoundTripFinding failure = new RoundTripHarness(Subject(Save)).RunFile("deck", Deck).Failures.Single();

        Assert.AreEqual("PSH-RT-006", failure.RuleId);
        StringAssert.Contains(failure.Actual, "parts that differ: /ppt/slides/slide1.xml");
    }

    [TestMethod]
    [Requirement("FR-TST-093")]
    public void RunFile_SecondSaveDiffersInTheContainerOnly_Fails()
    {
        int year = 1990;
        RoundTripFinding failure = new RoundTripHarness(Subject(data => Rezip(data, static _ => { }, year: year++))).RunFile("deck", Deck).Failures.Single();

        Assert.AreEqual("PSH-RT-006", failure.RuleId);
        StringAssert.Contains(failure.Actual, "the parts are equal");
    }

    [TestMethod]
    [DataRow(1, "Load", "the first pass threw System.NotSupportedException: no 1")]
    [DataRow(2, "Save", "the first pass threw System.NotSupportedException: no 2")]
    [DataRow(3, "Load", "the second pass threw System.NotSupportedException: no 3")]
    [DataRow(4, "Save", "the second pass threw System.NotSupportedException: no 4")]
    public void RunFile_SubjectThrows_IsAFailureOfTheFile(int failingCall, string step, string message)
    {
        int calls = 0;
        IRoundTripSubject subject = RoundTripSubject.Create(
            "pptx",
            _ => ++calls == failingCall ? throw new NotSupportedException("no " + calls) : new object(),
            (_, output) =>
            {
                if (++calls == failingCall)
                {
                    throw new NotSupportedException("no " + calls);
                }

                output.Write(Deck);
            });

        RoundTripFinding failure = new RoundTripHarness(subject).RunFile("deck", Deck).Failures.Single();

        Assert.AreEqual("PSH-RT-008", failure.RuleId);
        Assert.AreEqual(step, failure.Kind);
        Assert.AreEqual(message, failure.Actual);
    }

    private static IRoundTripSubject Refusing(int refusedCall, Func<byte[], byte[]> save)
    {
        int calls = 0;
        void Count()
        {
            if (++calls == refusedCall)
            {
                throw new FeatureNotSupportedException(DiagnosticCode.Parse("PSA3102"), "not yet");
            }
        }

        IRoundTripSubject inner = Subject(save);
        return RoundTripSubject.Create(
            "pptx",
            input =>
            {
                Count();
                return inner.Load(input);
            },
            (document, output) =>
            {
                Count();
                inner.Save(document, output);
            });
    }

    [TestMethod]
    [DataRow(1, "not supported by Load: not yet")]
    [DataRow(2, "not supported by Save: not yet")]
    public void RunFile_LibraryRefusesTheFirstPass_IsNotSupportedAndNeitherFailureNorSuccess(int refusedCall, string reason)
    {
        RoundTripFileResult result = new RoundTripHarness(Refusing(refusedCall, static data => data)).RunFile("deck", Deck);

        Assert.AreEqual(RoundTripOutcome.NotSupported, result.Outcome);
        Assert.AreEqual(reason, result.SkipReason);
        Assert.IsEmpty(result.Failures);
    }

    [TestMethod]
    [DataRow(3)]
    [DataRow(4)]
    public void RunFile_LibraryRefusesItsOwnOutput_IsAFailureAndKeepsTheOtherFindings(int refusedCall)
    {
        byte[] damaged = EditText(Deck, Slide, "name=\"Picture 12\"", "name=\"Picture 13\"");

        RoundTripFileResult result = new RoundTripHarness(Refusing(refusedCall, _ => damaged)).RunFile("deck", Deck);

        Assert.AreEqual(RoundTripOutcome.Failed, result.Outcome);
        Assert.AreEqual("PSH-RT-004 PSH-RT-008", string.Join(' ', result.Failures.Select(static f => f.RuleId)));
    }

    [TestMethod]
    public void RunIds_OneFileIsNotSupportedAndTheOthersPass_IsNoSuccess()
    {
        RoundTripReport report = new RoundTripHarness(Refusing(1, static data => data)).RunIds(s_storeFiles);
        if (report.Results.Any(static r => r.IsNotCached))
        {
            report.AssertSucceeded();
        }

        Assert.HasCount(s_storeFiles.Length - 1, report.Results.Where(static r => r.Outcome == RoundTripOutcome.Passed));
        Assert.IsFalse(report.IsSuccess);
        StringAssert.Contains(Assert.ThrowsExactly<AssertInconclusiveException>(report.AssertSucceeded).Message, "1 not supported");
    }

    // ---- the corpus ------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("m0-smoke")]
    [DataRow("m1-roundtrip")]
    [Requirement("FR-TST-090")]
    public void RunSubset_WithoutAnyFileThatRan_IsNoSuccess(string subset)
    {
        // A subject of a format that no file has: also a subset with members then runs nothing.
        RoundTripReport report = new RoundTripHarness(RoundTripSubject.Create<object>("none", static _ => new object(), static (_, _) => { })).RunSubset(subset);

        Assert.IsFalse(report.IsSuccess);
        StringAssert.Contains(Assert.ThrowsExactly<AssertInconclusiveException>(report.AssertSucceeded).Message, "not a success");
    }

    [TestMethod]
    public void RunIds_NoIds_IsNoSuccess()
    {
        Assert.ThrowsExactly<AssertInconclusiveException>(new RoundTripHarness(Subject(static data => data)).RunIds([]).AssertSucceeded);
    }

    [TestMethod]
    public void RunIds_UnknownId_Throws()
    {
        Assert.ThrowsExactly<CorpusException>(() => new RoundTripHarness(Subject(static data => data)).RunIds(["team-authored/no-such-file"]));
    }

    [TestMethod]
    public void RunIds_FileIsNotInTheCache_IsSkippedAndNamesTheCommandThatFetchesIt()
    {
        using ManifestOnlyRepository repository = new();
        RoundTripReport report = new RoundTripHarness(Subject(static data => data), catalog: Corpus.Open(repository.Root)).RunIds(["team-authored/away"]);

        Assert.AreEqual(RoundTripOutcome.Skipped, report.Results.Single().Outcome);
        Assert.IsTrue(report.Results.Single().IsNotCached);
        StringAssert.Contains(Assert.ThrowsExactly<AssertInconclusiveException>(report.AssertSucceeded).Message, Corpus.FetchCommand);
    }

    [TestMethod]
    [Requirement("FR-TST-090")]
    public void RunIds_FilesOfTheStoreWithAnIdentitySubject_Pass()
    {
        RoundTripReport report = new RoundTripHarness(Subject(static data => data)).RunIds(s_storeFiles);

        report.AssertSucceeded();
        Assert.HasCount(s_storeFiles.Length, report.Results.Where(static r => r.Outcome == RoundTripOutcome.Passed));
    }

    [TestMethod]
    [Requirement("FR-TST-092")]
    public void RunIds_FilesOfTheStoreWithADamagingSubject_FailEachFile()
    {
        // The damage is in a part that every deck has and at an attribute that no rule may forgive.
        static byte[] Damage(byte[] package)
        {
            return EditBytes(package, "ppt/presentation.xml", static data => Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(data).Replace("sldSz cx=\"", "sldSz cx=\"1", StringComparison.Ordinal)));
        }

        RoundTripReport report = new RoundTripHarness(Subject(Damage)).RunIds(s_storeFiles);
        if (report.Results.Any(static r => r.IsNotCached))
        {
            report.AssertSucceeded();
        }

        Assert.IsTrue(report.Results.All(static r => r.Failures.Any(static f => f is { Part: "/ppt/presentation.xml", Path: "/p:presentation/p:sldSz@cx" })), report.ToString());
        Assert.ThrowsExactly<AssertFailedException>(report.AssertSucceeded);
    }

    [TestMethod]
    [Requirement("FR-TST-090")]
    [Requirement("FR-TST-092")]
    public void RunIds_FilesOfTheStoreWithARewritingSubject_PassByTheRulesOnly()
    {
        // The identity subject compares equal bytes. This one writes every XML part anew, with other relationship IDs and reversed attributes, so the diff sees all parts of real files.
        RoundTripReport report = new RoundTripHarness(Subject(static data => RewriteXml(data, static _ => { }))).RunIds(s_storeFiles);

        AssertOnlyTheSecondSaveDiffers(report);
        Assert.IsTrue(report.Results.All(static r => r.AcceptedCounts["NR-36-02"] > 100 && r.AcceptedCounts["NR-36-05"] > 10), report.ToString());
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(120_000, CooperativeCancellation = true)]
    [Requirement("FR-TST-092")]
    public void Compare_OneEditInAnyXmlPartOfTheStore_IsFound()
    {
        List<string> missed = [];
        int edits = 0;
        foreach (string id in s_storeFiles)
        {
            byte[] original = Corpus.Default.Get(id).ReadAllBytes();
            List<string> parts = [];
            RewriteXml(original, parts.Add);
            foreach (string part in parts)
            {
                Try("a removed element", static root => root.Descendants().ElementAt(root.Descendants().Count() / 2).Remove());
                Try("a changed attribute", static root => Middle(root).Value += "7");
                Try("an added text", static root => root.Descendants().ElementAt(root.Descendants().Count() / 2).Add("x"));

                void Try(string name, Action<XElement> edit)
                {
                    byte[] damaged = EditBytes(original, part, data =>
                    {
                        XElement root = Parse(data);
                        if (!root.HasElements || (name == "a changed attribute" && !Attributes(root).Any()))
                        {
                            return data;
                        }

                        edits++;
                        edit(root);
                        return Encoding.UTF8.GetBytes(root.ToString(XmlSaveOptions.DisableFormatting));
                    });
                    if (!damaged.AsSpan().SequenceEqual(Rezip(original, static _ => { })) && PackageComparer.Compare(original, damaged).Failures.Count == 0)
                    {
                        missed.Add(id + " " + part + ": " + name);
                    }
                }
            }
        }

        Assert.IsGreaterThan(500, edits);
        Assert.IsEmpty(missed, string.Join('\n', missed));

        static IEnumerable<XAttribute> Attributes(XElement root)
        {
            return root.Descendants().Attributes().Where(static a => !a.IsNamespaceDeclaration);
        }

        static XAttribute Middle(XElement root)
        {
            return Attributes(root).ElementAt(Attributes(root).Count() / 2);
        }
    }

    private static void AssertOnlyTheSecondSaveDiffers(RoundTripReport report)
    {
        if (report.Results.Any(static r => r.IsNotCached))
        {
            report.AssertSucceeded();
        }

        // Each save renames and reverses again, so the second output cannot be the first one.
        CollectionAssert.AreEqual(Enumerable.Repeat("PSH-RT-006", report.Results.Count).ToArray(), report.Results.SelectMany(static r => r.Failures).Select(static f => f.RuleId).ToArray(), report.ToString());
    }

    private static XElement Parse(byte[] data)
    {
        return XElement.Load(new MemoryStream(data), XmlLoadOptions.PreserveWhitespace);
    }

    private static byte[] RewriteXml(byte[] package, Action<string> rewritten)
    {
        XNamespace relationships = OfficeRelationships.TrimEnd('/');
        return Rezip(package, entries =>
        {
            for (int i = 0; i < entries.Count; i++)
            {
                (string name, byte[] data) = entries[i];
                bool isRelationships = name.EndsWith(".rels", StringComparison.Ordinal);
                if (!isRelationships && !name.EndsWith(".xml", StringComparison.Ordinal))
                {
                    continue;
                }

                XElement root = Parse(data);
                foreach (XAttribute id in root.DescendantsAndSelf().Attributes().Where(a => isRelationships ? a.Name == "Id" : a.Name.Namespace == relationships && a.Value.Length > 0))
                {
                    id.Value = "x" + id.Value;
                }

                foreach (XElement element in root.DescendantsAndSelf())
                {
                    element.ReplaceAttributes(element.Attributes().Reverse().ToArray());
                }

                entries[i] = (name, Encoding.UTF8.GetBytes(root.ToString(XmlSaveOptions.DisableFormatting)));
                if (!isRelationships && name != ContentTypes)
                {
                    rewritten(name);
                }
            }
        });
    }

    // A repository with one manifest entry whose bytes are nowhere.
    private sealed class ManifestOnlyRepository : IDisposable
    {
        public ManifestOnlyRepository()
        {
            Root = Directory.CreateTempSubdirectory("powersharp-roundtrip-").FullName;
            string manifest = Path.Combine(Root, "corpus", "manifest");
            Directory.CreateDirectory(manifest);
            Directory.CreateDirectory(Path.Combine(Root, "corpus", "subsets"));
            File.WriteAllText(Path.Combine(manifest, "team-authored.json"), """
                {
                  "$schema": "../manifest.schema.json",
                  "group": "team-authored",
                  "entries": [
                    {
                      "id": "team-authored/away",
                      "sha256": "0000000000000000000000000000000000000000000000000000000000000000",
                      "size": 1,
                      "format": "pptx",
                      "tags": ["format:pptx"],
                      "manualTags": []
                    }
                  ]
                }
                """);
        }

        public string Root { get; }

        public void Dispose()
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}
