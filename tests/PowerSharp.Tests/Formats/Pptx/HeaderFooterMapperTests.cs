// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of <see cref="HeaderFooterMapper"/> (T07.06.05, SR-DOM-026, FR-PPTX-133, FR-PPTX-134, FR-PPTX-136, SR-PPTX-031 to SR-PPTX-033): <c>p:hf</c> of a layout, a slide master, the
/// notes master and the handout master read into <c>HeaderFooter</c> and written back. Every page is read from one hand-written package and written again; the expected flags and
/// elements are worked out by hand from the attributes of <c>CT_HeaderFooter</c> (ECMA-376 Part 1 section 19.3.1.25: four <c>xsd:boolean</c> attributes whose default is
/// <c>true</c>) and from the child orders of the four root elements.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-026")]
[Requirement("FR-DOM-120")]
[Requirement("FR-PPTX-133")]
[Requirement("FR-PPTX-134")]
[Requirement("FR-PPTX-136")]
public sealed class HeaderFooterMapperTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string X = "urn:test:x";
    private const string Odr = R + "/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string Master1 = "/ppt/slideMasters/slideMaster1.xml";
    private const string Layout1 = "/ppt/slideLayouts/slideLayout1.xml";
    private const string NotesPart = "/ppt/notesMasters/notesMaster1.xml";
    private const string HandoutPart = "/ppt/handoutMasters/handoutMaster1.xml";
    private const string Theme1 = "/ppt/theme/theme1.xml";
    private const string Theme2 = "/ppt/theme/theme2.xml";
    private const string Theme3 = "/ppt/theme/theme3.xml";

    private const string Tree = "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree>";
    private const string ClrMap = "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>";

    private static readonly XNamespace s_p = P;

    public static IEnumerable<object[]> Kinds => [[PageKind.Layout], [PageKind.Master], [PageKind.Notes], [PageKind.Handout]];

    public enum PageKind
    {
        Layout,
        Master,
        Notes,
        Handout,
    }

    // ---- read: absent, empty and partial elements are three different values ---------------------------------------------------------------------------------------

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Read_NoElement_FlagsAreNullAndNoElementIsWritten(PageKind kind)
    {
        using Loaded loaded = Load(kind, string.Empty);

        Assert.IsNull(loaded.Flags);
        Assert.IsNull(loaded.WriteXml().Element(s_p + "hf"));
        loaded.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Read_EmptyElement_EveryItemIsOnAndTheElementIsWrittenEmpty(PageKind kind)
    {
        using Loaded loaded = Load(kind, "<p:hf/>");

        Assert.AreEqual(new HeaderFooterFlags(), loaded.Flags);
        Assert.IsNotNull(loaded.Flags);
        XElement hf = loaded.WriteXml().Element(s_p + "hf")!;
        Assert.IsFalse(hf.HasAttributes);
        Assert.IsFalse(hf.HasElements);
        Assert.AreEqual(1, loaded.WriteXml().Elements(s_p + "hf").Count());
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Read_PartialElement_TheMissingAttributesKeepTheirDefaultOfTrue(PageKind kind)
    {
        using Loaded loaded = Load(kind, "<p:hf hdr=\"0\"/>");

        Assert.AreEqual(new HeaderFooterFlags(SlideNumber: true, Header: false, Footer: true, DateTime: true), loaded.Flags);
        AssertAttributes(loaded.WriteXml().Element(s_p + "hf")!, "hdr=0");
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Read_ThreeAttributesOff_OnlyTheFooterStaysOn(PageKind kind)
    {
        using Loaded loaded = Load(kind, "<p:hf sldNum=\"0\" hdr=\"0\" dt=\"0\"/>");

        Assert.AreEqual(new HeaderFooterFlags(SlideNumber: false, Header: false, Footer: true, DateTime: false), loaded.Flags);
        AssertAttributes(loaded.WriteXml().Element(s_p + "hf")!, "sldNum=0", "hdr=0", "dt=0");
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Read_AllAttributesOff_AllFourAreWrittenInSchemaOrder(PageKind kind)
    {
        // The attributes are in another order in the file; the writer uses the order of the schema.
        using Loaded loaded = Load(kind, "<p:hf dt=\"false\" ftr=\"0\" hdr=\"false\" sldNum=\"0\"/>");

        Assert.AreEqual(new HeaderFooterFlags(false, false, false, false), loaded.Flags);
        AssertAttributes(loaded.WriteXml().Element(s_p + "hf")!, "sldNum=0", "hdr=0", "ftr=0", "dt=0");
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Read_DeclaredTrueAttributes_AreWrittenBackWhileTheFlagIsUnchanged(PageKind kind)
    {
        using Loaded loaded = Load(kind, "<p:hf sldNum=\"1\" hdr=\"true\" ftr=\"1\" dt=\"0\"/>");

        Assert.AreEqual(new HeaderFooterFlags(DateTime: false), loaded.Flags);

        // The file declares them, so the program does not drop them; a true value is written as 1.
        AssertAttributes(loaded.WriteXml().Element(s_p + "hf")!, "sldNum=1", "hdr=1", "ftr=1", "dt=0");
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Read_InvalidBoolean_IsReportedAndReadsAsTheDefault(PageKind kind)
    {
        using Loaded loaded = Load(kind, "<p:hf hdr=\"maybe\" dt=\"0\"/>");

        Assert.AreEqual(new HeaderFooterFlags(DateTime: false), loaded.Flags);
        Assert.AreEqual(1, loaded.Sink.With("PS0414").Count);

        // The invalid value is not kept: the repaired attribute is the default, which is left out.
        AssertAttributes(loaded.WriteXml().Element(s_p + "hf")!, "dt=0");
    }

    // ---- not preserved twice -----------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Read_Element_IsNotAlsoPreservedAsAPayload(PageKind kind)
    {
        using Loaded loaded = Load(kind, "<p:hf hdr=\"0\"/>");

        Assert.IsFalse(loaded.Page.Preserved.Any(p => p.Kind == PreservedKind.Element && p.LocalName == "hf"));
        Assert.AreEqual(1, loaded.WriteXml().Elements(s_p + "hf").Count());
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Write_EditedFlags_ReplaceTheElementThatWasRead(PageKind kind)
    {
        using Loaded loaded = Load(kind, "<p:hf hdr=\"0\"/>");

        loaded.Flags = new HeaderFooterFlags(SlideNumber: false, Header: true, Footer: true, DateTime: true);

        XElement root = loaded.WriteXml();
        Assert.AreEqual(1, root.Elements(s_p + "hf").Count());
        AssertAttributes(root.Element(s_p + "hf")!, "sldNum=0");
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Write_EditedAttributeOnly_KeepsTheOtherDeclaredAttributes(PageKind kind)
    {
        using Loaded loaded = Load(kind, "<p:hf ftr=\"1\" dt=\"0\"/>");

        loaded.Flags = loaded.Flags! with { Header = false };

        AssertAttributes(loaded.WriteXml().Element(s_p + "hf")!, "hdr=0", "ftr=1", "dt=0");
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Write_FlagsSetToNull_DropTheElementAndWhatItHeld(PageKind kind)
    {
        using Loaded loaded = Load(kind, "<p:hf x:flag=\"1\" hdr=\"0\"><x:child/><p:extLst><p:ext uri=\"{11111111-0000-0000-0000-000000000001}\"><x:one/></p:ext></p:extLst></p:hf>");

        loaded.Flags = null;

        XElement root = loaded.WriteXml();
        Assert.IsNull(root.Element(s_p + "hf"));
        Assert.IsNull(root.Attribute(XName.Get("flag", X)), "The attribute of p:hf does not move to the root.");
        Assert.IsFalse(root.Descendants(XName.Get("one", X)).Any(), "The extension of p:hf does not move to the root list.");
    }

    // ---- new pages ---------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Write_NewPageWithoutFlags_WritesNoElement(PageKind kind)
    {
        using Loaded loaded = Load(kind, string.Empty);

        Assert.IsNull(loaded.WriteNew(null).Element(s_p + "hf"));
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Write_NewPageWithDefaultFlags_WritesAnEmptyElement(PageKind kind)
    {
        using Loaded loaded = Load(kind, string.Empty);

        XElement hf = loaded.WriteNew(new HeaderFooterFlags()).Element(s_p + "hf")!;

        Assert.IsFalse(hf.HasAttributes);
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Write_NewPage_WritesOnlyTheItemsThatAreOff(PageKind kind)
    {
        using Loaded loaded = Load(kind, string.Empty);

        AssertAttributes(loaded.WriteNew(new HeaderFooterFlags(Footer: false)).Element(s_p + "hf")!, "ftr=0");
        AssertAttributes(loaded.WriteNew(new HeaderFooterFlags(false, true, true, false)).Element(s_p + "hf")!, "sldNum=0", "dt=0");
        AssertAttributes(loaded.WriteNew(new HeaderFooterFlags(false, false, false, false)).Element(s_p + "hf")!, "sldNum=0", "hdr=0", "ftr=0", "dt=0");
    }

    // ---- what the model does not hold ----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void RoundTrip_UnknownAttributeOfTheElement_StaysOnTheElement(PageKind kind)
    {
        using Loaded loaded = Load(kind, "<p:hf x:flag=\"7\" ftr=\"0\"/>");

        XElement root = loaded.WriteXml();

        XElement hf = root.Element(s_p + "hf")!;
        Assert.AreEqual("7", (string?)hf.Attribute(XName.Get("flag", X)));
        Assert.AreEqual("0", (string?)hf.Attribute("ftr"));
        Assert.IsNull(root.Attribute(XName.Get("flag", X)), "The attribute is not copied to the root.");
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void RoundTrip_UnknownAttributeOfTheRoot_StaysOnTheRoot(PageKind kind)
    {
        using Loaded loaded = Load(kind, "<p:hf ftr=\"0\" x:own=\"1\"/>", rootAttributes: "x:flag=\"root\"");

        XElement root = loaded.WriteXml();

        Assert.AreEqual("root", (string?)root.Attribute(XName.Get("flag", X)));
        Assert.IsNull(root.Element(s_p + "hf")!.Attribute(XName.Get("flag", X)));
        Assert.AreEqual("1", (string?)root.Element(s_p + "hf")!.Attribute(XName.Get("own", X)));
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void RoundTrip_ExtensionListOfTheElement_IsWrittenInsideIt(PageKind kind)
    {
        const string HfUri = "{11111111-0000-0000-0000-000000000001}";
        const string RootUri = "{22222222-0000-0000-0000-000000000002}";
        using Loaded loaded = Load(
            kind,
            "<p:hf hdr=\"0\"><p:extLst><p:ext uri=\"" + HfUri + "\"><x:one/></p:ext></p:extLst></p:hf>",
            rootExtension: "<p:extLst><p:ext uri=\"" + RootUri + "\"><x:two/></p:ext></p:extLst>");

        XElement root = loaded.WriteXml();

        XElement hf = root.Element(s_p + "hf")!;
        AssertSequence(hf.Elements().Select(e => e.Name.LocalName), "extLst");
        AssertSequence(hf.Element(s_p + "extLst")!.Elements(s_p + "ext").Select(e => (string)e.Attribute("uri")!), HfUri);
        AssertSequence(root.Elements(s_p + "extLst").SelectMany(e => e.Elements(s_p + "ext")).Select(e => (string)e.Attribute("uri")!), RootUri);
        Assert.AreEqual("extLst", root.Elements().Last().Name.LocalName, "The list of the root stays the last child.");
        Assert.AreEqual("hf", root.Elements().Reverse().Skip(1).First().Name.LocalName);
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void RoundTrip_UnknownChildOfTheElement_IsWrittenInsideItBeforeTheExtensionList(PageKind kind)
    {
        using Loaded loaded = Load(
            kind,
            "<p:hf dt=\"0\"><x:child a=\"1\"/><p:extLst><p:ext uri=\"{11111111-0000-0000-0000-000000000001}\"><x:one/></p:ext></p:extLst></p:hf>");

        XElement hf = loaded.WriteXml().Element(s_p + "hf")!;

        AssertSequence(hf.Elements().Select(e => e.Name.LocalName), "child", "extLst");
        Assert.AreEqual("1", (string?)hf.Element(XName.Get("child", X))!.Attribute("a"));
    }

    // ---- unedited pages are written as they were read ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void RoundTrip_UneditedPage_IsByteStable(PageKind kind)
    {
        string hf = "<p:hf sldNum=\"0\" ftr=\"1\" x:flag=\"3\"><x:child/><p:extLst><p:ext uri=\"{11111111-0000-0000-0000-000000000001}\"><x:one/></p:ext></p:extLst></p:hf>";
        using Loaded loaded = Load(kind, hf);

        string first = loaded.WriteText();
        string second = loaded.WriteText();

        Assert.AreEqual(first, second);
        StringAssert.Contains(first, "<p:hf sldNum=\"0\" ftr=\"1\" x:flag=\"3\">");
        StringAssert.Contains(first, "<x:child ");
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void RoundTrip_WrittenPage_ReadsBackToTheSameFlags(PageKind kind)
    {
        using Loaded loaded = Load(kind, "<p:hf hdr=\"0\" dt=\"0\"/>");
        string written = loaded.WriteText();

        using Loaded again = Load(kind, ExtractHf(written));

        Assert.AreEqual(new HeaderFooterFlags(Header: false, DateTime: false), again.Flags);
        Assert.AreEqual(loaded.Flags, again.Flags);
    }

    // ---- the page kinds ----------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void HasElement_IsTrueForTheFourKindsOnly()
    {
        var presentation = new Presentation();

        Assert.IsTrue(HeaderFooterMapper.HasElement(new SlideLayout(presentation)));
        Assert.IsTrue(HeaderFooterMapper.HasElement(new SlideMaster(presentation)));
        Assert.IsTrue(HeaderFooterMapper.HasElement(new NotesMaster(presentation)));
        Assert.IsTrue(HeaderFooterMapper.HasElement(new HandoutMaster(presentation)));
        Assert.IsFalse(HeaderFooterMapper.HasElement(new Slide(presentation)));
        Assert.IsFalse(HeaderFooterMapper.HasElement(new NotesSlide(presentation)));
        Assert.IsNull(HeaderFooterMapper.GetFlags(new Slide(presentation)));
    }

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------------------------------------

    private static void AssertAttributes(XElement element, params string[] expected)
    {
        AssertSequence(element.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace == XNamespace.None).Select(a => a.Name.LocalName + "=" + a.Value), expected);
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] items = [.. actual];
        CollectionAssert.AreEqual(expected, items, "Expected [" + string.Join(", ", expected) + "] but was [" + string.Join(", ", items) + "].");
    }

    // The p:hf element of a written part, as text, to read it again.
    private static string ExtractHf(string written)
    {
        int start = written.IndexOf("<p:hf", StringComparison.Ordinal);
        if (start < 0)
        {
            return string.Empty;
        }

        int selfClosing = written.IndexOf("/>", start, StringComparison.Ordinal);
        int open = written.IndexOf('>', start);
        if (selfClosing >= 0 && selfClosing == open - 1)
        {
            return written[start..(selfClosing + 2)];
        }

        int end = written.IndexOf("</p:hf>", start, StringComparison.Ordinal);
        return written[start..(end + "</p:hf>".Length)];
    }

    private static Loaded Load(PageKind kind, string hf, string rootAttributes = "", string rootExtension = "")
    {
        return new Loaded(kind, hf, rootAttributes, rootExtension);
    }

    private static string Root(PageKind kind, string rootAttributes, string hf, string rootExtension)
    {
        (string name, string clrMap) = kind switch
        {
            PageKind.Layout => ("sldLayout", string.Empty),
            PageKind.Master => ("sldMaster", ClrMap),
            PageKind.Notes => ("notesMaster", ClrMap),
            _ => ("handoutMaster", ClrMap),
        };

        return "<p:" + name + " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:x=\"" + X + "\" mc:Ignorable=\"x\" "
            + rootAttributes + "><p:cSld>" + Tree + "</p:cSld>" + clrMap + hf + rootExtension + "</p:" + name + ">";
    }

    private static OpcBuilder Package(PageKind kind, string pageXml)
    {
        const string ThemeContentType = "application/vnd.openxmlformats-officedocument.theme+xml";
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        string lists = "<p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst>"
            + "<p:notesMasterIdLst><p:notesMasterId r:id=\"rId2\"/></p:notesMasterIdLst><p:handoutMasterIdLst><p:handoutMasterId r:id=\"rId3\"/></p:handoutMasterIdLst>";
        var presentation = new BuilderPart(
            "/ppt/presentation.xml",
            Pml + "presentation.main+xml",
            "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\">" + lists + "<p:sldIdLst/><p:sldSz cx=\"12192000\" cy=\"6858000\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/></p:presentation>");
        presentation.AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml", id: "rId1");
        presentation.AddRelationship(Odr + "notesMaster", "notesMasters/notesMaster1.xml", id: "rId2");
        presentation.AddRelationship(Odr + "handoutMaster", "handoutMasters/handoutMaster1.xml", id: "rId3");
        builder.AddPart(presentation);

        string plainMaster = Root(PageKind.Master, string.Empty, string.Empty, string.Empty);
        var master = new BuilderPart(Master1, Pml + "slideMaster+xml", kind == PageKind.Master ? pageXml : plainMaster);
        master.AddRelationship(Odr + "theme", "../theme/theme1.xml", id: "rId1");
        master.AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml", id: "rId2");
        builder.AddPart(master);

        var notes = new BuilderPart(NotesPart, Pml + "notesMaster+xml", kind == PageKind.Notes ? pageXml : Root(PageKind.Notes, string.Empty, string.Empty, string.Empty));
        notes.AddRelationship(Odr + "theme", "../theme/theme2.xml", id: "rId1");
        builder.AddPart(notes);

        var handout = new BuilderPart(HandoutPart, Pml + "handoutMaster+xml", kind == PageKind.Handout ? pageXml : Root(PageKind.Handout, string.Empty, string.Empty, string.Empty));
        handout.AddRelationship(Odr + "theme", "../theme/theme3.xml", id: "rId1");
        builder.AddPart(handout);

        var layout = new BuilderPart(Layout1, Pml + "slideLayout+xml", kind == PageKind.Layout ? pageXml : Root(PageKind.Layout, string.Empty, string.Empty, string.Empty));
        layout.AddRelationship(Odr + "slideMaster", "../slideMasters/slideMaster1.xml", id: "rId1");
        builder.AddPart(layout);

        foreach ((string name, string title) in new[] { (Theme1, "One"), (Theme2, "Two"), (Theme3, "Three") })
        {
            builder.AddPart(new BuilderPart(name, ThemeContentType, "<a:theme xmlns:a=\"" + A + "\" name=\"" + title + "\"/>"));
        }

        return builder;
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

    // One page of one kind read from a package of its own.
    private sealed class Loaded : IDisposable
    {
        private readonly PageKind _kind;
        private readonly MemoryStream _source;
        private readonly OperationScope _scope;
        private readonly OpcPackage _package;
        private readonly PptxReadContext _context;
        private readonly PagePartLayout? _layout;
        private readonly Func<SlideBase, PagePartLayout?, string> _write;

        public Loaded(PageKind kind, string hf, string rootAttributes, string rootExtension)
        {
            _kind = kind;
            _source = new MemoryStream(Package(kind, Root(kind, rootAttributes, hf, rootExtension)).Build());
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            _package = OpcPackage.Open(_source, PackageReadOptions.Default, _scope);
            var graph = PartGraph.Build(_package, _scope);
            _context = new PptxReadContext(_scope);
            var presentation = new Presentation();
            PartGraphNode presentationPart = graph.GetNode(PartName.Parse("/ppt/presentation.xml"))!;
            PresentationPartReadResult presentationResult;
            using (PptxPartReader reader = _context.OpenPart(presentationPart.Part))
            {
                presentationResult = new PresentationPartReader(_context, presentation, presentationPart).Read(reader);
            }

            switch (kind)
            {
                case PageKind.Layout:
                    {
                        PartGraphNode part = graph.GetNode(PartName.Parse(Layout1))!;
                        var layout = new SlideLayout(presentation);
                        using PptxPartReader reader = _context.OpenPart(part.Part);
                        SlideLayoutPartReadResult result = SlideLayoutPartMapper.Read(_context, reader, layout, part);
                        Page = layout;
                        _layout = result.Layout;
                        _write = (page, pageLayout) => Write(stream => SlideLayoutPartMapper.Write((SlideLayout)page, stream, NewScope(), Layout1, new PageWriteOptions { Layout = pageLayout }));
                        break;
                    }

                case PageKind.Master:
                    {
                        PresentationPagePart<SlideMaster> pagePart = presentationResult.Masters[0];
                        using PptxPartReader reader = _context.OpenPart(pagePart.Part.Part);
                        SlideMasterPartReadResult result = SlideMasterPartMapper.Read(_context, reader, pagePart.Page, pagePart.Part);
                        Page = pagePart.Page;
                        _layout = result.Layout;
                        _write = (page, pageLayout) =>
                        {
                            var master = (SlideMaster)page;
                            SlideMasterPartRelationships plan = SlideMasterPartMapper.PlanRelationships(master, [], PartName.Parse(Master1), _ => PartName.Parse(Layout1), PartName.Parse(Theme1));
                            return Write(stream => SlideMasterPartMapper.Write(master, plan, stream, NewScope(), Master1, new PageWriteOptions { Layout = pageLayout }));
                        };
                        break;
                    }

                case PageKind.Notes:
                    {
                        PresentationPagePart<NotesMaster> pagePart = presentationResult.NotesMaster!.Value;
                        using PptxPartReader reader = _context.OpenPart(pagePart.Part.Part);
                        NotesMasterPartReadResult result = NotesMasterPartMapper.Read(_context, reader, pagePart.Page, pagePart.Part);
                        Page = pagePart.Page;
                        _layout = result.Layout;
                        _write = (page, pageLayout) => Write(stream => NotesMasterPartMapper.Write((NotesMaster)page, stream, NewScope(), NotesPart, new PageWriteOptions { Layout = pageLayout }));
                        break;
                    }

                default:
                    {
                        PresentationPagePart<HandoutMaster> pagePart = presentationResult.HandoutMaster!.Value;
                        using PptxPartReader reader = _context.OpenPart(pagePart.Part.Part);
                        HandoutMasterPartReadResult result = HandoutMasterPartMapper.Read(_context, reader, pagePart.Page, pagePart.Part);
                        Page = pagePart.Page;
                        _layout = result.Layout;
                        _write = (page, pageLayout) => Write(stream => HandoutMasterPartMapper.Write((HandoutMaster)page, stream, NewScope(), HandoutPart, new PageWriteOptions { Layout = pageLayout }));
                        break;
                    }
            }
        }

        public RecordingDiagnosticsSink Sink { get; }

        public SlideBase Page { get; }

        public HeaderFooterFlags? Flags
        {
            get => HeaderFooterMapper.GetFlags(Page);
            set => HeaderFooterMapper.SetFlags(Page, value);
        }

        public string WriteText()
        {
            return _write(Page, _layout);
        }

        public XElement WriteXml()
        {
            return XElement.Parse(WriteText());
        }

        // A page that was not read from a file: the flags are written without what the read of a file would have kept.
        public XElement WriteNew(HeaderFooterFlags? flags)
        {
            var presentation = new Presentation();
            SlideBase page = _kind switch
            {
                PageKind.Layout => new SlideLayout(presentation),
                PageKind.Master => new SlideMaster(presentation),
                PageKind.Notes => new NotesMaster(presentation),
                _ => new HandoutMaster(presentation),
            };
            HeaderFooterMapper.SetFlags(page, flags);
            return XElement.Parse(_write(page, null));
        }

        public void Dispose()
        {
            _package.Dispose();
            _scope.Dispose();
            _source.Dispose();
        }
    }
}
