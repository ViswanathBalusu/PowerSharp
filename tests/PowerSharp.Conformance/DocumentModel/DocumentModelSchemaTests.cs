// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.DocumentModel;

/// <summary>
/// The parts of chapter 07 that PowerSharp writes are valid (T07.24.05, TR-DOM-014): presentation, slides, layouts, masters, notes and handout pages, comments and their authors, properties,
/// custom XML properties and tags against the schemas of ECMA-376, modern comments and extension lists against those of [MS-PPTX]. <see cref="PackageSchemaTests"/> does the same for
/// the corpus.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-DOM-014")]
public sealed class DocumentModelSchemaTests
{
    private const string ModernComments = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";

    private static readonly string[] s_everyPackage =
    [
        "/docProps/app.xml", "/docProps/core.xml", "/ppt/presProps.xml", "/ppt/presentation.xml", "/ppt/slideLayouts/slideLayout1.xml", "/ppt/slideMasters/slideMaster1.xml",
        "/ppt/slides/slide1.xml", "/ppt/tableStyles.xml", "/ppt/theme/theme1.xml", "/ppt/viewProps.xml",
    ];

    private static readonly XNamespace s_powerpoint = "http://schemas.microsoft.com/office/powerpoint/2013/main/command";
    private static readonly XNamespace s_drawing = "http://schemas.microsoft.com/office/drawing/2013/main/command";

    // [MS-PPTX] 2.12.3.21 and [MS-ODRAWXML] 2.29.3 declare the content of these lists as xsd:any and give it by a grammar: no schema declares the monikers.
    private static readonly Dictionary<string, string> s_monikers = new(StringComparer.Ordinal)
    {
        ["sldMkLst"] = "pc:docMk pc:sldMk",
        ["deMkLst"] = "pc:docMk pc:sldMk ac:spMk",
        ["txMkLst"] = "pc:docMk pc:sldMk ac:spMk ac:txMk",
    };

    // Each fixture deck, and the parts it adds that have a root in the schemas.
    private static readonly Dictionary<string, (Func<byte[]> Build, string[] Parts)> s_decks = new(StringComparer.Ordinal)
    {
        ["properties"] = (
            PropertiesRoundTripTests.Fixture,
            ["/customXml/itemProps1.xml", "/docProps/custom.xml", "/ppt/tags/tag1.xml", "/ppt/tags/tag2.xml", "/ppt/tags/tag3.xml", "/ppt/tags/tag4.xml", "/ppt/tags/tag5.xml"]),
        ["legacy comments"] = (static () => CommentRoundTripTests.Fixture(CommentStorage.Legacy), ["/ppt/commentAuthors.xml", "/ppt/comments/comment1.xml"]),
        ["modern comments"] = (static () => CommentRoundTripTests.Fixture(CommentStorage.Modern), []),
        ["pages"] = (Pages, ["/ppt/handoutMasters/handoutMaster1.xml", "/ppt/notesMasters/notesMaster1.xml", "/ppt/notesSlides/notesSlide1.xml", "/ppt/slides/slide2.xml", "/ppt/slides/slide3.xml"]),
    };

    /// <summary>Each fixture in each conformance class.</summary>
    public static IEnumerable<(string Deck, OoxmlConformance Conformance)> Cases()
    {
        return s_decks.Keys.SelectMany(static deck => new[] { (deck, OoxmlConformance.Transitional), (deck, OoxmlConformance.Strict) });
    }

