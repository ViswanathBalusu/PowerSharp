// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;

namespace PowerSharp.Tests.Formats.Pptx.Parts;

/// <summary>
/// Tests of <see cref="NotesMasterPartMapper"/> and <see cref="HandoutMasterPartMapper"/> (T21.04.05): the roots <c>p:notesMaster</c> and <c>p:handoutMaster</c> with
/// <c>p:cSld</c>, <c>p:hf</c> (mapped into <c>HeaderFooter</c>) and the hand-offs of <c>p:clrMap</c> and <c>p:notesStyle</c> preserved at their slots, the children in the order of SR-PPTX-033, the
/// required relationship to the theme, notes slides without a notes master (PS0711) and extra masters of the lists (PS0723). Every deck is one hand-written package
/// with fixed relationships (see <see cref="Package"/>); the expected values, anchors and element orders are worked out by hand from the XML of each test and from the
/// child orders of <c>CT_NotesMaster</c> and <c>CT_HandoutMaster</c> (ECMA-376 Part 1 §19.3.1.27 and §19.3.1.24).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-136")]
[Requirement("SR-PPTX-033")]
[Requirement("SR-DOM-023")]
public sealed class NotesHandoutMasterPartTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string X = "urn:test:x";
    private const string Odr = R + "/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string NotesPart = "/ppt/notesMasters/notesMaster1.xml";
    private const string NotesPart2 = "/ppt/notesMasters/notesMaster2.xml";
    private const string HandoutPart = "/ppt/handoutMasters/handoutMaster1.xml";
    private const string HandoutPart2 = "/ppt/handoutMasters/handoutMaster2.xml";
    private const string Theme2 = "/ppt/theme/theme2.xml";
    private const string Theme3 = "/ppt/theme/theme3.xml";
    private const string Theme4 = "/ppt/theme/theme4.xml";

    private const string Tree = "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree>";
    private const string ClrMap = "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>";

    // A picture without an image relationship, which the shape tree reader keeps verbatim as an unknown shape.
    private const string PictureShape = "<p:pic><p:nvPicPr><p:cNvPr id=\"2\" name=\"Picture 1\"/></p:nvPicPr></p:pic>";

    private static readonly XNamespace s_p = P;

    // ---- p:notesMaster (FR-PPTX-136, SR-PPTX-033, SR-DOM-023) -------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_NotesMaster_ReadsTheNameAndFindsTheTheme()
    {
        using Outcome outcome = Open(notes: NotesMasterXml(string.Empty, "<p:cSld name=\"Notes Master\">" + Tree + "</p:cSld>" + ClrMap));
        (NotesMaster master, NotesMasterPartReadResult result) = outcome.ReadNotes();

        Assert.AreEqual("Notes Master", master.Name);
        Assert.AreSame(outcome.Node(Theme2), result.ThemePart);
        Assert.AreSame(master, outcome.Presentation.NotesMaster);
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_NotesMasterWithoutTheme_HasNoThemePart()
    {
        using Outcome outcome = Open(notesTheme: false);
        (_, NotesMasterPartReadResult result) = outcome.ReadNotes();

        Assert.IsNull(result.ThemePart);
    }

    [TestMethod]
    public void Read_NotesMasterChildrenWithoutHandlers_ArePreservedAtTheirSchemaSlots()
    {
        using Outcome outcome = Open(notes: NotesMasterXml(string.Empty, FullNotesBody));
        (NotesMaster master, _) = outcome.ReadNotes();

        // Gaps after p:cSld: clrMap 7, hf 8 (mapped into HeaderFooter, T07.06.05), notesStyle 9, extLst 10 (read by the extension list handler).
        AssertSequence(
            Describe(master.Preserved.Where(p => p.Kind == PreservedKind.Element)),
            "Element p:clrMap BeforeChild(7)",
            "Element p:notesStyle BeforeChild(9)");
        Assert.AreEqual(new HeaderFooterFlags(DateTime: false), master.HeaderFooter);
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void RoundTrip_NotesMasterChildren_AreWrittenInSchemaOrder()
    {
        using Outcome outcome = Open(notes: NotesMasterXml(string.Empty, FullNotesBody));
        (NotesMaster master, NotesMasterPartReadResult result) = outcome.ReadNotes();

        XElement root = WriteNotes(master, result.Layout);

        Assert.AreEqual(s_p + "notesMaster", root.Name);
        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "cSld", "clrMap", "hf", "notesStyle", "extLst");
        Assert.AreEqual("lt1", (string?)root.Element(s_p + "clrMap")!.Attribute("bg1"));
        Assert.AreEqual("0", (string?)root.Element(s_p + "hf")!.Attribute("dt"));
        Assert.AreEqual("l", (string?)root.Element(s_p + "notesStyle")!.Element(XName.Get("lvl1pPr", A))!.Attribute("algn"));
        AssertSequence(
            root.Element(s_p + "extLst")!.Elements(s_p + "ext").Select(e => (string)e.Attribute("uri")!),
            "{55555555-0000-0000-0000-000000000005}");
    }

    [TestMethod]
    public void RoundTrip_NotesMasterChildrenOutOfOrder_AreWrittenInSchemaOrder()
    {
        // p:notesStyle and p:hf before p:clrMap in the file: each preserved child of the schema has its own slot, so the write puts it back in schema order.
        string body = "<p:cSld>" + Tree + "</p:cSld><p:notesStyle><a:lvl1pPr/></p:notesStyle><p:hf ftr=\"0\"/>" + ClrMap;
        using Outcome outcome = Open(notes: NotesMasterXml(string.Empty, body));
        (NotesMaster master, NotesMasterPartReadResult result) = outcome.ReadNotes();

        AssertSequence(WriteNotes(master, result.Layout).Elements().Select(e => e.Name.LocalName), "cSld", "clrMap", "hf", "notesStyle");
    }

    [TestMethod]
    public void RoundTrip_NotesMasterWithUnknownContent_KeepsItsPlace()
    {
        // An unknown attribute of the root, an element between p:clrMap and p:hf and one at the end.
        string body = "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + "<x:between/><p:hf/><p:notesStyle/><x:last/>";
        using Outcome outcome = Open(notes: NotesMasterXml("x:flag=\"1\"", body));
        (NotesMaster master, NotesMasterPartReadResult result) = outcome.ReadNotes();

        AssertSequence(
            Describe(master.Preserved.Where(p => p.Kind == PreservedKind.Element)),
            "Element p:clrMap BeforeChild(7)",
            "Element x:between BeforeChild(8)",
            "Element p:notesStyle BeforeChild(9)",
            "Element x:last BeforeChild(10)");
        Assert.AreEqual(new HeaderFooterFlags(), master.HeaderFooter);
        XElement root = WriteNotes(master, result.Layout);
        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "cSld", "clrMap", "between", "hf", "notesStyle", "last");
        Assert.AreEqual("1", (string?)root.Attribute(XName.Get("flag", X)));
    }

    [TestMethod]
    public void RoundTrip_NotesMasterShapes_AreWrittenBack()
    {
        string body = "<p:cSld name=\"Notes\"><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + PictureShape + "</p:spTree></p:cSld>" + ClrMap;
        using Outcome outcome = Open(notes: NotesMasterXml(string.Empty, body));
        (NotesMaster master, NotesMasterPartReadResult result) = outcome.ReadNotes();

        Assert.AreEqual(1, master.Shapes.Shapes.Count);
        XElement root = WriteNotes(master, result.Layout);

        XElement tree = root.Element(s_p + "cSld")!.Element(s_p + "spTree")!;
        Assert.AreEqual("Notes", (string?)root.Element(s_p + "cSld")!.Attribute("name"));
        AssertSequence(tree.Elements().Select(e => e.Name.LocalName), "nvGrpSpPr", "grpSpPr", "pic");
        Assert.AreEqual("Picture 1", (string?)tree.Element(s_p + "pic")!.Element(s_p + "nvPicPr")!.Element(s_p + "cNvPr")!.Attribute("name"));
    }

    [TestMethod]
    public void Write_NewNotesMaster_WritesTheRootAndTheRequiredShapeTree()
    {
        var master = new NotesMaster(new Presentation()) { Name = "Notes" };

        XElement root = WriteNotes(master, null);

        Assert.AreEqual(s_p + "notesMaster", root.Name);
        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "cSld");
        Assert.AreEqual("Notes", (string?)root.Element(s_p + "cSld")!.Attribute("name"));
        Assert.IsNotNull(root.Element(s_p + "cSld")!.Element(s_p + "spTree"));
        Assert.AreEqual(0, root.Attributes().Count(a => !a.IsNamespaceDeclaration));
    }

    [TestMethod]
    public void Read_NotesMasterWrongRoot_Throws()
    {
        using Outcome outcome = Open();
        PartGraphNode part = outcome.Node(HandoutPart);
        using PptxPartReader reader = outcome.Context.OpenPart(part.Part);

        _ = Assert.ThrowsExactly<ArgumentException>(() => NotesMasterPartMapper.Read(outcome.Context, reader, outcome.Presentation.NotesMaster!, part));
    }

    [TestMethod]
    public void PlanRelationships_NewNotesMaster_RelatesTheTheme()
    {
        ImmutableArray<Relationship> planned = NotesMasterPartMapper.PlanRelationships([], PartName.Parse(NotesPart), PartName.Parse(Theme2));

        AssertSequence(planned.Select(r => r.Id + " " + r.Type + " " + r.ResolvedTarget + " " + r.Target), "rId1 " + Odr + "theme " + Theme2 + " ../theme/theme2.xml");
    }

    [TestMethod]
    public void PlanRelationships_LoadedNotesMaster_KeepsTheThemeIdAndEverythingElse()
    {
        using Outcome outcome = Open();
        ImmutableArray<Relationship> existing = [.. outcome.Node(NotesPart).Part.Relationships];

        ImmutableArray<Relationship> planned = NotesMasterPartMapper.PlanRelationships(existing, PartName.Parse(NotesPart), PartName.Parse(Theme2));

        Assert.AreEqual(existing.Length, planned.Length);
        AssertSequence(planned.Select(r => r.Id + " " + r.Target), existing.Select(r => r.Id + " " + r.Target).ToArray());
        Assert.AreEqual("rId1", planned.Single(r => r.Type == Odr + "theme").Id);
    }

    [TestMethod]
    public void PlanRelationships_NotesMasterThatTookAnotherTheme_DropsTheOldThemeAndKeepsTheRest()
    {
        using Outcome outcome = Open();
        ImmutableArray<Relationship> existing = [.. outcome.Node(NotesPart).Part.Relationships];

        // The notes master takes the fourth theme: the relationship to theme 2 (rId1) is dropped, the image (rId2) and the hyperlink (rId3) stay, the new theme takes rId4.
        ImmutableArray<Relationship> planned = NotesMasterPartMapper.PlanRelationships(existing, PartName.Parse(NotesPart), PartName.Parse(Theme4));

        AssertSequence(planned.Select(r => r.Id + " " + r.Target), "rId2 ../media/image1.png", "rId3 http://example.com/", "rId4 ../theme/theme4.xml");
    }

    // ---- notes slides without a notes master (PS0711) ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void EnsureForNotesSlides_NotesSlidesWithoutNotesMaster_CreatesTheDefaultWithPS0711()
    {
        using Outcome outcome = Open(withNotes: false);
        Assert.IsNull(outcome.Presentation.NotesMaster);

        NotesMaster? created = NotesMasterPartMapper.EnsureForNotesSlides(outcome.Context, outcome.Presentation, hasNotesSlides: true, "/ppt/notesSlides/notesSlide1.xml");

        Assert.IsNotNull(created);
        Assert.AreSame(created, outcome.Presentation.NotesMaster);
        Assert.AreSame(outcome.Presentation, created.HomePresentation);
        Assert.AreEqual(0, created.Shapes.Shapes.Count);
        Diagnostic diagnostic = outcome.Sink.With("PS0711").Single();
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual("/ppt/notesSlides/notesSlide1.xml", diagnostic.Location?.PartName);
    }

    [TestMethod]
    public void EnsureForNotesSlides_DefaultNotesMaster_OwnsATheme_AndIsWritten()
    {
        using Outcome outcome = Open(withNotes: false);
        NotesMaster created = NotesMasterPartMapper.EnsureForNotesSlides(outcome.Context, outcome.Presentation, hasNotesSlides: true)!;

        // The master of the model, not a shared one, holds the theme (INV-THM-1).
        Assert.IsNotNull(created.Theme);
        XElement root = WriteNotes(created, null);
        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "cSld");
        ImmutableArray<Relationship> relationships = NotesMasterPartMapper.PlanRelationships([], PartName.Parse(NotesPart), PartName.Parse(Theme2));
        Assert.AreEqual(1, relationships.Length);
        Assert.AreEqual(1, outcome.Sink.With("PS0711").Count);
    }

    [TestMethod]
    public void EnsureForNotesSlides_NamesTheNotesMasterWhenNoPartIsGiven()
    {
        using Outcome outcome = Open(withNotes: false);

        _ = NotesMasterPartMapper.EnsureForNotesSlides(outcome.Context, outcome.Presentation, hasNotesSlides: true);

        Assert.AreEqual("notesMaster", outcome.Sink.With("PS0711").Single().Location?.PartName);
    }

    [TestMethod]
    public void EnsureForNotesSlides_NotesMasterPresent_AddsNothing()
    {
        using Outcome outcome = Open();
        NotesMaster existing = outcome.Presentation.NotesMaster!;

        NotesMaster? created = NotesMasterPartMapper.EnsureForNotesSlides(outcome.Context, outcome.Presentation, hasNotesSlides: true);

        Assert.IsNull(created);
        Assert.AreSame(existing, outcome.Presentation.NotesMaster);
        Assert.AreEqual(0, outcome.Sink.With("PS0711").Count);
    }

    [TestMethod]
    public void EnsureForNotesSlides_NoNotesSlides_AddsNothing()
    {
        using Outcome outcome = Open(withNotes: false);

        NotesMaster? created = NotesMasterPartMapper.EnsureForNotesSlides(outcome.Context, outcome.Presentation, hasNotesSlides: false);

        Assert.IsNull(created);
        Assert.IsNull(outcome.Presentation.NotesMaster);
        Assert.AreEqual(0, outcome.Sink.With("PS0711").Count);
    }

    [TestMethod]
    public void EnsureForNotesSlides_UnderTheStrictPolicy_FailsTheLoad()
    {
        using Outcome outcome = Open(withNotes: false);
        var sink = RepairingDiagnosticsSink.Create(new LoadOptions { Repair = RepairPolicy.Strict });

        CorruptDocumentException thrown = Assert.Throws<CorruptDocumentException>(() => sink.Run(() =>
        {
            using var scope = new OperationScope(ResourceLimits.Server, sink.Reporter);
            return NotesMasterPartMapper.EnsureForNotesSlides(new PptxReadContext(scope), outcome.Presentation, hasNotesSlides: true);
        }));

        Assert.AreEqual("PS0711", thrown.Code.Value);
    }

    // ---- p:handoutMaster (FR-PPTX-136, SR-PPTX-033, SR-DOM-023) -----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_HandoutMaster_ReadsTheNameAndFindsTheTheme()
    {
        using Outcome outcome = Open(handout: HandoutMasterXml(string.Empty, "<p:cSld name=\"Handout Master\">" + Tree + "</p:cSld>" + ClrMap));
        (HandoutMaster master, HandoutMasterPartReadResult result) = outcome.ReadHandout();

        Assert.AreEqual("Handout Master", master.Name);
        Assert.AreSame(outcome.Node(Theme3), result.ThemePart);
        Assert.AreSame(master, outcome.Presentation.HandoutMaster);
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_HandoutMasterWithoutTheme_HasNoThemePart()
    {
        using Outcome outcome = Open(handoutTheme: false);
        (_, HandoutMasterPartReadResult result) = outcome.ReadHandout();

        Assert.IsNull(result.ThemePart);
    }

    [TestMethod]
    public void Read_HandoutMasterChildrenWithoutHandlers_ArePreservedAtTheirSchemaSlots()
    {
        using Outcome outcome = Open(handout: HandoutMasterXml(string.Empty, FullHandoutBody));
        (HandoutMaster master, _) = outcome.ReadHandout();

        // Gaps after p:cSld: clrMap 7, hf 8 (mapped into HeaderFooter, T07.06.05), extLst 9.
        AssertSequence(
            Describe(master.Preserved.Where(p => p.Kind == PreservedKind.Element)),
            "Element p:clrMap BeforeChild(7)");
        Assert.AreEqual(new HeaderFooterFlags(Header: false), master.HeaderFooter);
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void RoundTrip_HandoutMasterChildren_AreWrittenInSchemaOrder()
    {
        using Outcome outcome = Open(handout: HandoutMasterXml(string.Empty, FullHandoutBody));
        (HandoutMaster master, HandoutMasterPartReadResult result) = outcome.ReadHandout();

        XElement root = WriteHandout(master, result.Layout);

        Assert.AreEqual(s_p + "handoutMaster", root.Name);
        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "cSld", "clrMap", "hf", "extLst");
        Assert.AreEqual("0", (string?)root.Element(s_p + "hf")!.Attribute("hdr"));
        AssertSequence(
            root.Element(s_p + "extLst")!.Elements(s_p + "ext").Select(e => (string)e.Attribute("uri")!),
            "{66666666-0000-0000-0000-000000000006}");
    }

    [TestMethod]
    public void RoundTrip_HandoutMasterChildrenOutOfOrder_AreWrittenInSchemaOrder()
    {
        string body = "<p:cSld>" + Tree + "</p:cSld><p:hf hdr=\"0\"/>" + ClrMap;
        using Outcome outcome = Open(handout: HandoutMasterXml(string.Empty, body));
        (HandoutMaster master, HandoutMasterPartReadResult result) = outcome.ReadHandout();

        AssertSequence(WriteHandout(master, result.Layout).Elements().Select(e => e.Name.LocalName), "cSld", "clrMap", "hf");
    }

    [TestMethod]
    public void RoundTrip_HandoutMasterWithANotesStyle_KeepsItAsUnknownContent()
    {
        // p:handoutMaster has no text style: a p:notesStyle that a damaged file puts there follows the last child of the schema read before it.
        string body = "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + "<p:hf/><p:notesStyle><a:lvl1pPr/></p:notesStyle>";
        using Outcome outcome = Open(handout: HandoutMasterXml("x:flag=\"1\"", body));
        (HandoutMaster master, HandoutMasterPartReadResult result) = outcome.ReadHandout();

        AssertSequence(
            Describe(master.Preserved.Where(p => p.Kind == PreservedKind.Element)),
            "Element p:clrMap BeforeChild(7)",
            "Element p:notesStyle BeforeChild(9)");
        XElement root = WriteHandout(master, result.Layout);
        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "cSld", "clrMap", "hf", "notesStyle");
        Assert.AreEqual("1", (string?)root.Attribute(XName.Get("flag", X)));
    }

    [TestMethod]
    public void Write_NewHandoutMaster_WritesTheRootAndTheRequiredShapeTree()
    {
        var master = new HandoutMaster(new Presentation());

        XElement root = WriteHandout(master, null);

        Assert.AreEqual(s_p + "handoutMaster", root.Name);
        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "cSld");
        Assert.IsNotNull(root.Element(s_p + "cSld")!.Element(s_p + "spTree"));
        Assert.AreEqual(0, root.Attributes().Count(a => !a.IsNamespaceDeclaration));
    }

    [TestMethod]
    public void Read_HandoutMasterWrongRoot_Throws()
    {
        using Outcome outcome = Open();
        PartGraphNode part = outcome.Node(NotesPart);
        using PptxPartReader reader = outcome.Context.OpenPart(part.Part);

        _ = Assert.ThrowsExactly<ArgumentException>(() => HandoutMasterPartMapper.Read(outcome.Context, reader, outcome.Presentation.HandoutMaster!, part));
    }

    [TestMethod]
    public void PlanRelationships_NewHandoutMaster_RelatesTheTheme()
    {
        ImmutableArray<Relationship> planned = HandoutMasterPartMapper.PlanRelationships([], PartName.Parse(HandoutPart), PartName.Parse(Theme3));

        AssertSequence(planned.Select(r => r.Id + " " + r.Type + " " + r.ResolvedTarget + " " + r.Target), "rId1 " + Odr + "theme " + Theme3 + " ../theme/theme3.xml");
    }

    [TestMethod]
    public void PlanRelationships_LoadedHandoutMaster_KeepsTheThemeId()
    {
        using Outcome outcome = Open();
        ImmutableArray<Relationship> existing = [.. outcome.Node(HandoutPart).Part.Relationships];

        ImmutableArray<Relationship> planned = HandoutMasterPartMapper.PlanRelationships(existing, PartName.Parse(HandoutPart), PartName.Parse(Theme3));

        Assert.AreEqual(1, planned.Length);
        Assert.AreSame(existing[0], planned[0]);
    }

    [TestMethod]
    public void PlanRelationships_HandoutMasterThatTookAnotherTheme_DropsTheOldTheme()
    {
        using Outcome outcome = Open();
        ImmutableArray<Relationship> existing = [.. outcome.Node(HandoutPart).Part.Relationships];

        ImmutableArray<Relationship> planned = HandoutMasterPartMapper.PlanRelationships(existing, PartName.Parse(HandoutPart), PartName.Parse(Theme4));

        // The identifiers restart after the largest one that is left: none.
        AssertSequence(planned.Select(r => r.Id + " " + r.Target), "rId1 ../theme/theme4.xml");
    }

    // ---- extra masters of the lists (PS0723) -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_ExtraNotesAndHandoutMasters_AreLeftUnreadAndReportedWithPS0723()
    {
        using Outcome outcome = Open(
            notes: NotesMasterXml(string.Empty, "<p:cSld name=\"First notes\">" + Tree + "</p:cSld>" + ClrMap),
            handout: HandoutMasterXml(string.Empty, "<p:cSld name=\"First handout\">" + Tree + "</p:cSld>" + ClrMap),
            extras: true);

        // The first entry of each list is the master of the presentation; the others are returned for the loader to keep as parts and are not read.
        Assert.AreEqual(NotesPart, outcome.PresentationResult.NotesMaster!.Value.Part.Name.Value);
        Assert.AreEqual(HandoutPart, outcome.PresentationResult.HandoutMaster!.Value.Part.Name.Value);
        AssertSequence(outcome.PresentationResult.ExtraMasterParts.Select(p => p.Name.Value), NotesPart2, HandoutPart2);
        // Both lists are one fault of the presentation part, which the reporter delivers once (FR-DIA-042).
        Assert.AreEqual(1, outcome.Sink.With("PS0723").Count);

        (NotesMaster notes, NotesMasterPartReadResult notesResult) = outcome.ReadNotes();
        (HandoutMaster handout, HandoutMasterPartReadResult handoutResult) = outcome.ReadHandout();

        Assert.AreEqual("First notes", notes.Name);
        Assert.AreEqual("First handout", handout.Name);
        Assert.AreSame(outcome.Node(Theme2), notesResult.ThemePart);
        Assert.AreSame(outcome.Node(Theme3), handoutResult.ThemePart);
        Assert.IsFalse(outcome.PresentationResult.ExtraMasterParts.Any(extra => ReferenceEquals(extra, outcome.Node(NotesPart)) || ReferenceEquals(extra, outcome.Node(HandoutPart))));
    }

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------------------------------------

    private static string FullNotesBody =>
        "<p:cSld name=\"Notes Master\">" + Tree + "</p:cSld>" + ClrMap + "<p:hf dt=\"0\"/>"
        + "<p:notesStyle><a:lvl1pPr algn=\"l\"><a:defRPr sz=\"1200\"/></a:lvl1pPr></p:notesStyle>"
        + "<p:extLst><p:ext uri=\"{55555555-0000-0000-0000-000000000005}\"><x:five/></p:ext></p:extLst>";

    private static string FullHandoutBody =>
        "<p:cSld name=\"Handout Master\">" + Tree + "</p:cSld>" + ClrMap + "<p:hf hdr=\"0\"/>"
        + "<p:extLst><p:ext uri=\"{66666666-0000-0000-0000-000000000006}\"><x:six/></p:ext></p:extLst>";

    private static string NotesMasterXml(string attributes, string body)
    {
        return "<p:notesMaster xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:x=\"" + X + "\" mc:Ignorable=\"x\" "
            + attributes + ">" + body + "</p:notesMaster>";
    }

    private static string HandoutMasterXml(string attributes, string body)
    {
        return "<p:handoutMaster xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:x=\"" + X + "\" mc:Ignorable=\"x\" "
            + attributes + ">" + body + "</p:handoutMaster>";
    }

    private static Outcome Open(
        string? notes = null,
        string? handout = null,
        bool notesTheme = true,
        bool handoutTheme = true,
        bool withNotes = true,
        bool extras = false)
    {
        string minimalNotes = NotesMasterXml(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap);
        string minimalHandout = HandoutMasterXml(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap);
        return new Outcome(Package(notes ?? minimalNotes, handout ?? minimalHandout, notesTheme, handoutTheme, withNotes, extras));
    }

    // The presentation lists one slide master (rId1) and, with notes, the notes master 1 (rId2); with extras it lists notes master 2 (rId3) after it. It lists handout
    // master 1 (rId4) and, with extras, handout master 2 (rId5). Notes master 1 relates to theme 2 (rId1), to an image (rId2) and to an external hyperlink (rId3);
    // handout master 1 to theme 3 (rId1). The extras relate to theme 4 (rId1). Without notes the package has no notes master at all.
    private static OpcBuilder Package(string notesXml, string handoutXml, bool notesTheme, bool handoutTheme, bool withNotes, bool extras)
    {
        const string SlideMasterName = "/ppt/slideMasters/slideMaster1.xml";
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");

        string notesList = withNotes
            ? "<p:notesMasterIdLst><p:notesMasterId r:id=\"rId2\"/>" + (extras ? "<p:notesMasterId r:id=\"rId3\"/>" : string.Empty) + "</p:notesMasterIdLst>"
            : string.Empty;
        string handoutList = "<p:handoutMasterIdLst><p:handoutMasterId r:id=\"rId4\"/>" + (extras ? "<p:handoutMasterId r:id=\"rId5\"/>" : string.Empty) + "</p:handoutMasterIdLst>";
        var presentation = new BuilderPart(
            "/ppt/presentation.xml",
            Pml + "presentation.main+xml",
            "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst>"
            + notesList + handoutList + "<p:sldIdLst/><p:sldSz cx=\"12192000\" cy=\"6858000\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/></p:presentation>");
        presentation.AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml", id: "rId1");
        if (withNotes)
        {
            presentation.AddRelationship(Odr + "notesMaster", "notesMasters/notesMaster1.xml", id: "rId2");
            if (extras)
            {
                presentation.AddRelationship(Odr + "notesMaster", "notesMasters/notesMaster2.xml", id: "rId3");
            }
        }

        presentation.AddRelationship(Odr + "handoutMaster", "handoutMasters/handoutMaster1.xml", id: "rId4");
        if (extras)
        {
            presentation.AddRelationship(Odr + "handoutMaster", "handoutMasters/handoutMaster2.xml", id: "rId5");
        }

        builder.AddPart(presentation);
        builder.AddPart(new BuilderPart(SlideMasterName, Pml + "slideMaster+xml", "<p:sldMaster xmlns:p=\"" + P + "\"><p:cSld>" + Tree + "</p:cSld></p:sldMaster>"));

        if (withNotes)
        {
            var notes = new BuilderPart(NotesPart, Pml + "notesMaster+xml", notesXml);
            if (notesTheme)
            {
                notes.AddRelationship(Odr + "theme", "../theme/theme2.xml", id: "rId1");
            }

            notes.AddRelationship(Odr + "image", "../media/image1.png", id: "rId2");
            notes.AddRelationship(Odr + "hyperlink", "http://example.com/", OpcTargetMode.External, id: "rId3");
            builder.AddPart(notes);
            builder.AddPart(new BuilderPart("/ppt/media/image1.png", "image/png", "png"));
        }

        var handout = new BuilderPart(HandoutPart, Pml + "handoutMaster+xml", handoutXml);
        if (handoutTheme)
        {
            handout.AddRelationship(Odr + "theme", "../theme/theme3.xml", id: "rId1");
        }

        builder.AddPart(handout);

        if (extras)
        {
            var extraNotes = new BuilderPart(NotesPart2, Pml + "notesMaster+xml", NotesMasterXml(string.Empty, "<p:cSld name=\"Second notes\">" + Tree + "</p:cSld>" + ClrMap));
            extraNotes.AddRelationship(Odr + "theme", "../theme/theme4.xml", id: "rId1");
            builder.AddPart(extraNotes);
            var extraHandout = new BuilderPart(HandoutPart2, Pml + "handoutMaster+xml", HandoutMasterXml(string.Empty, "<p:cSld name=\"Second handout\">" + Tree + "</p:cSld>" + ClrMap));
            extraHandout.AddRelationship(Odr + "theme", "../theme/theme4.xml", id: "rId1");
            builder.AddPart(extraHandout);
        }

        const string ThemeContentType = "application/vnd.openxmlformats-officedocument.theme+xml";
        foreach ((string name, string title) in new[] { (Theme2, "Two"), (Theme3, "Three"), (Theme4, "Four") })
        {
            builder.AddPart(new BuilderPart(name, ThemeContentType, "<a:theme xmlns:a=\"" + A + "\" name=\"" + title + "\"/>"));
        }

        return builder;
    }

    private static XElement WriteNotes(NotesMaster master, PagePartLayout? layout)
    {
        return XElement.Parse(Write(stream => NotesMasterPartMapper.Write(master, stream, NewScope(), NotesPart, new PageWriteOptions { Layout = layout })));
    }

    private static XElement WriteHandout(HandoutMaster master, PagePartLayout? layout)
    {
        return XElement.Parse(Write(stream => HandoutMasterPartMapper.Write(master, stream, NewScope(), HandoutPart, new PageWriteOptions { Layout = layout })));
    }

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
    }

    // The text of the root element: the XML declaration and the line break after it are left out.
    private static string Write(Action<Stream> write)
    {
        using var stream = new MemoryStream();
        write(stream);
        string text = new UTF8Encoding(false).GetString(stream.ToArray()).TrimStart('\uFEFF');
        int root = text.IndexOf("<p:", StringComparison.Ordinal);
        return text[root..];
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] items = [.. actual];
        CollectionAssert.AreEqual(expected, items, "Expected [" + string.Join(", ", expected) + "] but was [" + string.Join(", ", items) + "].");
    }

    private static string[] Describe(IEnumerable<PreservedPayload> payloads)
    {
        return payloads.Select(payload =>
        {
            string name = string.IsNullOrEmpty(payload.Prefix) ? payload.LocalName : payload.Prefix + ":" + payload.LocalName;
            return payload.Kind + " " + name + " " + payload.Anchor;
        }).ToArray();
    }

    private sealed class Outcome : IDisposable
    {
        private readonly MemoryStream _source;

        public Outcome(OpcBuilder builder)
        {
            _source = new MemoryStream(builder.Build());
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
            Graph = PartGraph.Build(Package, Scope);
            Context = new PptxReadContext(Scope);
            Presentation = new Presentation();
            PartGraphNode presentationPart = Node("/ppt/presentation.xml");
            using PptxPartReader reader = Context.OpenPart(presentationPart.Part);
            PresentationResult = new PresentationPartReader(Context, Presentation, presentationPart).Read(reader);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public PartGraph Graph { get; }

        public PptxReadContext Context { get; }

        public Presentation Presentation { get; }

        public PresentationPartReadResult PresentationResult { get; }

        public PartGraphNode Node(string name)
        {
            return Graph.GetNode(PartName.Parse(name))!;
        }

        public (NotesMaster Master, NotesMasterPartReadResult Result) ReadNotes()
        {
            PresentationPagePart<NotesMaster> page = PresentationResult.NotesMaster!.Value;
            using PptxPartReader reader = Context.OpenPart(page.Part.Part);
            return (page.Page, NotesMasterPartMapper.Read(Context, reader, page.Page, page.Part));
        }

        public (HandoutMaster Master, HandoutMasterPartReadResult Result) ReadHandout()
        {
            PresentationPagePart<HandoutMaster> page = PresentationResult.HandoutMaster!.Value;
            using PptxPartReader reader = Context.OpenPart(page.Part.Part);
            return (page.Page, HandoutMasterPartMapper.Read(Context, reader, page.Page, page.Part));
        }

        public void Dispose()
        {
            Package.Dispose();
            Scope.Dispose();
            _source.Dispose();
        }
    }
}
