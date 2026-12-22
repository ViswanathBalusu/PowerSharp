// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using System.Xml;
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

namespace PowerSharp.Tests.Formats.Pptx.Parts;

/// <summary>
/// Tests of <see cref="SlidePartMapper"/>, <see cref="NotesSlidePartMapper"/> and <see cref="CommonSlideDataMapper"/> (T21.04.03): the root attributes of
/// <c>p:sld</c> and <c>p:notes</c>, <c>p:cSld</c> with its name and creation ID, the hand-offs and preserved children in schema order, the relationships to the
/// layout, the notes slide, the slide and the notes master, and the repairs PS0704 and PS2119. Every deck is one hand-written package with fixed relationships
/// (see <see cref="Package"/>); the expected values, anchors and element orders are worked out by hand from the XML of each test and the schema orders of
/// SR-PPTX-030, SR-PPTX-033 and SR-PPTX-034.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-132")]
[Requirement("FR-PPTX-135")]
[Requirement("SR-PPTX-030")]
[Requirement("SR-PPTX-033")]
[Requirement("SR-PPTX-034")]
[Requirement("SR-PPTX-035")]
[Requirement("SR-DOM-020")]
[Requirement("SR-DOM-023")]
[Requirement("SR-DOM-024")]
[Requirement("SR-DOM-025")]
public sealed class SlidePartMapperTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string X = "urn:test:x";
    private const string Odr = R + "/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string CreationIdUri = "{BB962C8B-B14F-4D97-AF65-F5344CB8AC3E}";
    private const string Slide1 = "/ppt/slides/slide1.xml";
    private const string Slide2 = "/ppt/slides/slide2.xml";
    private const string Layout1 = "/ppt/slideLayouts/slideLayout1.xml";
    private const string Notes1 = "/ppt/notesSlides/notesSlide1.xml";
    private const string NotesMaster1 = "/ppt/notesMasters/notesMaster1.xml";

    private const string Tree = "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree>";

    private static readonly XNamespace s_p = P;

    // ---- root attributes (SR-DOM-020, SR-DOM-023) -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_RootAttributes_MapToTheSlideFlags()
    {
        using Outcome outcome = ReadSlide(Sld("showMasterSp=\"0\" showMasterPhAnim=\"false\" show=\"0\"", "<p:cSld>" + Tree + "</p:cSld>"));

        Assert.IsTrue(outcome.Slide.Hidden);
        Assert.IsFalse(outcome.Slide.ShowMasterShapes);
        Assert.IsFalse(outcome.Slide.ShowMasterPlaceholderAnimations);
        Assert.IsFalse(outcome.Slide.HasPreserved);
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_NoRootAttributes_KeepsTheDefaults()
    {
        using Outcome outcome = ReadSlide(Sld(string.Empty, "<p:cSld>" + Tree + "</p:cSld>"));

        Assert.IsFalse(outcome.Slide.Hidden);
        Assert.IsTrue(outcome.Slide.ShowMasterShapes);
        Assert.IsTrue(outcome.Slide.ShowMasterPlaceholderAnimations);
        Assert.IsNull(outcome.Slide.Name);
        Assert.IsNull(outcome.Slide.CreationId);
    }

    [TestMethod]
    public void Read_ShownSlide_IsNotHidden()
    {
        using Outcome outcome = ReadSlide(Sld("show=\"1\"", "<p:cSld>" + Tree + "</p:cSld>"));

        Assert.IsFalse(outcome.Slide.Hidden);
    }

    [TestMethod]
    public void Write_NewSlide_WritesTheRequiredShapeTreeAndNoDefaults()
    {
        var presentation = new Presentation();
        var slide = new Slide(presentation);

        string xml = WriteSlideText(slide, null);

        // SR-PPTX-030 and SR-PPTX-034: p:cSld and p:spTree are always written, and so is the color map override (SR-THM-032); a new tree has the root properties of FR-SHP-008.
        Assert.AreEqual(
            "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\"><p:cSld><p:spTree>"
            + "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
            + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>"
            + "</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping /></p:clrMapOvr></p:sld>",
            xml);
    }

    [TestMethod]
    public void Write_HiddenSlide_WritesShowZeroOnly()
    {
        var slide = new Slide(new Presentation()) { Hidden = true };

        XElement root = WriteSlide(slide, null);

        Assert.AreEqual("0", (string?)root.Attribute("show"));
        Assert.IsNull(root.Attribute("showMasterSp"));
        Assert.IsNull(root.Attribute("showMasterPhAnim"));
    }

    [TestMethod]
    public void Write_EveryFlagOff_WritesTheAttributesInSchemaOrder()
    {
        var slide = new Slide(new Presentation()) { Hidden = true, ShowMasterShapes = false, ShowMasterPlaceholderAnimations = false };

        XElement root = WriteSlide(slide, null);

        AssertSequence(root.Attributes().Where(a => !a.IsNamespaceDeclaration).Select(a => a.Name.LocalName + "=" + a.Value), "showMasterSp=0", "showMasterPhAnim=0", "show=0");
    }

    [TestMethod]
    public void RoundTrip_HiddenSlide_KeepsItsFlags()
    {
        using Outcome outcome = ReadSlide(Sld("showMasterSp=\"0\" show=\"0\"", "<p:cSld>" + Tree + "</p:cSld>"));

        XElement root = WriteSlide(outcome.Slide, outcome.Result.Layout);

        Assert.AreEqual("0", (string?)root.Attribute("showMasterSp"));
        Assert.AreEqual("0", (string?)root.Attribute("show"));
        Assert.IsNull(root.Attribute("showMasterPhAnim"));
    }

    [TestMethod]
    public void Read_NotesRootAttributes_MapToTheNotesFlags()
    {
        using Outcome outcome = ReadSlide(Sld(string.Empty, "<p:cSld>" + Tree + "</p:cSld>"), Notes("showMasterSp=\"0\" showMasterPhAnim=\"0\"", "<p:cSld>" + Tree + "</p:cSld>"));
        (NotesSlide notes, _) = outcome.ReadNotes();

        Assert.IsFalse(notes.ShowMasterShapes);
        Assert.IsFalse(notes.ShowMasterPlaceholderAnimations);

        XElement root = WriteNotes(notes, null);
        Assert.AreEqual(s_p + "notes", root.Name);
        Assert.AreEqual("0", (string?)root.Attribute("showMasterSp"));
        Assert.AreEqual("0", (string?)root.Attribute("showMasterPhAnim"));
    }

    // ---- p:cSld: name and creation ID (SR-DOM-024, SR-DOM-025) --------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_CommonSlideData_ReadsTheNameAndTheCreationId()
    {
        using Outcome outcome = ReadSlide(Sld(string.Empty, "<p:cSld name=\"Agenda\">" + Tree + CreationIdList("2914237011") + "</p:cSld>"));

        Assert.AreEqual("Agenda", outcome.Slide.Name);
        Assert.AreEqual(2914237011u, outcome.Slide.CreationId);

        // The extension has its owner: nothing is preserved and its content in a namespace that is not understood is not reported (PS0653).
        Assert.IsFalse(outcome.Slide.HasPreserved);
        Assert.AreEqual(0, outcome.Sink.With("PS0653").Count);
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_CreationId_IsReservedWithThePresentation()
    {
        using Outcome outcome = ReadSlide(Sld(string.Empty, "<p:cSld>" + Tree + CreationIdList("77") + "</p:cSld>"));

        // A second page cannot take the value that the read reserved.
        Assert.IsFalse(outcome.Presentation.Ids.TryReserveCreationId(77));
    }

    [TestMethod]
    public void Read_InvalidCreationId_ReportsPS0410AndLeavesNone()
    {
        using Outcome outcome = ReadSlide(Sld(string.Empty, "<p:cSld>" + Tree + CreationIdList("-5") + "</p:cSld>"));

        Assert.IsNull(outcome.Slide.CreationId);
        Assert.AreEqual(1, outcome.Sink.With("PS0410").Count);
    }

    [TestMethod]
    public void Read_EmptyName_IsKeptApartFromNoName()
    {
        using Outcome outcome = ReadSlide(Sld(string.Empty, "<p:cSld name=\"\">" + Tree + "</p:cSld>"));

        Assert.AreEqual(string.Empty, outcome.Slide.Name);
        XElement commonSlideData = WriteSlide(outcome.Slide, outcome.Result.Layout).Element(s_p + "cSld")!;
        Assert.AreEqual(string.Empty, (string?)commonSlideData.Attribute("name"));
    }

    [TestMethod]
    public void RoundTrip_NameAndCreationId_AreWrittenOnCommonSlideData()
    {
        using Outcome outcome = ReadSlide(Sld(string.Empty, "<p:cSld name=\"Agenda\">" + Tree + CreationIdList("2914237011") + "</p:cSld>"));

        XElement root = WriteSlide(outcome.Slide, outcome.Result.Layout);

        XElement commonSlideData = root.Element(s_p + "cSld")!;
        Assert.AreEqual("Agenda", (string?)commonSlideData.Attribute("name"));
        AssertSequence(commonSlideData.Elements().Select(e => e.Name.LocalName), "spTree", "extLst");
        XElement extension = commonSlideData.Element(s_p + "extLst")!.Element(s_p + "ext")!;
        Assert.AreEqual(CreationIdUri, (string?)extension.Attribute("uri"));
        Assert.AreEqual("2914237011", (string?)extension.Element(XName.Get("creationId", P14))!.Attribute("val"));
        Assert.IsNull(root.Element(s_p + "extLst"));
    }

    [TestMethod]
    public void Write_NewSlideWithNameAndCreationId_DeclaresP14OnTheRoot()
    {
        var presentation = new Presentation();
        var slide = new Slide(presentation) { Name = "Title" };
        slide.CreationId = 12;

        string xml = WriteSlideText(slide, null);

        StringAssert.StartsWith(xml, "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:p14=\"" + P14 + "\"><p:cSld name=\"Title\">");
        StringAssert.EndsWith(xml, "</p:spTree><p:extLst><p:ext uri=\"" + CreationIdUri + "\"><p14:creationId val=\"12\" /></p:ext></p:extLst></p:cSld><p:clrMapOvr><a:masterClrMapping /></p:clrMapOvr></p:sld>");
    }

    // ---- hand-offs and preserved children (FR-PPTX-132, FR-PPTX-135, SR-PPTX-030, SR-PPTX-034) --------------------------------------------------------------------

    [TestMethod]
    public void Read_ChildrenWithoutHandlers_ArePreservedAtTheirSchemaSlots()
    {
        using Outcome outcome = ReadSlide(Sld(string.Empty, FullSlideBody), withReport: true);

        // Gaps: custDataLst 3, controls 4 inside p:cSld; clrMapOvr 7 (mapped into ColorMapOverride), transition 8, timing 9 after it. The p:bg is mapped to the background (T10.01.08), not preserved.
        AssertSequence(
            Describe(outcome.Slide.Preserved),
            "Element p:custDataLst BeforeChild(3)",
            "Element p:controls BeforeChild(4)",
            "Element p:transition BeforeChild(8)",
            "Element p:timing BeforeChild(9)");
        // The four children, and the p:nvGrpSpPr and p:grpSpPr of the tree, which the shape tree reader keeps as its root properties.
        Assert.AreEqual(6, outcome.Report!.Build().GetPreservedCount(PreservedContentKind.Element));
    }

    [TestMethod]
    public void RoundTrip_PreservedChildren_AreWrittenInSchemaOrder()
    {
        using Outcome outcome = ReadSlide(Sld(string.Empty, FullSlideBody));

        XElement root = WriteSlide(outcome.Slide, outcome.Result.Layout);

        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "cSld", "clrMapOvr", "transition", "timing");
        AssertSequence(root.Element(s_p + "cSld")!.Elements().Select(e => e.Name.LocalName), "bg", "spTree", "custDataLst", "controls");
        Assert.AreEqual("slow", (string?)root.Element(s_p + "transition")!.Attribute("spd"));
        Assert.IsNotNull(root.Element(s_p + "clrMapOvr")!.Element(XName.Get("masterClrMapping", A)));
        Assert.AreEqual("tmRoot", (string?)root.Element(s_p + "timing")!.Descendants(s_p + "cTn").Single().Attribute("nodeType"));
    }

    [TestMethod]
    public void RoundTrip_UnknownContent_KeepsItsPlaceAmongTheSchemaChildren()
    {
        string body = "<x:first/><p:cSld x:c=\"2\">" + Tree + "<x:inner/></p:cSld><x:second/><p:timing/><x:last/>";
        using Outcome outcome = ReadSlide(Sld("x:r=\"1\"", body));

        AssertSequence(
            Describe(outcome.Slide.Preserved),
            "Attribute x:r Attributes",
            "Element x:first BeforeChild(0)",
            "Attribute x:c Attributes",
            "Element x:inner BeforeChild(3)",
            "Element x:second BeforeChild(7)",
            "Element p:timing BeforeChild(9)",
            "Element x:last BeforeChild(10)");

        XElement root = WriteSlide(outcome.Slide, outcome.Result.Layout);
        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "first", "cSld", "second", "timing", "last");
        AssertSequence(root.Element(s_p + "cSld")!.Elements().Select(e => e.Name.LocalName), "spTree", "inner");
        Assert.AreEqual("1", (string?)root.Attribute(XName.Get("r", X)));
        Assert.IsNull(root.Attribute(XName.Get("c", X)));
        Assert.AreEqual("2", (string?)root.Element(s_p + "cSld")!.Attribute(XName.Get("c", X)));
    }

    [TestMethod]
    public void RoundTrip_Extensions_StayWithTheirExtensionList()
    {
        string body = "<p:cSld>" + Tree + "<p:extLst><p:ext uri=\"{11111111-0000-0000-0000-000000000001}\"><x:one/></p:ext></p:extLst></p:cSld>"
            + "<p:extLst><p:ext uri=\"{22222222-0000-0000-0000-000000000002}\"><x:two/></p:ext></p:extLst>";
        using Outcome outcome = ReadSlide(Sld(string.Empty, body));

        XElement root = WriteSlide(outcome.Slide, outcome.Result.Layout);

        XElement commonSlideData = root.Element(s_p + "cSld")!;
        AssertSequence(
            commonSlideData.Element(s_p + "extLst")!.Elements(s_p + "ext").Select(e => (string)e.Attribute("uri")!),
            "{11111111-0000-0000-0000-000000000001}");
        AssertSequence(
            root.Element(s_p + "extLst")!.Elements(s_p + "ext").Select(e => (string)e.Attribute("uri")!),
            "{22222222-0000-0000-0000-000000000002}");
    }

    [TestMethod]
    public void Read_RegisteredHandler_ReadsTheChildAndItsWriterWritesItInPlace()
    {
        object? readOwner = null;
        var table = new PptxElementHandlerTable(
        [
            new PptxElementHandlerRow(
                [PartKind.Slide],
                null,
                "transition",
                20,
                (context, reader, owner) =>
                {
                    readOwner = owner;
                    _ = reader.ReadRawElement(out _);
                },
                (writer, owner) =>
                {
                    writer.WriteStartElement("p", "transition", P);
                    writer.WriteAttributeString("spd", "fast");
                    writer.WriteEndElement();
                }),
        ]);
        using Outcome outcome = ReadSlide(Sld(string.Empty, FullSlideBody), options: new PageReadOptions { Handlers = table });

        Assert.AreSame(outcome.Slide, readOwner);
        Assert.IsFalse(outcome.Slide.Preserved.Any(p => p.LocalName == "transition"));

        XElement root = WriteSlide(outcome.Slide, outcome.Result.Layout, table);
        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "cSld", "clrMapOvr", "transition", "timing");
        Assert.AreEqual("fast", (string?)root.Element(s_p + "transition")!.Attribute("spd"));
    }

    [TestMethod]
    public void RoundTrip_AlternateContentTransition_IsWrittenOnceAsRecorded()
    {
        string block = "<mc:AlternateContent xmlns:mc=\"" + Mc + "\"><mc:Choice xmlns:p14=\"" + P14 + "\" Requires=\"p14\">"
            + "<p:transition spd=\"slow\" p14:dur=\"2000\"><p14:prism/></p:transition></mc:Choice>"
            + "<mc:Fallback><p:transition spd=\"slow\"><p:fade/></p:transition></mc:Fallback></mc:AlternateContent>";
        using Outcome outcome = ReadSlide(Sld(string.Empty, "<p:cSld>" + Tree + "</p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>" + block + "<p:timing/>"));

        XElement root = WriteSlide(outcome.Slide, outcome.Result.Layout);

        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "cSld", "clrMapOvr", "AlternateContent", "timing");
        Assert.AreEqual(2, root.Descendants(s_p + "transition").Count());
        Assert.IsNotNull(root.Descendants(XName.Get("prism", P14)).SingleOrDefault());
    }

    [TestMethod]
    public void Read_CustomerDataWithoutScope_IsPreservedAndWrittenBack()
    {
        string body = "<p:cSld>" + Tree + "<p:custDataLst><p:tags r:id=\"rId9\"/></p:custDataLst></p:cSld>";
        using Outcome outcome = ReadSlide(Sld(string.Empty, body));

        XElement root = WriteSlide(outcome.Slide, outcome.Result.Layout);

        XElement tags = root.Element(s_p + "cSld")!.Element(s_p + "custDataLst")!.Element(s_p + "tags")!;
        Assert.AreEqual("rId9", (string?)tags.Attribute(XName.Get("id", R)));
    }

    [TestMethod]
    public void Read_UnknownShapes_RoundTripVerbatimInTheTree()
    {
        string tree = "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + "<p:pic><p:nvPicPr><p:cNvPr id=\"4\" name=\"Picture 3\"/></p:nvPicPr></p:pic></p:spTree>";
        using Outcome outcome = ReadSlide(Sld(string.Empty, "<p:cSld>" + tree + "</p:cSld>"));

        Assert.AreEqual(1, outcome.Slide.Shapes.Shapes.Count);
        XElement written = WriteSlide(outcome.Slide, outcome.Result.Layout).Element(s_p + "cSld")!.Element(s_p + "spTree")!;
        AssertSequence(written.Elements().Select(e => e.Name.LocalName), "nvGrpSpPr", "grpSpPr", "pic");
        Assert.AreEqual("Picture 3", (string?)written.Descendants(s_p + "cNvPr").Last().Attribute("name"));
    }

    [TestMethod]
    public void Read_WrongRoot_Throws()
    {
        using Outcome outcome = Open(Sld(string.Empty, string.Empty), null);
        var notes = new NotesSlide(outcome.Presentation);
        using PptxPartReader reader = outcome.Context.OpenPart(outcome.SlidePart.Part);

        _ = Assert.ThrowsExactly<ArgumentException>(() => NotesSlidePartMapper.Read(outcome.Context, reader, notes, outcome.SlidePart));
    }

    // ---- layout and notes (SR-PPTX-035, PS0704) ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_Slide_FindsItsLayoutAndItsNotesSlide()
    {
        using Outcome outcome = ReadSlide(Sld(string.Empty, "<p:cSld>" + Tree + "</p:cSld>"));

        Assert.AreEqual(Layout1, outcome.Result.LayoutPart!.Name.Value);
        Assert.IsFalse(outcome.Result.LayoutRepaired);
        Assert.AreEqual(Notes1, outcome.Result.NotesPart!.Name.Value);
        Assert.AreEqual(0, outcome.Sink.With("PS0704").Count);
    }

    [TestMethod]
    public void Read_SlideWithoutLayout_ReportsPS0704AndTakesTheFallback()
    {
        using Outcome outcome = ReadSlide(Sld(string.Empty, "<p:cSld>" + Tree + "</p:cSld>"), slidePart: Slide2, useFallback: true);

        Assert.AreEqual(1, outcome.Sink.With("PS0704").Count);
        Assert.IsTrue(outcome.Result.LayoutRepaired);
        Assert.AreSame(outcome.Graph.GetNode(PartName.Parse(Layout1)), outcome.Result.LayoutPart);
        Assert.IsNull(outcome.Result.NotesPart);
    }

    [TestMethod]
    public void Read_SlideWithoutLayoutOrFallback_HasNoLayoutPart()
    {
        using Outcome outcome = ReadSlide(Sld(string.Empty, "<p:cSld>" + Tree + "</p:cSld>"), slidePart: Slide2);

        Assert.AreEqual(1, outcome.Sink.With("PS0704").Count);
        Assert.IsNull(outcome.Result.LayoutPart);
    }

    [TestMethod]
    public void Read_NotesSlide_FindsItsSlideAndNotesMaster()
    {
        using Outcome outcome = ReadSlide(Sld(string.Empty, "<p:cSld>" + Tree + "</p:cSld>"), Notes(string.Empty, "<p:cSld>" + Tree + "</p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>"));

        (NotesSlide notes, NotesSlidePartReadResult result) = outcome.ReadNotes();

        Assert.AreSame(outcome.SlidePart, result.SlidePart);
        Assert.AreEqual(NotesMaster1, result.NotesMasterPart!.Name.Value);
        Assert.IsEmpty(notes.Preserved);
        Assert.IsNull(notes.ColorMapOverride);
        XElement root = WriteNotes(notes, result.Layout);
        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "cSld", "clrMapOvr");
    }

    [TestMethod]
    public void PlanRelationships_Slide_AddsTheLayoutThenTheNotesSlide()
    {
        var slide = PartName.Parse(Slide1);
        var layout = PartName.Parse(Layout1);
        var notes = PartName.Parse(Notes1);

        ImmutableArray<Relationship> planned = SlidePartMapper.PlanRelationships([], slide, layout, notes);

        AssertSequence(
            planned.Select(r => r.Id + " " + r.Type + " " + r.ResolvedTarget),
            "rId1 " + Odr + "slideLayout " + Layout1,
            "rId2 " + Odr + "notesSlide " + Notes1);
    }

    [TestMethod]
    public void PlanRelationships_Slide_KeepsAnExistingRelationship()
    {
        var slide = PartName.Parse(Slide1);
        var layout = PartName.Parse(Layout1);
        var existing = new Relationship("rId7", Odr + "slideLayout", "../slideLayouts/slideLayout1.xml", TargetMode.Internal) { ResolvedTarget = layout };

        ImmutableArray<Relationship> planned = SlidePartMapper.PlanRelationships([existing], slide, layout, null);

        Assert.AreEqual(1, planned.Length);
        Assert.AreSame(existing, planned[0]);
    }

    [TestMethod]
    public void PlanRelationships_NotesSlide_AddsTheNotesMasterAndTheSlide()
    {
        ImmutableArray<Relationship> planned = NotesSlidePartMapper.PlanRelationships(
            [],
            PartName.Parse(Notes1),
            PartName.Parse(Slide1),
            PartName.Parse(NotesMaster1));

        AssertSequence(
            planned.Select(r => r.Id + " " + r.Type + " " + r.ResolvedTarget),
            "rId1 " + Odr + "notesMaster " + NotesMaster1,
            "rId2 " + Odr + "slide " + Slide1);
    }

    // ---- slides not listed (PS2119) ----------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void FindUnlistedSlides_SlideRelatedButNotListed_ReportsPS2119()
    {
        using Outcome outcome = Open(Sld(string.Empty, string.Empty), null);
        PartGraphNode presentationPart = outcome.Graph.GetNode(PartName.Parse("/ppt/presentation.xml"))!;
        PresentationPartReadResult presentation;
        using (PptxPartReader reader = outcome.Context.OpenPart(presentationPart.Part))
        {
            presentation = new PresentationPartReader(outcome.Context, outcome.Presentation, presentationPart).Read(reader);
        }

        IReadOnlyList<PartGraphNode> unlisted = SlidePartMapper.FindUnlistedSlides(outcome.Context, presentationPart, presentation);

        AssertSequence(unlisted.Select(n => n.Name.Value), Slide2);
        Assert.AreEqual(1, outcome.Sink.With("PS2119").Count);
    }

    [TestMethod]
    public void FindUnlistedSlides_WithReport_LogsTheRepair()
    {
        using Outcome outcome = Open(Sld(string.Empty, string.Empty), null);
        PartGraphNode presentationPart = outcome.Graph.GetNode(PartName.Parse("/ppt/presentation.xml"))!;
        PresentationPartReadResult presentation;
        using (PptxPartReader reader = outcome.Context.OpenPart(presentationPart.Part))
        {
            presentation = new PresentationPartReader(outcome.Context, outcome.Presentation, presentationPart).Read(reader);
        }

        var report = new LoadReportBuilder(new RepairLog(outcome.Scope.Diagnostics));
        IReadOnlyList<PartGraphNode> unlisted = SlidePartMapper.FindUnlistedSlides(outcome.Context, presentationPart, presentation, report);

        Assert.AreEqual(1, unlisted.Count);
        Assert.AreEqual(1, outcome.Sink.With("PS2119").Count);
    }

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------------------------------------

    private static string FullSlideBody =>
        "<p:cSld><p:bg><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg>" + Tree
        + "<p:custDataLst><p:tags r:id=\"rId9\"/></p:custDataLst><p:controls><p:control spid=\"_x0000_s1\" r:id=\"rId8\"/></p:controls></p:cSld>"
        + "<p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr><p:transition spd=\"slow\"/>"
        + "<p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" nodeType=\"tmRoot\"/></p:par></p:tnLst></p:timing>";

    private static string Sld(string attributes, string body)
    {
        return "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:x=\"" + X + "\" mc:Ignorable=\"x\" "
            + attributes + ">" + body + "</p:sld>";
    }

    private static string Notes(string attributes, string body)
    {
        return "<p:notes xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" " + attributes + ">" + body + "</p:notes>";
    }

    private static string CreationIdList(string value)
    {
        return "<p:extLst><p:ext uri=\"" + CreationIdUri + "\"><p14:creationId xmlns:p14=\"" + P14 + "\" val=\"" + value + "\"/></p:ext></p:extLst>";
    }

    private static Outcome ReadSlide(
        string slideXml,
        string? notesXml = null,
        string slidePart = Slide1,
        bool useFallback = false,
        bool withReport = false,
        PageReadOptions? options = null)
    {
        Outcome outcome = Open(slideXml, notesXml, slidePart);
        try
        {
            LoadReportBuilder? report = withReport ? new LoadReportBuilder(new RepairLog(outcome.Scope.Diagnostics)) : null;
            var slide = new Slide(outcome.Presentation);
            PartGraphNode? fallback = useFallback ? outcome.Graph.GetNode(PartName.Parse(Layout1)) : null;
            using PptxPartReader reader = outcome.Context.OpenPart(outcome.SlidePart.Part);
            outcome.Slide = slide;
            outcome.Report = report;
            outcome.Result = SlidePartMapper.Read(outcome.Context, reader, slide, outcome.SlidePart, fallback, (options ?? PageReadOptions.Default) with { Report = report });
            return outcome;
        }
        catch
        {
            outcome.Dispose();
            throw;
        }
    }

    private static Outcome Open(string slideXml, string? notesXml, string slidePart = Slide1)
    {
        return new Outcome(Package(slideXml, notesXml ?? Notes(string.Empty, "<p:cSld>" + Tree + "</p:cSld>"), slidePart), slidePart);
    }

    // The presentation lists slide 1 only and relates to slides 1 and 2, the master and the notes master; slide 1 relates to layout 1 and to notes slide 1,
    // which relates to the notes master and back to slide 1; slide 2 has no relationships. The XML under test is put in slidePart.
    private static OpcBuilder Package(string slideXml, string notesXml, string slidePart)
    {
        string minimalSlide = Sld(string.Empty, "<p:cSld>" + Tree + "</p:cSld>");
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        var presentation = new BuilderPart(
            "/ppt/presentation.xml",
            Pml + "presentation.main+xml",
            "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst>"
            + "<p:sldIdLst><p:sldId id=\"256\" r:id=\"rId2\"/></p:sldIdLst><p:sldSz cx=\"12192000\" cy=\"6858000\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/></p:presentation>");
        presentation.AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml", id: "rId1");
        presentation.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId2");
        presentation.AddRelationship(Odr + "slide", "slides/slide2.xml", id: "rId3");
        presentation.AddRelationship(Odr + "notesMaster", "notesMasters/notesMaster1.xml", id: "rId4");
        builder.AddPart(presentation);

        var master = new BuilderPart("/ppt/slideMasters/slideMaster1.xml", Pml + "slideMaster+xml", "<x/>");
        master.AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml", id: "rId1");
        builder.AddPart(master);
        var layout = new BuilderPart(Layout1, Pml + "slideLayout+xml", "<x/>");
        layout.AddRelationship(Odr + "slideMaster", "../slideMasters/slideMaster1.xml", id: "rId1");
        builder.AddPart(layout);

        var slide1 = new BuilderPart(Slide1, Pml + "slide+xml", slidePart == Slide1 ? slideXml : minimalSlide);
        slide1.AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml", id: "rId1");
        slide1.AddRelationship(Odr + "notesSlide", "../notesSlides/notesSlide1.xml", id: "rId2");
        builder.AddPart(slide1);
        builder.AddPart(new BuilderPart(Slide2, Pml + "slide+xml", slidePart == Slide2 ? slideXml : minimalSlide));

        var notes = new BuilderPart(Notes1, Pml + "notesSlide+xml", notesXml);
        notes.AddRelationship(Odr + "notesMaster", "../notesMasters/notesMaster1.xml", id: "rId1");
        notes.AddRelationship(Odr + "slide", "../slides/slide1.xml", id: "rId2");
        builder.AddPart(notes);
        builder.AddPart(new BuilderPart(NotesMaster1, Pml + "notesMaster+xml", "<x/>"));
        return builder;
    }

    private static XElement WriteSlide(Slide slide, PagePartLayout? layout, PptxElementHandlerTable? handlers = null)
    {
        return XElement.Parse(WriteSlideText(slide, layout, handlers));
    }

    private static string WriteSlideText(Slide slide, PagePartLayout? layout, PptxElementHandlerTable? handlers = null)
    {
        return Write(stream => SlidePartMapper.Write(slide, stream, NewScope(), Slide1, new PageWriteOptions { Layout = layout, Handlers = handlers }));
    }

    private static XElement WriteNotes(NotesSlide notes, PagePartLayout? layout)
    {
        return XElement.Parse(Write(stream => NotesSlidePartMapper.Write(notes, stream, NewScope(), Notes1, new PageWriteOptions { Layout = layout })));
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

        public Outcome(OpcBuilder builder, string slidePart)
        {
            _source = new MemoryStream(builder.Build());
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
            Graph = PartGraph.Build(Package, Scope);
            SlidePart = Graph.GetNode(PartName.Parse(slidePart))!;
            Context = new PptxReadContext(Scope);
            Presentation = new Presentation();
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public PartGraph Graph { get; }

        public PartGraphNode SlidePart { get; }

        public PptxReadContext Context { get; }

        public Presentation Presentation { get; }

        public Slide Slide { get; set; } = null!;

        public SlidePartReadResult Result { get; set; } = null!;

        public LoadReportBuilder? Report { get; set; }

        public (NotesSlide Notes, NotesSlidePartReadResult Result) ReadNotes()
        {
            PartGraphNode part = Graph.GetNode(PartName.Parse(Notes1))!;
            var notes = new NotesSlide(Presentation);
            using PptxPartReader reader = Context.OpenPart(part.Part);
            NotesSlidePartReadResult result = NotesSlidePartMapper.Read(Context, reader, notes, part);
            return (notes, result);
        }

        public void Dispose()
        {
            Package.Dispose();
            Scope.Dispose();
            _source.Dispose();
        }
    }
}
