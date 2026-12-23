// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Corpus;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// The registration of the area mappers (T21.22.03): a deck for each area loads into the model and is written back without a difference, and the decks of the corpus show the frames, texts and tables that
/// their XML holds. The pages are written with the page mappers (<see cref="PageRoundTrip"/>), because an unedited part never reaches a writer through the package saver.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-021")]
[Requirement("FR-PPTX-026")]
public sealed class AreaMapperRegistrationTests
{
    private static readonly XNamespace s_p = RepairDeck.P;
    private static readonly XNamespace s_a = RepairDeck.A;
    private static readonly XNamespace s_mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    public static IEnumerable<object[]> Areas => AreaDecks.Shapes.Keys.Select(static area => new object[] { area });

    [TestMethod]
    [DynamicData(nameof(Areas))]
    public void Area_LoadedAndWritten_IsUnchanged(string area)
    {
        using Presentation presentation = PageRoundTrip.Load(AreaDecks.Build(area));

        Assert.IsGreaterThan(0, FirstSlide(presentation).Shapes.Shapes.Count, "The slide was not read.");
        AssertUnchanged(presentation, area);
    }

    [TestMethod]
    public void Geometry_IsInTheModel()
    {
        Shape[] shapes = ShapesOf("geometry", out Presentation presentation);
        using (presentation)
        {
            Assert.IsInstanceOfType<PresetGeometry>(((AutoShape)shapes[0]).Geometry);
            Assert.IsInstanceOfType<CustomGeometry>(((AutoShape)shapes[1]).Geometry);
            AssertFrame(shapes[0], 914400, 457200, 1828800, 685800);
        }
    }

    // Without a geometry table the writer gives every shape rect, so both a loaded page and one without a source must have it.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EveryPreset_SurvivesTheLoadAndTheWriteOfThePage(bool asNewPage)
    {
        // A token that the table got wrong would load as PresetShape.Unknown.
        PresetShape[] members = [.. Enum.GetValues<PresetShape>().Where(static preset => preset != PresetShape.Unknown)];
        string[] presets = [.. members.Select(PresetShapeTokens.ToToken)];
        using Presentation presentation = PageRoundTrip.Load(AreaDecks.BuildPresets(presets));
        Slide slide = FirstSlide(presentation);

        Assert.IsGreaterThan(180, presets.Length);
        CollectionAssert.AreEqual(members, slide.Shapes.Shapes.Select(static shape => ((PresetGeometry)((AutoShape)shape).Geometry!).Preset).ToArray());
        CollectionAssert.AreEqual(
            presets,
            XElement.Load(new MemoryStream(PageRoundTrip.Write(slide, out _, asNewPage))).Descendants(s_a + "prstGeom").Select(static geometry => geometry.Attribute("prst")!.Value).ToArray());
    }

    [TestMethod]
    public void Transforms_OfGroupsAndGraphicFrames_AreInTheModel()
    {
        Shape[] shapes = ShapesOf("transform", out Presentation presentation);
        using (presentation)
        {
            Assert.IsNotNull(((GroupShape)shapes[0]).DeclaredGroupTransform);
            Assert.HasCount(1, ((GroupShape)shapes[0]).Shapes);
            AssertFrame(shapes[1], 7, 8, 9, 10);
        }
    }

    [TestMethod]
    public void Formatting_IsInTheModel()
    {
        Shape[] fills = ShapesOf("fill", out Presentation first);
        Shape[] lines = ShapesOf("line", out Presentation second);
        Shape[] effects = ShapesOf("effects and 3D", out Presentation third);
        using (first)
        using (second)
        using (third)
        {
            Assert.IsInstanceOfType<GradientFill>(((AutoShape)fills[0]).Format.Fill);
            Assert.IsInstanceOfType<PictureFill>(((AutoShape)fills[1]).Format.Fill);
            Assert.IsInstanceOfType<PatternFill>(((AutoShape)fills[2]).Format.Fill);
            Assert.IsInstanceOfType<NoFill>(((AutoShape)lines[0]).Format.Fill);
            Assert.AreEqual(new Length(25400), ((AutoShape)lines[0]).Format.Line!.Width);
            Assert.IsInstanceOfType<EffectList>(((AutoShape)effects[0]).Format.Effects);
        }
    }

    [TestMethod]
    public void PicturesConnectorsAndInk_AreInTheModel()
    {
        Shape[] pictures = ShapesOf("picture", out Presentation first);
        Shape[] connectors = ShapesOf("connector", out Presentation second);
        Shape[] ink = ShapesOf("ink", out Presentation third);
        using (first)
        using (second)
        using (third)
        {
            Assert.AreEqual("/ppt/media/image1.png", ((PictureFrame)pictures[0]).Image!.Value.PartName);
            Assert.IsInstanceOfType<PresetGeometry>(((Connector)connectors[0]).Geometry);

            // Ink inside alternate content and the content part without it both load as ink.
            Assert.IsInstanceOfType<InkShape>(ink[0]);
            Assert.IsInstanceOfType<InkShape>(ink[1]);
            AssertFrame(ink[1], 1000, 2000, 3000, 4000);
        }
    }

