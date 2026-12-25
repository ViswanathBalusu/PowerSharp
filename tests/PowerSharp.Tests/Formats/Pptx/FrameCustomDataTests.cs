// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Media;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// The tags and customer data of tables, charts, media and embedded objects, whose shapes take the place of the one that the reader began with (FR-DOM-203, FR-DOM-205, SR-IMP-116).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-203")]
[Requirement("FR-DOM-205")]
public sealed class FrameCustomDataTests
{
    private const string Prefix = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string TagsPart = "ppt/tags/tag90.xml";
    private const string Item = "customXml/item90.xml";

    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace s_r = Prefix.TrimEnd('/');
    private static readonly Rect2D s_bounds = new(new Length(1000), new Length(2000), new Length(3_000_000), new Length(2_000_000));

    private static byte[] Deck(Type type)
    {
        if (type == typeof(VideoFrame))
        {
            return MediaDecks.Embedded();
        }

        if (type == typeof(OleObjectFrame))
        {
            return OleObjectReaderTests.Deck();
        }

        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        _ = type == typeof(Table) ? shapes.AddTable(2, 2, s_bounds) : (Shape)shapes.AddChart(ChartType.ClusteredColumn, s_bounds);
        return ObjectDecks.Save(presentation);
    }

    // Puts a list with a custom XML item and a tag into the properties of the last shape of the slide, as another program writes it.
    private static byte[] WithTag(byte[] deck)
    {
        return ObjectDecks.Edit(
            deck,
            static text =>
            {
                var slide = XDocument.Parse(text, System.Xml.Linq.LoadOptions.PreserveWhitespace);
                XElement shape = slide.Root!.Element(s_p + "cSld")!.Element(s_p + "spTree")!.Elements().Last();
                XElement properties = shape.Elements().First().Element(s_p + "nvPr")!;
                var list = new XElement(
                    s_p + "custDataLst", new XElement(s_p + "custData", new XAttribute(s_r + "id", "rId91")), new XElement(s_p + "tags", new XAttribute(s_r + "id", "rId90")));
                if (properties.Element(s_p + "extLst") is { } extensions)
                {
                    extensions.AddBeforeSelf(list);
                }
                else
                {
                    properties.Add(list);
                }

                return slide.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
            },
            ObjectDecks.Relationship("rId90", Prefix + "tags", "../tags/tag90.xml") + ObjectDecks.Relationship("rId91", Prefix + "customXml", "../../customXml/item90.xml"),
            (TagsPart, "application/vnd.openxmlformats-officedocument.presentationml.tags+xml", System.Text.Encoding.UTF8.GetBytes("<p:tagLst xmlns:p=\"" + s_p.NamespaceName + "\"><p:tag name=\"FOREIGN\" val=\"one\"/></p:tagLst>")),
            (Item, "application/xml", "<data/>"u8.ToArray()));
    }

    private static Shape Find(Presentation presentation, Type type)
    {
        return presentation.Slides[0].Shapes.Shapes.Single(shape => shape.GetType() == type);
    }

    [TestMethod]
    [DataRow(typeof(Table))]
    [DataRow(typeof(ChartFrame))]
    [DataRow(typeof(VideoFrame))]
    [DataRow(typeof(OleObjectFrame))]
    public void ATagOfAnotherProgram_SurvivesLoadChangeAndSave(Type type)
    {
        using Presentation presentation = ObjectDecks.Load(WithTag(Deck(type)));
        Shape shape = Find(presentation, type);
        Assert.AreEqual("one", shape.CustomData.Tags["FOREIGN"]);
        Assert.AreSame(presentation.CustomXmlParts.Single(), shape.CustomData.Parts.Single());
        Assert.AreEqual(1, presentation.CustomXmlParts[0].ReferenceCount);

        // The shape changes and the tag does not: the part stays the one that it was.
        shape.Name = "Changed";
        byte[] saved = ObjectDecks.Save(presentation);
        string[] parts = [TagsPart];
        CollectionAssert.AreEqual(parts, ObjectDecks.PartNames(saved).Where(static name => name.StartsWith("ppt/tags/", StringComparison.Ordinal)).ToArray());
        using Presentation again = ObjectDecks.Load(saved);
        Shape kept = Find(again, type);
        Assert.AreEqual(("Changed", "one", 1, 1), (kept.Name, kept.CustomData.Tags["FOREIGN"], kept.CustomData.Tags.Count, kept.CustomData.Parts.Count));

        // The tag changes too.
        kept.CustomData.Tags["FOREIGN"] = "two";
        kept.CustomData.Tags.Add("MORE", "three");
        using Presentation last = ObjectDecks.Load(ObjectDecks.Save(again));
        Assert.AreEqual(("two", "three"), (Find(last, type).CustomData.Tags["FOREIGN"], Find(last, type).CustomData.Tags["MORE"]));
    }
}
