// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Pptx.Parts;

/// <summary>
/// Tests of the view properties part (<see cref="ViewPropsPartMapper"/>, T21.04.07, FR-PPTX-137, SR-DOM-090 to SR-DOM-095): every view of <c>p:viewPr</c> with its attributes, the guides of
/// <c>p:guideLst</c> and the presentation-level <c>p15</c> lists that take precedence over them, the outline entries, and what the model does not know, read into
/// <see cref="Presentation.ViewProperties"/> and written back. The documents and the expected texts are written by hand from ECMA-376 Part 1 section 19.2.2 and [MS-PPTX] 2.2.11.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-137")]
[Requirement("SR-DOM-090")]
[Requirement("SR-DOM-091")]
[Requirement("SR-DOM-092")]
[Requirement("SR-DOM-093")]
[Requirement("SR-DOM-094")]
[Requirement("SR-DOM-095")]
public sealed class ViewPropsPartMapperTests
{
    private const string PartName = "/ppt/viewProps.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string P15 = "http://schemas.microsoft.com/office/powerpoint/2012/main";
    private const string X = "urn:test:x";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";
    private const string DefaultScale = "<p:scale><a:sx n=\"1\" d=\"1\"/><a:sy n=\"1\" d=\"1\"/></p:scale><p:origin x=\"0\" y=\"0\"/>";
    private const string Scale = "<p:scale><a:sx n=\"100\" d=\"100\"/><a:sy n=\"100\" d=\"100\"/></p:scale><p:origin x=\"0\" y=\"0\"/>";

    // p15 joins the understood namespaces of the reader at M4 (spec 06); here the reader of a deck of that milestone is used.
    private static readonly MceOptions s_mce = new() { Understood = PptxUnderstoodNamespaces.Default.With(P15) };

    private static readonly Guid s_seed = new("7a1d2b0c-3e44-4c5f-9a10-6b2f8e0d1c33");

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // One read of one part into a new presentation (optionally prepared by the test): what was read, kept and reported. The slides of the presentation are named by the
    // relationship IDs rId1, rId2 and so on, in their order.
    private sealed class Loaded : IDisposable
    {
        public Loaded(string xml, int slideCount = 0, Presentation? existing = null)
        {
            Presentation = existing ?? Presentation.Create(new CreateOptions { IdSeed = s_seed });
            for (int i = 0; i < slideCount; i++)
            {
                _ = AddSlide(Presentation);
            }

            Sink = new RecordingDiagnosticsSink();
            PartNode = new TestNode("viewProps part");
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            var context = new PptxReadContext(scope, mceOptions: s_mce);
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
            var recorder = new PreservedXmlRecorder(reader, PartNode, scope);
            Presentation presentation = Presentation;
            ViewPropsPartMapper.Read(context, reader, presentation, recorder, id => SlideOf(presentation, id));
            while (reader.Read())
            {
            }

            recorder.Complete();
        }

        public Presentation Presentation { get; }

        public RecordingDiagnosticsSink Sink { get; }

        public TestNode PartNode { get; }

        public ViewProperties View => Presentation.ViewProperties;

        public string Write()
        {
            return WritePart(Presentation);
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }
    }

    private static Slide? SlideOf(Presentation presentation, string id)
    {
        if (id.StartsWith("rId", StringComparison.Ordinal) && int.TryParse(id.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            && number >= 1 && number <= presentation.Slides.Count)
        {
            return presentation.Slides[number - 1];
        }

        return null;
    }

    private static string? RelationshipIdOf(Presentation presentation, Slide slide)
    {
        for (int i = 0; i < presentation.Slides.Count; i++)
        {
            if (ReferenceEquals(presentation.Slides[i], slide))
            {
                return "rId" + (i + 1).ToString(CultureInfo.InvariantCulture);
            }
        }

        return null;
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static string WritePart(Presentation presentation)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            var emitter = new PreservedXmlEmitter(scope);
            ViewPropsPartMapper.Write(writer, emitter, presentation, slide => RelationshipIdOf(presentation, slide));
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // Preserved fragments of other namespaces are written as self-contained XML with their own declarations: the comparison is of the infoset (names, attribute order, text)
    // without the declarations.
    private static void AssertSameXml(string expected, string actual)
    {
        XElement expectedRoot = WithoutDeclarations(expected);
        XElement actualRoot = WithoutDeclarations(actual);
        Assert.IsTrue(XNode.DeepEquals(expectedRoot, actualRoot), FirstDifference(expectedRoot, actualRoot) + "\n" + actual);
    }

    private static string FirstDifference(XElement expected, XElement actual)
    {
        if (expected.Name != actual.Name || !expected.Attributes().Select(static a => a.ToString()).SequenceEqual(actual.Attributes().Select(static a => a.ToString())))
        {
            return "expected <" + expected.Name.LocalName + " " + string.Join(" ", expected.Attributes()) + "> but was <" + actual.Name.LocalName + " " + string.Join(" ", actual.Attributes()) + ">";
        }

        XNode[] expectedNodes = expected.Nodes().ToArray();
        XNode[] actualNodes = actual.Nodes().ToArray();
        for (int i = 0; i < Math.Min(expectedNodes.Length, actualNodes.Length); i++)
        {
            if (expectedNodes[i] is XElement e && actualNodes[i] is XElement a)
            {
                string inner = FirstDifference(e, a);
                if (inner.Length != 0)
                {
                    return expected.Name.LocalName + "/" + inner;
                }
            }
            else if (!XNode.DeepEquals(expectedNodes[i], actualNodes[i]))
            {
                return expected.Name.LocalName + ": node " + i.ToString(CultureInfo.InvariantCulture) + " differs";
            }
        }

        return expectedNodes.Length == actualNodes.Length ? string.Empty : expected.Name.LocalName + ": expected " + expectedNodes.Length.ToString(CultureInfo.InvariantCulture) + " children but was " + actualNodes.Length.ToString(CultureInfo.InvariantCulture);
    }

    private static XElement WithoutDeclarations(string xml)
    {
        XElement root = XDocument.Parse(xml).Root!;
        foreach (XElement element in root.DescendantsAndSelf())
        {
            element.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        }

        return root;
    }

    private static string View(string content, string rootAttributes = "", string extraNamespaces = "")
    {
        return Declaration + "<p:viewPr xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\"" + extraNamespaces + rootAttributes + ">" + content + "</p:viewPr>";
    }

    private static string CView(string attributes = "")
    {
        return "<p:cViewPr" + attributes + ">" + Scale + "</p:cViewPr>";
    }

    // The common view that the writer writes for a view that declares nothing: the schema requires it, with the defaults of the model.
    private static string DefaultCView()
    {
        return "<p:cViewPr>" + DefaultScale + "</p:cViewPr>";
    }

    // The p15 lists of p:presentation: an extension list read through the table of the mapper into the presentation.
    private static RecordingDiagnosticsSink ReadPresentationExtensions(Presentation presentation, string extensions)
    {
        var sink = new RecordingDiagnosticsSink();
        string xml = Declaration + "<p:extLst xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:p15=\"" + P15 + "\">" + extensions + "</p:extLst>";
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope, mceOptions: s_mce);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "/ppt/presentation.xml", ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, new TestNode("presentation"), scope);
        _ = reader.MoveToContent();
        _ = ExtensionListHandler.Default.Read(context, reader, recorder, P, "presentation", presentation);
        while (reader.Read())
        {
        }

        recorder.Complete();
        return sink;
    }

