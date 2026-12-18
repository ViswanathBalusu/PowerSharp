// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the section list of the presentation part (<see cref="SectionListMapper"/>, T07.03.04, SR-DOM-012, FR-DOM-141, spec 07 section 6.5): the
/// <c>p14:sectionLst</c> extension is read into the sections of the presentation and written back with braced upper-case GUIDs, a presentation without sections writes
/// no extension, a save of selected slides writes the sections trimmed to them, and each repair of section 6.5 (unknown slide IDs, a slide listed twice, unlisted slides,
/// sections whose slides are not contiguous) leaves the sections as the runs of the slide order and reports PS0705. The documents are written by hand from [MS-PPTX] 2.2.5; the
/// expected runs are worked out by hand from each document, with the slides 256, 257, 258 and 259 in this order.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-012")]
[Requirement("FR-DOM-141")]
public sealed class SectionListMapperTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string Odr = R + "/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string PresentationPart = "/ppt/presentation.xml";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";
    private const string SectionUri = "{521415D9-36F7-43E2-AB2F-B90AF26B5E84}";

    private const string IdIntro = "{0A1B2C3D-4E5F-4A6B-8C7D-9E0F1A2B3C4D}";
    private const string IdBody = "{F0E1D2C3-B4A5-4968-8776-655443322110}";
    private const string IdEnd = "{11111111-2222-4333-8444-555555555555}";

    private static readonly Guid s_seed = new("6e2b8c14-91d3-4f07-a5c8-0d4b7e3f9a62");

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_ASectionList_MakesTheSectionsWithNamesIdsAndRunsInDocumentOrder()
    {
        using var loaded = Loaded.From(
            Section("Intro", IdIntro, 256, 257) + Section("Body", IdBody, 258) + Section("End", IdEnd, 259));

        SectionCollection sections = loaded.Presentation.Sections;
        Assert.AreEqual("Intro[256,257] Body[258] End[259]", Runs(loaded.Presentation));
        Assert.AreEqual(new Guid("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d"), sections[0].Id);
        Assert.AreEqual(new Guid("f0e1d2c3-b4a5-4968-8776-655443322110"), sections[1].Id);
        Assert.AreEqual(new Guid("11111111-2222-4333-8444-555555555555"), sections[2].Id);
        Assert.AreEqual("1,2,3", string.Join(",", sections.Select(static s => s.RefNumber.ToString(CultureInfo.InvariantCulture))));
        Assert.AreSame(sections[1], loaded.Presentation.Slides[2].Section);
        Assert.AreSame(sections[0], loaded.Presentation.Slides[0].Section);
        Assert.IsTrue(sections.Index.IsConsistent(4));
        loaded.Sink.AssertNone(DiagnosticSeverity.Warning);
        Assert.IsFalse(loaded.Presentation.Settings.HasPreserved);
    }

    [TestMethod]
    public void Read_ASectionList_IsNotAChangeOfThePresentation()
    {
        using var without = Loaded.From(null);
        using var with = Loaded.From(Section("Intro", IdIntro, 256, 257, 258, 259));

        Assert.AreEqual(without.Presentation.Version, with.Presentation.Version);
        Assert.AreEqual(1, with.Presentation.Sections.Count);
    }

    [TestMethod]
    public void Read_AFileWithoutTheExtension_HasNoSections()
    {
        using var loaded = Loaded.From(null);

        Assert.IsNull(loaded.Presentation.SectionsOrNull);
        Assert.AreEqual(0, loaded.Presentation.Sections.Count);
        Assert.IsNull(loaded.Presentation.Slides[0].Section);
        loaded.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    [DataRow("{521415d9-36f7-43e2-ab2f-b90af26b5e84}")]
    [DataRow("521415D9-36F7-43E2-AB2F-B90AF26B5E84")]
    public void Read_TheUriIsMatchedIgnoringCaseAndBraces_AndWrittenAsRead(string uri)
    {
        using var loaded = Loaded.From(Section("A", IdIntro, 256, 257, 258, 259), uri: uri);
        string xml = loaded.Write();

        Assert.AreEqual("A[256,257,258,259]", Runs(loaded.Presentation));
        StringAssert.Contains(xml, "<p:ext uri=\"" + uri + "\"><p14:sectionLst>");
    }

    [TestMethod]
    public void Read_AnEmptySectionList_HasNoSections()
    {
        using var loaded = Loaded.From(string.Empty);

        Assert.AreEqual(0, loaded.Presentation.Sections.Count);
        loaded.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_EmptySections_HoldNoSlidesAndNeedNoRepair()
    {
        // The first section is empty before the slides, the second has an empty slide ID list, the last has none at all.
        using var loaded = Loaded.From(
            Section("Pre", IdIntro) + Section("Main", IdBody, 256, 257, 258, 259) + "<p14:section name=\"Tail\" id=\"" + IdEnd + "\"/>");

        Assert.AreEqual("Pre[] Main[256,257,258,259] Tail[]", Runs(loaded.Presentation));
        Assert.IsTrue(loaded.Presentation.Sections.Index.IsConsistent(4));
        loaded.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_SectionsOfAPresentationWithoutSlides_AreKeptEmpty()
    {
        using var loaded = Loaded.From(Section("One", IdIntro) + Section("Two", IdBody), slides: []);

        Assert.AreEqual("One[] Two[]", Runs(loaded.Presentation));
        loaded.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_NamesAreTakenAsTheyAre_AndAnUnbracedLowerCaseGuidIsAccepted()
    {
        using var loaded = Loaded.From(
            "<p14:section name=\"A &amp; B _x0041_ \u00e4\" id=\"0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d\"><p14:sldIdLst><p14:sldId id=\"256\"/><p14:sldId id=\"257\"/><p14:sldId id=\"258\"/>"
            + "<p14:sldId id=\"259\"/></p14:sldIdLst></p14:section>");

        Assert.AreEqual("A & B _x0041_ \u00e4", loaded.Presentation.Sections[0].Name);
        Assert.AreEqual(new Guid("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d"), loaded.Presentation.Sections[0].Id);
        loaded.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_UnknownContentInTheList_IsLeftOutAndTheOtherExtensionsArePreserved()
    {
        string unknown = "<p:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"><x:future xmlns:x=\"urn:test:x\"/></p:ext>";
        using var loaded = Loaded.From(
            "<p14:future/>" + Section("Only", IdIntro, 256, 257, 258, 259) + "<p14:section name=\"Odd\" id=\"" + IdBody + "\" p14:other=\"1\"><p14:more/></p14:section>",
            extraExtension: unknown);

        Assert.AreEqual("Only[256,257,258,259] Odd[]", Runs(loaded.Presentation));
        loaded.Sink.AssertNone(DiagnosticSeverity.Warning);

        // The extension of the other URI went to the preserved content, the section list did not.
        Assert.AreEqual(1, loaded.Presentation.Settings.Preserved.Count);
    }

    [TestMethod]
    public void Read_MoreSectionsThanTheLimit_FailsTheLoad()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxSections = 2 };

        Assert.ThrowsExactly<ResourceLimitExceededException>(() =>
        {
            using var unused = Loaded.From(Section("A", IdIntro, 256, 257) + Section("B", IdBody, 258) + Section("C", IdEnd, 259), limits: limits);
        });
    }

    // ---- load repair (spec 07 section 6.5, PS0705) --------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("A:256,257|B:258,259", "A[256,257] B[258,259]", false, DisplayName = "consistent lists are not repaired")]
    [DataRow("A:|B:256,257|C:258,259", "A[] B[256,257] C[258,259]", false, DisplayName = "empty sections in front are not a repair")]
    [DataRow("A:256,999,257|B:258,259", "A[256,257] B[258,259]", true, DisplayName = "unknown slide IDs are dropped")]
    [DataRow("A:256,257,258|B:258,259", "A[256,257,258] B[259]", true, DisplayName = "a slide listed in two sections keeps the first")]
    [DataRow("A:256,256|B:257,258,259", "A[256] B[257,258,259]", true, DisplayName = "a slide listed twice in one section stays once")]
    [DataRow("A:256|B:258", "A[256,257] B[258,259]", true, DisplayName = "unlisted slides join the section of their predecessor")]
    [DataRow("A:257,258|B:259", "A[256,257,258] B[259]", true, DisplayName = "an unlisted first slide joins the first section")]
    [DataRow("A:|B:", "A[256,257,258,259] B[]", true, DisplayName = "no listed slide puts every slide in the first section")]
    [DataRow("A:256,258|B:257,259", "A[256] B[257,258,259]", true, DisplayName = "non-contiguous slides join the section of their predecessor")]
    [DataRow("A:256,258|B:|C:257,259", "A[256] B[] C[257,258,259]", true, DisplayName = "non-contiguous with an empty section between")]
    [DataRow("X:258,259|Y:256,257", "X[] Y[256,257,258,259]", true, DisplayName = "sections in another order than their slides")]
    [DataRow("A:256,500|B:256,258", "A[256,257] B[258,259]", true, DisplayName = "unknown, repeated and unlisted together")]
    public void Read_InconsistentLists_AreRepairedToTheRunsOfTheSlideOrder(string spec, string expectedRuns, bool repaired)
    {
        using var loaded = Loaded.From(SectionsOf(spec));

        Assert.AreEqual(expectedRuns, Runs(loaded.Presentation));
        Assert.IsTrue(loaded.Presentation.Sections.Index.IsConsistent(4));
        Assert.AreEqual("256,257,258,259", string.Join(",", loaded.Presentation.Slides.Select(static s => s.Id)), "The slide order is never changed.");
        Assert.AreEqual(repaired ? 1 : 0, loaded.Sink.With("PS0705").Count);
        loaded.Sink.AssertNone("PS0510");
        loaded.Sink.AssertNone("PS0511");
    }

    [TestMethod]
    public void Read_ARepairedList_ReportsPS0705OncePerPartAtTheList()
    {
        using var loaded = Loaded.From(SectionsOf("A:256,999|B:256,998|C:"));

        Assert.AreEqual(1, loaded.Sink.With("PS0705").Count);
        Diagnostic diagnostic = loaded.Sink.Only("PS0705");
        Assert.AreEqual(PresentationPart, diagnostic.Location?.PartName);
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual("A[256,257,258,259] B[] C[]", Runs(loaded.Presentation));
    }

    [TestMethod]
    public void Read_ASlideWhoseIdWasRepaired_IsNotTheSlideTheOldIdNames()
    {
        // The second slide repeats 256 and gets the next ID, 260 (PS0701). The list names 260, which no slide of the file had: it is dropped, and the slide joins the
        // section of its predecessor.
        using var loaded = Loaded.From(Section("A", IdIntro, 256, 260) + Section("B", IdBody, 258, 259), slides: [256, 256, 258, 259]);

        Assert.AreEqual("256,260,258,259", string.Join(",", loaded.Presentation.Slides.Select(static s => s.Id)));
        Assert.AreEqual("A[256,260] B[258,259]", Runs(loaded.Presentation));
        Assert.AreEqual(1, loaded.Sink.With("PS0701").Count);
        Assert.AreEqual(1, loaded.Sink.With("PS0705").Count);
    }

    [TestMethod]
    public void Read_ASlideIdWithoutValue_IsDroppedWithPS0410AndPS0705()
    {
        using var loaded = Loaded.From(
            "<p14:section name=\"A\" id=\"" + IdIntro + "\"><p14:sldIdLst><p14:sldId/><p14:sldId id=\"256\"/><p14:sldId id=\"257\"/><p14:sldId id=\"258\"/><p14:sldId id=\"259\"/></p14:sldIdLst></p14:section>");

        Assert.AreEqual("A[256,257,258,259]", Runs(loaded.Presentation));
        Assert.AreEqual(1, loaded.Sink.With("PS0410").Count);
        Assert.AreEqual(1, loaded.Sink.With("PS0705").Count);
    }

    [TestMethod]
    public void Read_AGuidOfAnotherSection_IsReplacedWithPS0705AndTheFirstKeepsIt()
    {
        using var loaded = Loaded.From(Section("First", IdIntro, 256, 257) + Section("Second", IdIntro, 258, 259));

        SectionCollection sections = loaded.Presentation.Sections;
        Assert.AreEqual(new Guid("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d"), sections[0].Id);
        Assert.AreNotEqual(Guid.Empty, sections[1].Id);
        Assert.AreNotEqual(sections[0].Id, sections[1].Id);
        Assert.AreEqual("First[256,257] Second[258,259]", Runs(loaded.Presentation));
        Assert.AreEqual(1, loaded.Sink.With("PS0705").Count);
    }

    [TestMethod]
    public void Read_AnEmptyGuid_IsReplacedWithPS0705()
    {
        using var loaded = Loaded.From(Section("Only", "{00000000-0000-0000-0000-000000000000}", 256, 257, 258, 259));

        Assert.AreNotEqual(Guid.Empty, loaded.Presentation.Sections[0].Id);
        Assert.AreEqual(1, loaded.Sink.With("PS0705").Count);
    }

    [TestMethod]
    [DataRow("id=\"not-a-guid\"", "PS0415")]
    [DataRow("", "PS0410")]
    public void Read_AMissingOrInvalidGuid_IsReportedByTheValueReaderAndGetsANewOne(string attribute, string code)
    {
        using var loaded = Loaded.From(
            "<p14:section name=\"A\" " + attribute + "><p14:sldIdLst><p14:sldId id=\"256\"/><p14:sldId id=\"257\"/><p14:sldId id=\"258\"/><p14:sldId id=\"259\"/></p14:sldIdLst></p14:section>");

        Assert.AreNotEqual(Guid.Empty, loaded.Presentation.Sections[0].Id);
        Assert.AreEqual(1, loaded.Sink.With(code).Count);
        loaded.Sink.AssertNone("PS0705");
    }

    [TestMethod]
    public void Read_ASectionWithoutAName_IsReportedAndNamedEmpty()
    {
        using var loaded = Loaded.From("<p14:section id=\"" + IdIntro + "\"><p14:sldIdLst><p14:sldId id=\"256\"/><p14:sldId id=\"257\"/><p14:sldId id=\"258\"/><p14:sldId id=\"259\"/></p14:sldIdLst></p14:section>");

        Assert.AreEqual(string.Empty, loaded.Presentation.Sections[0].Name);
        Assert.AreEqual(1, loaded.Sink.With("PS0410").Count);
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_TheSectionList_IsWrittenWithBracedUpperCaseGuidsAndReadBack()
    {
        // The GUIDs of the file are lower case and unbraced or braced; they are written braced and upper case, the ID list of an empty section is written empty.
        using var first = Loaded.From(
            Section("Intro", "{0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d}", 256, 257) + Section("Body", "f0e1d2c3-b4a5-4968-8776-655443322110", 258, 259)
            + Section("End", IdEnd));
        string xml = first.Write();

        StringAssert.Contains(xml, "xmlns:p14=\"" + P14 + "\"");
        StringAssert.Contains(
            xml,
            "<p:ext uri=\"{521415D9-36F7-43E2-AB2F-B90AF26B5E84}\"><p14:sectionLst>"
            + "<p14:section name=\"Intro\" id=\"" + IdIntro + "\"><p14:sldIdLst><p14:sldId id=\"256\" /><p14:sldId id=\"257\" /></p14:sldIdLst></p14:section>"
            + "<p14:section name=\"Body\" id=\"" + IdBody + "\"><p14:sldIdLst><p14:sldId id=\"258\" /><p14:sldId id=\"259\" /></p14:sldIdLst></p14:section>"
            + "<p14:section name=\"End\" id=\"" + IdEnd + "\"><p14:sldIdLst /></p14:section>"
            + "</p14:sectionLst></p:ext>");

        using var again = Loaded.FromXml(xml);
        Assert.AreEqual("Intro[256,257] Body[258,259] End[]", Runs(again.Presentation));
        Assert.AreEqual(first.Presentation.Sections[0].Id, again.Presentation.Sections[0].Id);
        Assert.AreEqual(first.Presentation.Sections[1].Id, again.Presentation.Sections[1].Id);
        Assert.AreEqual(first.Presentation.Sections[2].Id, again.Presentation.Sections[2].Id);
        again.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void RoundTrip_ARepairedList_IsWrittenAsTheRepairedSections()
    {
        using var first = Loaded.From(SectionsOf("A:256,999|B:258"));
        string xml = first.Write();

        // 257 joined A, 259 joined B.
        Assert.AreEqual("A:256,257|B:258,259", Describe(xml));
        using var again = Loaded.FromXml(xml);
        again.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Write_APresentationWithoutSections_WritesNoExtension()
    {
        using var loaded = Loaded.From(null);
        string xml = loaded.Write();

        Assert.IsFalse(xml.Contains("extLst", StringComparison.Ordinal), xml);
        Assert.IsFalse(xml.Contains("p14", StringComparison.Ordinal), xml);
    }

    [TestMethod]
    public void Write_AfterTheSectionsWereRemoved_DropsTheExtensionTheFileHad()
    {
        using var loaded = Loaded.From(Section("A", IdIntro, 256, 257) + Section("B", IdBody, 258, 259));
        loaded.Presentation.Sections.Clear();
        string xml = loaded.Write();

        Assert.IsFalse(xml.Contains("p14", StringComparison.Ordinal), xml);
        Assert.IsFalse(xml.Contains("extLst", StringComparison.Ordinal), xml);
    }

    [TestMethod]
    public void Write_TheExtensionKeepsItsPlaceAmongTheOtherExtensionsOfTheFile()
    {
        string unknown = "<p:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"><x:future xmlns:x=\"urn:test:x\"/></p:ext>";
        using var first = Loaded.From(Section("A", IdIntro, 256, 257, 258, 259), extraExtension: unknown, extraFirst: true);
        string xml = first.Write();

        XElement list = XElement.Parse(xml[Declaration.Length..]).Element(XName.Get("extLst", P))!;
        string[] uris = list.Elements().Select(static e => (string)e.Attribute("uri")!).ToArray();
        Assert.AreEqual("{AAAAAAAA-0000-0000-0000-000000000001}|" + SectionUri, string.Join("|", uris));
    }

    [TestMethod]
    public void Write_ANewPresentation_WritesTheSectionsWithTheirDeterministicGuids()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        Slide[] slides = AddSlides(presentation, 4);
        _ = presentation.Sections.Add("Opening", slides[0]);
        _ = presentation.Sections.Add("Closing", slides[2]);

        string xml = WriteNew(presentation, subset: null);

        string opening = Braced(presentation.Sections[0].Id);
        string closing = Braced(presentation.Sections[1].Id);
        Assert.AreEqual(
            "Opening:" + opening + ":" + slides[0].Id + "," + slides[1].Id + "|Closing:" + closing + ":" + slides[2].Id + "," + slides[3].Id,
            DescribeWithIds(xml));
        StringAssert.Contains(xml, "<p14:section name=\"Opening\" id=\"" + opening + "\">");
        Assert.AreEqual(opening.ToUpperInvariant(), opening);
    }

    [TestMethod]
    public void Write_ASaveOfSelectedSlides_WritesTheSectionsTrimmedToThem()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        Slide[] slides = AddSlides(presentation, 4);
        _ = presentation.Sections.Add("A", slides[0]);
        _ = presentation.Sections.Add("B", slides[2]);
        _ = presentation.Sections.Add("C", slides[3]);

        // B has only the slide that is left out: it is not written; A and C keep their slide.
        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, [slides[0], slides[3]]);
        string xml = WriteNew(presentation, plan);

        Assert.AreEqual(
            "A:" + Braced(presentation.Sections[0].Id) + ":" + slides[0].Id + "|C:" + Braced(presentation.Sections[2].Id) + ":" + slides[3].Id,
            DescribeWithIds(xml));
        Assert.AreEqual(3, presentation.Sections.Count, "The presentation keeps its sections.");
    }

    [TestMethod]
    public void Write_ASaveOfSlidesOfNoSection_WritesNoExtension()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        Slide[] slides = AddSlides(presentation, 2);
        _ = presentation.Sections.Add("A", slides[0]);
        _ = presentation.Sections.Add("B", slides[1]);

        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, []);
        string xml = WriteNew(presentation, plan);

        Assert.IsFalse(xml.Contains("p14", StringComparison.Ordinal), xml);
    }

    [TestMethod]
    public void Write_AnExplicitList_WritesThoseSectionsWithThoseSlides()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        Slide[] slides = AddSlides(presentation, 3);
        _ = presentation.Sections.Add("First", slides[0]);
        _ = presentation.Sections.Add("Second", slides[1]);
        ImmutableArray<PlannedSection> planned =
        [
            new PlannedSection(presentation.Sections[1], [slides[2]]),
            new PlannedSection(presentation.Sections[0], []),
        ];

        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PresentationPart))
        {
            var emitter = new PowerSharp.Formats.Pptx.Preservation.PreservedXmlEmitter(scope);
            emitter.StartRoot(writer, "ext", new NamespaceOrder("p14", P14));
            SectionListMapper.Write(writer, planned);
            writer.EndElement();
            writer.Complete();
        }

        string xml = Encoding.UTF8.GetString(stream.ToArray());
        var root = XElement.Parse(xml[Declaration.Length..]);
        XNamespace p14 = P14;
        XElement[] written = root.Element(p14 + "sectionLst")!.Elements(p14 + "section").ToArray();
        Assert.AreEqual(2, written.Length);
        Assert.AreEqual("Second", (string?)written[0].Attribute("name"));
        Assert.AreEqual(Braced(presentation.Sections[1].Id), (string?)written[0].Attribute("id"));
        Assert.AreEqual(slides[2].Id.ToString(CultureInfo.InvariantCulture), (string?)written[0].Element(p14 + "sldIdLst")!.Element(p14 + "sldId")!.Attribute("id"));
        Assert.AreEqual("First", (string?)written[1].Attribute("name"));
        Assert.IsFalse(written[1].Element(p14 + "sldIdLst")!.HasElements);
    }

    [TestMethod]
    public void Write_AnEmptyExplicitList_WritesNothing()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PresentationPart))
        {
            var emitter = new PowerSharp.Formats.Pptx.Preservation.PreservedXmlEmitter(scope);
            emitter.StartRoot(writer, "ext", new NamespaceOrder("p14", P14));
            SectionListMapper.Write(writer, ImmutableArray<PlannedSection>.Empty);
            writer.EndElement();
            writer.Complete();
        }

        Assert.IsFalse(Encoding.UTF8.GetString(stream.ToArray()).Contains("sectionLst", StringComparison.Ordinal));
    }

    [TestMethod]
    public void HasSections_IsTrueForAPresentationOrPlanWithSections_AndFalseForOtherOwners()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        Slide[] slides = AddSlides(presentation, 2);

        Assert.IsFalse(SectionListMapper.HasSections(presentation));
        Assert.IsFalse(SectionListMapper.HasSections(slides[0]));
        Assert.IsTrue(SectionListMapper.PlanAll(presentation).IsEmpty);

        _ = presentation.Sections.Add("A", slides[0]);
        Assert.IsTrue(SectionListMapper.HasSections(presentation));
        Assert.IsTrue(SectionListMapper.HasSections(SlideSubsetPlanner.Plan(presentation, null)));
        Assert.IsFalse(SectionListMapper.HasSections(SlideSubsetPlanner.Plan(presentation, [])));
        Assert.AreEqual(1, SectionListMapper.PlanAll(presentation).Length);
        Assert.AreEqual(2, SectionListMapper.PlanAll(presentation)[0].Slides.Length);
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------

    private static string Braced(Guid id)
    {
        return "{" + id.ToString("D", CultureInfo.InvariantCulture).ToUpperInvariant() + "}";
    }

    // One p14:section with the slide IDs given.
    private static string Section(string name, string id, params uint[] slideIds)
    {
        var xml = new StringBuilder();
        _ = xml.Append("<p14:section name=\"").Append(name).Append("\" id=\"").Append(id).Append("\">");
        if (slideIds.Length == 0)
        {
            _ = xml.Append("<p14:sldIdLst/>");
        }
        else
        {
            _ = xml.Append("<p14:sldIdLst>");
            foreach (uint slideId in slideIds)
            {
                _ = xml.Append("<p14:sldId id=\"").Append(slideId.ToString(CultureInfo.InvariantCulture)).Append("\"/>");
            }

            _ = xml.Append("</p14:sldIdLst>");
        }

        return xml.Append("</p14:section>").ToString();
    }

    // "A:256,257|B:258" as the section elements: each section gets the GUID {00000000-0000-4000-8000-0000000000nn} for its position.
    private static string SectionsOf(string spec)
    {
        string[] sections = spec.Split('|');
        var xml = new StringBuilder();
        for (int i = 0; i < sections.Length; i++)
        {
            int colon = sections[i].IndexOf(':', StringComparison.Ordinal);
            string ids = sections[i][(colon + 1)..];
            uint[] slideIds = ids.Length == 0 ? [] : ids.Split(',').Select(static id => uint.Parse(id, CultureInfo.InvariantCulture)).ToArray();
            string guid = "{00000000-0000-4000-8000-0000000000" + (i + 1).ToString("X2", CultureInfo.InvariantCulture) + "}";
            _ = xml.Append(Section(sections[i][..colon], guid, slideIds));
        }

        return xml.ToString();
    }

    // "Intro[256,257] Body[258]": the sections in order with the IDs of their slides.
    private static string Runs(Presentation presentation)
    {
        return string.Join(
            " ",
            presentation.Sections.Select(static s => s.Name + "[" + string.Join(",", s.Slides.Select(static slide => slide.Id.ToString(CultureInfo.InvariantCulture))) + "]"));
    }

    // "A:256,257|B:258,259" from the section list of a written part.
    private static string Describe(string xml)
    {
        return string.Join(
            "|",
            SectionElements(xml).Select(static s => (string)s.Attribute("name")! + ":" + string.Join(",", SlideIds(s))));
    }

    // "A:{GUID}:256,257|B:{GUID}:258" from the section list of a written part.
    private static string DescribeWithIds(string xml)
    {
        return string.Join(
            "|",
            SectionElements(xml).Select(static s => (string)s.Attribute("name")! + ":" + (string)s.Attribute("id")! + ":" + string.Join(",", SlideIds(s))));
    }

    private static IEnumerable<XElement> SectionElements(string xml)
    {
        XNamespace p14 = P14;
        XElement? extension = XElement.Parse(xml[Declaration.Length..]).Element(XName.Get("extLst", P))?.Elements().FirstOrDefault(static e => (string?)e.Attribute("uri") == SectionUri);
        return extension?.Element(p14 + "sectionLst")?.Elements(p14 + "section") ?? [];
    }

    private static IEnumerable<string> SlideIds(XElement section)
    {
        XNamespace p14 = P14;
        return section.Element(p14 + "sldIdLst")!.Elements(p14 + "sldId").Select(static e => (string)e.Attribute("id")!);
    }

    private static Slide[] AddSlides(Presentation presentation, int count)
    {
        var slides = new Slide[count];
        for (int i = 0; i < count; i++)
        {
            var slide = new Slide(presentation);
            _ = presentation.PageIds.AssignNewId(slide);
            presentation.Slides.AttachLast(slide);
            slides[i] = slide;
        }

        return slides;
    }

    // Writes a presentation made in memory, whose slides are the parts /ppt/slides/slideN.xml, with the plan of a save of selected slides or of every slide.
    private static string WriteNew(Presentation presentation, SlideSubsetPlan? subset)
    {
        var parts = new Dictionary<SlideBase, PartName>(ReferenceEqualityComparer.Instance);
        int number = 1;
        foreach (Slide slide in presentation.Slides)
        {
            parts[slide] = PartName.Parse("/ppt/slides/slide" + number.ToString(CultureInfo.InvariantCulture) + ".xml");
            number++;
        }

        PresentationPartRelationships plan = PresentationPartWriter.PlanRelationships(presentation, PartName.Parse(PresentationPart), [], page => parts[page], subset: subset);
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var output = new MemoryStream();
        new PresentationPartWriter(presentation, plan, OoxmlConformance.Transitional, subset: subset).Write(output, scope);
        sink.AssertNone(DiagnosticSeverity.Warning);
        return Encoding.UTF8.GetString(output.ToArray());
    }

    // One read of a presentation part with four slides (the IDs of the file in list order, 256 to 259 by default) and the extension list given.
    private sealed class Loaded : IDisposable
    {
        private readonly MemoryStream _source;
        private readonly OpcPackage _package;
        private readonly OperationScope _scope;
        private readonly PartGraphNode _node;
        private readonly PresentationPartReadResult _result;

        private Loaded(string presentationXml, ResourceLimits limits)
        {
            _source = new MemoryStream(PackageOf(presentationXml).Build());
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(limits, new DiagnosticsReporter(Sink));
            _package = OpcPackage.Open(_source, PackageReadOptions.Default, _scope);
            _node = PartGraph.Build(_package, _scope).GetNode(PartName.Parse(PresentationPart))!;
            Presentation = new Presentation();
            var context = new PptxReadContext(_scope);
            using PptxPartReader reader = context.OpenPart(_node.Part);
            _result = new PresentationPartReader(context, Presentation, _node).Read(reader);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public Presentation Presentation { get; }

        // sections is the content of p14:sectionLst, or null for a part without the extension.
        public static Loaded From(string? sections, uint[]? slides = null, ResourceLimits? limits = null, string? extraExtension = null, bool extraFirst = false, string uri = SectionUri)
        {
            var xml = new StringBuilder();
            _ = xml.Append("<p:presentation xmlns:p=\"").Append(P).Append("\" xmlns:a=\"").Append(A).Append("\" xmlns:r=\"").Append(R).Append("\">");
            _ = xml.Append("<p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst><p:sldIdLst>");
            uint[] ids = slides ?? [256, 257, 258, 259];
            for (int i = 0; i < ids.Length; i++)
            {
                _ = xml.Append("<p:sldId id=\"").Append(ids[i].ToString(CultureInfo.InvariantCulture)).Append("\" r:id=\"rId").Append((5 + i).ToString(CultureInfo.InvariantCulture)).Append("\"/>");
            }

            _ = xml.Append("</p:sldIdLst><p:sldSz cx=\"12192000\" cy=\"6858000\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/>");
            if (sections is not null || extraExtension is not null)
            {
                string list = sections is null
                    ? string.Empty
                    : "<p:ext uri=\"" + uri + "\"><p14:sectionLst xmlns:p14=\"" + P14 + "\">" + sections + "</p14:sectionLst></p:ext>";
                _ = xml.Append("<p:extLst>").Append(extraFirst ? extraExtension + list : list + extraExtension).Append("</p:extLst>");
            }

            _ = xml.Append("</p:presentation>");
            return new Loaded(xml.ToString(), limits ?? ResourceLimits.Server);
        }

        // A read of the part that Write gave, with the relationships of the first read, which the writer kept.
        public static Loaded FromXml(string written)
        {
            return new Loaded(written[Declaration.Length..], ResourceLimits.Server);
        }

        // The part as a save with the relationships of the source writes it.
        public string Write()
        {
            var parts = new Dictionary<SlideBase, PartName>(ReferenceEqualityComparer.Instance);
            foreach (PresentationPagePart<SlideMaster> master in _result.Masters)
            {
                parts[master.Page] = master.Part.Name;
            }

            foreach (PresentationPagePart<Slide> slide in _result.Slides)
            {
                parts[slide.Page] = slide.Part.Name;
            }

            PresentationPartRelationships plan = PresentationPartWriter.PlanRelationships(
                Presentation,
                PartName.Parse(PresentationPart),
                [.. _node.Part.Relationships],
                page => parts[page]);
            var sink = new RecordingDiagnosticsSink();
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
            using var output = new MemoryStream();
            new PresentationPartWriter(Presentation, plan, OoxmlConformance.Transitional, _result.ExtensionLists).Write(output, scope);
            sink.AssertNone(DiagnosticSeverity.Warning);
            return Encoding.UTF8.GetString(output.ToArray());
        }

        public void Dispose()
        {
            Presentation.Dispose();
            _package.Dispose();
            _scope.Dispose();
            _source.Dispose();
        }

        // rId1 to a slide master, rId5 to rId8 to slides 1 to 4.
        private static OpcBuilder PackageOf(string presentationXml)
        {
            var builder = new OpcBuilder();
            builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
            var presentation = new BuilderPart(PresentationPart, Pml + "presentation.main+xml", presentationXml);
            presentation.AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml", id: "rId1");
            for (int i = 1; i <= 4; i++)
            {
                presentation.AddRelationship(Odr + "slide", "slides/slide" + i.ToString(CultureInfo.InvariantCulture) + ".xml", id: "rId" + (4 + i).ToString(CultureInfo.InvariantCulture));
            }

            builder.AddPart(presentation);
            builder.AddPart(new BuilderPart("/ppt/slideMasters/slideMaster1.xml", Pml + "slideMaster+xml", "<x/>"));
            for (int i = 1; i <= 4; i++)
            {
                builder.AddPart(new BuilderPart("/ppt/slides/slide" + i.ToString(CultureInfo.InvariantCulture) + ".xml", Pml + "slide+xml", "<x/>"));
            }

            return builder;
        }
    }
}
