// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the wiring of the comment parts into a save (<see cref="CommentPartsWiring"/>, T07.16.06; SR-DOM-055, FR-DOM-170): decks are planned and written as whole
/// packages in memory, with the real slide, presentation and comment writers, and the saved archives are read back with <see cref="ZipArchive"/> of the framework. The
/// part names, relationship targets and types, content types and the place of <c>p188:commentRel</c> are worked out by hand from spec 21 sections 5.1, 6.4 and 6.5 and
/// [MS-PPTX] 2.1.5, 2.1.6 and 2.2.10.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-055")]
[Requirement("FR-DOM-170")]
public sealed class CommentPartsWiringTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string P188 = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Rels = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string Types = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string CommentRelUri = "{6950BFC3-D8DA-4A85-94F7-54DA5524770B}";
    private const string LegacyCommentsType = Odr + "comments";
    private const string LegacyAuthorsType = Odr + "commentAuthors";
    private const string ModernCommentsType = "http://schemas.microsoft.com/office/2018/10/relationships/comments";
    private const string ModernAuthorsType = "http://schemas.microsoft.com/office/2018/10/relationships/authors";
    private const string LegacyCommentsContentType = Pml + "comments+xml";
    private const string LegacyAuthorsContentType = Pml + "commentAuthors+xml";
    private const string ModernCommentsContentType = "application/vnd.ms-powerpoint.comments+xml";
    private const string ModernAuthorsContentType = "application/vnd.ms-powerpoint.authors+xml";
    private const string Main = "/ppt/presentation.xml";
    private const string Master = "/ppt/slideMasters/slideMaster1.xml";
    private const string Layout = "/ppt/slideLayouts/slideLayout1.xml";
    private const string Tree = "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree>";

    private static readonly Guid s_seed = new("6e2b8c14-91d3-4f07-a5c8-0d4b7e3f9a62");
    private static readonly XNamespace s_p = P;
    private static readonly XNamespace s_p188 = P188;
    private static readonly XNamespace s_r = R;
    private static readonly XNamespace s_rels = Rels;
    private static readonly XNamespace s_types = Types;

    // ---- modern comments --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_ModernComments_NamesRelatesAndTypesTheirParts()
    {
        using var deck = Deck.Create(3);
        _ = deck.Slides[0].Comments.Add(deck.Ada, "First", Modern);
        _ = deck.Slides[2].Comments.Add(deck.Ada, "Third", Modern);

        using var saved = Saved.Write(deck, deck.Slides, CommentStorage.AsLoaded);

        // Spec 21 section 6.4: modernComment_{sldId}_{n:X8}, n counted from zero over the parts of the package in slide order; the slides are 256, 257 and 258.
        string first = "ppt/comments/modernComment_" + deck.Slides[0].PageId.ToString(CultureInfo.InvariantCulture) + "_00000000.xml";
        string third = "ppt/comments/modernComment_" + deck.Slides[2].PageId.ToString(CultureInfo.InvariantCulture) + "_00000001.xml";
        Assert.AreEqual(256u, deck.Slides[0].PageId);
        Assert.IsNotNull(saved.Archive.GetEntry(first));
        Assert.IsNotNull(saved.Archive.GetEntry(third));
        Assert.AreEqual(ModernCommentsContentType, saved.ContentTypeOf("/" + first));
        Assert.AreEqual(ModernCommentsContentType, saved.ContentTypeOf("/" + third));
        Assert.AreEqual(ModernAuthorsContentType, saved.ContentTypeOf("/ppt/authors.xml"));
        Assert.IsNull(saved.Archive.GetEntry("ppt/commentAuthors.xml"), "No legacy comment, so no legacy authors part.");
        Assert.AreEqual(2, saved.Archive.Entries.Count(static e => e.FullName.StartsWith("ppt/comments/", StringComparison.Ordinal)));

        // Slide 1: the layout is rId1, the comments part rId2 (SlidePartMapper.PlanRelationships was asked first).
        XElement slide = saved.Xml("ppt/slides/slide1.xml");
        (string Id, string Type, string Target)[] slideRels = saved.Relationships("ppt/slides/_rels/slide1.xml.rels");
        CollectionAssert.AreEqual(
            new[] { ("rId1", Odr + "slideLayout", "../slideLayouts/slideLayout1.xml"), ("rId2", ModernCommentsType, "../comments/" + Path.GetFileName(first)) },
            slideRels);
        XElement ext = slide.Element(s_p + "extLst")!.Elements(s_p + "ext").Single();
        Assert.AreEqual(CommentRelUri, (string?)ext.Attribute("uri"));
        XElement rel = ext.Elements().Single();
        Assert.AreEqual(s_p188 + "commentRel", rel.Name);
        Assert.AreEqual("rId2", (string?)rel.Attribute(s_r + "id"));

        // Slide 2 has no comment: no relationship, no extension list.
        Assert.IsNull(saved.Xml("ppt/slides/slide2.xml").Element(s_p + "extLst"));
        Assert.AreEqual(1, saved.Relationships("ppt/slides/_rels/slide2.xml.rels").Length);

        // The presentation part relates to the modern authors part only.
        (string Id, string Type, string Target)[] presentationRels = saved.Relationships("ppt/_rels/presentation.xml.rels");
        Assert.AreEqual(1, presentationRels.Count(static r => r.Type == ModernAuthorsType));
        Assert.AreEqual("authors.xml", presentationRels.Single(static r => r.Type == ModernAuthorsType).Target);
        Assert.AreEqual(0, presentationRels.Count(static r => r.Type == LegacyAuthorsType));

        // The parts hold what the mappers write.
        Assert.AreEqual(1, saved.Xml(first).Elements(s_p188 + "cm").Count());
        Assert.AreEqual("Ada Lovelace", (string?)saved.Xml("ppt/authors.xml").Elements(s_p188 + "author").Single().Attribute("name"));
    }

    [TestMethod]
    public void Save_ModernComment_WritesTheExtensionIdentifierOfTheRelationshipThatTheSlideHas()
    {
        using var deck = Deck.Create(1);
        _ = deck.Slides[0].Comments.Add(deck.Ada, "Hello", Modern);

        using var saved = Saved.Write(deck, deck.Slides, CommentStorage.AsLoaded);

        string id = (string)saved.Xml("ppt/slides/slide1.xml").Descendants(s_p188 + "commentRel").Single().Attribute(s_r + "id")!;
        (string Id, string Type, string Target) comments = saved.Relationships("ppt/slides/_rels/slide1.xml.rels").Single(static r => r.Type == ModernCommentsType);
        Assert.AreEqual(id, comments.Id);
    }

    // ---- legacy comments --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_LegacyComments_NamesRelatesAndTypesTheirParts()
    {
        using var deck = Deck.Create(3);
        _ = deck.Slides[0].Comments.Add(deck.Ada, "One", Legacy);
        _ = deck.Slides[1].Comments.Add(deck.Ada, "Two", Legacy);

        using var saved = Saved.Write(deck, deck.Slides, CommentStorage.AsLoaded);

        Assert.AreEqual(LegacyCommentsContentType, saved.ContentTypeOf("/ppt/comments/comment1.xml"));
        Assert.AreEqual(LegacyCommentsContentType, saved.ContentTypeOf("/ppt/comments/comment2.xml"));
        Assert.AreEqual(LegacyAuthorsContentType, saved.ContentTypeOf("/ppt/commentAuthors.xml"));
        Assert.IsNull(saved.Archive.GetEntry("ppt/authors.xml"), "No modern comment, so no modern authors part.");
        CollectionAssert.AreEqual(
            new[] { ("rId1", Odr + "slideLayout", "../slideLayouts/slideLayout1.xml"), ("rId2", LegacyCommentsType, "../comments/comment1.xml") },
            saved.Relationships("ppt/slides/_rels/slide1.xml.rels"));
        CollectionAssert.AreEqual(
            new[] { ("rId1", Odr + "slideLayout", "../slideLayouts/slideLayout1.xml"), ("rId2", LegacyCommentsType, "../comments/comment2.xml") },
            saved.Relationships("ppt/slides/_rels/slide2.xml.rels"));
        Assert.AreEqual(1, saved.Relationships("ppt/_rels/presentation.xml.rels").Count(static r => r.Type == LegacyAuthorsType && r.Target == "commentAuthors.xml"));

        // Legacy comments are linked by relationship alone: no extension on the slide.
        Assert.IsNull(saved.Xml("ppt/slides/slide1.xml").Element(s_p + "extLst"));
        Assert.AreEqual("One", (string)saved.Xml("ppt/comments/comment1.xml").Element(s_p + "cm")!.Element(s_p + "text")!);

        // lastIdx of the author is the highest index (1 and 2) that the two comments were given (FR-DOM-169).
        Assert.AreEqual("2", (string?)saved.Xml("ppt/commentAuthors.xml").Element(s_p + "cmAuthor")!.Attribute("lastIdx"));
    }

    // ---- storage conversion (FR-DOM-170) ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_ModernStorageWithLegacyComments_ConvertsThemAndWritesModernParts()
    {
        using var deck = Deck.Create(2);
        Comment comment = deck.Slides[0].Comments.Add(deck.Ada, "Old", Legacy);

        using var saved = Saved.Write(deck, deck.Slides, CommentStorage.Modern);

        Assert.AreEqual(CommentStorage.Modern, comment.Storage);
        Assert.AreEqual(1, saved.Plan.ConvertedComments);
        Assert.IsNull(saved.Archive.GetEntry("ppt/comments/comment1.xml"));
        Assert.IsNull(saved.Archive.GetEntry("ppt/commentAuthors.xml"));
        Assert.IsNotNull(saved.Archive.GetEntry("ppt/authors.xml"));
        Assert.AreEqual(ModernCommentsType, saved.Relationships("ppt/slides/_rels/slide1.xml.rels").Single(static r => r.Type != Odr + "slideLayout").Type);
        Assert.AreEqual(1, saved.Xml("ppt/slides/slide1.xml").Descendants(s_p188 + "commentRel").Count());
    }

    [TestMethod]
    public void Save_LegacyStorageWithModernComments_ConvertsThemAndWritesLegacyParts()
    {
        using var deck = Deck.Create(2);
        Comment comment = deck.Slides[1].Comments.Add(deck.Ada, "New", Modern);

        using var saved = Saved.Write(deck, deck.Slides, CommentStorage.Legacy);

        Assert.AreEqual(CommentStorage.Legacy, comment.Storage);
        Assert.AreEqual(1, saved.Plan.ConvertedComments);
        Assert.IsNotNull(saved.Archive.GetEntry("ppt/comments/comment1.xml"));
        Assert.IsNotNull(saved.Archive.GetEntry("ppt/commentAuthors.xml"));
        Assert.IsNull(saved.Archive.GetEntry("ppt/authors.xml"));
        Assert.IsFalse(saved.Archive.Entries.Any(static e => e.FullName.Contains("modernComment", StringComparison.Ordinal)));
        Assert.AreEqual(0, saved.Xml("ppt/slides/slide2.xml").Descendants(s_p188 + "commentRel").Count());
        Assert.AreEqual(LegacyCommentsType, saved.Relationships("ppt/slides/_rels/slide2.xml.rels").Single(static r => r.Type != Odr + "slideLayout").Type);
    }

    [TestMethod]
    public void Save_AsLoaded_KeepsTheStorageOfEachCommentAndWritesBothKindsOfParts()
    {
        using var deck = Deck.Create(2);
        Comment legacy = deck.Slides[0].Comments.Add(deck.Ada, "Legacy", Legacy);
        Comment modern = deck.Slides[0].Comments.Add(deck.Ada, "Modern", Modern);

        using var saved = Saved.Write(deck, deck.Slides, CommentStorage.AsLoaded);

        Assert.AreEqual(0, saved.Plan.ConvertedComments);
        Assert.AreEqual(CommentStorage.Legacy, legacy.Storage);
        Assert.AreEqual(CommentStorage.Modern, modern.Storage);
        SlideCommentParts parts = saved.Plan.Slides[0];
        Assert.AreEqual("/ppt/comments/comment1.xml", parts.LegacyPart!.Value.Value);
        StringAssert.StartsWith(parts.ModernPart!.Value.Value, "/ppt/comments/modernComment_256_00000000");
        Assert.IsNull(saved.Plan.Slides[1].LegacyPart);
        Assert.IsNull(saved.Plan.Slides[1].ModernPart);
        Assert.AreEqual(2, saved.Relationships("ppt/slides/_rels/slide1.xml.rels").Count(static r => r.Type != Odr + "slideLayout"));
        Assert.IsNotNull(saved.Archive.GetEntry("ppt/commentAuthors.xml"));
        Assert.IsNotNull(saved.Archive.GetEntry("ppt/authors.xml"));
        Assert.AreEqual(1, saved.Xml("ppt/slides/slide1.xml").Descendants(s_p188 + "commentRel").Count());
    }

    // ---- names and relationships that the file had ------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_PartsTheFileHad_KeepNamesAndIdentifiersAndNewPartsTakeTheSmallestFreeNumber()
    {
        using var deck = Deck.Create(2);
        _ = deck.Slides[0].Comments.Add(deck.Ada, "Kept", Legacy);
        _ = deck.Slides[1].Comments.Add(deck.Ada, "New", Legacy);
        var existing = new Relationship("rId5", LegacyCommentsType, "../comments/comment7.xml", TargetMode.Internal) { ResolvedTarget = PartName.Parse("/ppt/comments/comment7.xml") };
        var names = new PartNameAllocator();
        _ = names.Reserve(PartName.Parse("/ppt/comments/comment7.xml"));

        CommentPartsPlan plan = CommentPartsWiring.Plan(
            deck.Presentation,
            deck.Slides,
            CommentStorage.AsLoaded,
            names,
            slide => ReferenceEquals(slide, deck.Slides[0]) ? [existing] : default);

        Assert.AreEqual("/ppt/comments/comment7.xml", plan.Slides[0].LegacyPart!.Value.Value);
        Assert.AreEqual("/ppt/comments/comment1.xml", plan.Slides[1].LegacyPart!.Value.Value);
        ImmutableArray<Relationship> relationships = plan.PlanSlideRelationships(deck.Slides[0], PartName.Parse("/ppt/slides/slide1.xml"), [existing]);
        Assert.AreEqual(1, relationships.Length);
        Assert.AreSame(existing, relationships[0]);
    }

    [TestMethod]
    public void PlanSlideRelationships_RelationshipToAPartThatThePlanDoesNotWrite_IsDropped()
    {
        using var deck = Deck.Create(1);
        _ = deck.Slides[0].Comments.Add(deck.Ada, "Now modern", Modern);
        var stale = new Relationship("rId2", LegacyCommentsType, "../comments/comment1.xml", TargetMode.Internal) { ResolvedTarget = PartName.Parse("/ppt/comments/comment1.xml") };
        var other = new Relationship("rId1", Odr + "slideLayout", "../slideLayouts/slideLayout1.xml", TargetMode.Internal) { ResolvedTarget = PartName.Parse(Layout) };
        CommentPartsPlan plan = CommentPartsWiring.Plan(deck.Presentation, deck.Slides, CommentStorage.AsLoaded, new PartNameAllocator());

        ImmutableArray<Relationship> relationships = plan.PlanSlideRelationships(deck.Slides[0], PartName.Parse("/ppt/slides/slide1.xml"), [other, stale]);

        CollectionAssert.AreEqual(new[] { "rId1 " + Odr + "slideLayout", "rId2 " + ModernCommentsType }, relationships.Select(static r => r.Id + " " + r.Type).ToArray());
    }

    [TestMethod]
    public void PrunePresentationRelationships_AuthorsPartThatTheSaveDoesNotWrite_IsDropped()
    {
        using var deck = Deck.Create(1);
        _ = deck.Slides[0].Comments.Add(deck.Ada, "Modern", Modern);
        var legacyAuthors = new Relationship("rId9", LegacyAuthorsType, "commentAuthors.xml", TargetMode.Internal) { ResolvedTarget = PartName.Parse("/ppt/commentAuthors.xml") };
        var theme = new Relationship("rId1", Odr + "theme", "theme/theme1.xml", TargetMode.Internal) { ResolvedTarget = PartName.Parse("/ppt/theme/theme1.xml") };
        CommentPartsPlan plan = CommentPartsWiring.Plan(deck.Presentation, deck.Slides, CommentStorage.AsLoaded, new PartNameAllocator(), null, [theme, legacyAuthors]);

        ImmutableArray<Relationship> pruned = plan.PrunePresentationRelationships([theme, legacyAuthors]);

        CollectionAssert.AreEqual(new[] { theme }, pruned.ToArray());
        ImmutableArray<Relationship> same = plan.PrunePresentationRelationships([theme]);
        Assert.AreEqual(1, same.Length);
    }

    [TestMethod]
    public void Plan_NoCommentsAndNoAuthors_WritesNoCommentParts()
    {
        using var deck = Deck.Create(2, withAuthor: false);

        using var saved = Saved.Write(deck, deck.Slides, CommentStorage.AsLoaded);

        Assert.IsFalse(saved.Plan.Parts.Any());
        Assert.IsTrue(saved.Plan.PresentationTargets.IsEmpty);
        Assert.IsFalse(saved.Archive.Entries.Any(static e => e.FullName.StartsWith("ppt/comments/", StringComparison.Ordinal)));
        Assert.IsNull(saved.Archive.GetEntry("ppt/authors.xml"));
        Assert.IsNull(saved.Archive.GetEntry("ppt/commentAuthors.xml"));
    }

    // ---- authors without comments -----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_AuthorsWithoutCommentsInANewDeck_WritesTheAuthorsOfTheDefaultStorage()
    {
        using var deck = Deck.Create(1);

        using var saved = Saved.Write(deck, deck.Slides, CommentStorage.AsLoaded);

        // A new presentation resolves AsLoaded to Modern (D-025), and its author has a modern ID already.
        Assert.IsNotNull(saved.Archive.GetEntry("ppt/authors.xml"));
        Assert.IsNull(saved.Archive.GetEntry("ppt/commentAuthors.xml"));
        Assert.IsNull(saved.Plan.AuthorsPart);
        Assert.AreEqual("/ppt/authors.xml", saved.Plan.ModernAuthorsPart!.Value.Value);
    }

    [TestMethod]
    public void Plan_AuthorsWithoutCommentsWhereTheFileHadTheLegacyPart_KeepsTheLegacyPartOnly()
    {
        using var deck = Deck.Create(1);
        var existing = new Relationship("rId4", LegacyAuthorsType, "commentAuthors.xml", TargetMode.Internal) { ResolvedTarget = PartName.Parse("/ppt/commentAuthors.xml") };
        var names = new PartNameAllocator();
        _ = names.Reserve(PartName.Parse("/ppt/commentAuthors.xml"));

        CommentPartsPlan plan = CommentPartsWiring.Plan(deck.Presentation, deck.Slides, CommentStorage.AsLoaded, names, null, [existing]);

        Assert.AreEqual("/ppt/commentAuthors.xml", plan.AuthorsPart!.Value.Value);
        Assert.IsNull(plan.ModernAuthorsPart);
        Assert.AreEqual(PartKind.CommentAuthors, plan.PresentationTargets.Single().Kind);
    }

    // ---- selected slides ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_SelectedSlides_WiresOnlyTheSlidesThatAreSaved()
    {
        using var deck = Deck.Create(3);
        _ = deck.Slides[0].Comments.Add(deck.Ada, "A", Legacy);
        _ = deck.Slides[2].Comments.Add(deck.Ada, "C", Legacy);

        using var saved = Saved.Write(deck, [deck.Slides[2]], CommentStorage.AsLoaded);

        Assert.AreEqual(1, saved.Plan.Slides.Length);
        Assert.AreEqual("/ppt/comments/comment1.xml", saved.Plan.Slides[0].LegacyPart!.Value.Value);
        Assert.AreEqual("C", (string)saved.Xml("ppt/comments/comment1.xml").Element(s_p + "cm")!.Element(s_p + "text")!);
        Assert.AreEqual(1, saved.Archive.Entries.Count(static e => e.FullName.StartsWith("ppt/comments/", StringComparison.Ordinal)));
    }

    // ---- the extension (SR-DOM-055) ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_AfterTheModernCommentsWereRemoved_WritesNoExtension()
    {
        using var deck = Deck.Create(1);
        Comment comment = deck.Slides[0].Comments.Add(deck.Ada, "Gone soon", Modern);
        _ = CommentPartsWiring.Plan(deck.Presentation, deck.Slides, CommentStorage.AsLoaded, new PartNameAllocator())
            .PlanSlideRelationships(deck.Slides[0], PartName.Parse("/ppt/slides/slide1.xml"), []);
        Assert.IsTrue(CommentPartsWiring.HasCommentRelationship(deck.Slides[0]));
        comment.Remove();

        CommentPartsPlan plan = CommentPartsWiring.Plan(deck.Presentation, deck.Slides, CommentStorage.AsLoaded, new PartNameAllocator());
        _ = plan.PlanSlideRelationships(deck.Slides[0], PartName.Parse("/ppt/slides/slide1.xml"), []);

        Assert.IsFalse(CommentPartsWiring.HasCommentRelationship(deck.Slides[0]));
        Assert.IsNull(SlideXml(deck.Slides[0]).Element(s_p + "extLst"));
    }

    [TestMethod]
    public void WriteSlideWithoutAPlan_WritesNoCommentRelationship()
    {
        using var deck = Deck.Create(1);
        _ = deck.Slides[0].Comments.Add(deck.Ada, "Unplanned", Modern);

        XElement slide = SlideXml(deck.Slides[0]);

        Assert.IsNull(slide.Element(s_p + "extLst"));
    }

    [TestMethod]
    public void ReadSlide_CommentRelationshipExtension_IsConsumedAndOtherExtensionsArePreserved()
    {
        const string Other = "{11111111-2222-3333-4444-555555555555}";
        string slideXml = "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"" + R + "\"><p:cSld>" + Tree + "</p:cSld>"
            + "<p:extLst><p:ext uri=\"" + CommentRelUri + "\"><p188:commentRel xmlns:p188=\"" + P188 + "\" r:id=\"rId2\"/></p:ext>"
            + "<p:ext uri=\"" + Other + "\"><x:y xmlns:x=\"urn:test:x\"/></p:ext></p:extLst></p:sld>";
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/slides/slide1.xml");
        builder.AddPart(new BuilderPart("/ppt/slides/slide1.xml", Pml + "slide+xml", slideXml));
        using var source = new MemoryStream(builder.Build());
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        var graph = PartGraph.Build(package, scope);
        PartGraphNode part = graph.GetNode(PartName.Parse("/ppt/slides/slide1.xml"))!;
        using var presentation = new Presentation();
        var slide = new Slide(presentation);
        var context = new PptxReadContext(scope);

        SlidePartReadResult result;
        using (PptxPartReader reader = context.OpenPart(part.Part))
        {
            result = SlidePartMapper.Read(context, reader, slide, part);
        }

        Assert.AreEqual(1, slide.Preserved.GetOfKind(PreservedAnchorKind.ExtensionList).Count, "Only the unknown extension is preserved.");
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        _ = result;
        XElement written = SlideXml(slide, result.Layout);
        XElement[] exts = written.Element(s_p + "extLst")!.Elements(s_p + "ext").ToArray();
        Assert.AreEqual(1, exts.Length);
        Assert.AreEqual(Other, (string?)exts[0].Attribute("uri"));
    }

    // ---- candidates, content and arguments -----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void CreateEntries_GivesEveryPartItsContentTypeAndNoSource()
    {
        using var deck = Deck.Create(1);
        _ = deck.Slides[0].Comments.Add(deck.Ada, "M", Modern);
        _ = deck.Slides[0].Comments.Add(deck.Ada, "L", Legacy);
        CommentPartsPlan plan = CommentPartsWiring.Plan(deck.Presentation, deck.Slides, CommentStorage.AsLoaded, new PartNameAllocator());

        ImmutableArray<PartPlanEntry> entries = plan.CreateEntries();

        CollectionAssert.AreEqual(
            new[]
            {
                "/ppt/comments/comment1.xml " + LegacyCommentsContentType + " LegacyComments slide:256",
                "/ppt/comments/modernComment_256_00000000.xml " + ModernCommentsContentType + " ModernComments slide:256",
                "/ppt/commentAuthors.xml " + LegacyAuthorsContentType + " CommentAuthors ",
                "/ppt/authors.xml " + ModernAuthorsContentType + " ModernAuthors ",
            },
            entries.Select(static e => e.Name.Value + " " + e.Part.ContentType + " " + e.Kind + " " + e.ElementRef).ToArray());
        Assert.IsTrue(entries.All(static e => e.Part.Source is null && e.Part.Relationships.IsEmpty));
    }

    [TestMethod]
    public void Plan_TwiceForOneDeck_GivesTheSameNames()
    {
        using var deck = Deck.Create(3);
        _ = deck.Slides[0].Comments.Add(deck.Ada, "A", Modern);
        _ = deck.Slides[1].Comments.Add(deck.Ada, "B", Legacy);
        _ = deck.Slides[2].Comments.Add(deck.Ada, "C", Modern);

        CommentPartsPlan first = CommentPartsWiring.Plan(deck.Presentation, deck.Slides, CommentStorage.AsLoaded, new PartNameAllocator());
        CommentPartsPlan second = CommentPartsWiring.Plan(deck.Presentation, deck.Slides, CommentStorage.AsLoaded, new PartNameAllocator());

        CollectionAssert.AreEqual(first.Parts.ToArray(), second.Parts.ToArray());
        Assert.AreEqual(5, first.Parts.Count());
    }

    [TestMethod]
    public void TryWritePart_PartOfAnotherKind_WritesNothing()
    {
        using var deck = Deck.Create(1);
        CommentPartsPlan plan = CommentPartsWiring.Plan(deck.Presentation, deck.Slides, CommentStorage.AsLoaded, new PartNameAllocator());
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var output = new MemoryStream();

        bool written = plan.TryWritePart(PartName.Parse("/ppt/slides/slide1.xml"), output, scope);

        Assert.IsFalse(written);
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void Plan_InvalidArguments_Throw()
    {
        using var deck = Deck.Create(2);
        using var other = Presentation.Create();
        var foreign = new Slide(other);
        other.PageIds.AssignNewId(foreign);
        other.Slides.AttachLast(foreign);
        var names = new PartNameAllocator();

        Assert.ThrowsExactly<ArgumentNullException>(() => CommentPartsWiring.Plan(null!, deck.Slides, CommentStorage.AsLoaded, names));
        Assert.ThrowsExactly<ArgumentNullException>(() => CommentPartsWiring.Plan(deck.Presentation, null!, CommentStorage.AsLoaded, names));
        Assert.ThrowsExactly<ArgumentNullException>(() => CommentPartsWiring.Plan(deck.Presentation, deck.Slides, CommentStorage.AsLoaded, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CommentPartsWiring.Plan(deck.Presentation, deck.Slides, (CommentStorage)99, names));
        Assert.ThrowsExactly<ArgumentException>(() => CommentPartsWiring.Plan(deck.Presentation, [foreign], CommentStorage.AsLoaded, names));
        Assert.ThrowsExactly<ArgumentException>(() => CommentPartsWiring.Plan(deck.Presentation, [deck.Slides[0], deck.Slides[0]], CommentStorage.AsLoaded, names));

        CommentPartsPlan plan = CommentPartsWiring.Plan(deck.Presentation, [deck.Slides[0]], CommentStorage.AsLoaded, names);
        Assert.ThrowsExactly<ArgumentException>(() => plan.PlanSlideRelationships(deck.Slides[1], PartName.Parse("/ppt/slides/slide2.xml"), []));
        Assert.ThrowsExactly<ArgumentException>(() => plan.PlanSlideRelationships(deck.Slides[0], PartName.Parse("/ppt/slides/slide1.xml"), default));
        Assert.ThrowsExactly<ArgumentNullException>(() => plan.PlanSlideRelationships(null!, PartName.Parse("/ppt/slides/slide1.xml"), []));
        Assert.ThrowsExactly<ArgumentException>(() => plan.PrunePresentationRelationships(default));
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------------------------------

    private static CommentOptions Modern => new() { Storage = CommentStorage.Modern };

    private static CommentOptions Legacy => new() { Storage = CommentStorage.Legacy };

    private static XElement SlideXml(Slide slide, PagePartLayout? layout = null)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        SlidePartMapper.Write(slide, stream, scope, "/ppt/slides/slide1.xml", new PageWriteOptions { Layout = layout });
        return XElement.Parse(Encoding.UTF8.GetString(stream.ToArray()).TrimStart('\uFEFF'));
    }

    private static Relationship Rel(string id, string type, string target)
    {
        return new Relationship(id, type, target, TargetMode.Internal) { ResolvedTarget = PartName.Parse(target) };
    }

    private static PartPlanEntry Entry(string name, string contentType, PartKind kind, params Relationship[] relationships)
    {
        return new PartPlanEntry(new PlannedPart(PartName.Parse(name), contentType, [.. relationships]), kind);
    }

    // A presentation with some slides and one author, Ada.
    private sealed class Deck : IDisposable
    {
        private Deck(Presentation presentation, CommentAuthor? ada, IReadOnlyList<Slide> slides)
        {
            Presentation = presentation;
            Ada = ada!;
            Slides = slides;
        }

        public Presentation Presentation { get; }

        public CommentAuthor Ada { get; }

        public IReadOnlyList<Slide> Slides { get; }

        public static Deck Create(int slides, bool withAuthor = true)
        {
            var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
            CommentAuthor? ada = withAuthor ? presentation.CommentAuthors.Add("Ada Lovelace", "AL") : null;
            var list = new List<Slide>();
            for (int i = 0; i < slides; i++)
            {
                var slide = new Slide(presentation);
                presentation.PageIds.AssignNewId(slide);
                presentation.Slides.AttachLast(slide);
                list.Add(slide);
            }

            return new Deck(presentation, ada, list);
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }
    }

    // One save of a deck to a package in memory, planned and written with the real writers; the archive is open for inspection.
    private sealed class Saved : IDisposable
    {
        private readonly ZipArchive _archive;

        private Saved(CommentPartsPlan plan, byte[] bytes)
        {
            Plan = plan;
            _archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        }

        public CommentPartsPlan Plan { get; }

        public ZipArchive Archive => _archive;

        public static Saved Write(Deck deck, IReadOnlyList<Slide> slides, CommentStorage storage)
        {
            Presentation presentation = deck.Presentation;
            var names = new PartNameAllocator();
            var slideParts = new Dictionary<Slide, PartName>(ReferenceEqualityComparer.Instance);
            foreach (Slide slide in slides)
            {
                var name = PartName.Parse("/ppt/slides/slide" + (slide.Index + 1).ToString(CultureInfo.InvariantCulture) + ".xml");
                _ = names.Reserve(name);
                slideParts.Add(slide, name);
            }

            SlideSubsetPlan? subset = slides.Count == presentation.Slides.Count ? null : SlideSubsetPlanner.Plan(presentation, slides);
            CommentPartsPlan plan = CommentPartsWiring.Plan(presentation, slides, storage, names);
            var layout = PartName.Parse(Layout);
            var candidates = new List<PartPlanEntry>();

            // The presentation part: pages in list order, then the authors parts, as SR-PPTX-005 says.
            PresentationPartRelationships presentationRels = PresentationPartWriter.PlanRelationships(
                presentation,
                PartName.Parse(Main),
                plan.PrunePresentationRelationships([]),
                page => page is Slide slide ? slideParts[slide] : PartName.Parse(Master),
                [.. plan.PresentationTargets],
                null,
                subset);
            candidates.Add(new PartPlanEntry(new PlannedPart(PartName.Parse(Main), Pml + "presentation.main+xml", presentationRels.Relationships), PartKind.Presentation));
            candidates.Add(Entry(Master, Pml + "slideMaster+xml", PartKind.SlideMaster, Rel("rId1", Odr + "slideLayout", Layout)));
            candidates.Add(Entry(Layout, Pml + "slideLayout+xml", PartKind.SlideLayout, Rel("rId1", Odr + "slideMaster", Master)));
            foreach (Slide slide in slides)
            {
                PartName slidePart = slideParts[slide];
                ImmutableArray<Relationship> relationships = SlidePartMapper.PlanRelationships([], slidePart, layout, null);
                relationships = plan.PlanSlideRelationships(slide, slidePart, relationships);
                candidates.Add(new PartPlanEntry(new PlannedPart(slidePart, Pml + "slide+xml", relationships), PartKind.Slide));
            }

            candidates.AddRange(plan.CreateEntries());
            var partPlan = PartPlan.Build(null, candidates, [Rel("rId1", Odr + "officeDocument", Main)]);
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
            var content = new Content(presentation, presentationRels, plan, slideParts, subset, scope);
            using var output = new MemoryStream();
            _ = PptxWriter.Write(output, partPlan, content, null, ZipEntryOrderer.CreateWriteOptions(new DateTime(1980, 1, 1)), scope);
            return new Saved(plan, output.ToArray());
        }

        public string ContentTypeOf(string partName)
        {
            XElement root = Xml("[Content_Types].xml");
            XElement? over = root.Elements(s_types + "Override").SingleOrDefault(e => (string?)e.Attribute("PartName") == partName);
            return over is null ? string.Empty : (string)over.Attribute("ContentType")!;
        }

        public (string Id, string Type, string Target)[] Relationships(string entry)
        {
            return [.. Xml(entry).Elements(s_rels + "Relationship").Select(static e => ((string)e.Attribute("Id")!, (string)e.Attribute("Type")!, (string)e.Attribute("Target")!))];
        }

        public XElement Xml(string entry)
        {
            using Stream stream = _archive.GetEntry(entry)?.Open() ?? throw new AssertFailedException("The archive has no entry " + entry);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return XElement.Parse(reader.ReadToEnd().TrimStart('\uFEFF'));
        }

        public void Dispose()
        {
            _archive.Dispose();
        }
    }

    // The content of the parts of a save: the real writers for the presentation, slides and comment parts, and stand-ins for the master and the layout.
    private sealed class Content(
        Presentation presentation,
        PresentationPartRelationships relationships,
        CommentPartsPlan plan,
        Dictionary<Slide, PartName> slideParts,
        SlideSubsetPlan? subset,
        OperationScope scope) : IPptxPartContent
    {
        public void WritePart(PartPlanEntry entry, Stream output)
        {
            switch (entry.Kind)
            {
                case PartKind.Presentation:
                    new PresentationPartWriter(presentation, relationships, OoxmlConformance.Transitional, subset: subset).Write(output, scope);
                    return;
                case PartKind.Slide:
                    foreach ((Slide slide, PartName name) in slideParts)
                    {
                        if (name == entry.Name)
                        {
                            SlidePartMapper.Write(slide, output, scope, name.Value);
                            return;
                        }
                    }

                    throw new InvalidOperationException("No slide for " + entry.Name.Value);
                case PartKind.SlideMaster:
                case PartKind.SlideLayout:
                    output.Write(Encoding.UTF8.GetBytes("<x/>"));
                    return;
                default:
                    Assert.IsTrue(plan.TryWritePart(entry.Name, output, scope), entry.Name.Value);
                    return;
            }
        }

        public IBlobSource GetBlob(PartPlanEntry entry)
        {
            throw new InvalidOperationException("The deck has no blob part.");
        }
    }
}