    [TestMethod]
    public void TextAndMath_AreInTheModel()
    {
        Shape[] text = ShapesOf("text", out Presentation first);
        Shape[] math = ShapesOf("math", out Presentation second);
        using (first)
        using (second)
        {
            TextBody body = ((AutoShape)text[0]).TextBody!;
            Assert.HasCount(3, body.Paragraphs);
            CollectionAssert.AreEqual(new[] { typeof(Run), typeof(LineBreak), typeof(Run), typeof(TextField) }, body.Paragraphs[0].Items.Select(static item => item.GetType()).ToArray());
            Assert.AreEqual("Hello ", ((Run)body.Paragraphs[0].Items[0]).Text);
            Assert.IsFalse(body.Paragraphs[1].Properties.HasPreserved, "The picture bullet stayed raw XML: the text has no image host.");
            Assert.IsInstanceOfType<MathItem>(((AutoShape)math[1]).TextBody!.Paragraphs[0].Items[1]);
        }
    }

    [TestMethod]
    [Requirement("FR-TBL-007")]
    public void TableAndTheTextOfItsCells_AreInTheModel()
    {
        Shape[] shapes = ShapesOf("table", out Presentation presentation);
        using (presentation)
        {
            var table = (Table)shapes[0];
            Assert.HasCount(2, table.Columns);
            Assert.HasCount(2, table.Rows);
            AssertFrame(table, 100, 200, 5000000, 741680);
            foreach (TableCell cell in table.Rows.SelectMany(static row => row.Cells))
            {
                TextBody body = cell.TextBody!;
                Assert.AreEqual("cell", ((Run)body.Paragraphs[0].Items[0]).Text);
                Assert.AreEqual("link", ((Run)body.Paragraphs[1].Items[0]).Text);
                Assert.IsFalse(body.Paragraphs[1].Properties.HasPreserved, "The picture bullet stayed raw XML: the cell text has no image host.");
            }
        }
    }

    [TestMethod]
    public void AnEditOfEachArea_IsWrittenAtItsPlaceAndNothingElseChanges()
    {
        using Presentation text = PageRoundTrip.Load(AreaDecks.Build("text"));
        ((Run)((AutoShape)FirstSlide(text).Shapes.Shapes[0]).TextBody!.Paragraphs[0].Items[0]).Text = "Bye";
        AssertOneDifference(text, "/a:t", "\"Bye\"");

        using Presentation table = PageRoundTrip.Load(AreaDecks.Build("table"));
        ((Run)((Table)FirstSlide(table).Shapes.Shapes[0]).Rows[1].Cells[0].TextBody!.Paragraphs[0].Items[0]).Text = "Bye";
        AssertOneDifference(table, "/a:t", "\"Bye\"");

        using Presentation line = PageRoundTrip.Load(AreaDecks.Build("line"));
        ShapeFormat format = ((AutoShape)FirstSlide(line).Shapes.Shapes[0]).Format;
        format.Line = format.Line! with { Width = new Length(12700) };
        AssertOneDifference(line, "/a:ln", "actual 12700");
    }