    private static string SlideGuideExtension(string guides)
    {
        return "<p:ext uri=\"{EFAFB233-063F-42B5-8137-9DF3F51BA10A}\"><p15:sldGuideLst>" + guides + "</p15:sldGuideLst></p:ext>";
    }

    private static string NotesGuideExtension(string guides)
    {
        return "<p:ext uri=\"{2D200454-40CA-4A62-9FC3-DE9A4176ACB9}\"><p15:notesGuideLst>" + guides + "</p15:notesGuideLst></p:ext>";
    }

    // ---- reading the root -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_LastViewTokens_CoverEveryViewOfTheSchema()
    {
        string[] tokens = ["sldView", "sldMasterView", "notesView", "handoutView", "notesMasterView", "outlineView", "sldSorterView", "sldThumbnailView"];
        ViewType[] views =
        [
            ViewType.Slide, ViewType.SlideMaster, ViewType.Notes, ViewType.Handout, ViewType.NotesMaster, ViewType.Outline, ViewType.SlideSorter, ViewType.SlideThumbnail,
        ];
        for (int i = 0; i < tokens.Length; i++)
        {
            using var loaded = new Loaded(View(string.Empty, " lastView=\"" + tokens[i] + "\""));
            Assert.AreEqual(views[i], loaded.View.LastView, tokens[i]);
            loaded.Sink.AssertNone();
        }
    }

    [TestMethod]
    public void Read_RootAttributes_MapLastViewAndShowComments()
    {
        using var shown = new Loaded(View(string.Empty, " lastView=\"outlineView\" showComments=\"1\""));
        using var hidden = new Loaded(View(string.Empty, " showComments=\"0\""));
        using var plain = new Loaded(View(string.Empty));

        Assert.AreEqual(true, shown.View.ShowComments);
        Assert.AreEqual(false, hidden.View.ShowComments);
        Assert.AreEqual(ViewType.NotDefined, hidden.View.LastView);
        Assert.AreEqual(ViewType.NotDefined, plain.View.LastView);
        Assert.IsNull(plain.View.ShowComments);
        Assert.IsNull(plain.View.Normal);
        Assert.IsNull(plain.View.Slide);
        Assert.IsNull(plain.View.Notes);
        Assert.IsNull(plain.View.Outline);
        Assert.IsNull(plain.View.NotesText);
        Assert.IsNull(plain.View.Sorter);
        Assert.IsNull(plain.View.GridSpacing);
    }

    [TestMethod]
    public void Read_AnUnknownLastView_IsIgnoredAndReported()
    {
        using var loaded = new Loaded(View(string.Empty, " lastView=\"cinemaView\""));

        Assert.AreEqual(ViewType.NotDefined, loaded.View.LastView);
        Assert.AreEqual(1, loaded.Sink.With("PS0410").Count);
    }

    [TestMethod]
    public void Read_ARootThatIsNotViewPr_IsReportedAndNothingIsRead()
    {
        string xml = Declaration + "<p:presentationPr xmlns:p=\"" + P + "\"><p:normalViewPr/></p:presentationPr>";

        using var loaded = new Loaded(xml);

        loaded.Sink.AssertCodes("PS2108");
        Assert.IsNull(loaded.View.Normal);
    }

    [TestMethod]
    public void Read_GridSpacing_ReadsTheSize()
    {
        using var loaded = new Loaded(View("<p:gridSpacing cx=\"72008\" cy=\"36004\"/>"));

        Assert.AreEqual(new Size2D(new Length(72_008), new Length(36_004)), loaded.View.GridSpacing);
        loaded.Sink.AssertNone();
    }

