// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the PPTX mapping of <c>CT_Hyperlink</c> (<see cref="HyperlinkMapper"/>, T07.07.05; SR-DOM-080 to SR-DOM-084, FR-DOM-227, FR-VBA-101). The documents and the
/// expected XML are written out by hand from ECMA-376 Part 1 section 20.1.2.2.23 (the attributes and their defaults) and from the table of spec 07 section 6.11 (the
/// <c>action</c> values and which of them use a relationship); relationship types are the literal URIs of ECMA-376 Part 1 section 15.2. They are not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-080")]
[Requirement("SR-DOM-081")]
[Requirement("SR-DOM-082")]
[Requirement("SR-DOM-083")]
[Requirement("SR-DOM-084")]
[Requirement("FR-DOM-227")]
[Requirement("FR-VBA-101")]
public sealed class HyperlinkMapperTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    private const string RStrict = "http://purl.oclc.org/ooxml/officeDocument/relationships";
    private const string Ahyp = "http://schemas.microsoft.com/office/drawing/2018/hyperlinkcolor";
    private const string HyperlinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    private const string SlideType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    private const string AudioType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/audio";
    private const string ColorUri = "{A12FA001-AC4F-418D-AE19-62706E023703}";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private static readonly Guid s_seed = new("5b0c8f2e-91d4-4a7b-8c36-0e5f7a1d92c3");
    private static readonly byte[] s_wav = [0x52, 0x49, 0x46, 0x46, 0x04, 0x00, 0x00, 0x00, 0x57, 0x41, 0x56, 0x45];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // A part <a:root>INNER</a:root>, with the reader on the first element child of the root.
    private sealed class ReadHarness : IDisposable
    {
        private readonly OperationScope _scope;

        public ReadHarness(string inner, bool strict = false, HyperlinkPartBindings? bindings = null, Action<RelationshipCollection>? relationships = null)
        {
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Relationships = new RelationshipCollection(PartName.Parse(SlidePart));
            relationships?.Invoke(Relationships);
            Host = new RelationshipHyperlinkHost(Relationships, bindings);
            Context = new PptxReadContext(_scope, conformance: strict ? ConformanceClass.Strict : ConformanceClass.Transitional);
            string xml = "<a:root xmlns:a=\"" + (strict ? AStrict : A) + "\" xmlns:r=\"" + (strict ? RStrict : R) + "\" xmlns:ahyp=\"" + Ahyp + "\">" + inner + "</a:root>";
            Reader = Context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
            _ = Reader.Read();
            do
            {
                _ = Reader.Read();
            }
            while (Reader.NodeType != XmlNodeType.Element);

            Values = new PptxValueReader(Context, Reader);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public RelationshipCollection Relationships { get; }

        public RelationshipHyperlinkHost Host { get; }

        public PptxReadContext Context { get; }

        public PptxPartReader Reader { get; }

        public PptxValueReader Values { get; }

        public HyperlinkRead Read()
        {
            return HyperlinkMapper.Read(Context, Reader, Values, Host);
        }

        public string Position()
        {
            return Reader.NodeType + ":" + Reader.LocalName;
        }

        public void Dispose()
        {
            Reader.Dispose();
            _scope.Dispose();
        }
    }

    private static HyperlinkRead ReadOne(string element, Action<RelationshipCollection>? relationships = null, HyperlinkPartBindings? bindings = null)
    {
        using var harness = new ReadHarness(element, bindings: bindings, relationships: relationships);
        return harness.Read();
    }

    private static Hyperlink Link(string element, Action<RelationshipCollection>? relationships = null, HyperlinkPartBindings? bindings = null)
    {
        return ReadOne(element, relationships, bindings).Link;
    }

    private static void AddExternal(RelationshipCollection relationships, string id, string target)
    {
        _ = relationships.Add(HyperlinkType, target, TargetMode.External, id);
    }

    // The outcome of one write: the part, the inner XML of the root, and the relationships that the host added.
    private sealed record WriteResult(string Text, string Inner, RelationshipCollection Relationships, bool Written);

    private static WriteResult WriteOne(
        Hyperlink? link,
        HyperlinkTrigger trigger = HyperlinkTrigger.Click,
        HyperlinkOwnerKind owner = HyperlinkOwnerKind.Shape,
        HyperlinkPartBindings? bindings = null,
        ModelNode? container = null,
        MacroHyperlinkCleanup? cleanup = null,
        ImmutableArray<string> extensions = default,
        RelationshipCollection? relationships = null)
    {
        relationships ??= new RelationshipCollection(PartName.Parse(SlidePart));
        var host = new RelationshipHyperlinkHost(relationships, bindings);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        bool written;
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            var namespaces = new NamespaceOrder("a", A);
            HyperlinkMapper.RegisterNamespaces(namespaces, link);
            writer.StartRoot("root", namespaces);
            written = HyperlinkMapper.Write(writer, link, container, trigger, owner, host, cleanup, extensions);
            writer.EndElement();
            writer.Complete();
        }

        string text = Encoding.UTF8.GetString(stream.ToArray());
        int open = text.IndexOf('>', Declaration.Length);
        string inner = text[open - 1] == '/' ? string.Empty : text[(open + 1)..text.LastIndexOf("</a:root>", StringComparison.Ordinal)];
        return new WriteResult(text, inner, relationships, written);
    }

    private static string Inner(Hyperlink? link, HyperlinkPartBindings? bindings = null)
    {
        return WriteOne(link, bindings: bindings).Inner;
    }

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static HyperlinkPartBindings SlideBindings(params (string Part, Slide Slide)[] slides)
    {
        return new HyperlinkPartBindings
        {
            SlideOfPart = part => slides.Where(entry => entry.Part == part.Value).Select(static entry => entry.Slide).FirstOrDefault(),
            PartOfSlide = slide => slides.Where(entry => ReferenceEquals(entry.Slide, slide)).Select(static entry => PartName.Parse(entry.Part)).Cast<PartName?>().FirstOrDefault(),
        };
    }

    // ---- reading: targets -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_ExternalUrlWithAttributes_IsAUrlLinkWithTheTargetUnchanged()
    {
        Hyperlink link = Link(
            "<a:hlinkClick r:id=\"rId7\" tooltip=\"Open it\" tgtFrame=\"_blank\"/>",
            relationships => AddExternal(relationships, "rId7", "HTTPS://Example.org/A%20b?x=1&y=2#Frag"));

        Assert.AreEqual(HyperlinkActionType.Url, link.ActionType);
        Assert.AreEqual("HTTPS://Example.org/A%20b?x=1&y=2#Frag", link.Url);
        Assert.AreEqual("Open it", link.Tooltip);
        Assert.AreEqual("_blank", link.TargetFrame);
        Assert.IsTrue(link.History);
        Assert.IsFalse(link.HighlightClick);
        Assert.IsFalse(link.EndSounds);
        Assert.IsNull(link.Sound);
        Assert.AreEqual(HyperlinkColorSource.Theme, link.ColorSource);
    }

    [TestMethod]
    public void Read_MailtoAndRelativeAndUnsafeSchemes_AreKeptExactly()
    {
        Assert.AreEqual("mailto:a@example.org?subject=Hi%20there", Link("<a:hlinkClick r:id=\"rId1\"/>", r => AddExternal(r, "rId1", "mailto:a@example.org?subject=Hi%20there")).Url);
        Assert.AreEqual("other/deck.pptx", Link("<a:hlinkClick r:id=\"rId1\"/>", r => AddExternal(r, "rId1", "other/deck.pptx")).Url);

        // A link read from a file keeps an unsafe scheme; lint reports it (FR-DOM-228).
        Hyperlink unsafeLink = Link("<a:hlinkClick r:id=\"rId1\"/>", r => AddExternal(r, "rId1", "javascript:alert(1)"));
        Assert.AreEqual(HyperlinkActionType.Url, unsafeLink.ActionType);
        Assert.AreEqual("javascript:alert(1)", unsafeLink.Url);
        Assert.AreEqual(HyperlinkRisk.UnsafeScheme, unsafeLink.Classify());
    }

    [TestMethod]
    public void Read_AttributeValues_ReplaceTheirDefaults()
    {
        Hyperlink link = Link(
            "<a:hlinkClick r:id=\"rId1\" history=\"0\" highlightClick=\"1\" endSnd=\"true\"/>",
            r => AddExternal(r, "rId1", "https://example.org/"));

        Assert.IsFalse(link.History);
        Assert.IsTrue(link.HighlightClick);
        Assert.IsTrue(link.EndSounds);
    }

    [TestMethod]
    public void Read_EmptyRelationshipIdWithoutAction_IsNoAction()
    {
        Assert.AreSame(Hyperlink.None, Link("<a:hlinkClick r:id=\"\"/>"));
        Assert.AreSame(Hyperlink.None, Link("<a:hlinkClick/>"));
        Assert.AreSame(Hyperlink.None, Link("<a:hlinkHover r:id=\"\" action=\"\"/>"));
    }

    [TestMethod]
    public void Read_NoActionWithAttributes_KeepsTheAttributes()
    {
        Hyperlink link = Link("<a:hlinkClick r:id=\"\" action=\"ppaction://noaction\" tooltip=\"Nothing\" highlightClick=\"1\"/>");

        Assert.AreEqual(HyperlinkActionType.NoAction, link.ActionType);
        Assert.AreEqual("Nothing", link.Tooltip);
        Assert.IsTrue(link.HighlightClick);
    }

    [TestMethod]
    public void Read_InvalidUrlWithoutRelationship_IsAUrlLinkThatIsNotValid()
    {
        Hyperlink link = Link("<a:hlinkClick r:id=\"\" invalidUrl=\"htp:/bad url\"/>");

        Assert.AreEqual(HyperlinkActionType.Url, link.ActionType);
        Assert.AreEqual("htp:/bad url", link.Url);
        Assert.IsFalse(link.IsValidUri);
    }

    [TestMethod]
    public void Read_InvalidUrlNextToARelationship_PrefersTheRelationship()
    {
        Hyperlink link = Link("<a:hlinkClick r:id=\"rId1\" invalidUrl=\"stale\"/>", r => AddExternal(r, "rId1", "https://example.org/"));

        Assert.AreEqual("https://example.org/", link.Url);
    }

    [TestMethod]
    [DataRow("ppaction://hlinkshowjump?jump=nextslide", HyperlinkActionType.NextSlide)]
    [DataRow("ppaction://hlinkshowjump?jump=previousslide", HyperlinkActionType.PreviousSlide)]
    [DataRow("ppaction://hlinkshowjump?jump=firstslide", HyperlinkActionType.FirstSlide)]
    [DataRow("ppaction://hlinkshowjump?jump=lastslide", HyperlinkActionType.LastSlide)]
    [DataRow("ppaction://hlinkshowjump?jump=lastslideviewed", HyperlinkActionType.LastViewedSlide)]
    [DataRow("ppaction://hlinkshowjump?jump=endshow", HyperlinkActionType.EndShow)]
    [DataRow("PPAction://HlinkShowJump?Jump=NextSlide", HyperlinkActionType.NextSlide)]
    [DataRow("ppaction://media", HyperlinkActionType.StartStopMedia)]
    public void Read_ActionsWithoutARelationship_MapToTheirKind(string action, HyperlinkActionType expected)
    {
        Hyperlink link = Link("<a:hlinkClick r:id=\"\" action=\"" + action + "\"/>");

        Assert.AreEqual(expected, link.ActionType);
    }

    [TestMethod]
    public void Read_MacroAndOleVerb_CarryTheirParameters()
    {
        Hyperlink macro = Link("<a:hlinkClick r:id=\"\" action=\"ppaction://macro?name=Module1.Show%20All\"/>");
        Hyperlink verb = Link("<a:hlinkClick r:id=\"\" action=\"ppaction://ole?verb=-3\"/>");

        Assert.AreEqual(HyperlinkActionType.Macro, macro.ActionType);
        Assert.AreEqual("Module1.Show All", macro.MacroName);
        Assert.AreEqual(HyperlinkActionType.OleVerb, verb.ActionType);
        Assert.AreEqual(-3, verb.OleVerb);
    }

    [TestMethod]
    public void Read_SlideJump_ResolvesTheSlideOfTheRelationship()
    {
        Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        HyperlinkPartBindings bindings = SlideBindings(("/ppt/slides/slide1.xml", first), ("/ppt/slides/slide2.xml", second));

        Hyperlink link = Link(
            "<a:hlinkClick r:id=\"rId3\" action=\"ppaction://hlinksldjump\"/>",
            r => _ = r.Add(SlideType, "slide2.xml", TargetMode.Internal, "rId3"),
            bindings);

        Assert.AreEqual(HyperlinkActionType.Slide, link.ActionType);
        Assert.AreSame(second, link.TargetSlide);
    }

    [TestMethod]
    public void Read_SlideJumpToAPartThatIsNoSlide_IsNoActionWithPs0703()
    {
        using var harness = new ReadHarness(
            "<a:hlinkClick r:id=\"rId3\" action=\"ppaction://hlinksldjump\" tooltip=\"Back\"/>",
            bindings: SlideBindings(),
            relationships: r => _ = r.Add(SlideType, "slide9.xml", TargetMode.Internal, "rId3"));

        Hyperlink link = harness.Read().Link;

        Assert.AreEqual(HyperlinkActionType.NoAction, link.ActionType);
        Assert.AreEqual("Back", link.Tooltip);
        _ = harness.Sink.Only("PS0703");
    }

    [TestMethod]
    public void Read_SlideJumpWithoutARelationship_IsNoActionWithPs2104AndPs0703()
    {
        using var harness = new ReadHarness("<a:hlinkClick r:id=\"rId9\" action=\"ppaction://hlinksldjump\"/>");

        Assert.AreEqual(HyperlinkActionType.NoAction, harness.Read().Link.ActionType);
        _ = harness.Sink.Only("PS2104");
        _ = harness.Sink.Only("PS0703");
    }

    [TestMethod]
    public void Read_CustomShow_ResolvesTheShowAndTheReturnFlag()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CustomShow show = presentation.CustomShows.Add("Short version", [slide]);
        var bindings = new HyperlinkPartBindings { CustomShowById = id => presentation.CustomShows.FindById(id) };
        string idText = show.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);

        Hyperlink returning = Link("<a:hlinkClick r:id=\"\" action=\"ppaction://customshow?id=" + idText + "&amp;return=true\"/>", bindings: bindings);
        Hyperlink oneWay = Link("<a:hlinkClick r:id=\"\" action=\"ppaction://customshow?id=" + idText + "\"/>", bindings: bindings);

        Assert.AreEqual(HyperlinkActionType.CustomShow, returning.ActionType);
        Assert.AreSame(show, returning.TargetCustomShow);
        Assert.IsTrue(returning.ReturnAfterCustomShow);
        Assert.AreSame(show, oneWay.TargetCustomShow);
        Assert.IsFalse(oneWay.ReturnAfterCustomShow);
    }

    [TestMethod]
    public void Read_CustomShowThatDoesNotExist_IsNoActionWithPs0703()
    {
        using var harness = new ReadHarness(
            "<a:hlinkClick r:id=\"\" action=\"ppaction://customshow?id=77&amp;return=false\"/>",
            bindings: new HyperlinkPartBindings { CustomShowById = static _ => null });

        Assert.AreEqual(HyperlinkActionType.NoAction, harness.Read().Link.ActionType);
        _ = harness.Sink.Only("PS0703");
    }

    [TestMethod]
    public void Read_FilePresentationAndProgram_TakeTheirPathFromTheExternalRelationship()
    {
        Action<RelationshipCollection> relationships = r =>
        {
            AddExternal(r, "rId1", "file:///C:\\Docs\\report.docx");
            AddExternal(r, "rId2", "other deck.pptx");
            AddExternal(r, "rId3", "file:///C:\\Windows\\notepad.exe");
        };

        Hyperlink file = Link("<a:hlinkClick r:id=\"rId1\" action=\"ppaction://hlinkfile\"/>", relationships);
        Hyperlink presentation = Link("<a:hlinkClick r:id=\"rId2\" action=\"ppaction://hlinkpres?slideindex=4&amp;slidetitle=\"/>", relationships);
        Hyperlink fromStart = Link("<a:hlinkClick r:id=\"rId2\" action=\"ppaction://hlinkpres\"/>", relationships);
        Hyperlink program = Link("<a:hlinkClick r:id=\"rId3\" action=\"ppaction://program\"/>", relationships);

        Assert.AreEqual(HyperlinkActionType.OpenFile, file.ActionType);
        Assert.AreEqual("file:///C:\\Docs\\report.docx", file.Path);
        Assert.AreEqual(HyperlinkActionType.OpenPresentation, presentation.ActionType);
        Assert.AreEqual("other deck.pptx", presentation.Path);
        Assert.AreEqual(4, presentation.SlideIndexInTarget);
        Assert.IsNull(fromStart.SlideIndexInTarget);
        Assert.AreEqual(HyperlinkActionType.Program, program.ActionType);
        Assert.AreEqual("file:///C:\\Windows\\notepad.exe", program.Path);
    }

    [TestMethod]
    public void Read_FileActionWithoutRelationship_KeepsTheRawAction()
    {
        Hyperlink link = Link("<a:hlinkClick r:id=\"\" action=\"ppaction://hlinkfile\"/>");

        Assert.AreEqual(HyperlinkActionType.Unknown, link.ActionType);
        Assert.AreEqual("ppaction://hlinkfile", link.RawAction);
        Assert.IsNull(link.RawTarget);
    }

    [TestMethod]
    public void Read_UnknownAction_KeepsRawActionAndTarget()
    {
        Hyperlink link = Link(
            "<a:hlinkClick r:id=\"rId1\" action=\"ppaction://xyzzy?a=b\" tooltip=\"?\"/>",
            r => AddExternal(r, "rId1", "https://example.org/z"));

        Assert.AreEqual(HyperlinkActionType.Unknown, link.ActionType);
        Assert.AreEqual("ppaction://xyzzy?a=b", link.RawAction);
        Assert.AreEqual("https://example.org/z", link.RawTarget);
        Assert.AreEqual("?", link.Tooltip);
    }

    [TestMethod]
    public void Read_KnownActionWithParametersItDoesNotUse_IsKeptRaw()
    {
        Hyperlink link = Link("<a:hlinkClick r:id=\"\" action=\"ppaction://hlinkshowjump?jump=nextslide&amp;extra=1\"/>");

        Assert.AreEqual(HyperlinkActionType.Unknown, link.ActionType);
        Assert.AreEqual("ppaction://hlinkshowjump?jump=nextslide&extra=1", link.RawAction);
    }

    [TestMethod]
    public void Read_RelationshipThatDoesNotExist_ReportsPs2104AndKeepsWhatItCan()
    {
        using var withInvalid = new ReadHarness("<a:hlinkClick r:id=\"rId5\" invalidUrl=\"not a url\"/>");
        Hyperlink invalid = withInvalid.Read().Link;
        using var plain = new ReadHarness("<a:hlinkClick r:id=\"rId5\"/>");
        Hyperlink none = plain.Read().Link;

        Assert.AreEqual("not a url", invalid.Url);
        Assert.AreSame(Hyperlink.None, none);
        _ = withInvalid.Sink.Only("PS2104");
        _ = plain.Sink.Only("PS2104");
    }

    // ---- reading: sound, color source, extensions -------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_Sound_ResolvesTheAudioPartAndKeepsNameAndBuiltInFlag()
    {
        var bindings = new HyperlinkPartBindings { ReadAudio = part => part.Value == "/ppt/media/media1.wav" ? s_wav : null };

        Hyperlink link = Link(
            "<a:hlinkClick r:id=\"\" action=\"ppaction://noaction\"><a:snd r:embed=\"rId4\" name=\"applause.wav\" builtIn=\"1\"/></a:hlinkClick>",
            r => _ = r.Add(AudioType, "../media/media1.wav", TargetMode.Internal, "rId4"),
            bindings);

        Assert.IsNotNull(link.Sound);
        Assert.AreEqual("applause.wav", link.Sound.Name);
        Assert.IsTrue(link.Sound.BuiltIn);
        CollectionAssert.AreEqual(s_wav, link.Sound.Data.ToArray());
    }

    [TestMethod]
    public void Read_SoundWithoutData_IsDroppedWithPs2012()
    {
        using var harness = new ReadHarness(
            "<a:hlinkClick r:id=\"rId1\"><a:snd r:embed=\"rId8\" name=\"x.wav\"/></a:hlinkClick>",
            relationships: r => AddExternal(r, "rId1", "https://example.org/"));

        Hyperlink link = harness.Read().Link;

        Assert.IsNull(link.Sound);
        Assert.AreEqual("https://example.org/", link.Url);
        _ = harness.Sink.Only("PS2012");
    }

    [TestMethod]
    [DataRow("{A12FA001-AC4F-418D-AE19-62706E023703}", "tx", HyperlinkColorSource.Text)]
    [DataRow("{a12fa001-ac4f-418d-ae19-62706e023703}", "tx", HyperlinkColorSource.Text)]
    [DataRow("A12FA001-AC4F-418D-AE19-62706E023703", "tx", HyperlinkColorSource.Text)]
    [DataRow("{A12FA001-AC4F-418D-AE19-62706E023703}", "hlink", HyperlinkColorSource.Theme)]
    public void Read_ColorExtension_MapsToTheColorSource(string uri, string token, HyperlinkColorSource expected)
    {
        Hyperlink link = Link(
            "<a:hlinkClick r:id=\"rId1\"><a:extLst><a:ext uri=\"" + uri + "\"><ahyp:hlinkClr val=\"" + token + "\"/></a:ext></a:extLst></a:hlinkClick>",
            r => AddExternal(r, "rId1", "https://example.org/"));

        Assert.AreEqual(expected, link.ColorSource);
    }

    [TestMethod]
    public void Read_ColorExtensionOfAHoverLinkOfText_IsRead()
    {
        Hyperlink link = Link(
            "<a:hlinkMouseOver r:id=\"rId1\"><a:extLst><a:ext uri=\"" + ColorUri + "\"><ahyp:hlinkClr val=\"tx\"/></a:ext></a:extLst></a:hlinkMouseOver>",
            r => AddExternal(r, "rId1", "https://example.org/"));

        Assert.AreEqual(HyperlinkColorSource.Text, link.ColorSource);
    }

    [TestMethod]
    public void Read_ColorExtensionWithAnUnknownToken_KeepsTheThemeColorAndReports()
    {
        using var harness = new ReadHarness(
            "<a:hlinkClick r:id=\"\"><a:extLst><a:ext uri=\"" + ColorUri + "\"><ahyp:hlinkClr val=\"purple\"/></a:ext></a:extLst></a:hlinkClick>");

        Assert.AreEqual(HyperlinkColorSource.Theme, harness.Read().Link.ColorSource);
        _ = harness.Sink.Only("PS2308");
    }

    [TestMethod]
    public void Read_UnknownExtensions_AreReturnedAsRawXmlInFileOrder()
    {
        using var harness = new ReadHarness(
            "<a:hlinkClick r:id=\"rId1\"><a:extLst>"
            + "<a:ext uri=\"{11111111-1111-1111-1111-111111111111}\"><x:one xmlns:x=\"urn:x\" k=\"1\"/></a:ext>"
            + "<a:ext uri=\"" + ColorUri + "\"><ahyp:hlinkClr val=\"tx\"/></a:ext>"
            + "<a:ext uri=\"{22222222-2222-2222-2222-222222222222}\"><x:two xmlns:x=\"urn:x\"/></a:ext>"
            + "</a:extLst></a:hlinkClick>",
            relationships: r => AddExternal(r, "rId1", "https://example.org/"));

        HyperlinkRead read = harness.Read();

        Assert.AreEqual(HyperlinkColorSource.Text, read.Link.ColorSource);
        Assert.AreEqual(2, read.Extensions.Length);
        StringAssert.Contains(read.Extensions[0], "{11111111-1111-1111-1111-111111111111}");
        StringAssert.Contains(read.Extensions[0], "urn:x");
        StringAssert.Contains(read.Extensions[1], "{22222222-2222-2222-2222-222222222222}");
        harness.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_ASecondColorExtension_IsKeptAsRawXml()
    {
        using var harness = new ReadHarness(
            "<a:hlinkClick r:id=\"\"><a:extLst>"
            + "<a:ext uri=\"" + ColorUri + "\"><ahyp:hlinkClr val=\"tx\"/></a:ext>"
            + "<a:ext uri=\"" + ColorUri + "\"><ahyp:hlinkClr val=\"hlink\"/></a:ext>"
            + "</a:extLst></a:hlinkClick>");

        HyperlinkRead read = harness.Read();

        Assert.AreEqual(HyperlinkColorSource.Text, read.Link.ColorSource);
        Assert.AreEqual(1, read.Extensions.Length);
        StringAssert.Contains(read.Extensions[0], "hlink");
    }

    [TestMethod]
    public void Read_ExtensionsBeyondTheLimit_AreSkippedWithoutFailing()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxExtensionsPerList = 2 };
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(limits, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        var items = new StringBuilder();
        for (int i = 1; i <= 5; i++)
        {
            _ = items.Append("<a:ext uri=\"{0000000").Append(i).Append("-0000-0000-0000-000000000000}\"/>");
        }

        string xml = "<a:root xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\"><a:hlinkClick r:id=\"\"><a:extLst>" + items + "</a:extLst></a:hlinkClick></a:root>";
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        _ = reader.Read();
        do
        {
            _ = reader.Read();
        }
        while (reader.NodeType != XmlNodeType.Element);

        var host = new RelationshipHyperlinkHost(new RelationshipCollection(PartName.Parse(SlidePart)));
        HyperlinkRead read = HyperlinkMapper.Read(context, reader, new PptxValueReader(context, reader), host);

        Assert.AreEqual(2, read.Extensions.Length);
    }

    // ---- reading: reader position and namespaces --------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_LeavesTheReaderOnTheEndTagOrOnAnEmptyElement()
    {
        using var withContent = new ReadHarness(
            "<a:hlinkClick r:id=\"\"><a:snd r:embed=\"rId1\"/><a:extLst><a:ext uri=\"{33333333-3333-3333-3333-333333333333}\"/></a:extLst></a:hlinkClick><a:hlinkHover r:id=\"\"/>");
        using var empty = new ReadHarness("<a:hlinkClick r:id=\"\"/><a:hlinkHover r:id=\"\"/>");

        _ = withContent.Read();
        string afterContent = withContent.Position();
        _ = empty.Read();
        string afterEmpty = empty.Position();

        Assert.AreEqual("EndElement:hlinkClick", afterContent);
        Assert.AreEqual("Element:hlinkClick", afterEmpty);
    }

    [TestMethod]
    public void Read_TwoSiblings_AreReadOneAfterTheOther()
    {
        using var harness = new ReadHarness(
            "<a:hlinkClick r:id=\"rId1\"><a:extLst><a:ext uri=\"{44444444-4444-4444-4444-444444444444}\"><x:y xmlns:x=\"urn:x\"/></a:ext></a:extLst></a:hlinkClick>"
            + "<a:hlinkHover r:id=\"\" action=\"ppaction://hlinkshowjump?jump=endshow\"/>",
            relationships: r => AddExternal(r, "rId1", "https://example.org/one"));

        Hyperlink click = harness.Read().Link;
        _ = harness.Reader.Read();
        _ = harness.Reader.MoveToContent();
        Assert.AreEqual("hlinkHover", harness.Reader.LocalName);
        Hyperlink hover = harness.Read().Link;

        Assert.AreEqual("https://example.org/one", click.Url);
        Assert.AreEqual(HyperlinkActionType.EndShow, hover.ActionType);
    }

    [TestMethod]
    public void Read_StrictNamespaces_AreReadAsTransitional()
    {
        using var harness = new ReadHarness(
            "<a:hlinkClick r:id=\"rId1\" tooltip=\"Strict\" history=\"0\"/>",
            strict: true,
            relationships: r => AddExternal(r, "rId1", "https://example.org/strict"));

        Hyperlink link = harness.Read().Link;

        Assert.AreEqual("https://example.org/strict", link.Url);
        Assert.AreEqual("Strict", link.Tooltip);
        Assert.IsFalse(link.History);
    }

    [TestMethod]
    public void Read_TooltipsAndTargetsThatLookLikeEscapes_AreNotDecoded()
    {
        // The attributes are xsd:string, not ST_Xstring: "_x0041_" is text.
        Hyperlink link = Link("<a:hlinkClick r:id=\"rId1\" tooltip=\"a_x0041_b\"/>", r => AddExternal(r, "rId1", "https://example.org/_x0041_"));

        Assert.AreEqual("a_x0041_b", link.Tooltip);
        Assert.AreEqual("https://example.org/_x0041_", link.Url);
    }

    [TestMethod]
    public void Read_EmptyTooltipAndFrame_AreNoValue()
    {
        Hyperlink link = Link("<a:hlinkClick r:id=\"rId1\" tooltip=\"\" tgtFrame=\"\"/>", r => AddExternal(r, "rId1", "https://example.org/"));

        Assert.IsNull(link.Tooltip);
        Assert.IsNull(link.TargetFrame);
    }

    [TestMethod]
    public void Read_ArgumentsAreChecked()
    {
        using var harness = new ReadHarness("<a:hlinkClick r:id=\"\"/>");

        Assert.ThrowsExactly<ArgumentNullException>(() => HyperlinkMapper.Read(null!, harness.Reader, harness.Values, harness.Host));
        Assert.ThrowsExactly<ArgumentNullException>(() => HyperlinkMapper.Read(harness.Context, null!, harness.Values, harness.Host));
        Assert.ThrowsExactly<ArgumentNullException>(() => HyperlinkMapper.Read(harness.Context, harness.Reader, null!, harness.Host));
        Assert.ThrowsExactly<ArgumentNullException>(() => HyperlinkMapper.Read(harness.Context, harness.Reader, harness.Values, null!));
        _ = harness.Reader.Read();
        Assert.ThrowsExactly<ArgumentException>(() => HyperlinkMapper.Read(harness.Context, harness.Reader, harness.Values, harness.Host));
    }

    // ---- writing: targets and relationships --------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_Url_UsesAnExternalHyperlinkRelationship()
    {
        WriteResult result = WriteOne(Hyperlink.ToUrl("https://example.org/a?b=c&d=e"));

        Assert.IsTrue(result.Written);
        Assert.AreEqual("<a:hlinkClick r:id=\"rId1\" />", result.Inner);
        Assert.AreEqual(1, result.Relationships.Count);
        Relationship relationship = result.Relationships[0];
        Assert.AreEqual("rId1", relationship.Id);
        Assert.AreEqual(HyperlinkType, relationship.Type);
        Assert.AreEqual("https://example.org/a?b=c&d=e", relationship.Target);
        Assert.AreEqual(TargetMode.External, relationship.TargetMode);
        StringAssert.StartsWith(result.Text, Declaration);
        StringAssert.Contains(result.Text, "xmlns:r=\"" + R + "\"");
    }

    [TestMethod]
    public void Write_TwoLinksToOneTarget_ShareTheRelationship()
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        _ = WriteOne(Hyperlink.ToUrl("https://example.org/same"), relationships: relationships);
        WriteResult second = WriteOne(Hyperlink.ToUrl("https://example.org/same"), HyperlinkTrigger.Hover, relationships: relationships);
        WriteResult third = WriteOne(Hyperlink.ToUrl("https://example.org/other"), relationships: relationships);

        Assert.AreEqual("<a:hlinkHover r:id=\"rId1\" />", second.Inner);
        Assert.AreEqual("<a:hlinkClick r:id=\"rId2\" />", third.Inner);
        Assert.AreEqual(2, relationships.Count);
    }

    [TestMethod]
    public void Write_UrlThatIsNotAValidUri_UsesInvalidUrlAndNoRelationship()
    {
        WriteResult result = WriteOne(Hyperlink.ToUrl("htp:/bad url"));

        Assert.AreEqual("<a:hlinkClick r:id=\"\" invalidUrl=\"htp:/bad url\" />", result.Inner);
        Assert.AreEqual(0, result.Relationships.Count);
    }

    [TestMethod]
    public void Write_UrlWithAnUnsafeSchemeAndNoRelationshipIssue_IsStillWritten()
    {
        WriteResult result = WriteOne(Hyperlink.ToUrl("data:text/plain;base64,AAAA", allowUnsafeScheme: true));

        Assert.IsTrue(result.Written);
        Assert.AreEqual("data:text/plain;base64,AAAA", result.Relationships[0].Target);
    }

    [TestMethod]
    [DataRow(HyperlinkActionType.NextSlide, "nextslide")]
    [DataRow(HyperlinkActionType.PreviousSlide, "previousslide")]
    [DataRow(HyperlinkActionType.FirstSlide, "firstslide")]
    [DataRow(HyperlinkActionType.LastSlide, "lastslide")]
    [DataRow(HyperlinkActionType.LastViewedSlide, "lastslideviewed")]
    [DataRow(HyperlinkActionType.EndShow, "endshow")]
    public void Write_Jumps_NeedNoRelationship(HyperlinkActionType type, string jump)
    {
        Hyperlink link = type switch
        {
            HyperlinkActionType.NextSlide => Hyperlink.NextSlide,
            HyperlinkActionType.PreviousSlide => Hyperlink.PreviousSlide,
            HyperlinkActionType.FirstSlide => Hyperlink.FirstSlide,
            HyperlinkActionType.LastSlide => Hyperlink.LastSlide,
            HyperlinkActionType.LastViewedSlide => Hyperlink.LastViewedSlide,
            _ => Hyperlink.EndShow,
        };

        WriteResult result = WriteOne(link);

        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://hlinkshowjump?jump=" + jump + "\" />", result.Inner);
        Assert.AreEqual(0, result.Relationships.Count);
    }

    [TestMethod]
    public void Write_MediaMacroAndOleVerb_NeedNoRelationship()
    {
        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://media\" />", Inner(Hyperlink.StartStopMedia));
        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://macro?name=Module1.Show%20All\" />", Inner(Hyperlink.RunMacro("Module1.Show All")));
        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://ole?verb=-3\" />", Inner(Hyperlink.InvokeOleVerb(-3)));
    }

    [TestMethod]
    public void Write_SlideJump_UsesAnInternalSlideRelationship()
    {
        Presentation presentation = NewPresentation();
        _ = AddSlide(presentation);
        Slide target = AddSlide(presentation);
        HyperlinkPartBindings bindings = SlideBindings(("/ppt/slides/slide2.xml", target));

        WriteResult result = WriteOne(Hyperlink.ToSlide(target), bindings: bindings);

        Assert.AreEqual("<a:hlinkClick r:id=\"rId1\" action=\"ppaction://hlinksldjump\" />", result.Inner);
        Relationship relationship = result.Relationships[0];
        Assert.AreEqual(SlideType, relationship.Type);
        Assert.AreEqual("slide2.xml", relationship.Target);
        Assert.AreEqual(TargetMode.Internal, relationship.TargetMode);
        Assert.AreEqual(PartName.Parse("/ppt/slides/slide2.xml"), relationship.ResolvedTarget);
    }

    [TestMethod]
    public void Write_SlideJumpToASlideThatIsNotSaved_IsNoActionAndKeepsOnlyWhatMustBeKept()
    {
        Presentation presentation = NewPresentation();
        Slide target = AddSlide(presentation);
        HyperlinkPartBindings omitted = SlideBindings();

        WriteResult plain = WriteOne(Hyperlink.ToSlide(target), bindings: omitted);
        WriteResult withTip = WriteOne(Hyperlink.ToSlide(target) with { Tooltip = "Gone" }, bindings: omitted);

        Assert.IsFalse(plain.Written);
        Assert.AreEqual(string.Empty, plain.Inner);
        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://noaction\" tooltip=\"Gone\" />", withTip.Inner);
        Assert.AreEqual(0, withTip.Relationships.Count);
    }

    [TestMethod]
    public void Write_CustomShow_WritesTheIdAndTheReturnFlagWithoutARelationship()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CustomShow show = presentation.CustomShows.Add("Short", [slide]);
        string id = show.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);

        WriteResult returning = WriteOne(Hyperlink.ToCustomShow(show, returnAfter: true));
        WriteResult oneWay = WriteOne(Hyperlink.ToCustomShow(show, returnAfter: false));

        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://customshow?id=" + id + "&amp;return=true\" />", returning.Inner);
        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://customshow?id=" + id + "&amp;return=false\" />", oneWay.Inner);
        Assert.AreEqual(0, returning.Relationships.Count);
    }

    [TestMethod]
    public void Write_CustomShowThatIsNotSaved_IsNoAction()
    {
        Presentation presentation = NewPresentation();
        CustomShow show = presentation.CustomShows.Add("Short", [AddSlide(presentation)]);
        var bindings = new HyperlinkPartBindings { IsCustomShowWritten = static _ => false };

        WriteResult result = WriteOne(Hyperlink.ToCustomShow(show, returnAfter: true), bindings: bindings);

        Assert.IsFalse(result.Written);
    }

    [TestMethod]
    public void Write_AnActionThatWasRead_KeepsItsFormAndTheTitleOfTheTargetSlide()
    {
        const string Action = "ppaction://hlinkpres?slideindex=4&amp;slidetitle=Second title";
        Hyperlink presentation = Link(
            "<a:hlinkClick r:id=\"rId2\" action=\"" + Action + "\"/>",
            static relationships => AddExternal(relationships, "rId2", "other.pptx"));
        Hyperlink macro = Link("<a:hlinkClick r:id=\"\" action=\"ppaction://macro?name=\\\\server\\tool.exe\"/>");

        Hyperlink masked = presentation.Rewrite(static address => address, static text => new string('x', text.Length));

        Assert.AreEqual("<a:hlinkClick r:id=\"rId1\" action=\"" + Action + "\" />", WriteOne(presentation).Inner);
        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://macro?name=\\\\server\\tool.exe\" />", WriteOne(macro).Inner);
        Assert.AreEqual("<a:hlinkClick r:id=\"rId1\" action=\"ppaction://hlinkpres?slideindex=4&amp;slidetitle=xxxxxxxxxxxx\" />", WriteOne(masked).Inner);
    }

    [TestMethod]
    public void Write_FilePresentationAndProgram_UseExternalRelationshipsToThePath()
    {
        WriteResult file = WriteOne(Hyperlink.OpenFile("file:///C:\\Docs\\report.docx"));
        WriteResult presentation = WriteOne(Hyperlink.OpenPresentation("other deck.pptx", 4));
        WriteResult fromStart = WriteOne(Hyperlink.OpenPresentation("other.pptx"));
        WriteResult program = WriteOne(Hyperlink.RunProgram("file:///C:\\Windows\\notepad.exe"));

        Assert.AreEqual("<a:hlinkClick r:id=\"rId1\" action=\"ppaction://hlinkfile\" />", file.Inner);
        Assert.AreEqual("<a:hlinkClick r:id=\"rId1\" action=\"ppaction://hlinkpres?slideindex=4&amp;slidetitle=\" />", presentation.Inner);
        Assert.AreEqual("<a:hlinkClick r:id=\"rId1\" action=\"ppaction://hlinkpres\" />", fromStart.Inner);
        Assert.AreEqual("<a:hlinkClick r:id=\"rId1\" action=\"ppaction://program\" />", program.Inner);
        Assert.AreEqual("file:///C:\\Docs\\report.docx", file.Relationships[0].Target);
        Assert.AreEqual("other deck.pptx", presentation.Relationships[0].Target);
        Assert.AreEqual("file:///C:\\Windows\\notepad.exe", program.Relationships[0].Target);
        Assert.AreEqual(TargetMode.External, program.Relationships[0].TargetMode);
        Assert.AreEqual(HyperlinkType, program.Relationships[0].Type);
    }

    [TestMethod]
    public void Write_UnknownAction_WritesTheRawActionAndTheTargetBack()
    {
        WriteResult result = WriteOne(Hyperlink.Unknown("ppaction://xyzzy?a=b", "https://example.org/z"));
        WriteResult withoutTarget = WriteOne(Hyperlink.Unknown("ppaction://xyzzy", null));

        Assert.AreEqual("<a:hlinkClick r:id=\"rId1\" action=\"ppaction://xyzzy?a=b\" />", result.Inner);
        Assert.AreEqual("https://example.org/z", result.Relationships[0].Target);
        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://xyzzy\" />", withoutTarget.Inner);
    }

    // ---- writing: no action, attributes, sound, color source --------------------------------------------------------------------------

    [TestMethod]
    public void Write_NoAction_IsLeftOutUnlessSomethingMustBeKept()
    {
        WriteResult plain = WriteOne(Hyperlink.None);
        WriteResult none = WriteOne(null);
        WriteResult tooltip = WriteOne(Hyperlink.None with { Tooltip = "Tip" });
        WriteResult noHistory = WriteOne(Hyperlink.None with { History = false });

        Assert.IsFalse(plain.Written);
        Assert.AreEqual(string.Empty, plain.Inner);
        Assert.IsFalse(none.Written);
        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://noaction\" tooltip=\"Tip\" />", tooltip.Inner);
        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://noaction\" history=\"0\" />", noHistory.Inner);
    }

    [TestMethod]
    public void Write_AllAttributes_AreInSchemaOrderAndDefaultsAreLeftOut()
    {
        Hyperlink link = Hyperlink.ToUrl("https://example.org/") with
        {
            TargetFrame = "_top",
            Tooltip = "Say \"hi\" & <go>",
            History = false,
            HighlightClick = true,
            EndSounds = true,
        };

        string inner = Inner(link);

        Assert.AreEqual(
            "<a:hlinkClick r:id=\"rId1\" tgtFrame=\"_top\" tooltip=\"Say &quot;hi&quot; &amp; &lt;go&gt;\" history=\"0\" highlightClick=\"1\" endSnd=\"1\" />",
            inner);
        Assert.AreEqual("<a:hlinkClick r:id=\"rId1\" />", Inner(Hyperlink.ToUrl("https://example.org/") with { History = true, HighlightClick = false, EndSounds = false }));
    }

    [TestMethod]
    public void Write_HoverElementNamesFollowTheOwner()
    {
        Hyperlink link = Hyperlink.NextSlide;

        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://hlinkshowjump?jump=nextslide\" />", WriteOne(link, HyperlinkTrigger.Click, HyperlinkOwnerKind.Shape).Inner);
        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://hlinkshowjump?jump=nextslide\" />", WriteOne(link, HyperlinkTrigger.Click, HyperlinkOwnerKind.Text).Inner);
        Assert.AreEqual("<a:hlinkHover r:id=\"\" action=\"ppaction://hlinkshowjump?jump=nextslide\" />", WriteOne(link, HyperlinkTrigger.Hover, HyperlinkOwnerKind.Shape).Inner);
        Assert.AreEqual("<a:hlinkMouseOver r:id=\"\" action=\"ppaction://hlinkshowjump?jump=nextslide\" />", WriteOne(link, HyperlinkTrigger.Hover, HyperlinkOwnerKind.Text).Inner);
    }

    [TestMethod]
    public void Write_Sound_UsesAnInternalAudioRelationship()
    {
        var bindings = new HyperlinkPartBindings { AddAudio = static _ => PartName.Parse("/ppt/media/media1.wav") };
        Hyperlink link = Hyperlink.NextSlide with { Sound = HyperlinkSound.FromWav("applause.wav", s_wav, builtIn: true) };

        WriteResult result = WriteOne(link, bindings: bindings);

        Assert.AreEqual(
            "<a:hlinkClick r:id=\"\" action=\"ppaction://hlinkshowjump?jump=nextslide\"><a:snd r:embed=\"rId1\" name=\"applause.wav\" builtIn=\"1\" /></a:hlinkClick>",
            result.Inner);
        Relationship relationship = result.Relationships[0];
        Assert.AreEqual(AudioType, relationship.Type);
        Assert.AreEqual("../media/media1.wav", relationship.Target);
        Assert.AreEqual(TargetMode.Internal, relationship.TargetMode);
    }

    [TestMethod]
    public void Write_SoundWithoutNameOrBuiltInFlag_LeavesThemOut()
    {
        var bindings = new HyperlinkPartBindings { AddAudio = static _ => PartName.Parse("/ppt/media/media2.wav") };
        Hyperlink link = Hyperlink.None with { Sound = HyperlinkSound.FromWav(string.Empty, s_wav) };

        string inner = Inner(link, bindings);

        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://noaction\"><a:snd r:embed=\"rId1\" /></a:hlinkClick>", inner);
    }

    [TestMethod]
    public void Write_TextColorSource_WritesTheExtensionFromTheExtensionTable()
    {
        Hyperlink link = Hyperlink.ToUrl("https://example.org/") with { ColorSource = HyperlinkColorSource.Text };

        WriteResult result = WriteOne(link);

        Assert.AreEqual(
            "<a:hlinkClick r:id=\"rId1\"><a:extLst><a:ext uri=\"" + ColorUri + "\"><ahyp:hlinkClr val=\"tx\" /></a:ext></a:extLst></a:hlinkClick>",
            result.Inner);
        StringAssert.Contains(result.Text, "xmlns:ahyp=\"" + Ahyp + "\"");
    }

    [TestMethod]
    public void Write_ThemeColorSource_WritesNoExtension()
    {
        string inner = Inner(Hyperlink.ToUrl("https://example.org/") with { ColorSource = HyperlinkColorSource.Theme });

        Assert.AreEqual("<a:hlinkClick r:id=\"rId1\" />", inner);
    }

    [TestMethod]
    public void Write_ColorSourceOfAHoverLinkOfText_UsesTheSameExtensionUri()
    {
        Hyperlink link = Hyperlink.NextSlide with { ColorSource = HyperlinkColorSource.Text };

        string inner = WriteOne(link, HyperlinkTrigger.Hover, HyperlinkOwnerKind.Text).Inner;

        StringAssert.Contains(inner, "<a:hlinkMouseOver ");
        StringAssert.Contains(inner, "<a:ext uri=\"" + ColorUri + "\">");
    }

    [TestMethod]
    public void Write_CharactersThatXmlForbids_AreWrittenAsReplacementCharacters()
    {
        Hyperlink link = Hyperlink.NextSlide with { Tooltip = "a\u0001b\ud83d\ude00c\ud800d" };

        string inner = Inner(link);

        StringAssert.Contains(inner, "tooltip=\"a\uFFFDb\ud83d\ude00c\uFFFDd\"");
    }

    [TestMethod]
    public void Write_RegisterNamespaces_DeclaresRelationshipsAndOnlyWhatTheLinkUses()
    {
        var plain = new NamespaceOrder("a", A);
        HyperlinkMapper.RegisterNamespaces(plain, Hyperlink.None);
        var url = new NamespaceOrder("a", A);
        HyperlinkMapper.RegisterNamespaces(url, Hyperlink.ToUrl("https://example.org/"));
        var colored = new NamespaceOrder("a", A);
        HyperlinkMapper.RegisterNamespaces(colored, Hyperlink.NextSlide with { ColorSource = HyperlinkColorSource.Text });

        Assert.IsFalse(plain.Contains("r"));
        Assert.IsTrue(url.Contains("r"));
        Assert.IsFalse(url.Contains("ahyp"));
        Assert.IsTrue(colored.Contains("ahyp"));
        Assert.ThrowsExactly<ArgumentNullException>(() => HyperlinkMapper.RegisterNamespaces(null!, Hyperlink.None));
    }

    [TestMethod]
    public void Write_ArgumentsAreChecked()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using var writer = new PptxXmlWriter(stream, scope, SlidePart);
        var host = new RelationshipHyperlinkHost(new RelationshipCollection(PartName.Parse(SlidePart)));

        Assert.ThrowsExactly<ArgumentNullException>(() => HyperlinkMapper.Write(null!, Hyperlink.None, null, HyperlinkTrigger.Click, HyperlinkOwnerKind.Shape, host));
        Assert.ThrowsExactly<ArgumentNullException>(() => HyperlinkMapper.Write(writer, Hyperlink.None, null, HyperlinkTrigger.Click, HyperlinkOwnerKind.Shape, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HyperlinkMapper.Write(writer, Hyperlink.None, null, (HyperlinkTrigger)9, HyperlinkOwnerKind.Shape, host));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HyperlinkMapper.Write(writer, Hyperlink.None, null, HyperlinkTrigger.Click, (HyperlinkOwnerKind)9, host));
    }

    // ---- macro links of a save that drops the project -------------------------------------------------------------------------------

    [TestMethod]
    public void Write_MacroLinkOfAPlan_IsWrittenAsNoActionAndOmitted()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var button = new AutoShape
        {
            ClickAction = Hyperlink.RunMacro("Alpha") with { Tooltip = "Run it", Sound = HyperlinkSound.FromWav("s.wav", s_wav) },
            HoverAction = Hyperlink.ToUrl("https://example.org/keep"),
        };
        slide.Shapes.Shapes.Add(button);
        var plan = MacroHyperlinkCleanup.Find(presentation);

        WriteResult click = WriteOne(button.ClickAction, HyperlinkTrigger.Click, container: button, cleanup: plan);
        WriteResult hover = WriteOne(button.HoverAction, HyperlinkTrigger.Hover, container: button, cleanup: plan);

        Assert.IsFalse(click.Written);
        Assert.AreEqual(string.Empty, click.Inner);
        Assert.AreEqual(0, click.Relationships.Count);
        Assert.AreEqual("<a:hlinkHover r:id=\"rId1\" />", hover.Inner);
        Assert.AreEqual(HyperlinkActionType.Macro, button.ClickAction!.ActionType, "The model is not changed.");
    }

    [TestMethod]
    public void Write_MacroLinkWithoutAPlan_IsWrittenAsAMacroAction()
    {
        string inner = Inner(Hyperlink.RunMacro("Alpha") with { Tooltip = "Run it" });

        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://macro?name=Alpha\" tooltip=\"Run it\" />", inner);
    }

    [TestMethod]
    public void Write_ARawMacroActionOfAPlan_IsDroppedToo()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var shape = new AutoShape { ClickAction = Hyperlink.Unknown("ppaction://macro", null) };
        slide.Shapes.Shapes.Add(shape);
        var plan = MacroHyperlinkCleanup.Find(presentation);

        Assert.IsFalse(WriteOne(shape.ClickAction, container: shape, cleanup: plan).Written);
    }

    [TestMethod]
    public void Write_LinkThatIsNotAMacroOfAPlan_IsWrittenAsStored()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var shape = new AutoShape { ClickAction = Hyperlink.RunMacro("Alpha") };
        slide.Shapes.Shapes.Add(shape);
        var plan = MacroHyperlinkCleanup.Find(presentation);
        shape.ClickAction = Hyperlink.NextSlide;

        string inner = WriteOne(shape.ClickAction, container: shape, cleanup: plan).Inner;

        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://hlinkshowjump?jump=nextslide\" />", inner);
    }

    [TestMethod]
    public void Write_MacroLinkOfAPlan_LeavesOutItsExtensionsToo()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var shape = new AutoShape { ClickAction = Hyperlink.RunMacro("Alpha") };
        slide.Shapes.Shapes.Add(shape);
        var plan = MacroHyperlinkCleanup.Find(presentation);

        WriteResult result = WriteOne(shape.ClickAction, container: shape, cleanup: plan, extensions: ["<a:ext uri=\"{55555555-5555-5555-5555-555555555555}\" />"]);

        Assert.IsFalse(result.Written);
    }

    [TestMethod]
    public void Write_APlanWithoutAContainer_IsRefused()
    {
        Presentation presentation = NewPresentation();
        var plan = MacroHyperlinkCleanup.Find(presentation);

        Assert.ThrowsExactly<ArgumentNullException>(() => WriteOne(Hyperlink.RunMacro("Alpha"), cleanup: plan));
    }

    // ---- raw extensions ------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_RawExtensions_AreWrittenBackAfterTheColorExtension()
    {
        const string Unknown = "<a:ext uri=\"{66666666-6666-6666-6666-666666666666}\"><x:k xmlns:x=\"urn:x\" v=\"1\" /></a:ext>";
        Hyperlink link = Hyperlink.NextSlide with { ColorSource = HyperlinkColorSource.Text };

        string inner = WriteOne(link, extensions: [Unknown]).Inner;

        Assert.AreEqual(
            "<a:hlinkClick r:id=\"\" action=\"ppaction://hlinkshowjump?jump=nextslide\"><a:extLst>"
            + "<a:ext uri=\"" + ColorUri + "\"><ahyp:hlinkClr val=\"tx\" /></a:ext>"
            + Unknown + "</a:extLst></a:hlinkClick>",
            inner);
    }

    [TestMethod]
    public void Write_NoActionWithOnlyRawExtensions_IsKept()
    {
        WriteResult result = WriteOne(Hyperlink.None, extensions: ["<a:ext uri=\"{77777777-7777-7777-7777-777777777777}\" />"]);

        Assert.IsTrue(result.Written);
        StringAssert.Contains(result.Inner, "action=\"ppaction://noaction\"");
        StringAssert.Contains(result.Inner, "{77777777-7777-7777-7777-777777777777}");
    }

    // ---- round trips ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_EveryActionAndAttribute_ComesBackEqual()
    {
        Presentation presentation = NewPresentation();
        _ = AddSlide(presentation);
        Slide target = AddSlide(presentation);
        CustomShow show = presentation.CustomShows.Add("Show", [target]);
        HyperlinkPartBindings slideBindings = SlideBindings(("/ppt/slides/slide2.xml", target));
        var bindings = new HyperlinkPartBindings
        {
            SlideOfPart = slideBindings.SlideOfPart,
            PartOfSlide = slideBindings.PartOfSlide,
            CustomShowById = id => presentation.CustomShows.FindById(id),
            AddAudio = static _ => PartName.Parse("/ppt/media/media1.wav"),
            ReadAudio = static part => part.Value == "/ppt/media/media1.wav" ? s_wav : null,
        };
        Hyperlink[] links =
        [
            Hyperlink.ToUrl("https://example.org/a?b=c&d=e#f"),
            Hyperlink.ToUrl("mailto:someone@example.org?subject=Hi%20there"),
            Hyperlink.ToUrl("relative/page.html"),
            Hyperlink.ToUrl("htp:/bad url"),
            Hyperlink.ToUrl("javascript:alert(1)", allowUnsafeScheme: true),
            Hyperlink.NextSlide,
            Hyperlink.PreviousSlide,
            Hyperlink.FirstSlide,
            Hyperlink.LastSlide,
            Hyperlink.LastViewedSlide,
            Hyperlink.EndShow,
            Hyperlink.StartStopMedia,
            Hyperlink.ToSlide(target),
            Hyperlink.ToCustomShow(show, returnAfter: true),
            Hyperlink.ToCustomShow(show, returnAfter: false),
            Hyperlink.OpenFile("file:///C:\\Docs\\report.docx"),
            Hyperlink.OpenPresentation("other deck.pptx"),
            Hyperlink.OpenPresentation("other deck.pptx", 6),
            Hyperlink.RunProgram("file:///C:\\Windows\\notepad.exe"),
            Hyperlink.RunMacro("Module1.Show All"),
            Hyperlink.InvokeOleVerb(2),
            Hyperlink.InvokeOleVerb(-3),
            Hyperlink.Unknown("ppaction://xyzzy?a=b", "https://example.org/z"),
            Hyperlink.Unknown("ppaction://xyzzy", null),
            Hyperlink.None with { Tooltip = "Only a tip" },
            Hyperlink.NextSlide with { Tooltip = "Tip \"quoted\" <&>", TargetFrame = "_blank", History = false, HighlightClick = true, EndSounds = true },
            Hyperlink.ToUrl("https://example.org/") with { ColorSource = HyperlinkColorSource.Text },
            Hyperlink.None with { Sound = HyperlinkSound.FromWav("applause.wav", s_wav, builtIn: true), ColorSource = HyperlinkColorSource.Text },
            Hyperlink.ToUrl("https://example.org/s") with { Sound = HyperlinkSound.FromWav(string.Empty, s_wav) },
        ];

        foreach (HyperlinkOwnerKind owner in new[] { HyperlinkOwnerKind.Shape, HyperlinkOwnerKind.Text })
        {
            foreach (HyperlinkTrigger trigger in new[] { HyperlinkTrigger.Click, HyperlinkTrigger.Hover })
            {
                foreach (Hyperlink link in links)
                {
                    WriteResult written = WriteOne(link, trigger, owner, bindings);
                    Assert.IsTrue(written.Written, link.ToString());

                    using var harness = new ReadHarness(written.Inner, bindings: bindings, relationships: r => CopyRelationships(written.Relationships, r));
                    HyperlinkRead read = harness.Read();

                    Assert.AreEqual(link, read.Link, written.Inner);
                    Assert.AreEqual(0, read.Extensions.Length);
                    harness.Sink.AssertNone();
                }
            }
        }
    }

    [TestMethod]
    public void RoundTrip_RawExtensions_AreStable()
    {
        const string Element =
            "<a:hlinkClick r:id=\"\" action=\"ppaction://noaction\"><a:extLst>"
            + "<a:ext uri=\"{88888888-8888-8888-8888-888888888888}\"><x:k xmlns:x=\"urn:x\" v=\"1\"><x:inner>text</x:inner></x:k></a:ext>"
            + "</a:extLst></a:hlinkClick>";
        using var harness = new ReadHarness(Element);
        HyperlinkRead read = harness.Read();

        WriteResult written = WriteOne(read.Link, extensions: read.Extensions);
        using var again = new ReadHarness(written.Inner);
        HyperlinkRead second = again.Read();

        Assert.AreEqual(1, read.Extensions.Length);
        CollectionAssert.AreEqual(read.Extensions.ToArray(), second.Extensions.ToArray());
        StringAssert.Contains(written.Inner, "<x:inner>text</x:inner>");
    }

    [TestMethod]
    public void RoundTrip_AFileThatPowerPointWrote_IsWrittenBackWithTheSameMeaning()
    {
        // The form of a hyperlink that PowerPoint writes for a run: the relationship, then the attributes in schema order.
        const string Element = "<a:hlinkClick r:id=\"rId2\" tooltip=\"Docs\" history=\"0\"/>";
        using var harness = new ReadHarness(Element, relationships: r => AddExternal(r, "rId2", "https://example.org/docs"));
        Hyperlink link = harness.Read().Link;

        WriteResult written = WriteOne(link, owner: HyperlinkOwnerKind.Text);

        Assert.AreEqual("<a:hlinkClick r:id=\"rId1\" tooltip=\"Docs\" history=\"0\" />", written.Inner);
        Assert.AreEqual("https://example.org/docs", written.Relationships[0].Target);
    }

    private static void CopyRelationships(RelationshipCollection from, RelationshipCollection to)
    {
        foreach (Relationship relationship in from)
        {
            _ = to.Add(relationship.Type, relationship.Target, relationship.TargetMode, relationship.Id);
        }
    }

    // ---- element names -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(false, false, "hlinkClick")]
    [DataRow(false, true, "hlinkClick")]
    [DataRow(true, false, "hlinkHover")]
    [DataRow(true, true, "hlinkMouseOver")]
    public void GetElementName_FollowsTheTriggerAndTheOwner(bool hover, bool text, string expected)
    {
        HyperlinkTrigger trigger = hover ? HyperlinkTrigger.Hover : HyperlinkTrigger.Click;
        HyperlinkOwnerKind owner = text ? HyperlinkOwnerKind.Text : HyperlinkOwnerKind.Shape;

        Assert.AreEqual(expected, HyperlinkMapper.GetElementName(trigger, owner));
    }
}
