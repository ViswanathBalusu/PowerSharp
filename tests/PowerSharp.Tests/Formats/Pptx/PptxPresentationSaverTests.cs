// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Progress;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Corpus;
using PowerSharp.Tests.Agent.Refs;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the saver of whole packages (T21.22.02; FR-PPTX-002, FR-PPTX-003, FR-PPTX-005, FR-PPTX-006, FR-PPTX-007): unedited, edited and new decks, every variant, the parts that no
/// mapper writes, saving over the loaded file and failing targets. The packages are compared with <see cref="ZipArchive"/> and LINQ to XML, never with the reader under test.
/// </summary>
[TestClass]
[Requirement("FR-PPTX-002")]
public sealed class PptxPresentationSaverTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string MsPpt = "application/vnd.ms-powerpoint.";

    // ---- unedited decks -----------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    [Requirement("FR-PPTX-003")]
    public void Save_UneditedMinimalDeck_KeepsEveryPartByteForByte(MinimalPptxVariant variant)
    {
        byte[] package = MinimalPptx.Build(variant);
        using Presentation presentation = Load(package);

        AssertSamePackage(package, Save(presentation), []);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_UneditedDeckWithNotesAndTwoMasters_KeepsEveryPartByteForByteTwice()
    {
        byte[] package = new RepairDeck().Build().Build();
        using Presentation presentation = Load(package);

        byte[] first = Save(presentation);
        AssertSamePackage(package, first, []);
        CollectionAssert.AreEqual(first, Save(presentation), "Two saves of one deck are identical.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_PartsThatNoMapperWrites_SurviveUneditedAndEditedSaves()
    {
        byte[] package = RichDeck();
        using Presentation presentation = Load(package);
        AssertSamePackage(package, Save(presentation), []);

        AddBox(presentation.Slides[0], "New box");

        AssertSamePackage(package, Save(presentation), [MinimalPptx.SlidePartName, MinimalPptx.ExtendedPropertiesPartName]);
    }

    // ---- edited decks -------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-PPTX-003")]
    public void Save_OneShapeAdded_ChangesOnlyTheSlidePartAndTheStatisticsAndLoadsAgain()
    {
        byte[] package = MinimalPptx.Transitional();
        using Presentation presentation = Load(package);
        int shapes = presentation.Slides[0].Shapes.Shapes.Count;
        AddBox(presentation.Slides[0], "Quarterly results");

        byte[] saved = Save(presentation);

        AssertSamePackage(package, saved, [MinimalPptx.SlidePartName, MinimalPptx.ExtendedPropertiesPartName]);
        using var kept = new MemoryStream();
        presentation.Save(kept, DocumentFormat.Pptx, new SaveOptions { Statistics = StatisticsPolicy.Preserve });
        AssertSamePackage(package, kept.ToArray(), [MinimalPptx.SlidePartName]);
        using Presentation again = Load(saved);
        Assert.AreEqual(0, again.LoadReport.Repairs.Count);
        Assert.HasCount(shapes + 1, again.Slides[0].Shapes.Shapes);
        AssertBox((AutoShape)again.Slides[0].Shapes.Shapes[shapes], "Quarterly results");
    }

    // The mappers write the Transitional class only (T21.07.01); a part that mixes both classes must never be written.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_EditedStrictDeck_FailsBeforeAnythingIsWritten()
    {
        using Presentation presentation = Load(MinimalPptx.Strict());
        AddBox(presentation.Slides[0], "Strict");
        using var output = new MemoryStream();

        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(output, DocumentFormat.Pptx));

        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_SlideRemoved_LeavesOutItsPartsAndKeepsTheOthers()
    {
        byte[] package = new RepairDeck().Build().Build();
        using Presentation presentation = Load(package);
        _ = presentation.Slides.DetachAt(0);

        byte[] saved = Save(presentation);

        Dictionary<string, byte[]> parts = Parts(saved);
        Assert.IsFalse(parts.ContainsKey(RepairDeck.Slide1));
        Assert.IsFalse(parts.ContainsKey(RepairDeck.Notes1));
        CollectionAssert.AreEqual(Parts(package)[RepairDeck.Slide2], parts[RepairDeck.Slide2]);
        using Presentation again = Load(saved);
        Assert.AreEqual(0, again.LoadReport.Repairs.Count);
        Assert.AreEqual(1, again.Slides.Count);
        Assert.AreEqual(257u, again.Slides[0].Id);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_SlideAddedToALoadedDeck_WritesItsPartAndKeepsTheOtherSlides()
    {
        byte[] package = MinimalPptx.Transitional();
        using Presentation presentation = Load(package);
        Slide slide = RefFixtures.AddSlide(presentation);
        slide.Layout = presentation.Masters[0].Layouts[0];
        AddBox(slide, "Second");

        byte[] saved = Save(presentation);

        CollectionAssert.AreEqual(Parts(package)[MinimalPptx.SlidePartName], Parts(saved)[MinimalPptx.SlidePartName]);
        using Presentation again = Load(saved);
        Assert.AreEqual(0, again.LoadReport.Repairs.Count);
        Assert.AreEqual(2, again.Slides.Count);
        Assert.AreSame(again.Masters[0].Layouts[0], again.Slides[1].Layout);
        AssertBox((AutoShape)again.Slides[1].Shapes.Shapes.Single(), "Second");
    }

    // The removal is one change of the shape tree, so the comment part does not count as dirty by itself.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_ShapeWithACommentRemoved_WritesTheNewAnchorOfTheComment()
    {
        using Presentation original = NewDeck();
        Shape box = original.Slides[0].Shapes.Shapes.Single();
        Comment comment = original.Slides[0].Comments.Add(original.CommentAuthors.Add("Reviewer", "R"), "Check this", new CommentOptions { Storage = CommentStorage.Modern });
        comment.Anchor = new ShapeAnchor(box.Id, null);
        byte[] package = Save(original);
        using Presentation presentation = Load(package);
        Assert.AreEqual(box.Id, ((ShapeAnchor)presentation.Slides[0].Comments.Single().Anchor).ShapeId);
        string part = Parts(package).Keys.Single(static name => name.StartsWith("/ppt/comments/", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal));
        StringAssert.Contains(Encoding.UTF8.GetString(Parts(package)[part]), "spMk", StringComparison.Ordinal);

        presentation.Slides[0].Shapes.Shapes.RemoveAt(0);
        byte[] saved = Save(presentation);

        Assert.IsFalse(Encoding.UTF8.GetString(Parts(saved)[part]).Contains("spMk", StringComparison.Ordinal));
        using Presentation again = Load(saved);
        Assert.AreEqual(0, again.LoadReport.Repairs.Count);
        Assert.IsInstanceOfType<SlideAnchor>(again.Slides[0].Comments.Single().Anchor);
        Assert.AreEqual("Check this", again.Slides[0].Comments.Single().Text);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(false)]
    [DataRow(true)]
    public void Save_EveryPresetOnANewAndOnALoadedPage_WritesThatPreset(bool loadedPage)
    {
        using Presentation presentation = loadedPage ? Load(MinimalPptx.Transitional()) : NewDeck();
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        shapes.Clear();
        PresetShape[] presets = [.. Enum.GetValues<PresetShape>().Where(static preset => preset != PresetShape.Unknown)];
        var bounds = new Rect2D(new Point2D(new Length(0), new Length(0)), new Size2D(new Length(914_400), new Length(914_400)));
        foreach (PresetShape preset in presets)
        {
            _ = shapes.AddAutoShape(preset, bounds);
        }

        _ = shapes.AddLine(new Point2D(new Length(0), new Length(0)), new Point2D(new Length(9), new Length(9)));

        byte[] saved = Save(presentation);

        string slide = Parts(saved).Keys.Single(static name => name.StartsWith("/ppt/slides/slide", StringComparison.Ordinal));
        XNamespace a = RepairDeck.A;
        string[] written = [.. XDocument.Load(new MemoryStream(Parts(saved)[slide])).Descendants(a + "prstGeom").Select(static element => element.Attribute("prst")!.Value)];
        Assert.HasCount(presets.Length + 1, written);
        Assert.HasCount(presets.Length, written.Distinct().ToArray(), "Each preset has a token of its own; the line at the end repeats one.");
        Assert.AreEqual("line", written[^1]);
        using Presentation again = Load(saved);
        CollectionAssert.AreEqual(presets, again.Slides[0].Shapes.Shapes.OfType<AutoShape>().Select(static shape => ((PresetGeometry)shape.Geometry!).Preset).ToArray());
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_ThemeWithAPictureAssignedToAnotherMaster_KeepsThePictureOfBothThemes()
    {
        // The picture replaces the first background fill of the theme.
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        XNamespace a = RepairDeck.A;
        XNamespace r = RepairDeck.R;
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        Testing.Builders.OpcPart source = builder.Parts.Single(static part => part.PartName == MinimalPptx.ThemePartName);
        XElement theme = XDocument.Parse(source.Xml!).Root!;
        theme.Descendants(a + "bgFillStyleLst").Single().Elements().First().ReplaceWith(
            new XElement(a + "blipFill", new XElement(a + "blip", new XAttribute(r + "embed", "rId9")), new XElement(a + "stretch", new XElement(a + "fillRect"))));
        var changed = new Testing.Builders.OpcPart(source.PartName, source.ContentType, theme.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
        _ = changed.AddRelationship(Odr + "image", "../media/image1.png", id: "rId9");
        builder.Parts[builder.Parts.IndexOf(source)] = changed;
        _ = builder.AddPart("/ppt/media/image1.png", "image/png", png);
        using Presentation presentation = Load(builder.Build());
        (SlideMaster second, _) = RefFixtures.AddMasterAndLayout(presentation);
        second.Theme = presentation.Masters[0].Theme;

        Dictionary<string, byte[]> parts = Parts(Save(presentation));

        string[] themes = [.. parts.Keys.Where(static name => name.StartsWith("/ppt/theme/theme", StringComparison.Ordinal))];
        Assert.HasCount(2, themes);
        foreach (string name in themes)
        {
            string id = XDocument.Load(new MemoryStream(parts[name])).Descendants(a + "blip").Single().Attribute(r + "embed")!.Value;
            string relationship = Relationships(parts["/ppt/theme/_rels/" + Path.GetFileName(name) + ".rels"]).Single(item => item.StartsWith(id + " ", StringComparison.Ordinal));
            string target = relationship.Split(' ')[2];
            CollectionAssert.AreEqual(png, parts[target.Replace("..", "/ppt", StringComparison.Ordinal)], name);
        }
    }
    // ---- new decks and variants ---------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(DocumentFormat.Pptx, Pml + "presentation.main+xml")]
    [DataRow(DocumentFormat.Pptm, MsPpt + "presentation.macroEnabled.main+xml")]
    [DataRow(DocumentFormat.Ppsx, Pml + "slideshow.main+xml")]
    [DataRow(DocumentFormat.Ppsm, MsPpt + "slideshow.macroEnabled.main+xml")]
    [DataRow(DocumentFormat.Potx, Pml + "template.main+xml")]
    [DataRow(DocumentFormat.Potm, MsPpt + "template.macroEnabled.main+xml")]
    [Requirement("FR-PPTX-005")]
    public void Save_NewAndLoadedDecks_HaveTheMainContentTypeOfTheVariantAndLoadAgain(DocumentFormat format, string contentType)
    {
        using Presentation created = NewDeck();
        using Presentation loaded = Load(MinimalPptx.Transitional());
        foreach (Presentation presentation in new[] { created, loaded })
        {
            byte[] saved = Save(presentation, format);

            Assert.AreEqual(contentType, ContentTypes(saved)["/ppt/presentation.xml"]);
            using Presentation again = Load(saved, format);
            Assert.AreEqual(format, again.SourceFormat);
            Assert.AreEqual(0, again.LoadReport.Repairs.Count);
            Assert.AreEqual(1, again.Slides.Count);
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_NewDeck_LoadsAgainWithItsContent()
    {
        using Presentation presentation = NewDeck();

        byte[] saved = Save(presentation);

        // PowerPoint 16.0 build 20625 does not open a deck with an empty list of notes masters.
        XNamespace p = RepairDeck.P;
        Assert.IsNull(XDocument.Load(new MemoryStream(Parts(saved)[MinimalPptx.PresentationPartName])).Root!.Element(p + "notesMasterIdLst"));
        using Presentation again = Load(saved);
        Assert.AreEqual(0, again.LoadReport.Repairs.Count);
        Assert.AreEqual(presentation.Masters[0].Id, again.Masters[0].Id);
        Assert.AreEqual(presentation.Masters[0].Layouts[0].Id, again.Masters[0].Layouts[0].Id);
        Assert.AreEqual(presentation.Slides[0].Id, again.Slides[0].Id);
        Assert.AreSame(again.Masters[0].Layouts[0], again.Slides[0].Layout);
        AssertBox((AutoShape)again.Slides[0].Shapes.Shapes.Single(), "Hello");
        CollectionAssert.AreEqual(saved, Save(presentation), "The output is deterministic.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-PPTX-005")]
    public void Save_FlatXml_LoadsAgain()
    {
        using Presentation presentation = NewDeck();

        byte[] saved = Save(presentation, DocumentFormat.PptxFlatXml);

        XNamespace pkg = "http://schemas.microsoft.com/office/2006/xmlPackage";
        Assert.AreEqual(pkg + "package", XDocument.Load(new MemoryStream(saved)).Root!.Name);
        using Presentation again = Load(saved, DocumentFormat.PptxFlatXml);
        AssertBox((AutoShape)again.Slides[0].Shapes.Shapes.Single(), "Hello");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_OptionsThatAreNotImplemented_FailBeforeAnythingIsWritten()
    {
        using Presentation presentation = Load(new RepairDeck().Build().Build());
        SaveOptions[] all =
        [
            new() { Charts = new ChartSaveOptions { RefreshStaleCaches = false } },
            new() { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } },
        ];
        foreach (SaveOptions options in all)
        {
            using var output = new MemoryStream();
            _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => PptxPresentationSaver.Save(presentation, output, DocumentFormat.Pptx, options));
            Assert.AreEqual(0L, output.Length);
        }
    }

    // ---- targets ------------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    [Requirement("FR-PPTX-006")]
    public void Save_OverTheLoadedFile_ReplacesItAndCanBeRepeated()
    {
        using var directory = new TestTempDirectory();
        byte[] package = RichDeck();
        string path = directory.WriteAllBytes("deck.pptx", package);
        using (var presentation = Presentation.Load(path))
        {
            presentation.Save(path);
            AssertSamePackage(package, File.ReadAllBytes(path), []);

            AddBox(presentation.Slides[0], "Over");
            presentation.Save(path);
            AssertSamePackage(package, File.ReadAllBytes(path), [MinimalPptx.SlidePartName, MinimalPptx.ExtendedPropertiesPartName]);
        }

        Assert.HasCount(1, Directory.GetFiles(Path.GetDirectoryName(path)!));
        using var again = Presentation.Load(path);
        AssertBox((AutoShape)again.Slides[0].Shapes.Shapes[^1], "Over");
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    [Requirement("FR-PPTX-006")]
    public void Save_ThatFailsHalfway_LeavesTheOldFileAndTheModelUsable()
    {
        using var directory = new TestTempDirectory();
        byte[] package = RichDeck();
        string path = directory.WriteAllBytes("deck.pptx", package);
        using var presentation = Presentation.Load(path);
        AddBox(presentation.Slides[0], "Later");
        int reports = 0;
        var options = new SaveOptions { Progress = new Reports(_ => throw new IOException("target " + reports++)) };

        _ = Assert.ThrowsExactly<IOException>(() => presentation.Save(path, options));

        Assert.AreEqual(1, reports);
        CollectionAssert.AreEqual(package, File.ReadAllBytes(path));
        Assert.HasCount(1, Directory.GetFiles(Path.GetDirectoryName(path)!));
        AssertSamePackage(package, Save(presentation), [MinimalPptx.SlidePartName, MinimalPptx.ExtendedPropertiesPartName]);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_StreamThatFails_ThrowsItsExceptionAndTheNextSaveWorks()
    {
        byte[] package = RichDeck();
        using Presentation presentation = Load(package);
        using var target = new FailingStream(200);

        IOException thrown = Assert.ThrowsExactly<IOException>(() => presentation.Save(target, DocumentFormat.Pptx));

        Assert.AreEqual("disk full", thrown.Message);
        AssertSamePackage(package, Save(presentation), []);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public async Task SaveAsync_NonSeekableTarget_WritesTheSameParts()
    {
        byte[] package = RichDeck();
        using Presentation presentation = Load(package);
        using var bytes = new MemoryStream();
        await using (Stream target = TestStreams.NonSeekable(bytes))
        {
            await presentation.SaveAsync(target, DocumentFormat.Pptx);
        }

        AssertSamePackage(package, bytes.ToArray(), []);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-PPTX-007")]
    public void Save_TokenCancelledDuringTheSave_ThrowsForThatToken()
    {
        using Presentation presentation = Load(RichDeck());
        using var cancellation = new CancellationTokenSource();
        using var output = new MemoryStream();
        var options = new SaveOptions { Progress = new Reports(_ => cancellation.Cancel()) };

        OperationCanceledException thrown = Assert.ThrowsExactly<OperationCanceledException>(
            () => PptxPresentationSaver.Save(presentation, output, DocumentFormat.Pptx, options, cancellation.Token));

        Assert.AreEqual(cancellation.Token, thrown.CancellationToken);
    }

    // ---- real decks ---------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    [Requirement("FR-PPTX-003")]
    [Timeout(TestTimeouts.Slow)] // It reads every deck of the corpus, so it grows with it.
    public void Save_TeamAuthoredDecks_KeepEveryPartUneditedAndChangeOnlyTheEditedSlide()
    {
        CorpusFile[] decks = [.. Corpus.Query("format:pptx and not malformed").Where(static file => file.Id.StartsWith("team-authored/", StringComparison.Ordinal) && file.IsCached)];
        if (decks.Length == 0)
        {
            Assert.Inconclusive("No team-authored PPTX deck is in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        var failures = new List<string>();
        foreach (CorpusFile deck in decks)
        {
            byte[] package = deck.ReadAllBytes();
            using Presentation presentation = Load(package);
            failures.AddRange(Differences(package, Save(presentation), []).Select(difference => deck.Id + " unedited: " + difference));
            if (presentation.Slides.Count == 0)
            {
                continue;
            }

            string part = presentation.SourcePackage!.Pages[presentation.Slides[0]].Part.Name.Value;
            int[] shapes = [.. presentation.Slides.Select(static slide => slide.Shapes.Descendants().Count())];
            AddBox(presentation.Slides[0], "Edited");
            if (presentation.SourceConformance == OoxmlConformance.Strict)
            {
                // An edited part of a Strict file cannot be written yet (T21.07.01): the save must say so, never write a mixed package.
                _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => Save(presentation), deck.Id);
                continue;
            }

            byte[] edited = Save(presentation);
            failures.AddRange(Differences(package, edited, Parts(package).ContainsKey(MinimalPptx.ExtendedPropertiesPartName) ? [part, MinimalPptx.ExtendedPropertiesPartName] : [part]).Select(difference => deck.Id + " edited: " + difference));

            using Presentation again = Load(edited);
            shapes[0]++;
            int[] after = [.. again.Slides.Select(static slide => slide.Shapes.Descendants().Count())];
            if (!shapes.SequenceEqual(after) || again.LoadReport.Repairs.Count != presentation.LoadReport.Repairs.Count)
            {
                failures.Add(deck.Id + " reloaded: shapes " + string.Join(',', after) + " for " + string.Join(',', shapes) + ", repairs " + again.LoadReport.Repairs.Count);
            }
        }

        Assert.AreEqual(string.Empty, string.Join("\n", failures));
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------------------------------

    private static Presentation Load(byte[] package, DocumentFormat format = DocumentFormat.Pptx)
    {
        return Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Format = format });
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format = DocumentFormat.Pptx)
    {
        using var output = new MemoryStream();
        presentation.Save(output, format);
        return output.ToArray();
    }

    // The deck has one plain master and layout instead of those of Presentation.Create.
    private static Presentation NewDeck()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        (_, SlideLayout layout) = RefFixtures.AddMasterAndLayout(presentation);
        Slide slide = RefFixtures.AddSlide(presentation);
        slide.Layout = layout;
        AddBox(slide, "Hello");
        return presentation;
    }

    private static void AddBox(SlideBase page, string text)
    {
        var box = new AutoShape { Name = "Box", IsTextBox = true };
        page.Shapes.Shapes.Add(box);
        box.Transform = new DeclaredTransform(new Point2D(new Length(914_400), new Length(457_200)), new Size2D(new Length(1_828_800), new Length(685_800)), null, null, null);
        _ = box.EnsureTextBody().Paragraphs[0].AppendRun(text);
    }

    private static void AssertBox(AutoShape box, string text)
    {
        Assert.AreEqual("Box", box.Name);
        Assert.IsTrue(box.IsTextBox);
        Assert.AreEqual(new Point2D(new Length(914_400), new Length(457_200)), box.Transform!.Offset);
        Assert.AreEqual(new Size2D(new Length(1_828_800), new Length(685_800)), box.Transform!.Extent);
        Assert.AreEqual(text, string.Concat(box.TextBody!.Paragraphs.Single().Runs.Select(static run => run.Text)));
    }

    // A deck with comments, authors, custom XML, a chart with its workbook, SmartArt data, media and a part of an unknown kind.
    private static byte[] RichDeck()
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        Testing.Builders.OpcPart slide = builder.Parts.Single(static part => part.PartName == MinimalPptx.SlidePartName);
        Testing.Builders.OpcPart main = builder.Parts.Single(static part => part.PartName == MinimalPptx.PresentationPartName);
        _ = slide.AddRelationship(Odr + "comments", "../comments/comment1.xml", id: "rId71");
        _ = main.AddRelationship(Odr + "commentAuthors", "commentAuthors.xml", id: "rId72");
        _ = main.AddRelationship(Odr + "customXml", "../customXml/item1.xml", id: "rId73");
        _ = slide.AddRelationship(Odr + "chart", "../charts/chart1.xml", id: "rId74");
        _ = slide.AddRelationship(Odr + "diagramData", "../diagrams/data1.xml", id: "rId75");
        _ = slide.AddRelationship("http://schemas.microsoft.com/office/2007/relationships/media", "../media/media1.mp4", id: "rId76");
        _ = slide.AddRelationship("http://example.com/unknown", "../custom/thing1.bin", id: "rId77");
        _ = slide.AddRelationship(Odr + "hyperlink", "https://example.com/", OpcTargetMode.External, "rId78");
        _ = builder.AddPart("/ppt/commentAuthors.xml", Pml + "commentAuthors+xml", "<p:cmAuthorLst xmlns:p=\"" + RepairDeck.P + "\"><p:cmAuthor id=\"0\" name=\"Reviewer\" initials=\"R\" lastIdx=\"1\" clrIdx=\"0\"/></p:cmAuthorLst>");
        _ = builder.AddPart("/ppt/comments/comment1.xml", Pml + "comments+xml", "<p:cmLst xmlns:p=\"" + RepairDeck.P + "\"><p:cm authorId=\"0\" dt=\"2024-01-02T03:04:05\" idx=\"1\"><p:pos x=\"10\" y=\"20\"/><p:text>Check this</p:text></p:cm></p:cmLst>");
        _ = builder.AddPart("/customXml/item1.xml", "application/xml", "<data xmlns=\"http://example.com/data\"><value>1</value></data>");
        var chart = new Testing.Builders.OpcPart(
            "/ppt/charts/chart1.xml",
            "application/vnd.openxmlformats-officedocument.drawingml.chart+xml",
            "<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"><c:chart><c:plotArea/></c:chart></c:chartSpace>");
        _ = chart.AddRelationship(Odr + "package", "../embeddings/book1.xlsx", id: "rId1");
        _ = builder.AddPart(chart);
        _ = builder.AddPart("/ppt/embeddings/book1.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", Encoding.ASCII.GetBytes("not a real workbook"));
        _ = builder.AddPart("/ppt/diagrams/data1.xml", "application/vnd.openxmlformats-officedocument.drawingml.diagramData+xml", "<dgm:dataModel xmlns:dgm=\"http://schemas.openxmlformats.org/drawingml/2006/diagram\"><dgm:ptLst/></dgm:dataModel>");
        _ = builder.AddPart("/ppt/media/media1.mp4", "video/mp4", [.. Enumerable.Range(0, 9000).Select(static i => (byte)(i * 7))]);
        _ = builder.AddPart("/ppt/custom/thing1.bin", "application/x-example", [1, 2, 3, 4, 5]);
        return builder.Build();
    }

    private static void AssertSamePackage(byte[] expected, byte[] actual, string[] changed)
    {
        Assert.AreEqual(string.Empty, string.Join("\n", Differences(expected, actual, changed)));
    }

    // Parts are compared byte for byte; the changed ones must differ. Relationships and content types are compared by value, because their items are written anew.
    private static List<string> Differences(byte[] expected, byte[] actual, string[] changed)
    {
        var differences = new List<string>();
        Dictionary<string, byte[]> before = Parts(expected);
        Dictionary<string, byte[]> after = Parts(actual);
        differences.AddRange(before.Keys.Except(after.Keys).Select(static name => "lost " + name));
        differences.AddRange(after.Keys.Except(before.Keys).Select(static name => "added " + name));
        foreach (string name in before.Keys.Intersect(after.Keys))
        {
            if (name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
            {
                string[] old = Relationships(before[name]);
                string[] now = Relationships(after[name]);
                differences.AddRange(old.Except(now).Select(item => "lost in " + name + ": " + item));
                differences.AddRange(now.Except(old).Select(item => "added in " + name + ": " + item));
            }
            else if (before[name].AsSpan().SequenceEqual(after[name]) == changed.Contains(name))
            {
                differences.Add((changed.Contains(name) ? "unchanged " : "changed ") + name);
            }
        }

        Dictionary<string, string> types = ContentTypes(expected);
        differences.AddRange(ContentTypes(actual).Where(type => types.GetValueOrDefault(type.Key) != type.Value).Select(static type => "content type " + type.Key + " " + type.Value));
        return differences;
    }

    private static string[] Relationships(byte[] xml)
    {
        return
        [
            .. XDocument.Load(new MemoryStream(xml)).Root!.Elements()
                .Select(static r => string.Join(' ', r.Attribute("Id")!.Value, r.Attribute("Type")!.Value, r.Attribute("Target")!.Value, r.Attribute("TargetMode")?.Value ?? "Internal")),
        ];
    }

    // Every item of the ZIP file but the content types, with the name of its part.
    private static Dictionary<string, byte[]> Parts(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        return zip.Entries.Where(static entry => entry.FullName != "[Content_Types].xml" && !entry.FullName.EndsWith('/')).ToDictionary(static entry => "/" + entry.FullName, ReadEntry);
    }

    private static Dictionary<string, string> ContentTypes(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        XElement types = XDocument.Load(new MemoryStream(ReadEntry(zip.GetEntry("[Content_Types].xml")!))).Root!;
        XNamespace ns = types.Name.Namespace;
        var defaults = types.Elements(ns + "Default").ToDictionary(static e => e.Attribute("Extension")!.Value, static e => e.Attribute("ContentType")!.Value, StringComparer.OrdinalIgnoreCase);
        var overrides = types.Elements(ns + "Override").ToDictionary(static e => e.Attribute("PartName")!.Value, static e => e.Attribute("ContentType")!.Value, StringComparer.OrdinalIgnoreCase);
        return Parts(package).Keys.ToDictionary(static name => name, name => overrides.GetValueOrDefault(name) ?? defaults.GetValueOrDefault(Path.GetExtension(name).TrimStart('.')) ?? "none");
    }

    private static byte[] ReadEntry(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private sealed class Reports(Action<ProgressInfo> report) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            report(value);
        }
    }

    /// <summary>A target that takes a number of bytes and then fails, as a full disk does.</summary>
    private sealed class FailingStream(int capacity) : MemoryStream
    {
        // The base class routes a write of a span to this method in a derived class, so this is the one place to count.
        public override void Write(byte[] buffer, int offset, int count)
        {
            if (Length + count > capacity)
            {
                throw new IOException("disk full");
            }

            base.Write(buffer, offset, count);
        }
    }
}