    // ---- the normal view --------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_NormalView_MapsEveryAttributeAndBothRestoredPanes()
    {
        string xml = View(
            "<p:normalViewPr showOutlineIcons=\"0\" snapVertSplitter=\"1\" vertBarState=\"minimized\" horzBarState=\"maximized\" preferSingleView=\"1\">"
            + "<p:restoredLeft sz=\"20000\" autoAdjust=\"0\"/><p:restoredTop sz=\"75500\"/></p:normalViewPr>");

        using var loaded = new Loaded(xml);

        NormalViewProperties? normal = loaded.View.Normal;
        Assert.IsNotNull(normal);
        Assert.AreEqual(false, normal.ShowOutlineIcons);
        Assert.AreEqual(true, normal.SnapVerticalSplitter);
        Assert.AreEqual(SplitterBarState.Minimized, normal.VerticalBarState);
        Assert.AreEqual(SplitterBarState.Maximized, normal.HorizontalBarState);
        Assert.AreEqual(true, normal.PreferSingleView);
        Assert.AreEqual(new RestoredRegion(new Ratio(20_000), false), normal.RestoredLeft);
        Assert.AreEqual(new RestoredRegion(new Ratio(75_500), null), normal.RestoredTop);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_SplitterBarStates_CoverEveryValueOfTheSchema()
    {
        string[] tokens = ["minimized", "restored", "maximized"];
        SplitterBarState[] states = [SplitterBarState.Minimized, SplitterBarState.Restored, SplitterBarState.Maximized];
        for (int i = 0; i < tokens.Length; i++)
        {
            using var loaded = new Loaded(View("<p:normalViewPr vertBarState=\"" + tokens[i] + "\" horzBarState=\"" + tokens[i] + "\"/>"));
            Assert.AreEqual(states[i], loaded.View.Normal!.VerticalBarState, tokens[i]);
            Assert.AreEqual(states[i], loaded.View.Normal.HorizontalBarState, tokens[i]);
        }
    }

    [TestMethod]
    public void Read_NormalViewWithoutAttributes_DeclaresNothing()
    {
        using var loaded = new Loaded(View("<p:normalViewPr/>"));

        NormalViewProperties? normal = loaded.View.Normal;
        Assert.IsNotNull(normal);
        Assert.IsNull(normal.ShowOutlineIcons);
        Assert.IsNull(normal.SnapVerticalSplitter);
        Assert.IsNull(normal.VerticalBarState);
        Assert.IsNull(normal.HorizontalBarState);
        Assert.IsNull(normal.PreferSingleView);
        Assert.IsNull(normal.RestoredLeft);
        Assert.IsNull(normal.RestoredTop);
    }

    [TestMethod]
    public void Read_AnUnknownBarState_IsIgnoredAndReported()
    {
        using var loaded = new Loaded(View("<p:normalViewPr vertBarState=\"folded\"/>"));

        Assert.IsNull(loaded.View.Normal!.VerticalBarState);
        Assert.AreEqual(1, loaded.Sink.With("PS0410").Count);
    }

    // ---- the slide and notes views, the common view properties and the guides -------------------------------------------------------------------

    [TestMethod]
    public void Read_SlideView_MapsFlagsScaleOriginAndGuides()
    {
        string xml = View(
            "<p:slideViewPr><p:cSldViewPr snapToGrid=\"0\" snapToObjects=\"1\" showGuides=\"1\">"
            + "<p:cViewPr varScale=\"1\"><p:scale><a:sx n=\"125\" d=\"100\"/><a:sy n=\"3\" d=\"4\"/></p:scale><p:origin x=\"-72\" y=\"-102\"/></p:cViewPr>"
            + "<p:guideLst><p:guide orient=\"horz\" pos=\"2160\"/><p:guide pos=\"3840\"/><p:guide orient=\"vert\" pos=\"-144\"/></p:guideLst>"
            + "</p:cSldViewPr></p:slideViewPr>");

        using var loaded = new Loaded(xml);

        CommonSlideViewProperties? slide = loaded.View.Slide;
        Assert.IsNotNull(slide);
        Assert.AreEqual(false, slide.SnapToGrid);
        Assert.AreEqual(true, slide.SnapToObjects);
        Assert.AreEqual(true, slide.ShowGuides);
        Assert.AreEqual(true, slide.VariableScale);
        Assert.AreEqual(new Rational(125, 100), slide.ScaleX);
        Assert.AreEqual(new Rational(3, 4), slide.ScaleY);
        Assert.AreEqual(new Point2D(new Length(-72), new Length(-102)), slide.Origin);
        Assert.AreEqual(3, slide.Guides.Count);

        // A position is in master units of 1/576 inch, 1587.5 EMU each: 2160 units are 3.75 inches, 3840 units 6.6667 inches and -144 units a quarter inch backwards.
        Assert.AreEqual(DrawingGuideOrientation.Horizontal, slide.Guides[0].Orientation);
        Assert.AreEqual(new Length(3_429_000), slide.Guides[0].Position);
        Assert.AreEqual(DrawingGuideOrientation.Vertical, slide.Guides[1].Orientation);
        Assert.AreEqual(new Length(6_096_000), slide.Guides[1].Position);
        Assert.AreEqual(DrawingGuideOrientation.Vertical, slide.Guides[2].Orientation);
        Assert.AreEqual(new Length(-228_600), slide.Guides[2].Position);
        Assert.IsNull(slide.Guides[0].Id);
        Assert.IsNull(slide.Guides[0].Name);
        Assert.IsNull(slide.Guides[0].Color);
        Assert.IsFalse(slide.Guides[0].UserDrawn);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_NotesView_MapsIntoTheNotesViewAndNotTheSlideView()
    {
        string xml = View("<p:notesViewPr><p:cSldViewPr snapToGrid=\"0\">" + CView() + "<p:guideLst><p:guide orient=\"horz\" pos=\"576\"/></p:guideLst></p:cSldViewPr></p:notesViewPr>");

        using var loaded = new Loaded(xml);

        Assert.IsNull(loaded.View.Slide);
        CommonSlideViewProperties? notes = loaded.View.Notes;
        Assert.IsNotNull(notes);
        Assert.AreEqual(false, notes.SnapToGrid);
        Assert.AreEqual(1, notes.Guides.Count);
        Assert.AreEqual(new Length(914_400), notes.Guides[0].Position);
        Assert.AreEqual(DrawingGuideOrientation.Horizontal, notes.Guides[0].Orientation);
    }

    [TestMethod]
    public void Read_CommonViewWithoutValues_DeclaresNothing()
    {
        using var loaded = new Loaded(View("<p:slideViewPr><p:cSldViewPr><p:cViewPr/></p:cSldViewPr></p:slideViewPr>"));

        CommonSlideViewProperties slide = loaded.View.Slide!;
        Assert.IsNull(slide.SnapToGrid);
        Assert.IsNull(slide.SnapToObjects);
        Assert.IsNull(slide.ShowGuides);
        Assert.IsNull(slide.VariableScale);
        Assert.IsNull(slide.ScaleX);
        Assert.IsNull(slide.ScaleY);
        Assert.IsNull(slide.Origin);
        Assert.AreEqual(0, slide.Guides.Count);
    }

    [TestMethod]
    public void Read_AZeroDenominatorOfTheScale_IsKeptAndReportedOnce()
    {
        string xml = View("<p:slideViewPr><p:cSldViewPr><p:cViewPr><p:scale><a:sx n=\"1\" d=\"0\"/><a:sy n=\"2\" d=\"0\"/></p:scale><p:origin x=\"0\" y=\"0\"/></p:cViewPr></p:cSldViewPr></p:slideViewPr>");

        using var loaded = new Loaded(xml);

        Assert.AreEqual(new Rational(1, 0), loaded.View.Slide!.ScaleX);
        Assert.AreEqual(new Rational(2, 0), loaded.View.Slide.ScaleY);
        Assert.AreEqual(1, loaded.Sink.With("PS0430").Count);
    }

    [TestMethod]
    public void Read_AGuideWithAnUnknownOrientation_IsAVerticalGuideAndReported()
    {
        string xml = View("<p:slideViewPr><p:cSldViewPr>" + CView() + "<p:guideLst><p:guide orient=\"diag\" pos=\"10\"/></p:guideLst></p:cSldViewPr></p:slideViewPr>");

        using var loaded = new Loaded(xml);

        Assert.AreEqual(DrawingGuideOrientation.Vertical, loaded.View.Slide!.Guides[0].Orientation);
        Assert.AreEqual(1, loaded.Sink.With("PS0410").Count);
    }

    // ---- the outline, notes text and sorter views ---------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_OutlineView_MapsTheCollapsedStateOfTheSlides()
    {
        string xml = View(
            "<p:outlineViewPr>" + CView()
            + "<p:sldLst><p:sld r:id=\"rId2\" collapse=\"1\"/><p:sld r:id=\"rId1\"/><p:sld r:id=\"rId3\" collapse=\"0\"/></p:sldLst></p:outlineViewPr>");

        using var loaded = new Loaded(xml, slideCount: 3);

        OutlineViewProperties? outline = loaded.View.Outline;
        Assert.IsNotNull(outline);
        Assert.AreEqual(3, outline.Entries.Count);
        Assert.AreSame(loaded.Presentation.Slides[1], outline.Entries[0].Slide);
        Assert.IsTrue(outline.Entries[0].Collapsed);
        Assert.AreSame(loaded.Presentation.Slides[0], outline.Entries[1].Slide);
        Assert.IsFalse(outline.Entries[1].Collapsed);
        Assert.AreSame(loaded.Presentation.Slides[2], outline.Entries[2].Slide);
        Assert.IsFalse(outline.Entries[2].Collapsed);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_AnOutlineEntryThatNamesNoSlide_IsDroppedAndReported()
    {
        string xml = View("<p:outlineViewPr>" + CView() + "<p:sldLst><p:sld r:id=\"rId9\" collapse=\"1\"/><p:sld r:id=\"rId1\" collapse=\"1\"/><p:sld collapse=\"1\"/></p:sldLst></p:outlineViewPr>");

        using var loaded = new Loaded(xml, slideCount: 1);

        Assert.AreEqual(1, loaded.View.Outline!.Entries.Count);
        Assert.AreSame(loaded.Presentation.Slides[0], loaded.View.Outline.Entries[0].Slide);
        // The same problem of the same attribute is reported once per part (FR-DIA-042).
        Assert.AreEqual(1, loaded.Sink.With("PS0410").Count);
    }

    [TestMethod]
    public void Read_OutlineViewWithoutAList_HasNoEntries()
    {
        using var loaded = new Loaded(View("<p:outlineViewPr varScale=\"1\"/>"));

        Assert.IsNotNull(loaded.View.Outline);
        Assert.AreEqual(0, loaded.View.Outline.Entries.Count);
    }

    [TestMethod]
    public void Read_NotesTextAndSorterViews_MapTheirCommonPropertiesAndTheFormattingFlag()
    {
        string xml = View(
            "<p:notesTextViewPr><p:cViewPr varScale=\"1\"><p:scale><a:sx n=\"50\" d=\"100\"/><a:sy n=\"50\" d=\"100\"/></p:scale><p:origin x=\"5\" y=\"6\"/></p:cViewPr></p:notesTextViewPr>"
            + "<p:sorterViewPr showFormatting=\"0\"><p:cViewPr><p:scale><a:sx n=\"1\" d=\"2\"/><a:sy n=\"3\" d=\"4\"/></p:scale><p:origin x=\"7\" y=\"8\"/></p:cViewPr></p:sorterViewPr>");

        using var loaded = new Loaded(xml);

        NotesTextViewProperties? notesText = loaded.View.NotesText;
        Assert.IsNotNull(notesText);
        Assert.AreEqual(true, notesText.VariableScale);
        Assert.AreEqual(new Rational(50, 100), notesText.ScaleX);
        Assert.AreEqual(new Point2D(new Length(5), new Length(6)), notesText.Origin);
        SorterViewProperties? sorter = loaded.View.Sorter;
        Assert.IsNotNull(sorter);
        Assert.AreEqual(false, sorter.ShowFormatting);
        Assert.AreEqual(new Rational(1, 2), sorter.ScaleX);
        Assert.AreEqual(new Rational(3, 4), sorter.ScaleY);
        Assert.AreEqual(new Point2D(new Length(7), new Length(8)), sorter.Origin);
        loaded.Sink.AssertNone();
    }

    // ---- the presentation-level guide lists -------------------------------------------------------------------------------------------

    [TestMethod]
    public void ReadPresentationExtensions_GuideLists_MapIdNameColorAndTheUserDrawnFlag()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        string slideGuides =
            "<p15:guide id=\"1\" name=\"Margin\" orient=\"horz\" pos=\"2160\" userDrawn=\"1\"><p15:clr><a:srgbClr val=\"FF0000\"/></p15:clr></p15:guide>"
            + "<p15:guide id=\"7\" pos=\"3840\"/>";
        string notesGuides = "<p15:guide id=\"2\" orient=\"vert\" pos=\"576\"/>";

        RecordingDiagnosticsSink sink = ReadPresentationExtensions(presentation, SlideGuideExtension(slideGuides) + NotesGuideExtension(notesGuides));

        CommonSlideViewProperties slide = presentation.ViewProperties.Slide!;
        Assert.AreEqual(2, slide.Guides.Count);
        DrawingGuide first = slide.Guides[0];
        Assert.AreEqual(1u, first.Id);
        Assert.AreEqual("Margin", first.Name);
        Assert.AreEqual(DrawingGuideOrientation.Horizontal, first.Orientation);
        Assert.AreEqual(new Length(3_429_000), first.Position);
        Assert.IsTrue(first.UserDrawn);
        Assert.AreEqual(new Rgb24(0xFF, 0x00, 0x00), first.Color);
        DrawingGuide second = slide.Guides[1];
        Assert.AreEqual(7u, second.Id);
        Assert.IsNull(second.Name);
        Assert.AreEqual(DrawingGuideOrientation.Vertical, second.Orientation);
        Assert.AreEqual(new Length(6_096_000), second.Position);
        Assert.IsFalse(second.UserDrawn);
        Assert.IsNull(second.Color);
        CommonSlideViewProperties notes = presentation.ViewProperties.Notes!;
        Assert.AreEqual(1, notes.Guides.Count);
        Assert.AreEqual(2u, notes.Guides[0].Id);
        Assert.AreEqual(new Length(914_400), notes.Guides[0].Position);
        sink.AssertNone();
    }

    [TestMethod]
    public void Read_APresentationLevelListReadFirst_TakesPrecedenceOverGuideLst()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        _ = ReadPresentationExtensions(presentation, SlideGuideExtension("<p15:guide id=\"1\" name=\"Kept\" orient=\"horz\" pos=\"1152\"/>"));
        string xml = View("<p:slideViewPr><p:cSldViewPr snapToGrid=\"0\">" + CView() + "<p:guideLst><p:guide pos=\"100\"/><p:guide pos=\"200\"/></p:guideLst></p:cSldViewPr></p:slideViewPr>");

        using var loaded = new Loaded(xml, existing: presentation);

        CommonSlideViewProperties slide = loaded.View.Slide!;
        Assert.AreEqual(false, slide.SnapToGrid);
        Assert.AreEqual(1, slide.Guides.Count);
        Assert.AreEqual("Kept", slide.Guides[0].Name);
        Assert.AreEqual(new Length(1_828_800), slide.Guides[0].Position);
    }

    [TestMethod]
    public void Read_APresentationLevelListReadAfterwards_ReplacesTheGuidesOfGuideLst()
    {
        string xml = View("<p:slideViewPr><p:cSldViewPr>" + CView() + "<p:guideLst><p:guide pos=\"100\"/><p:guide pos=\"200\"/></p:guideLst></p:cSldViewPr></p:slideViewPr>");
        using var loaded = new Loaded(xml);
        Assert.AreEqual(2, loaded.View.Slide!.Guides.Count);

        _ = ReadPresentationExtensions(loaded.Presentation, SlideGuideExtension("<p15:guide id=\"3\" name=\"Only\" orient=\"horz\" pos=\"576\"/>"));

        Assert.AreEqual(1, loaded.View.Slide.Guides.Count);
        Assert.AreEqual("Only", loaded.View.Slide.Guides[0].Name);
        Assert.AreEqual(DrawingGuideOrientation.Horizontal, loaded.View.Slide.Guides[0].Orientation);
    }

    [TestMethod]
    public void Read_ANotesListDoesNotTouchTheSlideGuides()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        _ = ReadPresentationExtensions(presentation, NotesGuideExtension("<p15:guide id=\"1\" pos=\"10\"/>"));
        string xml = View("<p:slideViewPr><p:cSldViewPr>" + CView() + "<p:guideLst><p:guide pos=\"576\"/></p:guideLst></p:cSldViewPr></p:slideViewPr>");

        using var loaded = new Loaded(xml, existing: presentation);

        Assert.AreEqual(1, loaded.View.Slide!.Guides.Count);
        Assert.AreEqual(new Length(914_400), loaded.View.Slide.Guides[0].Position);
        Assert.AreEqual(1, loaded.View.Notes!.Guides.Count);
    }

