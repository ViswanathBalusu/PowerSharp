// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.DocumentModel;

/// <summary>
/// The round trip of property and custom data fixtures and the recomputed statistics (T07.17.06; TR-DOM-006, SR-DOM-060, SR-DOM-070). The generated fixture holds every variant type,
/// tags on the presentation, master, layout, slide and shape, and one custom XML part that three owners share; the PowerPoint deck of corpus/fixtures/properties/New-PropertyDecks.ps1 comes
/// from the corpus.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-DOM-006")]
[Requirement("FR-PKG-209")]
public sealed class PropertiesRoundTripTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string Vt = "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes";

    private static readonly (string Name, PropertyValue Value)[] s_values =
    [
        ("string", PropertyValue.From("text")),
        ("int32", PropertyValue.From(-42)),
        ("int64", PropertyValue.From(-5_000_000_000L)),
        ("uint32", PropertyValue.From(4_000_000_000U)),
        ("uint64", PropertyValue.From(10_000_000_000UL)),
        ("double", PropertyValue.From(2.5)),
        ("single", PropertyValue.From(1.5f)),
        ("decimal", PropertyValue.From(12.25m)),
        ("currency", PropertyValue.FromCurrency(9.99m)),
        ("boolean", PropertyValue.From(true)),
        ("date", PropertyValue.From(new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.Zero))),
        ("guid", PropertyValue.From(new Guid("5D3C9F0E-52A7-4C5B-9D1C-3C1B7E0F1A2B"))),
        ("blob", PropertyValue.From(new byte[] { 1, 2, 3 }.AsMemory())),
        ("error", PropertyValue.FromError(0x80004005)),
    ];

    [TestMethod]
    public void GeneratedFixture_RoundTripsWithoutSemanticDiff()
    {
        byte[] package = Fixture();

        using (Presentation presentation = FixtureRoundTrip.Load(package))
        {
            foreach ((string name, PropertyValue value) in s_values)
            {
                Assert.AreEqual(value, presentation.Properties.Custom[name].Value, name);
            }

            Assert.AreEqual("presentation", presentation.CustomData.Tags["OWNER"]);
            Assert.AreEqual("master", presentation.Masters[0].CustomData.Tags["OWNER"]);
            Assert.AreEqual("layout", presentation.Masters[0].Layouts[0].CustomData.Tags["OWNER"]);
            Assert.AreEqual("slide", presentation.Slides[0].CustomData.Tags["OWNER"]);
            CustomXmlPart shared = presentation.CustomXmlParts.Single();
            Assert.AreSame(shared, presentation.CustomData.Parts.Single());
            Assert.AreSame(shared, presentation.Slides[0].CustomData.Parts.Single());
        }

        // The model has no member for the data of a shape yet, so the parts are compared by the harness only.
        FixtureRoundTrip.AssertNoSemanticDiff("properties", package);
    }

    [TestMethod]
    public void GeneratedFixture_RecomputedStatistics_MatchTheGoldenValues()
    {
        using Presentation presentation = FixtureRoundTrip.Load(Fixture());

        byte[] saved = FixtureRoundTrip.Save(presentation, new SaveOptions { Statistics = StatisticsPolicy.Always });

        // One slide: the paragraphs "Title" and "Body text" of the minimal deck, and "One two three" and "Four five".
        AssertStatistics(saved, slides: 1, hidden: 0, paragraphs: 4, words: 8, clips: 0);
    }

    [TestMethod]
    public void PowerPointFixtures_RoundTripAndRecomputeTheStatisticsOfPowerPoint()
    {
        foreach (CorpusFile file in FixtureRoundTrip.PowerPointFixtures("feature:fixture-properties"))
        {
            byte[] package = file.ReadAllBytes();
            FixtureRoundTrip.AssertNoSemanticDiff(file.Id, package);
            using Presentation presentation = FixtureRoundTrip.Load(package);

            byte[] saved = FixtureRoundTrip.Save(presentation, new SaveOptions { Statistics = StatisticsPolicy.Always });

            // The values that PowerPoint itself wrote into docProps/app.xml of this deck.
            AssertStatistics(saved, slides: 1, hidden: 0, paragraphs: 3, words: 7, clips: 0);
        }
    }

    private static void AssertStatistics(byte[] package, int slides, int hidden, int paragraphs, int words, int clips)
    {
        XElement root = XDocument.Parse(FixtureRoundTrip.Part(package, "docProps/app.xml")).Root!;
        string Value(string name)
        {
            return root.Element(root.Name.Namespace + name)!.Value;
        }

        Assert.AreEqual(
            string.Join(',', slides, hidden, paragraphs, words, clips),
            string.Join(',', Value("Slides"), Value("HiddenSlides"), Value("Paragraphs"), Value("Words"), Value("MMClips")));
    }

    internal static byte[] Fixture()
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        OpcPart slide = FixtureRoundTrip.Replace(
            builder,
            MinimalPptx.SlidePartName,
            "</p:spTree>",
            "<p:sp><p:nvSpPr><p:cNvPr id=\"10\" name=\"Box\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr><p:custDataLst><p:custData r:id=\"rId81\"/><p:tags r:id=\"rId82\"/></p:custDataLst></p:nvPr></p:nvSpPr><p:spPr/>"
            + "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>One two three</a:t></a:r></a:p><a:p><a:r><a:t>Four five</a:t></a:r></a:p></p:txBody></p:sp></p:spTree>"
            + "<p:custDataLst><p:custData r:id=\"rId81\"/><p:tags r:id=\"rId83\"/></p:custDataLst>");
        _ = slide.AddRelationship(Odr + "customXml", "../../customXml/item1.xml", id: "rId81");
        _ = slide.AddRelationship(Odr + "tags", "../tags/tag1.xml", id: "rId82");
        _ = slide.AddRelationship(Odr + "tags", "../tags/tag2.xml", id: "rId83");

        foreach ((string part, string closing, string tag) in new[]
        {
            (MinimalPptx.SlideMasterPartName, "</p:cSld>", "tag3.xml"),
            (MinimalPptx.SlideLayoutPartName, "</p:cSld>", "tag4.xml"),
        })
        {
            OpcPart page = FixtureRoundTrip.Replace(builder, part, closing, "<p:custDataLst><p:tags r:id=\"rId84\"/></p:custDataLst>" + closing);
            _ = page.AddRelationship(Odr + "tags", "../tags/" + tag, id: "rId84");
        }

        string xml = builder.Parts.Single(static p => p.PartName == MinimalPptx.PresentationPartName).Xml!;
        int notes = xml.IndexOf("<p:notesSz", StringComparison.Ordinal);
        string size = xml[notes..(xml.IndexOf("/>", notes, StringComparison.Ordinal) + 2)];
        OpcPart main = FixtureRoundTrip.Replace(builder, MinimalPptx.PresentationPartName, size, size + "<p:custDataLst><p:custData r:id=\"rId85\"/><p:tags r:id=\"rId86\"/></p:custDataLst>");
        _ = main.AddRelationship(Odr + "customXml", "../customXml/item1.xml", id: "rId85");
        _ = main.AddRelationship(Odr + "tags", "tags/tag5.xml", id: "rId86");

        foreach ((string name, string owner) in new[] { ("tag1", "shape"), ("tag2", "slide"), ("tag3", "master"), ("tag4", "layout"), ("tag5", "presentation") })
        {
            _ = builder.AddPart("/ppt/tags/" + name + ".xml", Pml + "tags+xml", "<p:tagLst xmlns:p=\"" + P + "\"><p:tag name=\"OWNER\" val=\"" + owner + "\"/></p:tagLst>");
        }

        var item = new OpcPart("/customXml/item1.xml", "application/xml", "<data xmlns=\"http://example.com/data\">1</data>");
        _ = item.AddRelationship(Odr + "customXmlProps", "itemProps1.xml", id: "rId1");
        _ = builder.AddPart(item);
        _ = builder.AddPart(
            "/customXml/itemProps1.xml",
            "application/vnd.openxmlformats-officedocument.customXmlProperties+xml",
            "<ds:datastoreItem ds:itemID=\"{C0000000-0000-0000-0000-000000000001}\" xmlns:ds=\"http://schemas.openxmlformats.org/officeDocument/2006/customXml\"><ds:schemaRefs/></ds:datastoreItem>");

        using Presentation presentation = FixtureRoundTrip.Load(builder.Build());
        foreach ((string name, PropertyValue value) in s_values)
        {
            _ = presentation.Properties.Custom.Set(name, value);
        }

        presentation.Properties.Core.Title = "A title";
        presentation.Properties.Core.Keywords = "one; two";
        presentation.Properties.Extended.Company = "PowerSharp team";
        byte[] saved = FixtureRoundTrip.Save(presentation);
        Assert.AreEqual(s_values.Length, XDocument.Parse(FixtureRoundTrip.Part(saved, "docProps/custom.xml")).Root!.Elements().Count(e => e.Elements().Single().Name.Namespace == Vt));
        return saved;
    }
}
