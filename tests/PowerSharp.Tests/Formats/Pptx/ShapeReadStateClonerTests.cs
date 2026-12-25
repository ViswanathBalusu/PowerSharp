// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.AgentInterface.History;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Agent.Refs;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using PowerSharp.Tests.Shapes;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcPart = PowerSharp.Packaging.Opc.OpcPart;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Clones and moves of the shapes of a loaded deck, saved and read again (T10.26.03, T09.08.06, FR-SHP-253): what is written for the clone or the moved shape is what the file had for the original, on the same page and on
/// another one, where every relationship leads to what it led to.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-253")]
[Requirement("SR-IMG-017")]
public sealed class ShapeReadStateClonerTests
{
    private const string P = RepairDeck.P;

    // The math deck without the equation of its bare shape: a save puts that shape in a block (SR-MTH-005, MathWrapperWriteTests), so it does not come back as it was.
    internal static Dictionary<string, string> DeckShapes { get; } = AreaDecks.Shapes.Select(static area => KeyValuePair.Create(area.Key, area.Value.Replace(AreaDecks.InlineMath, string.Empty, StringComparison.Ordinal))).Concat(ShapeCloneXmlTests.Kinds.Select(static kind => KeyValuePair.Create("one " + kind.Key, kind.Value))).ToDictionary(StringComparer.Ordinal);

    public static IEnumerable<object[]> Decks => DeckShapes.Keys.Select(static name => new object[] { name });

    [TestMethod]
    [DynamicData(nameof(Decks))]
    public void AClone_OnTheSamePage_IsSavedAsTheFileHadTheOriginal(string name)
    {
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(DeckShapes[name]));
        Slide slide = deck.Slides[0];
        (XElement[] source, RelationshipCollection read) = ShapesOf(slide);
        Shape[] originals = [.. slide.Shapes.Shapes];

        foreach (Shape original in originals)
        {
            _ = slide.Shapes.Shapes.InsertClone(slide.Shapes.Shapes.Count, original);
        }

