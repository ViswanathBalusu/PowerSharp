// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using PowerSharp.AgentInterface.History;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using PowerSharp.Tests.Formats.Pptx.SmartArt;
using PowerSharp.Themes;
using static PowerSharp.Tests.Shapes.ShapeDeck;
using static PowerSharp.Tests.Shapes.ShapeEdits;
using OpcPart = PowerSharp.Packaging.Opc.OpcPart;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the import of shapes from another presentation (T09.08.07, FR-SHP-254, spec 09 section 6.15, spec 01 section 6.1): the clone rules hold, the resources come along, the theme and the layout are those of
/// the target, and nothing leads back to the source, which most tests dispose before the target is saved.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-254")]
public sealed class ShapeImporterTests
{
    private const string OfficeRelationships = RepairDeck.R + "/";

    public static IEnumerable<object[]> Decks => ShapeReadStateClonerTests.DeckShapes.Keys.Select(static name => new object[] { name });

    [TestMethod]
    [DynamicData(nameof(Decks))]
    public void AnImport_IntoALoadedDeck_IsSavedAsTheFileHadTheOriginal(string name)
    {
        AssertImported(ShapeReadStateClonerTests.DeckShapes[name], static () => PageRoundTrip.Load(new RepairDeck().Build().Build()));
    }