    // ---- round trips ------------------------------------------------------------------------------------------------------------------

    private static string FullPart()
    {
        return View(
            "<p:normalViewPr showOutlineIcons=\"0\" snapVertSplitter=\"1\" vertBarState=\"minimized\" horzBarState=\"maximized\" preferSingleView=\"1\">"
            + "<p:restoredLeft sz=\"15620\" autoAdjust=\"0\"/><p:restoredTop sz=\"94660\"/></p:normalViewPr>"
            + "<p:slideViewPr><p:cSldViewPr snapToGrid=\"0\" snapToObjects=\"1\" showGuides=\"1\">"
            + "<p:cViewPr varScale=\"1\"><p:scale><a:sx n=\"125\" d=\"100\"/><a:sy n=\"3\" d=\"4\"/></p:scale><p:origin x=\"-72\" y=\"-102\"/></p:cViewPr>"
            + "<p:guideLst><p:guide orient=\"horz\" pos=\"2160\"/><p:guide pos=\"3840\"/></p:guideLst></p:cSldViewPr></p:slideViewPr>"
            + "<p:outlineViewPr>" + CView()
            + "<p:sldLst><p:sld r:id=\"rId2\" collapse=\"1\"/><p:sld r:id=\"rId1\"/></p:sldLst></p:outlineViewPr>"
            + "<p:notesTextViewPr>" + CView(" varScale=\"1\"") + "</p:notesTextViewPr>"
            + "<p:sorterViewPr showFormatting=\"0\">" + CView() + "</p:sorterViewPr>"
            + "<p:notesViewPr><p:cSldViewPr snapToGrid=\"0\">" + CView() + "<p:guideLst><p:guide orient=\"horz\" pos=\"576\"/></p:guideLst></p:cSldViewPr></p:notesViewPr>"
            + "<p:gridSpacing cx=\"72008\" cy=\"72008\"/>",
            " lastView=\"sldSorterView\" showComments=\"0\"");
    }