        using Presentation saved = SaveAndLoad(deck);
        (XElement[] written, RelationshipCollection relationships) = ShapesOf(saved.Slides[0]);
        Assert.HasCount(source.Length * 2, written);
        AssertSame(source, read, written[..source.Length], relationships, areClones: false);
        AssertSame(source, read, written[source.Length..], relationships, areClones: true);
        AssertUniqueIds(saved.Slides[0]);
    }

    [TestMethod]
    [DynamicData(nameof(Decks))]
    public void AClone_OnAnotherPage_IsSavedAsTheFileHadTheOriginal(string name)
    {
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(DeckShapes[name]));
        (XElement[] source, RelationshipCollection read) = ShapesOf(deck.Slides[0]);
        ShapeCollection target = deck.Slides[1].Shapes.Shapes;
        int before = target.Count;

        foreach (Shape original in deck.Slides[0].Shapes.Shapes)
        {
            _ = target.InsertClone(target.Count, original);
        }

        using Presentation saved = SaveAndLoad(deck);
        (XElement[] kept, RelationshipCollection keptRelationships) = ShapesOf(saved.Slides[0]);
        AssertSame(source, read, kept, keptRelationships, areClones: false);
        (XElement[] written, RelationshipCollection relationships) = ShapesOf(saved.Slides[1]);
        AssertSame(source, read, written[before..], relationships, areClones: true);
        AssertUniqueIds(saved.Slides[1]);
    }

    [TestMethod]
    [DynamicData(nameof(Decks))]
    public void AMove_ToAnotherPage_KeepsTheContent_AndCanBeUndone(string name)
    {
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(DeckShapes[name]));
        (XElement[] source, RelationshipCollection read) = ShapesOf(deck.Slides[0]);
        ShapeCollection target = deck.Slides[1].Shapes.Shapes;
        int before = target.Count;
        PresentationHistory history = deck.EnableHistory(HistoryOptions.Default);

        // From the front, so that the shapes keep their order.
        Shape[] originals = [.. deck.Slides[0].Shapes.Shapes];
        foreach (Shape original in originals)
        {
            original.MoveTo(target, target.Count);
        }

        using (Presentation saved = SaveAndLoad(deck))
        {
            Assert.IsEmpty(saved.Slides[0].Shapes.Shapes);
            (XElement[] written, RelationshipCollection relationships) = ShapesOf(saved.Slides[1]);
            XElement[] moved = written[before..];
            for (int i = 0; i < source.Length; i++)
            {
                // A move keeps the place on the slide, so a shape that had no frame of its own gets one.
                if (source[i].Element(XName.Get("spPr", P)) is { HasElements: false })
                {
                    moved[i].Element(XName.Get("spPr", P))!.Elements().Single(static e => e.Name.LocalName == "xfrm").Remove();
                }
            }

            AssertSame(source, read, moved, relationships, areClones: true);
        }

        for (int i = 0; i < originals.Length; i++)
        {
            _ = history.Undo();
        }

        using Presentation undone = SaveAndLoad(deck);
        (XElement[] restored, RelationshipCollection restoredRelationships) = ShapesOf(undone.Slides[0]);
        AssertSame(source, read, restored, restoredRelationships, areClones: false);
        Assert.HasCount(before, undone.Slides[1].Shapes.Shapes);
    }

    [TestMethod]
    public void AClone_OnANewPage_BringsItsRelationships_AndOutlivesTheOriginal()
    {
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(DeckShapes["one picture"] + DeckShapes["math"].Replace("id=\"2\"", "id=\"72\"", StringComparison.Ordinal)));
        (XElement[] source, RelationshipCollection read) = ShapesOf(deck.Slides[0]);
        Slide page = RefFixtures.AddSlide(deck);
        page.Layout = deck.Slides[0].Layout;
        Shape[] originals = [.. deck.Slides[0].Shapes.Shapes];
        foreach (Shape original in originals)
        {
            Shape first = deck.Slides[1].Shapes.Shapes.InsertClone(0, original);
            _ = page.Shapes.Shapes.InsertClone(page.Shapes.Shapes.Count, first);
            _ = deck.Slides[0].Shapes.Shapes.Remove(original);
            _ = deck.Slides[1].Shapes.Shapes.Remove(first);
        }

        using Presentation saved = SaveAndLoad(deck);
        Assert.IsEmpty(saved.Slides[0].Shapes.Shapes);
        (XElement[] written, RelationshipCollection relationships) = ShapesOf(saved.Slides[^1]);
        AssertSame(source, read, written, relationships, areClones: true);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void AnEditedClone_IsWrittenIntoItsBlock_AndTheOriginalIsNot(int target)
    {
        const string Creation = "<a:extLst><a:ext uri=\"{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}\"><a16:creationId xmlns:a16=\"http://schemas.microsoft.com/office/drawing/2014/main\" id=\"{11111111-2222-4333-8444-555555555555}\"/></a:ext></a:extLst>";
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(DeckShapes["math"].Replace(
            "<p:cNvPr id=\"2\" name=\"S\"/>",
            "<p:cNvPr id=\"2\" name=\"S\">" + Creation + "</p:cNvPr>",
            StringComparison.Ordinal)));
        var original = (AutoShape)deck.Slides[0].Shapes.Shapes[0];
        ShapeCollection shapes = deck.Slides[target].Shapes.Shapes;
        var clone = (AutoShape)shapes.InsertClone(shapes.Count, original);

        clone.Name = "Edited";
        clone.Transform = clone.Transform! with { Offset = new Point2D(new Length(915_400), new Length(457_200)) };

        using Presentation saved = SaveAndLoad(deck);
        XElement[] blocks = [.. ShapesOf(saved.Slides[0]).Shapes.Concat(target == 0 ? [] : ShapesOf(saved.Slides[target]).Shapes).Where(static e => e.Name.LocalName == "AlternateContent")];
        Assert.HasCount(2, blocks);
        Assert.AreEqual("S S", string.Join(' ', Values(blocks[0], "cNvPr", "name")));
        Assert.AreEqual("Edited Edited", string.Join(' ', Values(blocks[1], "cNvPr", "name")), "Both branches.");
        Assert.AreEqual("914400 914400", string.Join(' ', Values(blocks[0], "off", "x")));
        Assert.AreEqual("915400 915400", string.Join(' ', Values(blocks[1], "off", "x")));
        string[] ids = Values(blocks[1], "cNvPr", "id");
        Assert.AreEqual(ids[0], ids[1]);
        Assert.AreEqual(target == 1, Values(blocks[0], "cNvPr", "id")[0] == ids[0], "An ID is taken once on a page.");
        string[] creationIds = Values(blocks[1], "creationId", "id");
        Assert.AreEqual(creationIds[0], creationIds[1]);
        Assert.AreNotEqual("{11111111-2222-4333-8444-555555555555}", creationIds[0]);
    }

    [TestMethod]
    public void AShape_ThatMovesIntoAGroup_KeepsItsBlock()
    {
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(DeckShapes["math"] + DeckShapes["transform"].Replace(" id=\"", " id=\"4", StringComparison.Ordinal)));
        ShapeCollection root = deck.Slides[0].Shapes.Shapes;
        GroupShape group = root.OfType<GroupShape>().Single();
        root[0].MoveTo(group.Shapes, 1);

        using Presentation saved = SaveAndLoad(deck);
        XElement[] shapes = ShapesOf(saved.Slides[0]).Shapes;
        Assert.IsFalse(shapes.Any(static e => e.Name.LocalName == "AlternateContent"));
        XElement block = shapes.Single(static e => e.Name.LocalName == "grpSp").Elements().Single(static e => e.Name.LocalName == "AlternateContent");
        Assert.HasCount(2, block.Elements());
        string[] places = Values(block, "off", "x");
        Assert.AreEqual(places[0], places[1], "The other branch follows the move.");
        Assert.AreNotEqual("914400", places[0]);
    }

    [TestMethod]
    public void AGroup_WithABlockInside_IsClonedWithIt()
    {
        string group = DeckShapes["transform"].Replace("</p:grpSp>", DeckShapes["math"].Replace(" id=\"", " id=\"7", StringComparison.Ordinal) + "</p:grpSp>", StringComparison.Ordinal);
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(group));
        (XElement[] source, RelationshipCollection read) = ShapesOf(deck.Slides[0]);
        foreach (Slide page in new[] { deck.Slides[0], deck.Slides[1] })
        {
            _ = page.Shapes.Shapes.InsertClone(page.Shapes.Shapes.Count, deck.Slides[0].Shapes.Shapes[0]);
        }

        using Presentation saved = SaveAndLoad(deck);
        foreach (Slide page in new[] { saved.Slides[0], saved.Slides[1] })
        {
            (XElement[] written, RelationshipCollection relationships) = ShapesOf(page);
            AssertSame(source[..1], read, written[^1..], relationships, areClones: true);
            AssertUniqueIds(page);
        }
    }

    [TestMethod]
    public void AClonedChart_GetsPartsOfItsOwn()
    {
        const string ChartType = RepairDeck.R + "/chart";
        const string Frame = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"2\" name=\"C\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"9\" cy=\"9\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"><c:chart xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" r:id=\"rId50\"/></a:graphicData></a:graphic></p:graphicFrame>";
        string slide = "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\"><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + Frame + "</p:spTree></p:cSld></p:sld>";
        OpcBuilder builder = new RepairDeck().With(RepairDeck.Slide1, slide).Build();
        _ = builder.Parts.Single(static part => part.PartName == RepairDeck.Slide1).AddRelationship(ChartType, "../charts/chart1.xml", id: "rId50");
        _ = builder.AddPart("/ppt/charts/chart1.xml", "application/vnd.openxmlformats-officedocument.drawingml.chart+xml", "<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"/>");
        BuilderPart chart = builder.Parts.Single(static part => part.PartName == "/ppt/charts/chart1.xml");
        _ = chart.AddRelationship(RepairDeck.R + "/package", "../embeddings/book1.xlsx", id: "rId1");
        _ = builder.AddPart("/ppt/embeddings/book1.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", new byte[] { 1, 2, 3 });
        using Presentation deck = PageRoundTrip.Load(builder.Build());
        Shape original = deck.Slides[0].Shapes.Shapes[0];
        _ = deck.Slides[0].Shapes.Shapes.InsertClone(1, original);
        _ = deck.Slides[1].Shapes.Shapes.InsertClone(0, original);

        using var first = new MemoryStream();
        using var second = new MemoryStream();
        deck.Save(first, DocumentFormat.Pptx);
        deck.Save(second, DocumentFormat.Pptx);
        CollectionAssert.AreEqual(first.ToArray(), second.ToArray(), "The names of the copies depend on the deck alone.");
        using Presentation saved = PageRoundTrip.Load(first.ToArray());

        OpcPart[] charts = [.. saved.Slides.Take(2).SelectMany(static page => page.Presentation!.SourcePackage!.Pages[page].Part.Outgoing).Where(static edge => edge.Relationship.Type == ChartType).Select(static edge => edge.Target!.Part)];
        CollectionAssert.AreEquivalent(new List<string> { "/ppt/charts/chart1.xml", "/ppt/charts/chart2.xml", "/ppt/charts/chart3.xml" }, charts.Select(static part => part.Name.Value).ToList());
        CollectionAssert.AreEquivalent(
            new List<string> { "/ppt/embeddings/book1.xlsx", "/ppt/embeddings/book2.xlsx", "/ppt/embeddings/book3.xlsx" },
            charts.Select(static part => part.Relationships.Single().ResolvedTarget!.Value.Value).ToList());
    }

    [TestMethod]
    public void TwoSaves_OfTheSameDeck_WriteTheSame()
    {
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(DeckShapes["one picture"]));
        _ = deck.Slides[1].Shapes.Shapes.InsertClone(0, deck.Slides[0].Shapes.Shapes[0]);
        using var first = new MemoryStream();
        using var second = new MemoryStream();
        deck.Save(first, DocumentFormat.Pptx);
        deck.Save(second, DocumentFormat.Pptx);
        CollectionAssert.AreEqual(first.ToArray(), second.ToArray());
    }

    private static string[] Values(XElement element, string name, string attribute)
    {
        return [.. element.Descendants().Where(e => e.Name.LocalName == name).Select(e => e.Attribute(attribute)!.Value)];
    }

    internal static Presentation SaveAndLoad(Presentation deck)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        return PageRoundTrip.Load(output.ToArray());
    }

    internal static (XElement[] Shapes, RelationshipCollection Relationships) ShapesOf(SlideBase page)
    {
        XElement[] shapes = [.. PageRoundTrip.ReadSource(page).Descendants(XName.Get("spTree", P)).Single().Elements().Skip(2)];
        return (shapes, page.Presentation!.SourcePackage!.Pages[page].Part.Part.Relationships);
    }

    internal static void AssertSame(XElement[] expected, RelationshipCollection expectedRelationships, XElement[] actual, RelationshipCollection actualRelationships, bool areClones)
    {
        Assert.HasCount(expected.Length, actual);
        var differences = new List<string>();
        for (int i = 0; i < expected.Length; i++)
        {
            // A slide number is written as the number of its slide (FR-TXT-168, FieldCacheTests).
            foreach (XElement field in expected[i].Descendants().Concat(actual[i].Descendants()).Where(static e => e.Name.LocalName == "fld" && e.Attribute("type")?.Value == "slidenum"))
            {
                field.Elements().Single(static e => e.Name.LocalName == "t").Value = "number";
            }

            XElement left = areClones ? WithoutIdentity(expected[i]) : expected[i];
            XElement right = areClones ? WithoutIdentity(actual[i]) : actual[i];
            differences.AddRange(PageRoundTrip.Compare(left, expectedRelationships, right, actualRelationships));
        }

        Assert.IsEmpty(differences, string.Join("\n", differences));
    }

    // What a clone or a moved shape has of its own: the shape ID, the creation ID, the IDs of fields and the ends of connectors, which other tests check.
    private static XElement WithoutIdentity(XElement shape)
    {
        var copy = new XElement(shape);
        foreach (XElement element in copy.DescendantsAndSelf().ToArray())
        {
            switch (element.Name.LocalName)
            {
                case "cNvPr":
                    element.SetAttributeValue("id", null);
                    break;
                case "creationId" when element.Parent is { Parent: { } list } extension:
                    extension.Remove();
                    if (!list.HasElements)
                    {
                        list.Remove();
                    }

                    break;
                case "fld":
                    element.SetAttributeValue("id", null);
                    break;
                case "stCxn" or "endCxn":
                    element.Remove();
                    break;
                default:
                    break;
            }
        }

        return copy;
    }

    internal static void AssertUniqueIds(SlideBase page)
    {
        uint[] ids = [.. page.Shapes.Descendants().Select(static shape => shape.Id)];
        CollectionAssert.AllItemsAreUnique(ids);
    }
}