    [TestMethod]
    [DynamicData(nameof(Decks))]
    public void AnImport_IntoANewDeck_IsSavedAsTheFileHadTheOriginal(string name)
    {
        AssertImported(ShapeReadStateClonerTests.DeckShapes[name], CreateDeck);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-TXT-195")]
    public void TheRelationshipsOfKeptXml_InLinksAndRuns_ComeAlong(bool isTable)
    {
        // The extension of a link and an unknown child of the run properties name an image, an ink part and an external link.
        const string Extension = "<a:extLst><a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"><x:thing r:id=\"rId12\"><x:in r:embed=\"rId11\"/><x:out r:id=\"rId13\"/></x:thing></a:ext></a:extLst>";
        const string Link = "<a:hlinkClick r:id=\"rId13\">" + Extension + "</a:hlinkClick>";
        const string Properties = Link + "<a:hlinkMouseOver r:id=\"rId13\">" + Extension + "</a:hlinkMouseOver>" + Extension;
        const string Body = "<a:bodyPr/><a:lstStyle><a:lvl1pPr><a:defRPr>" + Properties + "</a:defRPr></a:lvl1pPr></a:lstStyle><a:p><a:r><a:rPr lang=\"en-US\">" + Properties + "</a:rPr><a:t>run</a:t></a:r><a:endParaRPr lang=\"en-US\">"
            + Properties + "</a:endParaRPr></a:p>";
        string xml = isTable
            ? "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"2\" name=\"T\">" + Link + "</p:cNvPr><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"9\" cy=\"9\"/></p:xfrm><a:graphic><a:graphicData uri=\""
                + AreaDecks.TableUri + "\"><a:tbl><a:tblPr/><a:tblGrid><a:gridCol w=\"9\"/></a:tblGrid><a:tr h=\"9\"><a:tc><a:txBody>" + Body + "</a:txBody><a:tcPr/></a:tc></a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>"
            : "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"S\">" + Link + "<a:hlinkHover r:id=\"rId13\">" + Extension + "</a:hlinkHover></p:cNvPr><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/><p:txBody>" + Body + "</p:txBody></p:sp>";

        AssertImported(xml, CreateDeck);
        AssertImported(xml, static () => PageRoundTrip.Load(new RepairDeck().Build().Build()));
    }

    private static void AssertImported(string xml, Func<Presentation> createTarget)
    {
        using Presentation reference = PageRoundTrip.Load(AreaDecks.BuildSlide(xml));
        (XElement[] expected, RelationshipCollection read) = ShapeReadStateClonerTests.ShapesOf(reference.Slides[0]);
        using Presentation target = createTarget();
        ShapeCollection shapes = target.Slides[0].Shapes.Shapes;
        int before = shapes.Count;
        using (Presentation source = PageRoundTrip.Load(AreaDecks.BuildSlide(xml)))
        {
            foreach (Shape original in source.Slides[0].Shapes.Shapes)
            {
                _ = shapes.InsertClone(shapes.Count, original);
            }

            // A clone of an imported shape, on another page, and the import of an imported shape are as good as the first.
            foreach (Shape imported in shapes.Skip(before).ToArray())
            {
                _ = shapes.InsertClone(shapes.Count, imported);
            }
        }

        using Presentation third = createTarget();
        ShapeCollection last = third.Slides[0].Shapes.Shapes;
        int beforeLast = last.Count;
        foreach (Shape imported in shapes.Skip(before).Take(expected.Length))
        {
            _ = last.InsertClone(last.Count, imported);
        }

        using Presentation saved = ShapeReadStateClonerTests.SaveAndLoad(target);
        (XElement[] written, RelationshipCollection relationships) = ShapeReadStateClonerTests.ShapesOf(saved.Slides[0]);
        AssertSame(expected, read, written[before..(before + expected.Length)], relationships);
        AssertSame(expected, read, written[(before + expected.Length)..], relationships);
        ShapeReadStateClonerTests.AssertUniqueIds(saved.Slides[0]);

        target.Dispose();
        using Presentation savedLast = ShapeReadStateClonerTests.SaveAndLoad(third);
        (written, relationships) = ShapeReadStateClonerTests.ShapesOf(savedLast.Slides[0]);
        AssertSame(expected, read, written[beforeLast..], relationships);
    }

    [TestMethod]
    public void AThemedShapeAndAPicture_TakeTheThemeOfTheTarget_AndBringTheImage()
    {
        ShapeDeck source = NewShapeXml.CreateDeckForDumps();
        ShapeDeck target = NewShapeXml.CreateDeckForDumps();
        source.Master.Theme.Colors.Accent1 = ColorSpec.FromSrgb(1, 2, 3);
        target.Master.Theme.Colors.Accent1 = ColorSpec.FromSrgb(9, 8, 7);
        AutoShape themed = AddBox(Root(source), "themed", Full(1, 2, 30, 40));
        themed.Format.Fill = new SolidFill(ColorSpec.FromScheme(SchemeColor.Accent1));
        PresentationImage image = source.Presentation.Images.Add(Png(7));
        PresentationImage background = source.Presentation.Images.Add(Png(8));
        var picture = new PictureFrame { Name = "p", Fill = new PictureFill(new Blip(image.Reference)), DeclaredTransform = Full(0, 0, 5, 5) };
        Root(source).Add(picture);
        picture.Format.Fill = new PictureFill(new Blip(background.Reference));
        long version = source.Presentation.Version;
        AutoShape first = null!;
        PictureFrame second = null!;

        // The pool of images stays after an undo, and an unused image is not saved.
        _ = target.Presentation.Images.Add(Png(7));
        _ = target.Presentation.Images.Add(Png(8));

        AssertOneReversibleStep(target, () => first = Root(target).InsertClone(0, themed), () =>
        {
            Assert.AreEqual(themed.Format.Fill, first.Format.Fill, "The color keeps its name.");
            Assert.AreEqual(ColorSpec.FromSrgb(9, 8, 7), target.Master.Theme.Colors.Accent1);
            Assert.AreEqual(themed.Transform, first.Transform);
        });
        AssertOneReversibleStep(target, () => second = Root(target).InsertClone(1, picture), () => Assert.AreEqual("p", second.Name));
        PictureFrame again = Root(target).InsertClone(2, picture);

        Assert.AreEqual(version, source.Presentation.Version, "The source does not change.");
        Assert.HasCount(2, target.Presentation.Images, "Each image once.");
        source.Presentation.Dispose();
        foreach (PictureFrame clone in new[] { second, again })
        {
            CollectionAssert.AreEqual(Png(7), Read(target.Presentation, clone.Fill!.Blip.Image!.Value));
            CollectionAssert.AreEqual(Png(8), Read(target.Presentation, ((PictureFill)clone.Format.Fill!).Blip.Image!.Value));
        }
    }

    [TestMethod]
    public void AGroup_IsImportedByTheCloneRules()
    {
        ShapeDeck source = NewShapeXml.CreateDeckForDumps();
        ShapeDeck target = NewShapeXml.CreateDeckForDumps();
        AutoShape outside = AddBox(Root(source), "outside", Full(0, 0, 10, 10));
        GroupShape group = AddGroup(Root(source), new DeclaredGroupTransform(At(10, 20), Sized(300, 400), At(1, 2), Sized(30, 40), null, null, null));
        AutoShape a = AddBox(group.Shapes, "a", Full(0, 0, 10, 10));
        AutoShape b = AddBox(group.Shapes, "b", Full(20, 20, 10, 10));
        _ = Glue(group.Shapes, a, b);
        _ = Glue(group.Shapes, outside, b);
        uint existing = AddBox(Root(target), "there", Full(0, 0, 10, 10)).Id;

        GroupShape clone = Root(target).InsertClone(0, group, At(5, 6));

        Assert.AreEqual(At(5, 6), clone.Transform!.Offset);
        Shape[] copies = [clone, .. clone.Shapes];
        Assert.IsTrue(copies.All(copy => copy.Id > existing && ReferenceEquals(copy.Presentation, target.Presentation)));
        Assert.AreEqual("a b", string.Join(' ', copies[1..3].Select(static shape => shape.Name)));
        var within = (Connector)copies[3];
        Assert.AreEqual((copies[1].Id, copies[2].Id), (within.Start!.Value.ShapeId, within.End!.Value.ShapeId));
        Assert.IsNull(((Connector)copies[4]).Start, "The shape outside did not come along.");
    }

    [TestMethod]
    public void ALinkToASlide_IsDroppedAndReported_UnlessTheCallerKnowsTheCounterpart()
    {
        ShapeDeck source = NewShapeXml.CreateDeckForDumps();
        ShapeDeck target = NewShapeXml.CreateDeckForDumps();
        target.Presentation.EditDiagnostics = new DiagnosticsReporter(target.Sink);
        AutoShape shape = Root(source).AddTextBox(Box(0, 0, 100, 100), "text");
        shape.ClickAction = Hyperlink.ToSlide(source.Slide);
        shape.TextBody!.Paragraphs[0].Runs.Single().Properties.ClickHyperlink = Hyperlink.ToSlide(source.Slide);

        AutoShape clone = Root(target).InsertClone(0, shape);

        Assert.AreEqual(Hyperlink.None, clone.ClickAction);
        Assert.AreEqual(Hyperlink.None, clone.TextBody!.Paragraphs[0].Runs.Single().Properties.ClickHyperlink);
        Assert.AreEqual("PS0717", target.Sink.Diagnostics.Single().Code.ToString());
        Assert.AreSame(source.Slide, shape.ClickAction!.TargetSlide, "The original stays.");

        var importer = new ShapeImporter(source.Presentation, target.Presentation, node => ReferenceEquals(node, source.Slide) ? target.Slide : null);
        var mapped = (AutoShape)new ShapeCloner(importer, shape, target.Slide.Shapes).Root;
        Assert.AreSame(target.Slide, mapped.ClickAction!.TargetSlide);
        Assert.AreSame(target.Slide, mapped.TextBody!.Paragraphs[0].Runs.Single().Properties.ClickHyperlink!.TargetSlide);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ALinkToASlide_InKeptContent_DoesNothingInTheCopy(bool isBlock)
    {
        // PowerPoint does not open a file with a slide jump that has no relationship (checked with 16.0 build 20625).
        const string Link = "<a:hlinkClick r:id=\"rId60\" tooltip=\"a &gt; b > c\" action=\"ppaction://hlinksldjump\"/>";
        const string Show = "<a:hlinkHover action='ppaction://customshow?id=0&amp;return=true' r:id=\"\"/>";
        const string Next = "<a:hlinkHover r:id=\"\" action=\"ppaction://hlinkshowjump?jump=nextslide\"/>";
        string shape = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"S\">" + Link + "TEXT</p:cNvPr><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
        string xml = isBlock
            ? "<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:future=\"urn:powersharp:test:future\"><mc:Choice Requires=\"future\">" + shape.Replace("TEXT", Next, StringComparison.Ordinal) + "</mc:Choice><mc:Fallback>"
                + shape.Replace("TEXT", Show, StringComparison.Ordinal) + "</mc:Fallback></mc:AlternateContent>"
            : "<x:gadget><x:nv><x:cNvPr name=\"g\" id=\"2\"/></x:nv><x:more>" + Link + Show + Next + "</x:more><x:last r:id=\"rId10\"/></x:gadget>";
        OpcBuilder builder = AreaDecks.CreateSlide(xml);
        _ = builder.Parts.Single(static part => part.PartName == RepairDeck.Slide1).AddRelationship(OfficeRelationships + "slide", "slide2.xml", id: "rId60");
        using Presentation source = PageRoundTrip.Load(builder.Build());
        using Presentation target = PageRoundTrip.Load(new RepairDeck().Build().Build());
        var sink = new CollectingDiagnosticsSink();
        target.EditDiagnostics = new DiagnosticsReporter(sink);
        _ = target.Slides[1].Shapes.Shapes.InsertClone(0, source.Slides[0].Shapes.Shapes.Single());
        source.Dispose();

        using Presentation saved = ShapeReadStateClonerTests.SaveAndLoad(target);
        (XElement[] written, RelationshipCollection relationships) = ShapeReadStateClonerTests.ShapesOf(saved.Slides[1]);
        XElement[] links = [.. written[0].Descendants().Where(static element => element.Name.LocalName.StartsWith("hlink", StringComparison.Ordinal))];
        // The branch that the model was read from is written from the model, where a link that does nothing is left out.
        Assert.HasCount(isBlock ? 2 : 3, links);
        foreach (XElement link in links)
        {
            Assert.AreEqual(string.Empty, link.Attribute(XName.Get("id", RepairDeck.R))!.Value);
            string expected = link.Attribute("action")!.Value.StartsWith("ppaction://hlinkshowjump", StringComparison.Ordinal) ? "ppaction://hlinkshowjump?jump=nextslide" : "ppaction://noaction";
            Assert.AreEqual(expected, link.Attribute("action")!.Value);
        }

        Assert.HasCount(1, links.Where(static link => link.Attribute("action")!.Value.Contains("nextslide", StringComparison.Ordinal)));
        Assert.AreEqual("a > b > c", links[0].Attribute("tooltip")!.Value);
        Assert.AreEqual("PS0717", sink.Diagnostics.Single().Code.ToString());
        if (!isBlock)
        {
            string id = written[0].Elements().Last().Attribute(XName.Get("id", RepairDeck.R))!.Value;
            StringAssert.StartsWith(relationships.GetById(id)!.ResolvedTarget!.Value.Value, "/ppt/media/", StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void ATableStyle_ComesAlong_OnceAndOnlyWhenItIsMissing()
    {
        ShapeDeck source = NewShapeXml.CreateDeckForDumps();
        ShapeDeck target = NewShapeXml.CreateDeckForDumps();
        TableStyle style = source.Presentation.TableStyles.AddCustom("Mine");
        var frame = new Table([new Length(100)], [new Length(100)]);
        Root(source).Add(frame);
        frame.Style = new TableStyleIdReference(style.StyleId);

        Assert.IsNull(target.Presentation.TableStyles.Find(style.StyleId));
        Table clone = null!;
        AssertOneReversibleStep(target, () => clone = Root(target).InsertClone(0, frame), () => Assert.AreEqual("Mine", target.Presentation.TableStyles.Find(style.StyleId)?.Name));
        _ = Root(target).InsertClone(0, frame);

        Assert.AreEqual(frame.Style, clone.Style);
        Assert.AreNotSame(style, target.Presentation.TableStyles.Find(style.StyleId));
        Assert.HasCount(1, target.Presentation.TableStyles.Where(known => known.StyleId == style.StyleId));
    }

    [TestMethod]
    public void APlaceholder_BindsToTheLayoutOfTheTarget()
    {
        ShapeDeck source = NewShapeXml.CreateDeckForDumps();
        ShapeDeck target = NewShapeXml.CreateDeckForDumps();
        source.Slide.Layout = source.Layout;
        target.Slide.Layout = target.Layout;
        _ = Add(source.Layout, new AutoShape(), PlaceholderType.Chart, Full(1, 2, 3, 4));
        source.Layout.Shapes.Shapes[0].Placeholder = new Placeholder(PlaceholderType.Chart, 13);
        AutoShape original = Add(source.Slide, new AutoShape());
        original.Placeholder = new Placeholder(PlaceholderType.Chart, 13);
        AutoShape other = Add(target.Layout, new AutoShape(), null, Full(50, 50, 50, 50));
        other.Placeholder = new Placeholder(PlaceholderType.Picture, 13);
        AutoShape same = Add(target.Layout, new AutoShape(), null, Full(70, 70, 70, 70));
        same.Placeholder = new Placeholder(PlaceholderType.Chart, 21);

        AutoShape clone = Root(target).InsertClone(0, original);

        Assert.AreEqual(new Placeholder(PlaceholderType.Chart, 21), clone.Placeholder);
        Assert.AreEqual(Box(1, 2, 3, 4), clone.GetEffectiveFrame().Value.Bounds, "The place on the slide stays.");
    }

    [TestMethod]
    public void AChart_BringsItsParts_AndAPart_NoBodyNames_StaysOut()
    {
        byte[] file = ChartDeck();
        using Presentation target = PageRoundTrip.Load(file);
        ShapeCollection shapes = target.Slides[1].Shapes.Shapes;
        using (Presentation source = PageRoundTrip.Load(file))
        {
            _ = shapes.InsertClone(0, source.Slides[0].Shapes.Shapes[0]);
        }

        using Presentation saved = ShapeReadStateClonerTests.SaveAndLoad(target);
        OpcPart[] charts = [.. saved.Slides.Take(2).SelectMany(page => saved.SourcePackage!.Pages[page].Part.Outgoing).Where(static edge => edge.Relationship.Type == OfficeRelationships + "chart").Select(static edge => edge.Target!.Part)];
        Assert.AreEqual("/ppt/charts/chart1.xml /ppt/charts/chart2.xml", string.Join(' ', charts.Select(static part => part.Name.Value).Order(StringComparer.Ordinal)));
        string[] books = [.. charts.Select(static part => part.Relationships.Single().ResolvedTarget!.Value.Value)];
        CollectionAssert.AllItemsAreUnique(books);
        foreach (string book in books)
        {
            using Stream content = saved.SourcePackage!.Package.GetPart(PartName.Parse(book))!.OpenRead();
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, ReadAll(content));
        }
    }

    [TestMethod]
    public void ASmartArt_BringsItsPartsAndImages_AndDropsItsSlideLinks()
    {
        const string LinkedText = "<a:bodyPr/><a:p><a:r><a:rPr><a:hlinkClick r:id=\"rId2\" action=\"ppaction://hlinksldjump\"/></a:rPr><a:t>x</a:t></a:r></a:p>";
        var deck = new SmartArtDeck
        {
            Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"1\"><dgm:spPr><a:blipFill><a:blip r:embed=\"rId1\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill></dgm:spPr><dgm:t>"
                + LinkedText + "</dgm:t></dgm:pt>" + SmartArtDeck.Transitions + "</dgm:ptLst><dgm:cxnLst>" + SmartArtDeck.Connection + "</dgm:cxnLst><dgm:bg/><dgm:whole/>" + SmartArtDeck.Link,
            Shapes = "<dsp:sp modelId=\"1\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr/><dsp:txBody>" + LinkedText + "</dsp:txBody></dsp:sp>",
            Relate = static (data, drawing) =>
            {
                _ = data.AddRelationship(OfficeRelationships + "image", "../media/image1.png", id: "rId1");
                _ = data.AddRelationship(OfficeRelationships + "slide", "../slides/slide2.xml", id: "rId2");
                _ = drawing.AddRelationship(OfficeRelationships + "slide", "../slides/slide2.xml", id: "rId2");
            },
        };
        using Presentation target = PageRoundTrip.Load(new RepairDeck().Build().Build());
        var sink = new CollectingDiagnosticsSink();
        target.EditDiagnostics = new DiagnosticsReporter(sink);
        SmartArtFrame clone;
        using (Presentation source = deck.Load())
        {
            clone = target.Slides[1].Shapes.Shapes.InsertClone(0, SmartArtDeck.FrameOf(source));
        }

        CheckModel(target, clone);
        Assert.AreEqual("PS0717", sink.Diagnostics.Single().Code.ToString());
        using Presentation saved = ShapeReadStateClonerTests.SaveAndLoad(target);
        CheckModel(saved, (SmartArtFrame)saved.Slides[1].Shapes.Shapes[0]);
        string[] parts = [.. saved.SourcePackage!.Package.Parts.Select(static part => part.Name.Value).Where(static name => name.StartsWith("/ppt/diagrams/", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
        Assert.AreEqual("/ppt/diagrams/colors1.xml /ppt/diagrams/data1.xml /ppt/diagrams/drawing1.xml /ppt/diagrams/layout1.xml /ppt/diagrams/quickStyle1.xml", string.Join(' ', parts));
        foreach (string name in (string[])["/ppt/diagrams/data1.xml", "/ppt/diagrams/drawing1.xml"])
        {
            using Stream content = saved.SourcePackage!.Package.GetPart(PartName.Parse(name))!.OpenRead();
            XElement link = XElement.Load(content).Descendants(XName.Get("hlinkClick", RepairDeck.A)).Single();
            Assert.AreEqual((string.Empty, "ppaction://noaction"), (link.Attribute(XName.Get("id", RepairDeck.R))!.Value, link.Attribute("action")!.Value));
        }

        static void CheckModel(Presentation presentation, SmartArtFrame frame)
        {
            SmartArtPoint point = frame.Diagram.Data.Points[1];
            var fill = (PictureFill)point.ShapeProperties!.Fill!;
            Assert.IsNotNull(presentation.Images.Find(fill.Blip.Image!.Value));
            Assert.AreEqual("x", point.TextBody!.Paragraphs[0].Text);
            Assert.IsNull(point.TextBody.Paragraphs[0].Runs.Single().Properties.ClickHyperlink?.TargetSlide);
            Assert.IsNull(frame.Diagram.Drawing!.Shapes[0].Text!.Paragraphs[0].Runs.Single().Properties.ClickHyperlink?.TargetSlide);
        }
    }

    [TestMethod]
    public void AnEmbeddedObject_BringsItsDataAndPreview()
    {
        using Presentation target = PageRoundTrip.Load(new RepairDeck().Build().Build());
        OleObjectFrame clone;
        using (Presentation source = PageRoundTrip.Load(OleObjectReaderTests.Deck()))
        {
            clone = target.Slides[1].Shapes.Shapes.InsertClone(0, source.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Single());
        }

        Check(target, clone);
        clone.ProgId = "Changed";
        using Presentation saved = ShapeReadStateClonerTests.SaveAndLoad(target);
        var read = (OleObjectFrame)saved.Slides[1].Shapes.Shapes[0];
        Check(saved, read);
        Assert.AreEqual("Changed", read.ProgId);

        static void Check(Presentation presentation, OleObjectFrame frame)
        {
            OleEmbeddedData data = ((EmbeddedOle)frame.Source).Data;
            Assert.AreEqual(OleDataKind.CompoundFile, data.Kind);
            using Stream content = presentation.Blobs.Get(data.Data).OpenRead();
            CollectionAssert.AreEqual(CompoundFileBytes.WithStream(1, 2, 3), ReadAll(content));
            Assert.IsNotNull(presentation.Images.Find(frame.Preview!.Blip.Image!.Value));
            Assert.IsFalse(frame.IsPreviewStale);
        }
    }

    [TestMethod]
    public void AnImport_IsUndoneAndRedone_AndSavedTheSame()
    {
        using Presentation source = PageRoundTrip.Load(ChartDeck());
        using Presentation target = PageRoundTrip.Load(new RepairDeck().Build().Build());
        PresentationHistory history = target.EnableHistory(HistoryOptions.Default);
        ShapeCollection shapes = target.Slides[0].Shapes.Shapes;
        int before = shapes.Count;
        _ = shapes.InsertClone(before, source.Slides[0].Shapes.Shapes[0]);
        source.Dispose();
        byte[] first = Save(target);

        _ = history.Undo();
        Assert.HasCount(before, shapes);
        using (Presentation without = PageRoundTrip.Load(Save(target)))
        {
            Assert.IsNull(without.SourcePackage!.Package.GetPart(PartName.Parse("/ppt/charts/chart1.xml")));
        }

        _ = history.Redo();
        using Presentation again = PageRoundTrip.Load(Save(target));
        using Presentation once = PageRoundTrip.Load(first);
        Assert.AreEqual(PageRoundTrip.ReadSource(once.Slides[0]).ToString(), PageRoundTrip.ReadSource(again.Slides[0]).ToString());
        Assert.IsNotNull(again.SourcePackage!.Package.GetPart(PartName.Parse("/ppt/charts/chart1.xml")));
    }

    [TestMethod]
    public void TheSource_IsNotHeld()
    {
        using Presentation target = PageRoundTrip.Load(new RepairDeck().Build().Build());
        WeakReference source = ImportEverything(target);

        for (int i = 0; i < 5 && source.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.IsFalse(source.IsAlive);
        Assert.IsNotEmpty(Save(target));
    }

    // Not inlined, so that no local of it keeps the presentation.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ImportEverything(Presentation target)
    {
        ShapeCollection shapes = target.Slides[0].Shapes.Shapes;
        foreach (string xml in ShapeReadStateClonerTests.DeckShapes.Values)
        {
            using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(xml));
            foreach (Shape shape in deck.Slides[0].Shapes.Shapes)
            {
                _ = shapes.InsertClone(shapes.Count, shape);
            }
        }

        Presentation source = PageRoundTrip.Load(AreaDecks.BuildSlide(ShapeReadStateClonerTests.DeckShapes["math"]));
        _ = shapes.InsertClone(0, source.Slides[0].Shapes.Shapes[0]);
        return new WeakReference(source);
    }

    private static Presentation CreateDeck()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        return deck.Presentation;
    }

    [TestMethod]
    [DataRow(null, DisplayName = "alone")]
    [DataRow("C", DisplayName = "alone in a group")]
    [DataRow("CS", DisplayName = "before a shape")]
    [DataRow("SC", DisplayName = "after a shape")]
    public void AHyperlinkInTheTitleOfAChart_BelongsToTheChartPart(string? order)
    {
        // rId1 is the workbook in the chart part and the layout in the part of the slide.
        const string Link = "<a:hlinkClick r:id=\"rId7\"><a:extLst><a:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:y xmlns:x=\"urn:x\" r:id=\"rId1\"/></a:ext></a:extLst></a:hlinkClick>";
        const string Title = "<c:chart><c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle><a:lvl1pPr><a:defRPr>" + Link + "</a:defRPr></a:lvl1pPr></a:lstStyle><a:p><a:r><a:rPr>" + Link + "</a:rPr><a:t>T</a:t></a:r></a:p></c:rich></c:tx></c:title><c:plotArea/></c:chart>";
        byte[] file = ChartDeck(Title, order, hasLink: true);
        foreach (bool isEdited in (bool[])[false, true])
        {
            using Presentation target = PageRoundTrip.Load(new RepairDeck().Build().Build());
            var sink = new CollectingDiagnosticsSink();
            target.EditDiagnostics = new DiagnosticsReporter(sink);
            Shape clone;
            using (Presentation source = PageRoundTrip.Load(file))
            {
                clone = target.Slides[0].Shapes.Shapes.InsertClone(0, source.Slides[0].Shapes.Shapes[0]);
            }

            Shape[] shapes = clone is GroupShape group ? [.. group.Shapes] : [clone];
            Assert.AreEqual(order ?? "C", string.Concat(shapes.Select(static shape => shape.Name)));
            Assert.IsEmpty(sink.Diagnostics, "No link of the slide is dropped.");
            if (isEdited)
            {
                shapes.OfType<ChartFrame>().Single().Chart.Title!.Overlay = true;
            }

            using Presentation saved = ShapeReadStateClonerTests.SaveAndLoad(target);
            OpcPart page = saved.SourcePackage!.Pages[saved.Slides[0]].Part.Part;
            Assert.AreEqual(1, page.Relationships.Count(static relationship => relationship.Type == OfficeRelationships + "slideLayout"));
            Relationship toChart = page.Relationships.Single(static relationship => relationship.Type == OfficeRelationships + "chart");
            OpcPart chart = saved.SourcePackage.Package.GetPart(toChart.ResolvedTarget!.Value)!;
            using Stream content = chart.OpenRead();
            XElement[] links = [.. XDocument.Load(content).Descendants(XName.Get("hlinkClick", RepairDeck.A))];
            var id = XName.Get("id", RepairDeck.R);
            Assert.HasCount(2, links);
            foreach (XElement link in links)
            {
                Assert.AreEqual("https://example.com/a", chart.Relationships.GetById(link.Attribute(id)!.Value)!.Target.ToString());
                Assert.AreEqual(OfficeRelationships + "package", chart.Relationships.GetById(link.Descendants(XName.Get("y", "urn:x")).Single().Attribute(id)!.Value)!.Type);
            }
        }
    }

    // The order of the shapes: C is the chart and S a text box. Two shapes are in a group.
    private static byte[] ChartDeck(string content = "", string? order = null, bool hasLink = false)
    {
        const string Frame = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"2\" name=\"C\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"9\" cy=\"9\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"><c:chart xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" r:id=\"rId50\"/></a:graphicData></a:graphic></p:graphicFrame>";
        const string Box = "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:p><a:r><a:t>x</a:t></a:r></a:p></p:txBody></p:sp>";
        string slide = "<p:sld xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\"><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + (order is null ? Frame : "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + string.Concat(order.Select(static letter => letter == 'C' ? Frame : Box)) + "</p:grpSp>")
            + "</p:spTree></p:cSld></p:sld>";
        OpcBuilder builder = new RepairDeck().With(RepairDeck.Slide1, slide).Build();
        _ = builder.Parts.Single(static part => part.PartName == RepairDeck.Slide1).AddRelationship(OfficeRelationships + "chart", "../charts/chart1.xml", id: "rId50");
        _ = builder.AddPart("/ppt/charts/chart1.xml", "application/vnd.openxmlformats-officedocument.drawingml.chart+xml", "<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\">" + content + "</c:chartSpace>");
        _ = builder.Parts.Single(static part => part.PartName == "/ppt/charts/chart1.xml").AddRelationship(OfficeRelationships + "package", "../embeddings/book1.xlsx", id: "rId1");
        if (hasLink)
        {
            _ = builder.Parts.Single(static part => part.PartName == "/ppt/charts/chart1.xml").AddRelationship(OfficeRelationships + "hyperlink", "https://example.com/a", OpcTargetMode.External, "rId7");
        }

        _ = builder.AddPart("/ppt/embeddings/book1.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", new byte[] { 1, 2, 3 });
        return builder.Build();
    }

    // The parts may have other names in the target: a relationship is compared by its type and by the kind of file it leads to.
    private static void AssertSame(XElement[] expected, RelationshipCollection expectedRelationships, XElement[] actual, RelationshipCollection actualRelationships)
    {
        ShapeReadStateClonerTests.AssertSame(expected, WithoutNumbers(expectedRelationships), actual, WithoutNumbers(actualRelationships), areClones: true);
    }

    private static RelationshipCollection WithoutNumbers(RelationshipCollection relationships)
    {
        var result = new RelationshipCollection(PartName.Parse(RepairDeck.Slide1));
        foreach (Relationship relationship in relationships)
        {
            _ = relationship.ResolvedTarget is { } target
                ? result.AddInternal(relationship.Type, PartName.Parse(string.Concat(target.Value.Where(static letter => !char.IsAsciiDigit(letter)))), relationship.Id)
                : result.Add(relationship.Type, relationship.Target, relationship.TargetMode, relationship.Id);
        }

        return result;
    }

    private static ShapeCollection Root(ShapeDeck deck)
    {
        return deck.Slide.Shapes.Shapes;
    }

    private static byte[] Save(Presentation deck)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static byte[] Read(Presentation deck, ImageReference image)
    {
        using Stream content = deck.Images.Single(known => known.Reference == image).OpenRead();
        return ReadAll(content);
    }

    private static byte[] ReadAll(Stream content)
    {
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return copy.ToArray();
    }

    // A PNG header with a size, which is all that the images are read for here.
    private static byte[] Png(int width)
    {
        byte[] data = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 0, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0];
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(16), width);
        return data;
    }
}
