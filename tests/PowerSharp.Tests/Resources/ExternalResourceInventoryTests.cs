// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Agent.Refs;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;
namespace PowerSharp.Tests.Resources;

/// <summary>
/// Tests of the external resource inventory: <c>Presentation.GetExternalResources</c> aggregates what the registered
/// <c>IExternalResourceSource</c> instances report, in a deterministic order and without fetching (T05.04.06, FR-DIA-244,
/// spec 05 section 4.12).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-244")]
public sealed class ExternalResourceInventoryTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    private static readonly Guid s_seed = new("5b1c7e90-2d4a-4f68-9e03-7a61d8c2f415");

    private static readonly ExternalResourceInfo s_picture = new(ResourceKind.Image, "slide:256/shape:2", "https://example.com/a.png", "rId3");

    private static readonly ExternalResourceInfo s_video = new(ResourceKind.Video, "slide:256/shape:5", "..\\media\\clip.mp4", "rId4");

    private static readonly ExternalResourceInfo s_workbook = new(ResourceKind.Workbook, null, "file:///C:/data/book.xlsx", null);

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    // ---- The empty presentation ----

    [TestMethod]
    public void GetExternalResources_OfAnEmptyPresentation_IsEmpty()
    {
        using Presentation presentation = NewPresentation();

        IReadOnlyList<ExternalResourceInfo> items = presentation.GetExternalResources();

        Assert.IsNotNull(items);
        Assert.IsEmpty(items);
    }

    [TestMethod]
    public void GetExternalResources_WithASourceThatHasNothing_IsEmpty()
    {
        using Presentation presentation = NewPresentation();
        presentation.RegisterExternalResourceSource(new FakeSource());

        Assert.IsEmpty(presentation.GetExternalResources());
    }

    // ---- Aggregation ----

    [TestMethod]
    public void GetExternalResources_ListsTheItemsOfASourceInItsOrder()
    {
        using Presentation presentation = NewPresentation();
        presentation.RegisterExternalResourceSource(new FakeSource(s_video, s_picture));

        IReadOnlyList<ExternalResourceInfo> items = presentation.GetExternalResources();

        CollectionAssert.AreEqual(new[] { s_video, s_picture }, items.ToArray());
    }

    [TestMethod]
    public void GetExternalResources_AsksTheSourcesInTheOrderOfRegistration()
    {
        using Presentation presentation = NewPresentation();
        presentation.RegisterExternalResourceSource(new FakeSource(s_workbook));
        presentation.RegisterExternalResourceSource(new FakeSource(s_picture, s_video));

        IReadOnlyList<ExternalResourceInfo> items = presentation.GetExternalResources();

        CollectionAssert.AreEqual(new[] { s_workbook, s_picture, s_video }, items.ToArray());
    }

    [TestMethod]
    public void GetExternalResources_DoesNotRemoveDuplicateItemsOfDifferentSources()
    {
        using Presentation presentation = NewPresentation();
        presentation.RegisterExternalResourceSource(new FakeSource(s_picture));
        presentation.RegisterExternalResourceSource(new FakeSource(s_picture));

        Assert.HasCount(2, presentation.GetExternalResources());
    }

    [TestMethod]
    public void RegisterExternalResourceSource_TheSameInstanceTwice_ListsItsItemsOnce()
    {
        using Presentation presentation = NewPresentation();
        var source = new FakeSource(s_picture);
        presentation.RegisterExternalResourceSource(source);
        presentation.RegisterExternalResourceSource(source);

        Assert.HasCount(1, presentation.GetExternalResources());
        Assert.AreEqual(1, source.Calls);
    }

    [TestMethod]
    public void GetExternalResources_PassesThePresentationToTheSource()
    {
        using Presentation presentation = NewPresentation();
        var source = new FakeSource(s_picture);
        presentation.RegisterExternalResourceSource(source);

        _ = presentation.GetExternalResources();

        Assert.AreSame(presentation, source.LastPresentation);
    }

    [TestMethod]
    public void GetExternalResources_ASourceCanBeSharedByPresentationsAndEachSeesItsOwn()
    {
        using Presentation first = NewPresentation();
        using Presentation second = NewPresentation();
        var source = new FakeSource(s_picture);
        first.RegisterExternalResourceSource(source);
        second.RegisterExternalResourceSource(source);
        second.RegisterExternalResourceSource(new FakeSource(s_video));

        Assert.HasCount(1, first.GetExternalResources());
        Assert.HasCount(2, second.GetExternalResources());
    }

    [TestMethod]
    public void GetExternalResources_IsDeterministicAndReturnsASnapshot()
    {
        using Presentation presentation = NewPresentation();
        presentation.RegisterExternalResourceSource(new FakeSource(s_picture, s_video));

        IReadOnlyList<ExternalResourceInfo> first = presentation.GetExternalResources();
        presentation.RegisterExternalResourceSource(new FakeSource(s_workbook));
        IReadOnlyList<ExternalResourceInfo> second = presentation.GetExternalResources();

        Assert.HasCount(2, first, "A later registration changes an earlier result.");
        CollectionAssert.AreEqual(new[] { s_picture, s_video, s_workbook }, second.ToArray());
        CollectionAssert.AreEqual(second.ToArray(), presentation.GetExternalResources().ToArray());
    }

    [TestMethod]
    public void GetExternalResources_DoesNotChangeTheModel()
    {
        using Presentation presentation = NewPresentation();
        presentation.RegisterExternalResourceSource(new FakeSource(s_picture));
        long before = presentation.Version;

        _ = presentation.GetExternalResources();

        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void GetExternalResources_AFailingSourcePropagatesItsException()
    {
        using Presentation presentation = NewPresentation();
        presentation.RegisterExternalResourceSource(new ThrowingSource());

        Assert.ThrowsExactly<InvalidOperationException>(() => presentation.GetExternalResources());
    }

    [TestMethod]
    public void RegisterExternalResourceSource_FromManyThreads_KeepsEverySourceOnce()
    {
        using Presentation presentation = NewPresentation();
        var sources = new FakeSource[32];
        for (int i = 0; i < sources.Length; i++)
        {
            sources[i] = new FakeSource(new ExternalResourceInfo(ResourceKind.Image, null, "https://example.com/" + i, null));
        }

        Parallel.ForEach(sources, source =>
        {
            presentation.RegisterExternalResourceSource(source);
            presentation.RegisterExternalResourceSource(source);
        });

        IReadOnlyList<ExternalResourceInfo> items = presentation.GetExternalResources();
        Assert.HasCount(sources.Length, items);
        Assert.HasCount(sources.Length, items.Select(static item => item.Target).Distinct());
    }

    [TestMethod]
    public void RegisterExternalResourceSource_Null_Throws()
    {
        using Presentation presentation = NewPresentation();

        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.RegisterExternalResourceSource(null!));
    }

    // ---- The item ----

    [TestMethod]
    public void ExternalResourceInfo_KeepsKindOwnerTargetAndRelationshipExactlyAsGiven()
    {
        var item = new ExternalResourceInfo(ResourceKind.OleObject, "slide:257/shape:9", " ..\\Ole Dir\\obj.xls ", "rId12");

        Assert.AreEqual(ResourceKind.OleObject, item.Kind);
        Assert.AreEqual("slide:257/shape:9", item.OwnerRef);
        Assert.AreEqual(" ..\\Ole Dir\\obj.xls ", item.Target);
        Assert.AreEqual("rId12", item.RelationshipId);
    }

    [TestMethod]
    public void ExternalResourceInfo_OwnerAndRelationshipMayBeNull_AndEqualityIsByValue()
    {
        var a = new ExternalResourceInfo(ResourceKind.Workbook, null, "book.xlsx", null);
        var b = new ExternalResourceInfo(ResourceKind.Workbook, null, "book.xlsx", null);

        Assert.AreEqual(a, b);
        Assert.AreNotEqual(a, a with { RelationshipId = "rId1" });
    }

    [TestMethod]
    public void ExternalResourceInfo_NullTarget_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ExternalResourceInfo(ResourceKind.Image, null, null!, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => s_picture with { Target = null! });
    }

    [TestMethod]
    public void ExternalResourceInfo_UndefinedKind_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ExternalResourceInfo((ResourceKind)99, null, "a.png", null));
    }

    // ---- The links that the model holds (T05.16.01) ----

    [TestMethod]
    public void ALinkedPictureFrame_IsListedWithItsOwnerAndItsTargetAsWritten()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        PictureFrame absolute = AddFrame(slide, LinkedFill(@"C:\Pictures\logo 1.png"));
        PictureFrame relative = AddFrame(slide, LinkedFill(@"..\media\chart.png"));
        PictureFrame web = AddFrame(slide, LinkedFill("https://example.com/Tracker.gif?id=7&x=%41"));

        ExternalResourceInfo[] items = [.. presentation.GetExternalResources()];

        // The targets are the texts of the document: no path becomes a URL, no escape is decoded, no case or separator changes.
        ExternalResourceInfo[] expected =
        [
            ImageItem(ShapeRef(slide, absolute), @"C:\Pictures\logo 1.png"),
            ImageItem(ShapeRef(slide, relative), @"..\media\chart.png"),
            ImageItem(ShapeRef(slide, web), "https://example.com/Tracker.gif?id=7&x=%41"),
        ];
        CollectionAssert.AreEqual(expected, items);
        Assert.IsNull(items[0].SourcePartName);
        Assert.IsNull(items[0].RelationshipId);
    }

    [TestMethod]
    public void EmbeddedPicturesAndLinksThatStayInsideTheDeck_AreNotListed()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        Slide other = RefFixtures.AddSlide(presentation);
        PresentationImage embedded = presentation.Images.Add(Png(5));
        _ = AddFrame(slide, new PictureFill(new Blip(embedded.Reference)));
        slide.Shapes.Shapes.Add(new AutoShape { ClickAction = Hyperlink.ToSlide(other), HoverAction = Hyperlink.RunMacro("Module1.Go") });
        slide.Shapes.Shapes.Add(new AutoShape { ClickAction = Hyperlink.EndShow });
        slide.Shapes.Shapes.Add(new AutoShape { ClickAction = Hyperlink.None });

        Assert.IsEmpty(presentation.GetExternalResources());
    }

    [TestMethod]
    public void EveryHolderOfAPictureFill_IsListedInTheOrderOfTheDocument()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        slide.Background.Properties = new BackgroundProperties(LinkedFill("background.png"));
        var autoShape = new AutoShape();
        autoShape.Format.Fill = LinkedFill("shape.png");
        slide.Shapes.Shapes.Add(autoShape);
        var group = new GroupShape();
        group.Format.Fill = LinkedFill("group.png");
        slide.Shapes.Shapes.Add(group);
        PictureFrame child = AddFrame(group, LinkedFill("child.png"));
        var table = new Table([new Length(1000), new Length(1000)], [new Length(500)]);
        table.Background = LinkedFill("table.png");
        table[0, 1].Format.Fill = LinkedFill("cell.png");
        slide.Shapes.Shapes.Add(table);

        ExternalResourceInfo[] items = [.. presentation.GetExternalResources()];

        // The background comes first; then the shapes in painting order, a group before its children, a table before its cells. A table cell is
        // addressed below its table.
        ExternalResourceInfo[] expected =
        [
            ImageItem(PageRef(slide), "background.png"),
            ImageItem(ShapeRef(slide, autoShape), "shape.png"),
            ImageItem(ShapeRef(slide, group), "group.png"),
            ImageItem(ShapeRef(slide, child), "child.png"),
            ImageItem(ShapeRef(slide, table), "table.png"),
            ImageItem(ShapeRef(slide, table) + "/cell:r0c1", "cell.png"),
        ];
        CollectionAssert.AreEqual(expected, items);
    }

    [TestMethod]
    public void ThePicturesInsideAFillOverlayAndAnAlphaModulateAndAnEffectGraph_AreListedWithTheirOwners()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        var overlay = new AutoShape();
        overlay.Format.Effects = new EffectList(FillOverlay: new FillOverlay(LinkedFill("overlay.png"), BlendMode.Over));
        slide.Shapes.Shapes.Add(overlay);
        var modulated = new PictureFrame
        {
            Fill = new PictureFill(new Blip(
                link: Link("base.png"),
                effects: [new AlphaModulateEffect(new EffectContainer(children: [new DagFill(LinkedFill("modulate.png"))]))])),
        };
        slide.Shapes.Shapes.Add(modulated);

        // The tree of the graph shows tree.png; the text of the graph also names text-only.png, which the tree does not show, and tree.png again.
        var graph = new AutoShape();
        var source = new EffectDagSource(
            "<a:effectDag/>",
            [new EffectDagRelationship("rId1", null, Link("tree.png")), new EffectDagRelationship("rId2", null, Link("text-only.png"))]);
        graph.Format.Effects = new EffectDag(new EffectContainer(children: [new DagFill(LinkedFill("tree.png"))]), source, isComplete: false);
        slide.Shapes.Shapes.Add(graph);

        ExternalResourceInfo[] items = [.. presentation.GetExternalResources()];

        ExternalResourceInfo[] expected =
        [
            ImageItem(ShapeRef(slide, overlay), "overlay.png"),
            ImageItem(ShapeRef(slide, modulated), "base.png"),
            ImageItem(ShapeRef(slide, modulated), "modulate.png"),
            ImageItem(ShapeRef(slide, graph), "tree.png"),
            ImageItem(ShapeRef(slide, graph), "text-only.png"),
        ];
        CollectionAssert.AreEqual(expected, items);
    }

    [TestMethod]
    public void TheExternalHyperlinksOfShapesAndText_AreListedInTheOrderOfTheQueryAndTheOtherActionsAreNot()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        var shape = new AutoShape { ClickAction = Hyperlink.ToUrl("https://example.com/click?a=1"), HoverAction = Hyperlink.OpenFile(@"C:\docs\hover.docx") };
        slide.Shapes.Shapes.Add(shape);
        Paragraph paragraph = shape.EnsureTextBody().Paragraphs[0];
        paragraph.AppendRun("one").Properties.ClickHyperlink = Hyperlink.ToUrl("mailto:a@example.com");
        paragraph.AppendRun("two").Properties.ClickHyperlink = Hyperlink.ToSlide(slide);
        paragraph.AppendRun("three").Properties.HoverHyperlink = Hyperlink.OpenPresentation(@"\\server\share\deck.pptx", 3);
        paragraph.AppendRun("four").Properties.ClickHyperlink = Hyperlink.RunProgram(@"C:\tools\run.exe");
        paragraph.AppendRun("five").Properties.ClickHyperlink = Hyperlink.RunMacro("Module1.Go");

        ExternalResourceInfo[] items = [.. presentation.GetExternalResources()];

        string owner = ShapeRef(slide, shape);
        ExternalResourceInfo[] expected =
        [
            LinkItem(owner, "https://example.com/click?a=1"),
            LinkItem(owner, @"C:\docs\hover.docx"),
            LinkItem(owner + "/text/para:0/run:0", "mailto:a@example.com"),
            LinkItem(owner + "/text/para:0/run:2", @"\\server\share\deck.pptx"),
            LinkItem(owner + "/text/para:0/run:3", @"C:\tools\run.exe"),
        ];
        CollectionAssert.AreEqual(expected, items);
    }

    [TestMethod]
    public void ATargetThatIsUsedTwice_IsListedTwiceWithItsOwners()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide first = RefFixtures.AddSlide(presentation);
        Slide second = RefFixtures.AddSlide(presentation);
        const string Target = "https://example.com/track.png";
        PictureFrame onFirst = AddFrame(first, LinkedFill(Target));
        PictureFrame onSecond = AddFrame(second, LinkedFill(Target));
        var both = new AutoShape { ClickAction = Hyperlink.ToUrl(Target), HoverAction = Hyperlink.ToUrl(Target) };
        second.Shapes.Shapes.Add(both);

        ExternalResourceInfo[] items = [.. presentation.GetExternalResources()];

        // One entry for each use: two owners, and two uses by one owner (the click and the hover link) are two equal entries.
        ExternalResourceInfo[] expected =
        [
            ImageItem(ShapeRef(first, onFirst), Target),
            ImageItem(ShapeRef(second, onSecond), Target),
            LinkItem(ShapeRef(second, both), Target),
            LinkItem(ShapeRef(second, both), Target),
        ];
        CollectionAssert.AreEqual(expected, items);
    }

    [TestMethod]
    public void ThePagesAreListedInThePageOrderOfTheImageUsages_AndAPictureAndALinkKeepTheirPlaceOnAPage()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        (SlideMaster master, SlideLayout layout) = RefFixtures.AddMasterAndLayout(presentation);
        Slide slide = RefFixtures.AddSlide(presentation);
        var notesMaster = new NotesMaster(presentation);
        _ = presentation.SetNotesMaster(notesMaster);
        var handoutMaster = new HandoutMaster(presentation);
        _ = presentation.SetHandoutMaster(handoutMaster);

        // Added in the reverse of the expected order, so that the order is the document's and not the order of the edits.
        PictureFrame onHandout = AddFrame(handoutMaster, LinkedFill("handout.png"));
        PictureFrame onNotes = AddFrame(notesMaster, LinkedFill("notes.png"));
        PictureFrame onMaster = AddFrame(master, LinkedFill("master.png"));
        PictureFrame onLayout = AddFrame(layout, LinkedFill("layout.png"));
        var link = new AutoShape { ClickAction = Hyperlink.ToUrl("https://example.com/mid") };
        PictureFrame last = new() { Fill = LinkedFill("last.png") };
        PictureFrame firstFrame = AddFrame(slide, LinkedFill("first.png"));
        slide.Shapes.Shapes.Add(link);
        slide.Shapes.Shapes.Add(last);

        ExternalResourceInfo[] items = [.. presentation.GetExternalResources()];

        ExternalResourceInfo[] expected =
        [
            ImageItem(ShapeRef(slide, firstFrame), "first.png"),
            LinkItem(ShapeRef(slide, link), "https://example.com/mid"),
            ImageItem(ShapeRef(slide, last), "last.png"),
            ImageItem(ShapeRef(layout, onLayout), "layout.png"),
            ImageItem(ShapeRef(master, onMaster), "master.png"),
            ImageItem(ShapeRef(notesMaster, onNotes), "notes.png"),
            ImageItem(ShapeRef(handoutMaster, onHandout), "handout.png"),
        ];
        CollectionAssert.AreEqual(expected, items);
    }

    [TestMethod]
    public void BuildingTheList_DoesNotChangeTheDeck_AndOnlyAnEmbeddingSaveCallsTheResolver()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        PictureFrame frame = AddFrame(slide, LinkedFill("https://example.com/a.png"));
        slide.Shapes.Shapes.Add(new AutoShape { ClickAction = Hyperlink.ToUrl("https://example.com/b") });
        var resolver = new FailingResolver();
        var options = new SaveOptions
        {
            LinkedResources = LinkedResourceSavePolicy.EmbedResolved,
            Resources = new ResourceResolutionOptions { Resolver = resolver },
        };
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        long version = presentation.Version;

        IReadOnlyList<ExternalResourceInfo> items = presentation.GetExternalResources();

        Assert.HasCount(2, items);
        Assert.AreEqual(ShapeRef(slide, frame), items[0].OwnerRef);
        Assert.AreEqual(0, resolver.Calls);
        Assert.AreEqual(version, presentation.Version);

        // The save asks for the picture and never for the target of a hyperlink. What is not provided stays a link.
        LinkedResourceEmbedResult embedded = LinkedResourceEmbedder.Embed(presentation, options, scope);

        Assert.AreEqual(1, resolver.Calls);
        Assert.AreEqual((0, 1), (embedded.Embedded, embedded.Unresolved));
        Assert.HasCount(2, presentation.GetExternalResources());
    }

    // ---- The relationships of preserved content ----

    [TestMethod]
    public void TheExternalRelationshipsOfPreservedContent_AreListedAsWrittenWithTheirPartAndRelationshipId()
    {
        using var source = new MemoryStream(PackageWithExternalRelationships().Build());
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        var graph = PartGraph.Build(package, scope);
        var copier = PreservedPartCopier.Collect(graph, PartDispatcher.DispatchAll(graph, scope), scope, IsReadByTheModel);
        using Presentation presentation = RefFixtures.NewPresentation();
        presentation.SetPreservedParts(copier);

        ExternalResourceInfo[] items = [.. presentation.GetExternalResources()];

        // The links of the package and of the parts that the model owns come first (the package, then the presentation, then the slide, each in the order
        // of its relationships part); then the preserved parts in the order of the part graph. A preserved part is not a node of the model, so it has no owner ref.
        ExternalResourceInfo[] expected =
        [
            new(ResourceKind.Other, null, "https://example.com/package", "rId8") { SourcePartName = null, IsHyperlink = true },
            new(ResourceKind.Image, null, "..\\media\\Logo.PNG", "rId9") { SourcePartName = "/ppt/slides/slide1.xml" },
            new(ResourceKind.Video, null, "file:///C:/clips/intro.mp4", "rId10") { SourcePartName = "/ppt/slides/slide1.xml" },
            new(ResourceKind.Audio, null, "\\\\server\\share\\song.mp3", "rId11") { SourcePartName = "/ppt/slides/slide1.xml" },
            new(ResourceKind.Workbook, null, @"C:\data\book.xlsx", "rId1") { SourcePartName = "/ppt/charts/chart1.xml" },
            new(ResourceKind.Other, null, "https://example.com/other", "rId2") { SourcePartName = "/ppt/charts/chart1.xml" },
        ];
        CollectionAssert.AreEqual(expected, items);
    }

    [TestMethod]
    public void AnInternalRelationshipOfPreservedContent_IsNotListed()
    {
        using var source = new MemoryStream(PackageWithExternalRelationships().Build());
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        var graph = PartGraph.Build(package, scope);
        var copier = PreservedPartCopier.Collect(graph, PartDispatcher.DispatchAll(graph, scope), scope, IsReadByTheModel);
        using Presentation presentation = RefFixtures.NewPresentation();
        presentation.SetPreservedParts(copier);

        // The chart part and its relationship to the slide's chart style are kept, but only the six external targets are links.
        Assert.IsFalse(presentation.GetExternalResources().Any(static item => item.Target.EndsWith("style1.xml", StringComparison.Ordinal)));
        Assert.HasCount(6, presentation.GetExternalResources());
        Assert.IsTrue(copier.Parts.Any(static part => part.Name.Value == "/ppt/charts/style1.xml"));
    }

    [TestMethod]
    public void ThePreservedLinksOfAPackageWithoutExternalRelationships_AreNotListed()
    {
        using var source = new MemoryStream(PackageWithExternalRelationships(withExternal: false).Build());
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        var graph = PartGraph.Build(package, scope);
        var copier = PreservedPartCopier.Collect(graph, PartDispatcher.DispatchAll(graph, scope), scope, IsReadByTheModel);
        using Presentation presentation = RefFixtures.NewPresentation();
        presentation.SetPreservedParts(copier);

        Assert.IsFalse(copier.IsEmpty);
        Assert.IsEmpty(presentation.GetExternalResources());
    }

    // ---- What the inventory cannot see ----

    [TestMethod]
    public void ExternalResourceGaps_AreNoneForADeckThatPreservesNothing()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        AddFrame(slide, LinkedFill("a.png"));

        Assert.AreEqual(ExternalResourceGaps.None, presentation.ExternalResourceGaps);
    }

    [TestMethod]
    public void ExternalResourceGaps_NameAPayloadThatNamesRelationshipsByIdentifier()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        const string Text = "<v:widget xmlns:v=\"urn:test:vendor\" xmlns:r=\"urn:test:r\" r:id=\"rId5\"/>";
        int start = Text.IndexOf("rId5", StringComparison.Ordinal);
        slide.Preserved.Add(PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            "urn:test:vendor",
            "widget",
            Text,
            "v",
            relationshipReferences: [new PreservedRelationshipReference("r:id", start, 4)]));
        slide.Preserved.Add(PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(1),
            "urn:test:vendor",
            "plain",
            "<v:plain xmlns:v=\"urn:test:vendor\"/>",
            "v"));

        // The payloads are not registered yet: the presentation does not know them.
        Assert.AreEqual(ExternalResourceGaps.None, presentation.ExternalResourceGaps);

        presentation.RegisterPreservedHolder(slide);

        Assert.AreEqual(ExternalResourceGaps.PreservedPayloadRelationships, presentation.ExternalResourceGaps);
        Assert.IsEmpty(presentation.GetExternalResources());
    }

    [TestMethod]
    public void ExternalResourceGaps_APayloadWithoutRelationshipReferences_IsNoGap()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        slide.Preserved.Add(PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            "urn:test:vendor",
            "plain",
            "<v:plain xmlns:v=\"urn:test:vendor\"/>",
            "v"));
        presentation.RegisterPreservedHolder(slide);

        Assert.AreEqual(ExternalResourceGaps.None, presentation.ExternalResourceGaps);
    }

    [TestMethod]
    public void ExternalResourceGaps_AReaderCanDeclareWhatItKeptWithoutRecording_AndTheFlagsAreKept()
    {
        using Presentation presentation = RefFixtures.NewPresentation();

        presentation.NoteExternalResourceGap(ExternalResourceGaps.UnrecordedExternalRelationships);
        presentation.NoteExternalResourceGap(ExternalResourceGaps.UnrecordedExternalRelationships);

        Assert.AreEqual(ExternalResourceGaps.UnrecordedExternalRelationships, presentation.ExternalResourceGaps);

        Slide slide = RefFixtures.AddSlide(presentation);
        const string Text = "<v:widget xmlns:v=\"urn:test:vendor\" xmlns:r=\"urn:test:r\" r:id=\"rId5\"/>";
        slide.Preserved.Add(PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            "urn:test:vendor",
            "widget",
            Text,
            "v",
            relationshipReferences: [new PreservedRelationshipReference("r:id", Text.IndexOf("rId5", StringComparison.Ordinal), 4)]));
        presentation.RegisterPreservedHolder(slide);

        Assert.AreEqual(
            ExternalResourceGaps.UnrecordedExternalRelationships | ExternalResourceGaps.PreservedPayloadRelationships,
            presentation.ExternalResourceGaps);
    }

    [TestMethod]
    public void NoteExternalResourceGap_IgnoresBitsThatAreNotMembers()
    {
        using Presentation presentation = RefFixtures.NewPresentation();

        presentation.NoteExternalResourceGap((ExternalResourceGaps)64);
        presentation.NoteExternalResourceGap(ExternalResourceGaps.None);

        Assert.AreEqual(ExternalResourceGaps.None, presentation.ExternalResourceGaps);
    }

    // ---- Helpers of the model sources ----

    private static Uri Link(string target)
    {
        return new Uri(target, UriKind.RelativeOrAbsolute);
    }

    private static PictureFill LinkedFill(string target)
    {
        return new PictureFill(new Blip(link: Link(target)));
    }

    private static PictureFrame AddFrame(SlideBase page, PictureFill fill)
    {
        var frame = new PictureFrame { Fill = fill };
        page.Shapes.Shapes.Add(frame);
        return frame;
    }

    private static PictureFrame AddFrame(GroupShape group, PictureFill fill)
    {
        var frame = new PictureFrame { Fill = fill };
        group.Shapes.Add(frame);
        return frame;
    }

    private static ExternalResourceInfo ImageItem(string owner, string target)
    {
        return new ExternalResourceInfo(ResourceKind.Image, owner, target, null);
    }

    private static ExternalResourceInfo LinkItem(string owner, string target)
    {
        return new ExternalResourceInfo(ResourceKind.Other, owner, target, null) { IsHyperlink = true };
    }

    private static string PageRef(SlideBase page)
    {
        return page switch
        {
            Slide slide => "slide:" + RefFixtures.Id(slide.Id),
            SlideLayout layout => "layout:" + RefFixtures.Id(layout.Id),
            SlideMaster master => "master:" + RefFixtures.Id(master.Id),
            NotesMaster => "notesMaster",
            _ => "handoutMaster",
        };
    }

    private static string ShapeRef(SlideBase page, Shape shape)
    {
        return PageRef(page) + "/shape:" + RefFixtures.Id(shape.Id);
    }

    private static byte[] Png(int width)
    {
        byte[] bytes = new byte[8 + 25 + 12];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), width);
        bytes[24] = 8;
        bytes[25] = 6;
        "IEND"u8.CopyTo(bytes.AsSpan(37));
        return bytes;
    }

    // The relationships that a reader of the model would claim in the package below: the main part and the slide. Everything else, and every
    // external relationship, is kept as it was read.
    private static bool IsReadByTheModel(PartName? owner, Relationship relationship)
    {
        return relationship.TargetMode == TargetMode.Internal
            && (relationship.Type == Odr + "officeDocument" || relationship.Type == Odr + "slide");
    }

    //   package        officeDocument -> presentation; hyperlink (external) -> https://example.com/package
    //   presentation   slide -> slide1
    //   slide1         chart -> chart1; image, video and audio (external)
    //   chart1         oleObject (external) -> workbook; an unknown type (external); chartStyle -> style1
    private static OpcBuilder PackageWithExternalRelationships(bool withExternal = true)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        BuilderPart slide = new BuilderPart("/ppt/slides/slide1.xml", "application/vnd.openxmlformats-officedocument.presentationml.slide+xml", "<p:sld/>")
            .AddRelationship(Odr + "chart", "../charts/chart1.xml", OpcTargetMode.Internal, "rId1");
        BuilderPart chart = new BuilderPart("/ppt/charts/chart1.xml", "application/vnd.openxmlformats-officedocument.drawingml.chart+xml", "<c:chartSpace xmlns:c=\"urn:test:c\"/>")
            .AddRelationship("http://schemas.microsoft.com/office/2011/relationships/chartStyle", "style1.xml", OpcTargetMode.Internal, "rId3");
        if (withExternal)
        {
            builder.AddPackageRelationship(Odr + "hyperlink", "https://example.com/package", OpcTargetMode.External, "rId8");
            _ = slide
                .AddRelationship(Odr + "image", "..\\media\\Logo.PNG", OpcTargetMode.External, "rId9")
                .AddRelationship(Odr + "video", "file:///C:/clips/intro.mp4", OpcTargetMode.External, "rId10")
                .AddRelationship(Odr + "audio", "\\\\server\\share\\song.mp3", OpcTargetMode.External, "rId11");
            _ = chart
                .AddRelationship(Odr + "oleObject", @"C:\data\book.xlsx", OpcTargetMode.External, "rId1")
                .AddRelationship("urn:test:unknown-relationship", "https://example.com/other", OpcTargetMode.External, "rId2");
        }

        builder.AddPart(new BuilderPart("/ppt/presentation.xml", "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml", "<p:presentation/>")
            .AddRelationship(Odr + "slide", "slides/slide1.xml", OpcTargetMode.Internal, "rId1"));
        builder.AddPart(slide);
        builder.AddPart(chart);
        builder.AddPart(new BuilderPart("/ppt/charts/style1.xml", "application/vnd.ms-office.chartstyle+xml", "<cs:chartStyle xmlns:cs=\"urn:test:cs\"/>"));
        return builder;
    }

    private sealed class FailingResolver : IResourceResolver
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            _ = Interlocked.Increment(ref _calls);
            throw new InvalidOperationException("This resolver provides nothing.");
        }
    }

    private sealed class FakeSource : IExternalResourceSource
    {
        private readonly ExternalResourceInfo[] _items;

        public FakeSource(params ExternalResourceInfo[] items)
        {
            _items = items;
        }

        public int Calls { get; private set; }

        public Presentation? LastPresentation { get; private set; }

        public IEnumerable<ExternalResourceInfo> GetExternalResources(Presentation presentation)
        {
            Calls++;
            LastPresentation = presentation;
            return _items;
        }
    }

    private sealed class ThrowingSource : IExternalResourceSource
    {
        public IEnumerable<ExternalResourceInfo> GetExternalResources(Presentation presentation)
        {
            throw new InvalidOperationException("The source failed.");
        }
    }
}