    [TestMethod]
    public void RoundTrip_EveryViewInSchemaOrder_ComesBackAsWritten()
    {
        string xml = FullPart();

        using var loaded = new Loaded(xml, slideCount: 2);

        AssertSameXml(xml, loaded.Write());
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void RoundTrip_TwiceFromTheSameModel_GivesTheSameBytes()
    {
        using var loaded = new Loaded(FullPart(), slideCount: 2);

        Assert.AreEqual(loaded.Write(), loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_ZeroDenominatorsAndLargeOrigins_AreWrittenAsRead()
    {
        string xml = View(
            "<p:slideViewPr><p:cSldViewPr><p:cViewPr><p:scale><a:sx n=\"1\" d=\"0\"/><a:sy n=\"-5\" d=\"7\"/></p:scale><p:origin x=\"2147483647\" y=\"-2147483648\"/></p:cViewPr></p:cSldViewPr></p:slideViewPr>");

        using var loaded = new Loaded(xml);

        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_UnknownContentOfTheRootAndOfTheViews_StaysWhereItStood()
    {
        string xml = View(
            "<x:first/>"
            + "<p:normalViewPr showOutlineIcons=\"0\" x:n=\"1\"><x:inNormal/><p:restoredLeft sz=\"15620\"/><x:midNormal/><p:restoredTop sz=\"94660\"/><x:endNormal/></p:normalViewPr>"
            + "<x:afterNormal/>"
            + "<p:slideViewPr><x:inSlide/>"
            + "<p:cSldViewPr snapToGrid=\"0\" x:c=\"1\"><x:beforeView/>"
            + "<p:cViewPr><x:beforeScale/><p:scale><a:sx n=\"1\" d=\"1\"/><a:sy n=\"1\" d=\"1\"/></p:scale><x:betweenScaleAndOrigin/><p:origin x=\"0\" y=\"0\"/><x:afterOrigin/></p:cViewPr>"
            + "<x:afterView/><p:guideLst><p:guide pos=\"576\"/></p:guideLst><x:afterGuides/></p:cSldViewPr>"
            + "<x:endSlide/></p:slideViewPr>"
            + "<p:outlineViewPr><x:inOutline/>" + CView(" varScale=\"1\" x:v=\"2\"")
            + "<p:sldLst><x:beforeEntries/><p:sld r:id=\"rId1\" collapse=\"1\"/><x:afterEntries/></p:sldLst><x:endOutline/></p:outlineViewPr>"
            + "<p:notesTextViewPr><x:inText/>" + CView() + "<x:endText/></p:notesTextViewPr>"
            + "<p:sorterViewPr showFormatting=\"1\" x:s=\"3\"><x:inSorter/>" + CView() + "<x:endSorter/></p:sorterViewPr>"
            + "<p:notesViewPr><x:inNotes/><p:cSldViewPr x:c=\"4\">" + CView() + "</p:cSldViewPr></p:notesViewPr>"
            + "<x:beforeGrid/><p:gridSpacing cx=\"1\" cy=\"2\"/><x:last/>",
            " lastView=\"notesView\" x:version=\"2\"",
            " xmlns:x=\"" + X + "\"");

        using var loaded = new Loaded(xml, slideCount: 1);

        Assert.IsTrue(loaded.View.HasPreserved);
        Assert.IsTrue(loaded.View.Normal!.HasPreserved);
        Assert.IsTrue(loaded.View.Slide!.HasPreserved);
        Assert.IsTrue(loaded.View.Outline!.HasPreserved);
        Assert.IsTrue(loaded.View.NotesText!.HasPreserved);
        Assert.IsTrue(loaded.View.Sorter!.HasPreserved);
        Assert.IsTrue(loaded.View.Notes!.HasPreserved);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_PreservedContentOfASlideView_FollowsItsPlaceWhenGuidesAreAddedOrRemoved()
    {
        string content =
            "<p:slideViewPr><x:inSlide/><p:cSldViewPr><x:beforeView/>" + CView() + "<x:afterView/>"
            + "<p:guideLst><p:guide pos=\"576\"/><p:guide pos=\"1152\"/></p:guideLst><x:afterGuides/></p:cSldViewPr><x:endSlide/></p:slideViewPr>";
        string xml = View(content, string.Empty, " xmlns:x=\"" + X + "\"");
        using var loaded = new Loaded(xml);
        CommonSlideViewProperties slide = loaded.View.Slide!;
        Assert.AreEqual(2, slide.Guides.Count);

        // The guides are the known children of the view, so the payloads shift with them (PreservedContent): the writer names each place again whatever the count.
        _ = slide.Guides.Add(DrawingGuideOrientation.Horizontal, new Length(1_828_800));
        slide.Guides.RemoveAt(0);

        string expected = View(
            "<p:slideViewPr><x:inSlide/><p:cSldViewPr><x:beforeView/>" + CView() + "<x:afterView/>"
            + "<p:guideLst><p:guide pos=\"1152\"/><p:guide orient=\"horz\" pos=\"1152\"/></p:guideLst><x:afterGuides/></p:cSldViewPr><x:endSlide/></p:slideViewPr>",
            string.Empty,
            " xmlns:x=\"" + X + "\"");
        AssertSameXml(expected, loaded.Write());

        slide.Guides.Clear();
        AssertSameXml(View(content.Replace("<p:guideLst><p:guide pos=\"576\"/><p:guide pos=\"1152\"/></p:guideLst>", string.Empty, StringComparison.Ordinal), string.Empty, " xmlns:x=\"" + X + "\""), loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_PreservedContentOfASlideViewReadAfterAPresentationLevelList_KeepsItsPlace()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        _ = ReadPresentationExtensions(presentation, SlideGuideExtension("<p15:guide id=\"1\" orient=\"horz\" pos=\"576\"/><p15:guide id=\"2\" pos=\"1152\"/>"));
        string xml = View(
            "<p:slideViewPr><x:inSlide/><p:cSldViewPr>" + CView() + "<x:afterView/><p:guideLst><p:guide pos=\"1\"/></p:guideLst><x:afterGuides/></p:cSldViewPr><x:endSlide/></p:slideViewPr>",
            string.Empty,
            " xmlns:x=\"" + X + "\"");

        using var loaded = new Loaded(xml, existing: presentation);

        string expected = View(
            "<p:slideViewPr><x:inSlide/><p:cSldViewPr>" + CView() + "<x:afterView/><p:guideLst><p:guide orient=\"horz\" pos=\"576\"/><p:guide pos=\"1152\"/></p:guideLst><x:afterGuides/></p:cSldViewPr><x:endSlide/></p:slideViewPr>",
            string.Empty,
            " xmlns:x=\"" + X + "\"");
        AssertSameXml(expected, loaded.Write());
    }
    [TestMethod]
    public void RoundTrip_TheExtensionsOfTheRoot_AreKeptInOrder()
    {
        string xml = View(
            "<p:normalViewPr><p:restoredLeft sz=\"15620\"/><p:restoredTop sz=\"94660\"/></p:normalViewPr>"
            + "<p:extLst>"
            + "<p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:first a=\"1\"/></p:ext>"
            + "<p:ext uri=\"{66666666-7777-8888-9999-000000000000}\"><x:second/></p:ext>"
            + "</p:extLst>",
            string.Empty,
            " xmlns:x=\"" + X + "\"");

        using var loaded = new Loaded(xml);

        Assert.IsTrue(loaded.View.HasPreserved);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_ASecondElementOfAView_IsPreservedAfterTheFirst()
    {
        string xml = View(
            "<p:normalViewPr showOutlineIcons=\"1\"><p:restoredLeft sz=\"15620\"/><p:restoredTop sz=\"94660\"/></p:normalViewPr>"
            + "<p:normalViewPr showOutlineIcons=\"0\"><p:restoredLeft sz=\"1\"/><p:restoredTop sz=\"2\"/></p:normalViewPr>");

        using var loaded = new Loaded(xml);

        Assert.AreEqual(true, loaded.View.Normal!.ShowOutlineIcons);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_AnOutlineWithoutEntries_KeepsItsCommonView()
    {
        string xml = View("<p:outlineViewPr>" + CView() + "</p:outlineViewPr>");

        using var loaded = new Loaded(xml);

        AssertSameXml(xml, loaded.Write());
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_ANewPresentation_WritesAnEmptyRoot()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });

        AssertSameXml(Declaration + "<p:viewPr xmlns:p=\"" + P + "\"/>", WritePart(presentation));
    }

    [TestMethod]
    public void Write_ViewsWithoutDeclaredValues_WriteWhatTheSchemaRequires()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        ViewProperties view = presentation.ViewProperties;
        view.Normal = new NormalViewProperties();
        view.Slide = new CommonSlideViewProperties();
        view.Notes = new CommonSlideViewProperties();
        view.NotesText = new NotesTextViewProperties();
        view.Sorter = new SorterViewProperties();
        view.Outline = new OutlineViewProperties();

        string expected = View(
            "<p:normalViewPr><p:restoredLeft sz=\"15620\"/><p:restoredTop sz=\"94660\"/></p:normalViewPr>"
            + "<p:slideViewPr><p:cSldViewPr>" + DefaultCView() + "</p:cSldViewPr></p:slideViewPr>"
            + "<p:outlineViewPr>" + DefaultCView() + "</p:outlineViewPr>"
            + "<p:notesTextViewPr>" + DefaultCView() + "</p:notesTextViewPr>"
            + "<p:sorterViewPr>" + DefaultCView() + "</p:sorterViewPr>"
            + "<p:notesViewPr><p:cSldViewPr>" + DefaultCView() + "</p:cSldViewPr></p:notesViewPr>");
        AssertSameXml(expected, WritePart(presentation));
    }

    [TestMethod]
    public void Write_TheModelAsSet_WritesItsValues()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        ViewProperties view = presentation.ViewProperties;
        view.LastView = ViewType.Outline;
        view.ShowComments = true;
        view.GridSpacing = new Size2D(new Length(100), new Length(200));
        view.Normal = new NormalViewProperties
        {
            VerticalBarState = SplitterBarState.Restored,
            RestoredLeft = new RestoredRegion(new Ratio(30_000), true),
        };
        var slide = new CommonSlideViewProperties
        {
            SnapToGrid = true,
            VariableScale = false,
            ScaleX = new Rational(2, 1),
            Origin = new Point2D(new Length(10), new Length(-20)),
        };
        _ = slide.Guides.Add(DrawingGuideOrientation.Horizontal, new Length(3_429_000));
        _ = slide.Guides.Add(DrawingGuideOrientation.Vertical, new Length(914_400));
        view.Slide = slide;
        var outline = new OutlineViewProperties();
        outline.SetCollapsed(second, true);
        outline.SetCollapsed(first, false);
        view.Outline = outline;

        string expected = View(
            "<p:normalViewPr vertBarState=\"restored\"><p:restoredLeft sz=\"30000\" autoAdjust=\"1\"/><p:restoredTop sz=\"94660\"/></p:normalViewPr>"
            + "<p:slideViewPr><p:cSldViewPr snapToGrid=\"1\">"
            + "<p:cViewPr varScale=\"0\"><p:scale><a:sx n=\"2\" d=\"1\"/><a:sy n=\"1\" d=\"1\"/></p:scale><p:origin x=\"10\" y=\"-20\"/></p:cViewPr>"
            + "<p:guideLst><p:guide orient=\"horz\" pos=\"2160\"/><p:guide pos=\"576\"/></p:guideLst>"
            + "</p:cSldViewPr></p:slideViewPr>"
            + "<p:outlineViewPr>" + DefaultCView() + "<p:sldLst><p:sld r:id=\"rId2\" collapse=\"1\"/><p:sld r:id=\"rId1\"/></p:sldLst></p:outlineViewPr>"
            + "<p:gridSpacing cx=\"100\" cy=\"200\"/>",
            " lastView=\"outlineView\" showComments=\"1\"");
        AssertSameXml(expected, WritePart(presentation));
    }

    [TestMethod]
    public void Write_AnOutlineEntryOfASlideWithoutRelationship_IsLeftOut()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        Slide slide = AddSlide(presentation);
        var outline = new OutlineViewProperties();
        outline.SetCollapsed(slide, true);
        presentation.ViewProperties.Outline = outline;
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            ViewPropsPartMapper.Write(writer, new PreservedXmlEmitter(scope), presentation, static _ => null);
        }

        string expected = View("<p:outlineViewPr>" + DefaultCView() + "</p:outlineViewPr>");
        AssertSameXml(expected, Encoding.UTF8.GetString(stream.ToArray()));
    }

    [TestMethod]
    public void Write_AfterTheModelChanged_WritesTheNewValuesAndKeepsWhatIsPreserved()
    {
        string xml = View(
            "<p:normalViewPr showOutlineIcons=\"1\" x:keep=\"yes\"><p:restoredLeft sz=\"15620\"/><p:restoredTop sz=\"94660\"/><x:note/></p:normalViewPr>"
            + "<p:slideViewPr><p:cSldViewPr snapToGrid=\"1\">" + CView() + "<p:guideLst><p:guide pos=\"576\"/></p:guideLst></p:cSldViewPr></p:slideViewPr>",
            " lastView=\"sldView\"",
            " xmlns:x=\"" + X + "\"");
        using var loaded = new Loaded(xml);

        loaded.View.LastView = ViewType.Notes;
        loaded.View.Normal!.ShowOutlineIcons = false;
        loaded.View.Slide!.SnapToGrid = false;
        _ = loaded.View.Slide.Guides.Add(DrawingGuideOrientation.Horizontal, new Length(1_828_800));

        string expected = xml
            .Replace("lastView=\"sldView\"", "lastView=\"notesView\"", StringComparison.Ordinal)
            .Replace("showOutlineIcons=\"1\"", "showOutlineIcons=\"0\"", StringComparison.Ordinal)
            .Replace("snapToGrid=\"1\"", "snapToGrid=\"0\"", StringComparison.Ordinal)
            .Replace("</p:guideLst>", "<p:guide orient=\"horz\" pos=\"1152\"/></p:guideLst>", StringComparison.Ordinal);
        AssertSameXml(expected, loaded.Write());
    }

    // ---- writing the presentation-level lists -------------------------------------------------------------------------------------------------

    private static string WriteGuideExtensions(Presentation presentation)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, "/ppt/presentation.xml"))
        {
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("p15");
            writer.StartRoot("presentation", namespaces);
            var emitter = new PreservedXmlEmitter(scope);
            var owner = new TestNode("presentation");
            _ = ExtensionListHandler.Default.Write(writer, "p", P, "presentation", presentation, owner.Preserved, null, emitter.WritePreserved);
            writer.EndElement();
            writer.Complete();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    [TestMethod]
    public void WritePresentationExtensions_GuideLists_WriteTheIdsNamesColorsAndFlags()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var slide = new CommonSlideViewProperties();
        _ = slide.Guides.AddLoaded(DrawingGuideOrientation.Horizontal, new Length(3_429_000), new Rgb24(0xFF, 0x00, 0x00), 4, "Margin", true);
        _ = slide.Guides.Add(DrawingGuideOrientation.Vertical, new Length(914_400));
        _ = slide.Guides.AddLoaded(DrawingGuideOrientation.Vertical, new Length(0), null, 1, null, false);
        presentation.ViewProperties.Slide = slide;
        var notes = new CommonSlideViewProperties();
        _ = notes.Guides.Add(DrawingGuideOrientation.Horizontal, new Length(457_200));
        presentation.ViewProperties.Notes = notes;

        // A guide without an ID gets the lowest ID that no guide of its list has: 1 is taken by the third guide, so it is 2.
        string expected = Declaration
            + "<p:presentation xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:p15=\"" + P15 + "\"><p:extLst>"
            + "<p:ext uri=\"{EFAFB233-063F-42B5-8137-9DF3F51BA10A}\"><p15:sldGuideLst>"
            + "<p15:guide id=\"4\" name=\"Margin\" orient=\"horz\" pos=\"2160\" userDrawn=\"1\"><p15:clr><a:srgbClr val=\"FF0000\"/></p15:clr></p15:guide>"
            + "<p15:guide id=\"2\" pos=\"576\"><p15:clr><a:srgbClr val=\"A4A3A4\"/></p15:clr></p15:guide>"
            + "<p15:guide id=\"1\" pos=\"0\"><p15:clr><a:srgbClr val=\"A4A3A4\"/></p15:clr></p15:guide>"
            + "</p15:sldGuideLst></p:ext>"
            + "<p:ext uri=\"{2D200454-40CA-4A62-9FC3-DE9A4176ACB9}\"><p15:notesGuideLst><p15:guide id=\"1\" orient=\"horz\" pos=\"288\"><p15:clr><a:srgbClr val=\"A4A3A4\"/></p15:clr></p15:guide></p15:notesGuideLst></p:ext>"
            + "</p:extLst></p:presentation>";
        AssertSameXml(expected, WriteGuideExtensions(presentation));
    }

