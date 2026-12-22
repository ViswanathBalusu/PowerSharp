// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formatting;
using PowerSharp.Inspection;
using PowerSharp.Inspection.Detectors;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Agent.Refs;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;

namespace PowerSharp.Tests.Inspection;

/// <summary>
/// The package detectors of the document inspection (T40.12.05, FR-ENH-080): embedded files and OLE packages, external links, macros, recordings and
/// timings, embedded fonts and sensitivity labels. The expected sizes are the lengths of the byte arrays written into the package, the part names are
/// the ones written by hand below, and a counting stream shows that no payload is read.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-080")]
public sealed class PackageDetectorTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string MsRel = "http://schemas.microsoft.com/office/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";

    private const string MainPart = "/ppt/presentation.xml";
    private const string Slide1 = "/ppt/slides/slide1.xml";
    private const string Slide2 = "/ppt/slides/slide2.xml";
    private const string Ole1 = "/ppt/embeddings/oleObject1.bin";
    private const string Ole2 = "/ppt/embeddings/oleObject2.bin";
    private const string Workbook = "/ppt/embeddings/Microsoft_Excel_Sheet1.xlsx";
    private const string Font1 = "/ppt/fonts/font1.fntdata";
    private const string Font2 = "/ppt/fonts/font2.fntdata";
    private const string Vba = "/ppt/vbaProject.bin";
    private const string Labels = "/docMetadata/LabelInfo.xml";

    private const int Ole1Length = 80_000;
    private const int Ole2Length = 70_000;
    private const int WorkbookLength = 90_000;
    private const int Font1Length = 75_000;
    private const int Font2Length = 72_000;
    private const int VbaLength = 66_000;
    private const int ImageLength = 68_000;

    private static readonly byte[] s_ole1 = Payload(Ole1Length, 1);
    private static readonly byte[] s_ole2 = Payload(Ole2Length, 2);
    private static readonly byte[] s_workbook = Payload(WorkbookLength, 3);
    private static readonly byte[] s_font1 = Payload(Font1Length, 4);
    private static readonly byte[] s_font2 = Payload(Font2Length, 5);
    private static readonly byte[] s_vba = Payload(VbaLength, 6);
    private static readonly byte[] s_image = Payload(ImageLength, 7);

    private static readonly string[] s_unmodelled =
    [
        Odr + "oleObject",
        Odr + "package",
        Odr + "font",
        MsRel + "2006/relationships/vbaProject",
        MsRel + "2020/02/relationships/classificationlabels",
    ];

    private const string LabelsXml = "<clbl:labelList xmlns:clbl=\"http://schemas.microsoft.com/office/2020/mipLabelMetadata\"/>";

    // ---- the package directory ------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void APackage_ReportsEveryCategoryWithSizesFromTheDirectory()
    {
        using var source = new MemoryStream(DeckPackage().Build());
        using OperationScope scope = NewScope();
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        using Presentation presentation = NewDeck();

        IReadOnlyList<InspectionFinding> findings = PackageDetectors.Detect(presentation, InspectionOptions.Default, package);

        AssertFindings(findings);
    }

    [TestMethod]
    public void APackage_GivesTheSameFindingsInAnyPartOrder()
    {
        using var forward = new MemoryStream(DeckPackage().Build());
        using var backward = new MemoryStream(DeckPackage(reverse: true).Build());
        using OperationScope scope = NewScope();
        using var first = OpcPackage.Open(forward, PackageReadOptions.Default, scope);
        using var second = OpcPackage.Open(backward, PackageReadOptions.Default, scope);
        using Presentation presentation = NewDeck();

        IReadOnlyList<InspectionFinding> one = PackageDetectors.Detect(presentation, InspectionOptions.Default, first);
        IReadOnlyList<InspectionFinding> other = PackageDetectors.Detect(presentation, InspectionOptions.Default, second);

        AssertFindings(other);
        CollectionAssert.AreEqual(one.ToArray(), other.ToArray());
    }

    [TestMethod]
    public void APackage_IsInspectedWithoutReadingAnyPayload()
    {
        using var source = new CountingStream(DeckPackage().Build());
        using OperationScope scope = NewScope();
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        using Presentation presentation = NewDeck();
        long afterOpen = source.BytesRead;

        IReadOnlyList<InspectionFinding> findings = PackageDetectors.Detect(presentation, InspectionOptions.Default, package);

        // Seven payloads of 66,000 to 90,000 bytes that do not compress: reading any one of them would read at least 66,000 bytes. The detector reads
        // the relationships parts of the package, a few kilobytes, and nothing else (opening the package is the package layer's own reading).
        Assert.IsGreaterThan(0, source.BytesRead - afterOpen);
        Assert.IsLessThan(ImageLength / 4, source.BytesRead - afterOpen);
        long afterFirst = source.BytesRead;
        _ = PackageDetectors.Detect(presentation, InspectionOptions.Default, package);
        Assert.AreEqual(afterFirst, source.BytesRead);
        AssertFindings(findings);
    }

    [TestMethod]
    public void ExternalRelationships_AreCountedByTargetModeAndNeverEchoTheirTargets()
    {
        using var source = new MemoryStream(DeckPackage().Build());
        using OperationScope scope = NewScope();
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        using Presentation presentation = NewDeck();

        InspectionFinding links = PackageDetectors.Detect(presentation, InspectionOptions.Default, package).Single(static f => f.Category == InspectionCategory.ExternalLinks);

        Assert.AreEqual(4L, links.Count);
        CollectionAssert.AreEqual(new[] { Slide1, Slide2 }, links.PartNames.ToArray());
        Assert.IsNull(links.Bytes);
        Assert.AreEqual("External relationships: 4", links.Detail);
        Assert.DoesNotContain("example", links.Detail!);
        Assert.AreEqual(InspectionCategory.ExternalLinks.GetSanitizeCategory(), links.SanitizeCategory);
    }

    [TestMethod]
    public void APackageWithoutTheseParts_HasNoFindings()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(new BuilderPart(MainPart, Pml + "presentation.main+xml", "<p:presentation/>")
            .AddRelationship(Odr + "image", "media/image1.png", OpcTargetMode.Internal, "rId1"));
        builder.AddPart(new BuilderPart("/ppt/media/image1.png", "image/png", s_image));
        using var source = new MemoryStream(builder.Build());
        using OperationScope scope = NewScope();
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        using Presentation presentation = NewDeck();

        Assert.IsEmpty(PackageDetectors.Detect(presentation, InspectionOptions.Default, package));
    }

    // ---- the preserved parts of the model -------------------------------------------------------------------------------------------------

    [TestMethod]
    public void APresentationWithPreservedParts_ReportsThemWithTheirDirectorySizes()
    {
        using var source = new MemoryStream(DeckPackage().Build());
        using OperationScope scope = NewScope();
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        var graph = PartGraph.Build(package, scope);
        var copier = PreservedPartCopier.Collect(graph, PartDispatcher.DispatchAll(graph, scope), scope, static (_, relationship) => !s_unmodelled.Contains(relationship.Type));
        using Presentation presentation = NewDeck();
        presentation.SetPreservedParts(copier);

        IReadOnlyList<InspectionFinding> findings = PackageDetectors.Detect(presentation, InspectionOptions.Default);

        // The orphan OLE object has no relationship, so the inventory does not see it; every other part is the same as in the package.
        InspectionFinding embedded = findings.Single(static f => f.Category == InspectionCategory.EmbeddedObjects);
        Assert.AreEqual(
            new InspectionFinding(
                InspectionCategory.EmbeddedObjects,
                2,
                partNames: [Ole1, Workbook],
                bytes: Ole1Length + WorkbookLength,
                detail: "Embedded package x1, OLE object x1"),
            embedded);
        Assert.AreEqual(FontsFinding(), findings.Single(static f => f.Category == InspectionCategory.EmbeddedFonts));
        Assert.AreEqual(MacrosFinding(), findings.Single(static f => f.Category == InspectionCategory.Macros));
        Assert.AreEqual(LabelPartFinding(), findings.Single(static f => f.Category == InspectionCategory.SensitivityLabels));
        // The slide's external OLE relationship is kept with the slide, and the inventory lists it (T05.16.01); the hyperlinks of the deck are not
        // kept by this predicate (it treats every other relationship as read), so they are not part of it.
        Assert.AreEqual(
            new InspectionFinding(InspectionCategory.ExternalLinks, 1, detail: "Linked OleObject x1"),
            findings.Single(static f => f.Category == InspectionCategory.ExternalLinks));
    }

    [TestMethod]
    public void APresentationThatPreservesNothing_HasNoFindings()
    {
        using Presentation presentation = NewDeck();

        Assert.IsEmpty(PackageDetectors.Detect(presentation, InspectionOptions.Default));
    }

    // ---- macros ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void AVbaProjectOfTheModel_IsAMacroFindingOfTheDeck()
    {
        using Presentation presentation = NewDeck();
        Assert.IsEmpty(PackageDetectors.Detect(presentation, InspectionOptions.Default));
        _ = presentation.EnsureVbaProject();

        InspectionFinding macros = PackageDetectors.Detect(presentation, InspectionOptions.Default).Single();

        Assert.AreEqual(new InspectionFinding(InspectionCategory.Macros, 1, refs: [ElementRef.Deck], detail: "VBA project"), macros);
    }

    [TestMethod]
    public void AVbaPart_IsNotReportedTwiceWhenTheModelHasTheProject()
    {
        using var source = new MemoryStream(DeckPackage().Build());
        using OperationScope scope = NewScope();
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        using Presentation presentation = NewDeck();
        _ = presentation.EnsureVbaProject();

        IReadOnlyList<InspectionFinding> macros = [.. PackageDetectors.Detect(presentation, InspectionOptions.Default, package).Where(static f => f.Category == InspectionCategory.Macros)];

        Assert.HasCount(1, macros);
        Assert.AreEqual(MacrosFinding(), macros[0]);
    }

    // ---- sensitivity labels in the custom properties ---------------------------------------------------------------------------------------

    [TestMethod]
    public void LabelProperties_AreCountedByLabelAndNeverEchoTheirValues()
    {
        using Presentation presentation = NewDeck();
        CustomPropertyCollection custom = presentation.Properties.Custom;
        _ = custom.Set("MSIP_Label_aaaa1111_Enabled", PropertyValue.From("true"));
        _ = custom.Set("MSIP_Label_aaaa1111_Name", PropertyValue.From("Confidential"));
        _ = custom.Set("MSIP_Label_bbbb2222_Enabled", PropertyValue.From("true"));
        _ = custom.Set("Project", PropertyValue.From("Atlas"));

        InspectionFinding label = PackageDetectors.Detect(presentation, InspectionOptions.Default).Single();

        Assert.AreEqual(
            new InspectionFinding(InspectionCategory.SensitivityLabels, 2, refs: [ElementRef.Deck], detail: "Labels: 2; custom properties: 3"),
            label);
        Assert.DoesNotContain("Confidential", label.Detail!);
    }

    [TestMethod]
    public void CustomPropertiesThatAreNotLabels_AreNotReported()
    {
        using Presentation presentation = NewDeck();
        _ = presentation.Properties.Custom.Set("Project", PropertyValue.From("Atlas"));

        Assert.IsEmpty(PackageDetectors.Detect(presentation, InspectionOptions.Default));
    }

    // ---- external links of the model ------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ExternalHyperlinks_AreOneFindingPerPageWithTheRefsOfTheirShapes()
    {
        using Presentation presentation = NewDeck();
        Slide first = RefFixtures.AddSlide(presentation);
        Slide second = RefFixtures.AddSlide(presentation);
        (SlideMaster master, _) = RefFixtures.AddMasterAndLayout(presentation);
        var web = new AutoShape { ClickAction = Hyperlink.ToUrl("https://example.com/a"), HoverAction = Hyperlink.ToUrl("mailto:a@example.com") };
        first.Shapes.Shapes.Add(web);
        var file = new AutoShape { ClickAction = Hyperlink.OpenFile(@"C:\data\budget.xlsx") };
        first.Shapes.Shapes.Add(file);
        first.Shapes.Shapes.Add(new AutoShape { ClickAction = Hyperlink.NextSlide, HoverAction = Hyperlink.RunMacro("Module1.Go") });
        RefFixtures.TextShape text = RefFixtures.AddTextShape(first);
        Run run = text.EnsureTextBody().Paragraphs[0].AppendRun("link");
        run.Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.org/");
        var onMaster = new AutoShape { ClickAction = Hyperlink.ToUrl("https://example.net/") };
        master.Shapes.Shapes.Add(onMaster);
        second.Shapes.Shapes.Add(new AutoShape { ClickAction = Hyperlink.EndShow });

        IReadOnlyList<InspectionFinding> findings = PackageDetectors.Detect(presentation, Only(InspectionCategory.ExternalLinks));

        // Pages in the order of their scope text: master before slide. The macro, the slide jump and the end show are not external.
        Assert.HasCount(2, findings);
        Assert.AreEqual(
            new InspectionFinding(
                InspectionCategory.ExternalLinks,
                1,
                refs: [ElementRef.Parse("master:" + Id(master.Id) + "/shape:" + Id(onMaster.Id))],
                detail: "ExternalWeb x1"),
            findings[0]);
        Assert.AreEqual(
            new InspectionFinding(
                InspectionCategory.ExternalLinks,
                4,
                refs:
                [
                    ElementRef.Parse("slide:" + Id(first.Id) + "/shape:" + Id(web.Id)),
                    ElementRef.Parse("slide:" + Id(first.Id) + "/shape:" + Id(file.Id)),
                    ElementRef.Parse("slide:" + Id(first.Id) + "/shape:" + Id(text.Id)),
                ],
                detail: "ExternalFile x1, ExternalWeb x3"),
            findings[1]);
    }

    [TestMethod]
    public void LinkedResources_AreOneFindingWithTheRefsOfTheirOwners()
    {
        using Presentation presentation = NewDeck();
        Slide slide = RefFixtures.AddSlide(presentation);
        string owner = "slide:" + Id(slide.Id) + "/shape:4";
        presentation.RegisterExternalResourceSource(new FixedSource(
            new ExternalResourceInfo(PowerSharp.Primitives.Resources.ResourceKind.Image, owner, "file:///a.png", "rId2"),
            new ExternalResourceInfo(PowerSharp.Primitives.Resources.ResourceKind.Workbook, null, "file:///b.xlsx", null),
            new ExternalResourceInfo(PowerSharp.Primitives.Resources.ResourceKind.OleObject, owner, "file:///c.doc", "rId3")));

        InspectionFinding finding = PackageDetectors.Detect(presentation, Only(InspectionCategory.ExternalLinks)).Single();

        Assert.AreEqual(
            new InspectionFinding(InspectionCategory.ExternalLinks, 3, refs: [ElementRef.Parse(owner)], detail: "Linked Image x1, Linked OleObject x1, Linked Workbook x1"),
            finding);
    }

    [TestMethod]
    public void TheLinksOfTheModel_AreCountedOnceTheLinkedPictureAsALinkedResourceAndTheHyperlinkAsAnExternalLink()
    {
        using Presentation presentation = NewDeck();
        Slide slide = RefFixtures.AddSlide(presentation);
        var picture = new PictureFrame { Fill = new PictureFill(new Blip(link: new Uri("https://example.com/pixel.gif"))) };
        slide.Shapes.Shapes.Add(picture);
        var web = new AutoShape { ClickAction = Hyperlink.ToUrl("https://example.com/a") };
        slide.Shapes.Shapes.Add(web);

        IReadOnlyList<InspectionFinding> findings = PackageDetectors.Detect(presentation, Only(InspectionCategory.ExternalLinks));

        // The inventory also lists the hyperlink (kind Hyperlink); the hyperlink detector has already counted it, so the linked-resource finding does not.
        Assert.HasCount(2, findings);
        Assert.IsTrue(findings.Any(static f => f.Detail == "ExternalWeb x1" && f.Count == 1));
        Assert.IsTrue(findings.Any(f => f.Detail == "Linked Image x1" && f.Count == 1 && f.Refs.Single().ToString() == "slide:" + Id(slide.Id) + "/shape:" + Id(picture.Id)));
    }
    // ---- recordings and timings -----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RecordingsAndTimings_AreOneFindingPerPageWithTheOwnersOfTheirPayloads()
    {
        using Presentation presentation = NewDeck();
        Slide first = RefFixtures.AddSlide(presentation);
        Slide second = RefFixtures.AddSlide(presentation);
        var media = new AutoShape();
        first.Shapes.Shapes.Add(media);
        var narrated = new AutoShape();
        second.Shapes.Shapes.Add(narrated);
        PreservedPayload laser = Extension("{3A86A75C-4F4B-4683-9AE1-C65F6400EC91}");
        PreservedPayload events = Extension("{e180d4a7-c9fb-4dfb-919c-405c955672eb}");
        PreservedPayload narration = Extension("{42D2F446-02D8-4167-A562-619A0277C38B}");
        PreservedPayload other = Extension("{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}");
        PreservedPayload timed = Element("transition", "<p:transition xmlns:p=\"" + P + "\" spd=\"med\" advTm=\"3000\"/>");
        PreservedPayload untimed = Element("transition", "<p:transition xmlns:p=\"" + P + "\" spd=\"med\"/>");
        first.Preserved.Add(laser);
        first.Preserved.Add(events);
        first.Preserved.Add(timed);
        first.Preserved.Add(other);
        media.Preserved.Add(narration);
        second.Preserved.Add(untimed);
        narrated.Preserved.Add(Extension("{42D2F446-02D8-4167-A562-619A0277C38B}"));
        presentation.RegisterPreservedHolder(first);
        presentation.RegisterPreservedHolder(media);
        presentation.RegisterPreservedHolder(second);
        presentation.RegisterPreservedHolder(narrated);

        IReadOnlyList<InspectionFinding> findings = PackageDetectors.Detect(presentation, Only(InspectionCategory.RecordingsAndTimings));

        Assert.HasCount(2, findings);
        long firstBytes = Size(laser) + Size(events) + Size(timed) + Size(narration);
        Assert.AreEqual(
            new InspectionFinding(
                InspectionCategory.RecordingsAndTimings,
                4,
                refs: [ElementRef.Parse("slide:" + Id(first.Id)), ElementRef.Parse("slide:" + Id(first.Id) + "/shape:" + Id(media.Id))],
                bytes: firstBytes,
                detail: "Advance timing x1, Laser trace x1, Narration marker x1, Show events x1"),
            findings[0]);
        Assert.AreEqual(
            new InspectionFinding(
                InspectionCategory.RecordingsAndTimings,
                1,
                refs: [ElementRef.Parse("slide:" + Id(second.Id) + "/shape:" + Id(narrated.Id))],
                bytes: Size(narration),
                detail: "Narration marker x1"),
            findings[1]);
    }

    // ---- options and arguments ------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void OnlyTheSelectedCategories_AreInspected()
    {
        using var source = new MemoryStream(DeckPackage().Build());
        using OperationScope scope = NewScope();
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        using Presentation presentation = NewDeck();

        IReadOnlyList<InspectionFinding> fonts = PackageDetectors.Detect(presentation, Only(InspectionCategory.EmbeddedFonts), package);
        IReadOnlyList<InspectionFinding> unrelated = PackageDetectors.Detect(presentation, Only(InspectionCategory.Comments), package);

        Assert.AreEqual(FontsFinding(), fonts.Single());
        Assert.IsEmpty(unrelated);
    }

    [TestMethod]
    public void TheHandledCategories_AreTheSixOfThePackage()
    {
        InspectionCategory[] expected =
        [
            InspectionCategory.EmbeddedObjects,
            InspectionCategory.ExternalLinks,
            InspectionCategory.Macros,
            InspectionCategory.RecordingsAndTimings,
            InspectionCategory.EmbeddedFonts,
            InspectionCategory.SensitivityLabels,
        ];

        CollectionAssert.AreEqual(expected, PackageDetectors.Categories.ToArray());
    }

    [TestMethod]
    public void InvalidArguments_AreRejected()
    {
        using Presentation presentation = NewDeck();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PackageDetectors.Detect(null!, InspectionOptions.Default));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PackageDetectors.Detect(presentation, null!));
    }

    // ---- helpers --------------------------------------------------------------------------------------------------------------------------

    private static void AssertFindings(IReadOnlyList<InspectionFinding> findings)
    {
        Assert.AreEqual(5, findings.Count);
        Assert.AreEqual(
            new InspectionFinding(
                InspectionCategory.EmbeddedObjects,
                3,
                partNames: [Ole1, Ole2, Workbook],
                bytes: Ole1Length + Ole2Length + WorkbookLength,
                detail: "Embedded package x1, OLE object x2"),
            findings.Single(static f => f.Category == InspectionCategory.EmbeddedObjects));
        Assert.AreEqual(FontsFinding(), findings.Single(static f => f.Category == InspectionCategory.EmbeddedFonts));
        Assert.AreEqual(MacrosFinding(), findings.Single(static f => f.Category == InspectionCategory.Macros));
        Assert.AreEqual(LabelPartFinding(), findings.Single(static f => f.Category == InspectionCategory.SensitivityLabels));
        InspectionFinding links = findings.Single(static f => f.Category == InspectionCategory.ExternalLinks);
        Assert.AreEqual(4L, links.Count);
        CollectionAssert.AreEqual(new[] { Slide1, Slide2 }, links.PartNames.ToArray());
    }

    private static InspectionFinding FontsFinding()
    {
        return new InspectionFinding(InspectionCategory.EmbeddedFonts, 2, partNames: [Font1, Font2], bytes: Font1Length + Font2Length, detail: "Embedded font x2");
    }

    private static InspectionFinding MacrosFinding()
    {
        return new InspectionFinding(InspectionCategory.Macros, 1, partNames: [Vba], bytes: VbaLength, detail: "VBA project x1");
    }

    private static InspectionFinding LabelPartFinding()
    {
        return new InspectionFinding(
            InspectionCategory.SensitivityLabels,
            1,
            partNames: [Labels],
            bytes: Encoding.UTF8.GetByteCount(LabelsXml),
            detail: "Sensitivity labels x1");
    }

    private static InspectionOptions Only(InspectionCategory category)
    {
        return new InspectionOptions { Categories = [category] };
    }

    private static Presentation NewDeck()
    {
        return Presentation.Create();
    }

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
    }

    private static string Id(uint id)
    {
        return RefFixtures.Id(id);
    }

    private static byte[] Payload(int length, int seed)
    {
        byte[] bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    private static long Size(PreservedPayload payload)
    {
        return payload.ByteSize;
    }

    private static PreservedPayload Extension(string uri)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Extension,
            PreservedAnchor.ExtensionList,
            null,
            "ext",
            "<p:ext xmlns:p=\"" + P + "\" uri=\"" + uri + "\"/>",
            "p",
            extensionUri: uri);
    }

    private static PreservedPayload Element(string localName, string text)
    {
        return PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), P, localName, text, "p");
    }

    // The deck of the tests (relative targets are resolved against the source part):
    //   package         officeDocument -> presentation; classificationlabels -> LabelInfo.xml
    //   presentation    slide -> slide1, slide2; font -> font1, font2; vbaProject -> vbaProject.bin
    //   slide1          oleObject -> oleObject1.bin; package -> workbook; image -> image1.png; hyperlink x2 (external); oleObject (external)
    //   slide2          hyperlink (external)
    // oleObject2.bin has no relationship. The parts are added in the order below, or the reverse.
    private static OpcBuilder DeckPackage(bool reverse = false)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPackageRelationship(MsRel + "2020/02/relationships/classificationlabels", "docMetadata/LabelInfo.xml");
        List<BuilderPart> parts =
        [
            new BuilderPart(MainPart, Pml + "presentation.main+xml", "<p:presentation/>")
                .AddRelationship(Odr + "slide", "slides/slide1.xml", OpcTargetMode.Internal, "rId1")
                .AddRelationship(Odr + "slide", "slides/slide2.xml", OpcTargetMode.Internal, "rId2")
                .AddRelationship(Odr + "font", "fonts/font1.fntdata", OpcTargetMode.Internal, "rId3")
                .AddRelationship(Odr + "font", "fonts/font2.fntdata", OpcTargetMode.Internal, "rId4")
                .AddRelationship(MsRel + "2006/relationships/vbaProject", "vbaProject.bin", OpcTargetMode.Internal, "rId5"),
            new BuilderPart(Slide1, Pml + "slide+xml", "<p:sld/>")
                .AddRelationship(Odr + "oleObject", "../embeddings/oleObject1.bin", OpcTargetMode.Internal, "rId1")
                .AddRelationship(Odr + "package", "../embeddings/Microsoft_Excel_Sheet1.xlsx", OpcTargetMode.Internal, "rId2")
                .AddRelationship(Odr + "image", "../media/image1.png", OpcTargetMode.Internal, "rId3")
                .AddRelationship(Odr + "hyperlink", "https://example.com/a", OpcTargetMode.External, "rId4")
                .AddRelationship(Odr + "hyperlink", "mailto:someone@example.com", OpcTargetMode.External, "rId5")
                .AddRelationship(Odr + "oleObject", "file:///C:/data/linked.xls", OpcTargetMode.External, "rId6"),
            new BuilderPart(Slide2, Pml + "slide+xml", "<p:sld/>")
                .AddRelationship(Odr + "hyperlink", "https://example.org/b", OpcTargetMode.External, "rId1"),
            new BuilderPart(Ole1, "application/vnd.openxmlformats-officedocument.oleObject", s_ole1),
            new BuilderPart(Ole2, "application/vnd.openxmlformats-officedocument.oleObject", s_ole2),
            new BuilderPart(Workbook, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", s_workbook),
            new BuilderPart(Font1, "application/x-fontdata", s_font1),
            new BuilderPart(Font2, "application/x-fontdata", s_font2),
            new BuilderPart(Vba, "application/vnd.ms-office.vbaProject", s_vba),
            new BuilderPart(Labels, "application/vnd.ms-office.classificationlabels+xml", LabelsXml),
            new BuilderPart("/ppt/media/image1.png", "image/png", s_image),
        ];
        if (reverse)
        {
            parts.Reverse();
        }

        foreach (BuilderPart part in parts)
        {
            builder.AddPart(part);
        }

        return builder;
    }

    private sealed class FixedSource(params ExternalResourceInfo[] items) : IExternalResourceSource
    {
        public IEnumerable<ExternalResourceInfo> GetExternalResources(Presentation presentation)
        {
            return items;
        }
    }

    // A stream that counts the bytes that were read from it.
    private sealed class CountingStream(byte[] data) : MemoryStream(data, writable: false)
    {
        public long BytesRead { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = base.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = base.Read(buffer);
            BytesRead += read;
            return read;
        }

        public override int ReadByte()
        {
            int value = base.ReadByte();
            if (value >= 0)
            {
                BytesRead++;
            }

            return value;
        }
    }
}