    [TestMethod]
    public void Fixtures_LoadedAndWritten_AreUnchanged()
    {
        using Presentation transitional = PageRoundTrip.Load(MinimalPptx.Transitional());
        using Presentation strict = PageRoundTrip.Load(MinimalPptx.Strict());
        AssertUnchanged(transitional, "MinimalPptx Transitional");
        AssertUnchanged(strict, "MinimalPptx Strict");
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    [Timeout(TestTimeouts.Slow)] // It reads every deck of the corpus, so it grows with it.
    public void CorpusDecks_LoadedAndWritten_AreUnchangedAndShowWhatTheirXmlHolds()
    {
        CorpusFile[] decks = [.. Corpus.Query("format:pptx and not malformed").Where(static file => file.IsCached)];
        if (decks.Length == 0)
        {
            Assert.Inconclusive("No PPTX deck is in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        int shapes = 0;
        foreach (CorpusFile deck in decks)
        {
            using Presentation presentation = PageRoundTrip.Load(deck.ReadAllBytes());
            if (deck.Id == "team-authored/ppt-links-converted")
            {
                // The deck has the other spellings of three actions, which the writer does not keep: a slide title, a default that is left out, and characters without escapes.
                Assert.IsTrue(PageRoundTrip.FindDifferences(presentation).All(static difference => difference.Contains("/a:hlinkClick[0]/@action: ", StringComparison.Ordinal)));
            }
            else
            {
                AssertUnchanged(presentation, deck.Id);
            }

            foreach ((SlideBase page, SourcePage source) in PageRoundTrip.PagesOf(presentation))
            {
                shapes += AssertShowsItsXml(page, deck.Id + " " + source.Part.Name.Value);
            }
        }

        Assert.IsGreaterThan(0, shapes);
    }

    [TestMethod]
    public void AreaDecks_ShowWhatTheirXmlHolds()
    {
        int shapes = 0;
        foreach (string area in AreaDecks.Shapes.Keys)
        {
            using Presentation presentation = PageRoundTrip.Load(AreaDecks.Build(area));
            shapes += AssertShowsItsXml(FirstSlide(presentation), area);
        }

        Assert.IsGreaterThan(10, shapes);
    }

    private static Slide FirstSlide(Presentation presentation)
    {
        return presentation.Slides[0];
    }

    private static Shape[] ShapesOf(string area, out Presentation presentation)
    {
        presentation = PageRoundTrip.Load(AreaDecks.Build(area));
        return [.. FirstSlide(presentation).Shapes.Shapes];
    }

    private static void AssertFrame(Shape shape, long x, long y, long width, long height)
    {
        Assert.AreEqual(new Point2D(new Length(x), new Length(y)), shape.Transform!.Offset);
        Assert.AreEqual(new Size2D(new Length(width), new Length(height)), shape.Transform.Extent);
    }

    private static void AssertUnchanged(Presentation presentation, string deck)
    {
        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, PageRoundTrip.FindDifferences(presentation)), deck);
    }

    private static void AssertOneDifference(Presentation presentation, string path, string actual)
    {
        string difference = Assert.ContainsSingle(PageRoundTrip.FindDifferences(presentation));
        Assert.Contains(path, difference);
        Assert.Contains(actual, difference);
    }

    // Compares the shapes of a page with the elements of its part by identifier, in document order, outside alternate content: the frame, the text of each paragraph and the text of each table cell.
    private static int AssertShowsItsXml(SlideBase page, string part)
    {
        Dictionary<uint, Queue<Shape>> model = [];
        foreach (Shape shape in page.Shapes.Descendants())
        {
            if (!model.TryGetValue(shape.Id, out Queue<Shape>? sameId))
            {
                model.Add(shape.Id, sameId = new Queue<Shape>());
            }

            sameId.Enqueue(shape);
        }

        int compared = 0;
        foreach (XElement element in PageRoundTrip.ReadSource(page).Element(s_p + "cSld")!.Element(s_p + "spTree")!.Descendants()
            .Where(static x => (x.Name == s_p + "sp" || x.Name == s_p + "pic" || x.Name == s_p + "cxnSp" || x.Name == s_p + "graphicFrame") && !x.Ancestors(s_mc + "AlternateContent").Any()))
        {
            uint id = uint.Parse(element.Elements().First().Element(s_p + "cNvPr")!.Attribute("id")!.Value, CultureInfo.InvariantCulture);
            string where = part + " shape " + id.ToString(CultureInfo.InvariantCulture);
            Assert.IsTrue(model.TryGetValue(id, out Queue<Shape>? candidates) && candidates.Count > 0, where);
            Shape shape = candidates!.Dequeue();
            if ((element.Element(s_p + "xfrm") ?? element.Element(s_p + "spPr")?.Element(s_a + "xfrm")) is { } xfrm)
            {
                AssertFrame(shape, Number(xfrm, "off", "x"), Number(xfrm, "off", "y"), Number(xfrm, "ext", "cx"), Number(xfrm, "ext", "cy"));
            }
            else
            {
                Assert.IsNull(shape.Transform, where);
            }

            if (element.Element(s_p + "txBody") is { } text)
            {
                CollectionAssert.AreEqual(TextOf(text), TextOf(((AutoShape)shape).TextBody!), where);
            }

            if (element.Descendants(s_a + "tbl").FirstOrDefault() is { } table)
            {
                XElement[][] rows = [.. table.Elements(s_a + "tr").Select(static row => row.Elements(s_a + "tc").ToArray())];
                var shown = (Table)shape;
                Assert.HasCount(rows.Length, shown.Rows, where);
                for (int row = 0; row < rows.Length; row++)
                {
                    Assert.HasCount(rows[row].Length, shown.Rows[row].Cells, where);
                    for (int column = 0; column < rows[row].Length; column++)
                    {
                        CollectionAssert.AreEqual(TextOf(rows[row][column].Element(s_a + "txBody")!), TextOf(shown.Rows[row].Cells[column].TextBody!), where);
                    }
                }
            }

            compared++;
        }

        return compared;
    }

    private static long Number(XElement transform, string child, string attribute)
    {
        return long.Parse(transform.Element(s_a + child)!.Attribute(attribute)!.Value, CultureInfo.InvariantCulture);
    }

    private static string[] TextOf(XElement body)
    {
        return [.. body.Elements(s_a + "p").Select(static p => string.Concat(p.Elements().Select(static item => item.Name == s_a + "br" ? "\n" : item.Name.Namespace == s_a ? item.Element(s_a + "t")?.Value : null)))];
    }

    private static string[] TextOf(TextBody body)
    {
        return
        [
            .. body.Paragraphs.Select(static paragraph => string.Concat(paragraph.Items.Select(static item => item switch
            {
                Run run => run.Text,
                TextField field => field.CachedText,
                LineBreak => "\n",
                _ => null,
            }))),
        ];
    }
}