    [TestMethod]
    public void WritePresentationExtensions_APresentationWithoutGuides_WritesNoList()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        presentation.ViewProperties.Slide = new CommonSlideViewProperties();

        AssertSameXml(Declaration + "<p:presentation xmlns:p=\"" + P + "\"/>", WriteGuideExtensions(presentation));
    }

    [TestMethod]
    public void RoundTrip_GuidesThroughBothForms_ComeBackWithTheirIdentity()
    {
        using var source = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var slide = new CommonSlideViewProperties();
        _ = slide.Guides.AddLoaded(DrawingGuideOrientation.Horizontal, new Length(3_429_000), new Rgb24(0x00, 0x80, 0x00), 9, "Title", true);
        _ = slide.Guides.AddLoaded(DrawingGuideOrientation.Vertical, new Length(6_096_000), null, 12, null, false);
        source.ViewProperties.Slide = slide;

        string viewXml = WritePart(source);
        string extensionXml = WriteGuideExtensions(source);
        XElement extensions = XDocument.Parse(extensionXml).Root!.Element(XName.Get("extLst", P))!;

        // The part of the presentation holds the list; the view part holds the plain guides, and the list wins when both are read.
        using var target = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        _ = ReadPresentationExtensions(target, string.Concat(extensions.Elements().Select(static element => element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting))));
        using var loaded = new Loaded(viewXml, existing: target);

        CommonSlideViewProperties read = loaded.View.Slide!;
        Assert.AreEqual(2, read.Guides.Count);
        Assert.AreEqual(9u, read.Guides[0].Id);
        Assert.AreEqual("Title", read.Guides[0].Name);
        Assert.AreEqual(new Rgb24(0x00, 0x80, 0x00), read.Guides[0].Color);
        Assert.IsTrue(read.Guides[0].UserDrawn);
        Assert.AreEqual(DrawingGuideOrientation.Horizontal, read.Guides[0].Orientation);
        Assert.AreEqual(12u, read.Guides[1].Id);
        Assert.AreEqual(new Length(6_096_000), read.Guides[1].Position);
    }
}