    [TestMethod]
    [DynamicData(nameof(Cases))]
    public void PartsOfTheDocumentModel_WrittenFromTheModel_AreValid(string deck, OoxmlConformance conformance)
    {
        SchemaSets sets = PackageSchemaTests.RequireAllSchemas();
        byte[] written;
        using (Presentation presentation = FixtureRoundTrip.Load(s_decks[deck].Build()))
        {
            written = FixtureRoundTrip.Save(presentation, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = conformance, ForceRewrite = true } });
        }

        SchemaValidationResult result = new SchemaValidator(sets).Validate(new MemoryStream(written));

        Assert.AreEqual(conformance == OoxmlConformance.Strict ? ConformanceClass.Strict : ConformanceClass.Transitional, result.Conformance);
        CollectionAssert.IsSubsetOf(s_everyPackage.Concat(s_decks[deck].Parts).ToArray(), result.ValidatedParts.ToArray(), string.Join('\n', result.ValidatedParts));
        SchemaFinding[] findings = [.. result.Findings.Where(static finding => !IsDeclaredByGrammarOnly(finding))];
        Assert.IsEmpty(findings, string.Join('\n', findings.Take(20)));

        // The parts of modern comments have no root in ECMA-376; the validator checks them by their namespace.
        if (deck == "modern comments")
        {
            Assert.IsTrue(sets.ExtensionsFor(result.Conformance)!.Namespaces.Contains(ModernComments));
            using var zip = new ZipArchive(new MemoryStream(written), ZipArchiveMode.Read);
            string[] names = [.. zip.Entries.Select(static entry => entry.FullName).Where(static name => name.StartsWith("ppt/comments/", StringComparison.Ordinal) || name == "ppt/authors.xml")];
            Assert.HasCount(2, names, string.Join('\n', names));
            foreach (string name in names)
            {
                StringAssert.Contains(FixtureRoundTrip.Part(written, name), ModernComments);
            }

            // What the schemas leave open: the monikers of the slide, then that of the shape, then that of the characters.
            XElement[] lists = [.. names.SelectMany(name => XDocument.Parse(FixtureRoundTrip.Part(written, name)).Descendants()).Where(static element => s_monikers.ContainsKey(element.Name.LocalName))];
            CollectionAssert.AreEquivalent(s_monikers.Keys, lists.Select(static list => list.Name.LocalName).Distinct().ToArray());
            foreach (XElement list in lists)
            {
                Assert.AreEqual(s_monikers[list.Name.LocalName], string.Join(' ', list.Elements().Select(static moniker => (moniker.Name.Namespace == s_powerpoint ? "pc:" : moniker.Name.Namespace == s_drawing ? "ac:" : "?:") + moniker.Name.LocalName)));
            }
        }
    }

    /// <summary>An error in a part of modern comments is found, although the part has no root in ECMA-376.</summary>
    [TestMethod]
    public void ErrorInAModernComment_IsFound()
    {
        SchemaSets sets = PackageSchemaTests.RequireAllSchemas();
        byte[] package = CommentRoundTripTests.Fixture(CommentStorage.Modern);
        string part;
        using (var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read))
        {
            part = zip.Entries.Single(static entry => entry.FullName.StartsWith("ppt/comments/", StringComparison.Ordinal) && entry.Name.EndsWith(".xml", StringComparison.Ordinal)).FullName;
        }

        byte[] changed = SmartArt.SmartArtDecks.Change(package, part, static root => root.Elements().First().SetAttributeValue("notInTheSchema", "1"));

        SchemaFinding finding = new SchemaValidator(sets).Validate(new MemoryStream(changed)).Findings[0];
        Assert.AreEqual("/" + part, finding.Part);
    }

    private static bool IsDeclaredByGrammarOnly(SchemaFinding finding)
    {
        return s_monikers.Values.SelectMany(static names => names.Split(' ')).Any(name =>
            finding.Message == "The '" + (name.StartsWith("pc:", StringComparison.Ordinal) ? s_powerpoint : s_drawing).NamespaceName + ":" + name[3..] + "' element is not declared.");
    }

    // What the page and settings writers of chapter 07 can write that the other fixtures do not have.
    private static byte[] Pages()
    {
        using var presentation = Presentation.Create();
        SlideLayout layout = presentation.Masters[0].Layouts[0];
        for (int i = 0; i < 3; i++)
        {
            Slide slide = presentation.Slides.Add(layout);
            slide.Name = "Slide " + (i + 1);
            slide.HeaderFooter.FooterText = "Footer";
            slide.HeaderFooter.SetSlideNumberVisible(true);
        }

        presentation.Slides[1].Hidden = true;
        presentation.Slides[0].EnsureNotes().HeaderFooter.HeaderText = "Header";
        presentation.EnsureNotesMaster().HeaderFooter = new HeaderFooterFlags(Header: false);
        presentation.EnsureHandoutMaster().HeaderFooter = new HeaderFooterFlags(DateTime: false);
        _ = presentation.EnsureNotesMaster().Guides.Add(DrawingGuideOrientation.Vertical, new Length(914_400));
        _ = layout.Guides.Add(DrawingGuideOrientation.Horizontal, new Length(914_400));
        _ = presentation.Sections.Add("First", presentation.Slides[0]);
        _ = presentation.Sections.Add("Second", presentation.Slides[2]);
        _ = presentation.CustomShows.Add("Short", [presentation.Slides[0], presentation.Slides[2]]);
        presentation.FirstSlideNumber = 5;
        presentation.SlideShow.Loop = true;
        presentation.SlideShow.UseTimings = false;
        presentation.ViewProperties.LastView = ViewType.NotesMaster;
        CustomXmlPart data = presentation.CustomXmlParts.Add("<data xmlns=\"http://example.com/data\"/>");
        presentation.Slides[0].CustomData.AddPart(data);
        presentation.Slides[0].CustomData.Tags.Add("OWNER", "slide");
        presentation.CustomData.Tags.Add("OWNER", "presentation");
        return FixtureRoundTrip.Save(presentation);
    }
}
