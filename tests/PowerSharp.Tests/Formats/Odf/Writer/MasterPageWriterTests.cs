// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>
/// Tests of <see cref="MasterPageWriter"/> and <see cref="OdfAutoLayoutTable"/> (T23.16.04, FR-ODP-374, FR-ODP-375, FR-ODP-441, FR-ODP-442, FR-ODP-440,
/// FR-ODP-089): a master with three used layouts becomes three master pages with their own presentation styles, presentation page layouts named by the
/// AutoLayout table, page layouts of the slide and notes sizes, frames on the backgroundobjects layer and the round-trip markers. The expected values are
/// the literals of the specification and of the ODF name encoding; lengths are computed by hand from the EMU values (360,000 EMU per centimeter, 36,000
/// per millimeter); the XML is parsed with the framework.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-374")]
[Requirement("FR-ODP-375")]
[Requirement("FR-ODP-441")]
[Requirement("FR-ODP-442")]
public sealed class MasterPageWriterTests
{
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const long EmuPerMillimeter = 36_000;

    private static readonly XNamespace s_style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace s_fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    private static readonly XNamespace s_draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private static readonly XNamespace s_text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private static readonly XNamespace s_svg = "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0";
    private static readonly XNamespace s_presentation = "urn:oasis:names:tc:opendocument:xmlns:presentation:1.0";
    private static readonly XNamespace s_ps = "urn:powersharp:odf:2026";

    private static readonly string[] s_frameStyleSuffixes = ["title", "subtitle", "outline1", "notes", "backgroundobjects"];

    private sealed class FakeTheme : IColorContext
    {
        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return slot == SchemeColor.Accent1 ? ColorSpec.FromHex("4472C4") : null;
        }
    }

    private sealed class Run : IDisposable
    {
        public Run(OdfExtensions extensions = OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip, SlideSize? slideSize = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Theme = new OdfThemeResolver(new FakeTheme(), static _ => null, Scope.Diagnostics);
            Outline = new OutlineStyleWriter(Theme, Scope);
            Automatic = new AutomaticStyleTable("M");
            Profile = new OdfTargetProfile(OdfVersion.Odf13, extensions);
            Writer = new MasterPageWriter(
                Outline,
                Automatic,
                Profile,
                slideSize ?? SlideSize.FromPreset(SlideSizePreset.Widescreen),
                new Size2D(new Length(6_858_000), new Length(9_144_000)),
                Scope);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OdfThemeResolver Theme { get; }

        public OutlineStyleWriter Outline { get; }

        public AutomaticStyleTable Automatic { get; }

        public OdfTargetProfile Profile { get; }

        public MasterPageWriter Writer { get; }

        public int Count(string code)
        {
            return Sink.Diagnostics.Count(d => d.Code.Value == code);
        }

        // The whole styles part, in the order a save writes it: automatic styles, common styles, master styles.
        public XElement Part()
        {
            using var buffer = new MemoryStream();
            OdfXmlPartWriter.Write(
                buffer,
                OdfRootKind.Styles,
                OdfVersion.Odf13,
                xml =>
                {
                    xml.WriteStartElement("office", "automatic-styles", OfficeNs);
                    Writer.WritePageLayouts(xml);
                    Automatic.Write(xml);
                    xml.WriteEndElement();
                    xml.WriteStartElement("office", "styles", OfficeNs);
                    Outline.Write(xml);
                    Writer.WritePresentationLayouts(xml);
                    xml.WriteEndElement();
                    xml.WriteStartElement("office", "master-styles", OfficeNs);
                    Writer.WriteMasterPages(xml);
                    xml.WriteEndElement();
                },
                Scope);
            return XElement.Parse(Encoding.UTF8.GetString(buffer.ToArray()));
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    // A rectangle from whole millimeters, which are exact in EMU.
    private static Rect2D Mm(long x, long y, long width, long height)
    {
        return new Rect2D(new Length(x * EmuPerMillimeter), new Length(y * EmuPerMillimeter), new Length(width * EmuPerMillimeter), new Length(height * EmuPerMillimeter));
    }

    private static MasterPagePlaceholder Ph(PlaceholderType type, Rect2D bounds, string? prompt = null, PlaceholderOrientation orientation = PlaceholderOrientation.Horizontal)
    {
        return new MasterPagePlaceholder(type, bounds, orientation, prompt);
    }

    private static MasterPagePlaceholder[] Footers()
    {
        return
        [
            Ph(PlaceholderType.DateTime, Mm(10, 175, 80, 12)),
            Ph(PlaceholderType.Footer, Mm(120, 175, 100, 12)),
            Ph(PlaceholderType.SlideNumber, Mm(250, 175, 80, 12)),
        ];
    }

    private static MasterPageSource Page(
        string master,
        string layout,
        uint layoutId,
        IReadOnlyList<MasterPagePlaceholder> placeholders,
        ColorSpec? background = null,
        bool showMasterShapes = true,
        MasterPageShapeWriter? masterShapes = null,
        MasterPageShapeWriter? layoutShapes = null,
        NotesPageSource? notes = null)
    {
        return new MasterPageSource(
            master,
            layout,
            2_147_483_648,
            layoutId,
            new MasterTextStyles(),
            placeholders,
            Background: background,
            ShowMasterShapes: showMasterShapes,
            MasterShapes: masterShapes,
            LayoutShapes: layoutShapes,
            Notes: notes);
    }

    private static MasterPageSource[] ThreeLayouts()
    {
        return
        [
            Page("Office Theme", "Title Slide", 2_147_483_649, [.. new[] { Ph(PlaceholderType.CenteredTitle, Mm(25, 30, 300, 60), "Click to edit Master title style"), Ph(PlaceholderType.Subtitle, Mm(25, 95, 300, 40)) }, .. Footers()]),
            Page("Office Theme", "Title and Content", 2_147_483_650, [.. new[] { Ph(PlaceholderType.Title, Mm(25, 10, 300, 25)), Ph(PlaceholderType.Body, Mm(25, 40, 300, 120), "First level\nSecond  level") }, .. Footers()]),
            Page("Office Theme", "Blank", 2_147_483_651, Footers()),
        ];
    }

    private static XElement[] MasterPages(XElement part)
    {
        return [.. part.Element(XName.Get("master-styles", OfficeNs))!.Elements(s_style + "master-page")];
    }

    private static void AssertNames(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static string Attr(XElement element, XNamespace ns, string name)
    {
        return (string?)element.Attribute(ns + name) ?? "(missing)";
    }

    // ---- Master pages, names and the outline-style convention (FR-ODP-374, FR-ODP-440) ----

    [TestMethod]
    public void Add_MasterWithThreeUsedLayouts_WritesThreeMasterPagesInOrder()
    {
        using var run = new Run();
        foreach (MasterPageSource source in ThreeLayouts())
        {
            _ = run.Writer.Add(source);
        }

        XElement part = run.Part();

        XElement[] pages = MasterPages(part);
        Assert.AreEqual(3, pages.Length);
        string[] names = ["Office_20_Theme_20_-_20_Title_20_Slide", "Office_20_Theme_20_-_20_Title_20_and_20_Content", "Office_20_Theme_20_-_20_Blank"];
        CollectionAssert.AreEqual(names, pages.Select(static p => Attr(p, s_style, "name")).ToArray());
        AssertNames(pages.Select(static p => Attr(p, s_style, "display-name")), "Office Theme - Title Slide", "Office Theme - Title and Content", "Office Theme - Blank");
        CollectionAssert.AreEqual(names, run.Writer.Pages.Select(static p => p.Name).ToArray());
        AssertNames(pages.Select(static p => Attr(p, s_style, "page-layout-name")), "PM1", "PM1", "PM1");
    }

    [TestMethod]
    public void Add_EachMasterPageHasItsOwnStylesNamedByThePageName()
    {
        using var run = new Run();
        foreach (MasterPageSource source in ThreeLayouts())
        {
            _ = run.Writer.Add(source);
        }

        XElement part = run.Part();

        // LibreOffice finds the text formatting of a master page by the name of the page (FR-ODP-440): the fourteen styles of each page start with it.
        XElement styles = part.Element(XName.Get("styles", OfficeNs))!;
        HashSet<string> styleNames = [.. styles.Elements(s_style + "style").Select(static e => Attr(e, s_style, "name"))];
        Assert.AreEqual(42, styleNames.Count);
        foreach (XElement page in MasterPages(part))
        {
            string name = Attr(page, s_style, "name");
            foreach (string suffix in s_frameStyleSuffixes)
            {
                Assert.IsTrue(styleNames.Contains(name + "-" + suffix), name + "-" + suffix);
            }

            foreach (XElement frame in page.Elements(s_draw + "frame"))
            {
                Assert.IsTrue(styleNames.Contains(Attr(frame, s_presentation, "style-name")), Attr(frame, s_presentation, "style-name"));
            }
        }
    }

    [TestMethod]
    public void Add_TwoMastersWithTheSameNames_GetDistinctPageNames()
    {
        using var run = new Run();
        _ = run.Writer.Add(Page("Master", "Layout", 1, Footers()));
        _ = run.Writer.Add(Page("Master", "Layout", 2, Footers()));
        _ = run.Writer.Add(Page(string.Empty, string.Empty, 3, Footers()));

        XElement part = run.Part();

        AssertNames(MasterPages(part).Select(static p => Attr(p, s_style, "name")), "Master_20_-_20_Layout", "Master_20_-_20_Layout_20_2", "Master");
        Assert.AreEqual("Master - Layout 2", Attr(MasterPages(part)[1], s_style, "display-name"));
    }

    // ---- Placeholder frames on the backgroundobjects layer (FR-ODP-374, FR-ODP-442) ----

    [TestMethod]
    public void Add_PlaceholderFrames_CarryClassStyleBoundsAndLayer()
    {
        using var run = new Run();
        _ = run.Writer.Add(ThreeLayouts()[1]);

        XElement part = run.Part();

        XElement page = MasterPages(part).Single();
        XElement[] frames = [.. page.Elements(s_draw + "frame")];
        AssertNames(frames.Select(static f => Attr(f, s_presentation, "class")), "title", "outline", "date-time", "footer", "page-number");
        string baseName = Attr(page, s_style, "name");
        XElement title = frames[0];
        Assert.AreEqual(baseName + "-title", Attr(title, s_presentation, "style-name"));
        Assert.AreEqual("backgroundobjects", Attr(title, s_draw, "layer"));
        Assert.AreEqual("true", Attr(title, s_presentation, "user-transformed"));

        // 25 mm = 2.5 cm, 10 mm = 1 cm, 300 mm = 30 cm, 25 mm = 2.5 cm.
        Assert.AreEqual("2.5cm", Attr(title, s_svg, "x"));
        Assert.AreEqual("1cm", Attr(title, s_svg, "y"));
        Assert.AreEqual("30cm", Attr(title, s_svg, "width"));
        Assert.AreEqual("2.5cm", Attr(title, s_svg, "height"));
        Assert.AreEqual(baseName + "-outline1", Attr(frames[1], s_presentation, "style-name"));
        Assert.AreEqual(baseName + "-backgroundobjects", Attr(frames[2], s_presentation, "style-name"));
        foreach (XElement frame in frames)
        {
            Assert.AreEqual("backgroundobjects", Attr(frame, s_draw, "layer"));
        }
    }

    [TestMethod]
    public void Add_PromptTextFieldsAndOutline_AreWrittenAsTextAndFields()
    {
        using var run = new Run();
        _ = run.Writer.Add(ThreeLayouts()[1]);

        XElement part = run.Part();

        XElement[] frames = [.. MasterPages(part).Single().Elements(s_draw + "frame")];
        Assert.IsTrue(frames[0].Element(s_draw + "text-box")!.Element(s_text + "p")!.IsEmpty);

        // The outline frame holds one list item per line of the prompt text; a run of two spaces is a text:s with its count.
        XElement list = frames[1].Element(s_draw + "text-box")!.Element(s_text + "list")!;
        XElement[] items = [.. list.Elements(s_text + "list-item")];
        Assert.AreEqual(2, items.Length);
        Assert.AreEqual("First level", items[0].Element(s_text + "p")!.Value);
        XElement second = items[1].Element(s_text + "p")!;
        Assert.AreEqual("Second", second.FirstNode!.ToString());
        Assert.AreEqual("2", Attr(second.Element(s_text + "s")!, s_text, "c"));
        Assert.AreEqual("level", ((XText)second.LastNode!).Value);

        Assert.IsNotNull(frames[2].Element(s_draw + "text-box")!.Element(s_text + "p")!.Element(s_presentation + "date-time"));
        Assert.IsNotNull(frames[3].Element(s_draw + "text-box")!.Element(s_text + "p")!.Element(s_presentation + "footer"));
        Assert.AreEqual("<number>", frames[4].Element(s_draw + "text-box")!.Element(s_text + "p")!.Element(s_text + "page-number")!.Value);
    }

    [TestMethod]
    public void ClassOf_ReversesTheClassTable()
    {
        (PlaceholderType Type, bool Notes, string Expected)[] rows =
        [
            (PlaceholderType.Title, false, "title"),
            (PlaceholderType.CenteredTitle, false, "title"),
            (PlaceholderType.Subtitle, false, "subtitle"),
            (PlaceholderType.Body, false, "outline"),
            (PlaceholderType.Body, true, "notes"),
            (PlaceholderType.Object, false, "object"),
            (PlaceholderType.Picture, false, "graphic"),
            (PlaceholderType.ClipArt, false, "graphic"),
            (PlaceholderType.Chart, false, "chart"),
            (PlaceholderType.Table, false, "table"),
            (PlaceholderType.Diagram, false, "orgchart"),
            (PlaceholderType.SlideImage, true, "page"),
            (PlaceholderType.DateTime, false, "date-time"),
            (PlaceholderType.Footer, false, "footer"),
            (PlaceholderType.Header, true, "header"),
            (PlaceholderType.SlideNumber, false, "page-number"),
        ];
        foreach ((PlaceholderType type, bool notes, string expected) in rows)
        {
            Assert.AreEqual(expected, MasterPageWriter.ClassOf(type, notes), type + " " + notes);
        }
    }

    [TestMethod]
    public void Add_UnknownPlaceholderType_IsWrittenAsObjectAndReportedOnce()
    {
        using var run = new Run();
        _ = run.Writer.Add(Page("M", "L", 1, [Ph(PlaceholderType.Unknown, Mm(0, 0, 10, 10)), Ph(PlaceholderType.Unknown, Mm(20, 0, 10, 10))]));

        XElement part = run.Part();

        Assert.AreEqual("object", Attr(MasterPages(part).Single().Elements(s_draw + "frame").First(), s_presentation, "class"));
        Assert.AreEqual(1, run.Count("PS2305"));
    }

    // ---- Presentation page layouts and the AutoLayout table (FR-ODP-441) ----

    [TestMethod]
    public void Add_ThreeLayouts_NamesThePresentationLayoutsByTheAutoLayoutTable()
    {
        using var run = new Run();
        foreach (MasterPageSource source in ThreeLayouts())
        {
            _ = run.Writer.Add(source);
        }

        XElement part = run.Part();

        // Title and subtitle are row 0, title and outline row 1, no placeholder at all the blank row 20; n counts the distinct layouts from 1.
        AssertNames(run.Writer.Pages.Select(static p => p.PresentationLayoutName), "AL1T0", "AL2T1", "AL3T20");
        XElement[] layouts = [.. part.Element(XName.Get("styles", OfficeNs))!.Elements(s_style + "presentation-page-layout")];
        AssertNames(layouts.Select(static l => Attr(l, s_style, "name")), "AL1T0", "AL2T1", "AL3T20");
        XElement[] first = [.. layouts[0].Elements(s_presentation + "placeholder")];
        AssertNames(first.Select(static p => Attr(p, s_presentation, "object")), "title", "subtitle");
        Assert.AreEqual("2.5cm", Attr(first[0], s_svg, "x"));
        Assert.AreEqual("3cm", Attr(first[0], s_svg, "y"));
        Assert.AreEqual("30cm", Attr(first[0], s_svg, "width"));
        Assert.AreEqual("6cm", Attr(first[0], s_svg, "height"));
        Assert.AreEqual("9.5cm", Attr(first[1], s_svg, "y"));
        Assert.AreEqual(2, layouts[1].Elements(s_presentation + "placeholder").Count());
        Assert.AreEqual(0, layouts[2].Elements(s_presentation + "placeholder").Count());
    }

    [TestMethod]
    public void Add_EqualLayouts_ShareOnePresentationLayout_AndOtherBoxesGetAnotherNumber()
    {
        using var run = new Run();
        MasterPagePlaceholder[] titleOnly = [Ph(PlaceholderType.Title, Mm(25, 10, 300, 25)), .. Footers()];
        _ = run.Writer.Add(Page("A", "One", 1, titleOnly));
        _ = run.Writer.Add(Page("B", "Two", 2, titleOnly));
        _ = run.Writer.Add(Page("C", "Three", 3, [Ph(PlaceholderType.Title, Mm(25, 12, 300, 25))]));

        XElement part = run.Part();

        // The same kind with the same boxes is one element; the same kind with another box is a new layout with the next n.
        AssertNames(run.Writer.Pages.Select(static p => p.PresentationLayoutName), "AL1T19", "AL1T19", "AL2T19");
        Assert.AreEqual(2, part.Element(XName.Get("styles", OfficeNs))!.Elements(s_style + "presentation-page-layout").Count());
        AssertNames(run.Writer.PresentationLayoutNames, "AL1T19", "AL2T19");
    }

    [TestMethod]
    public void Select_ChoosesTheRowOfEveryCombination()
    {
        Rect2D left = Mm(10, 30, 100, 100);
        Rect2D right = Mm(120, 30, 100, 100);
        Rect2D top = Mm(10, 30, 210, 40);
        Rect2D below = Mm(10, 80, 210, 50);
        static AutoLayoutPlaceholder T()
        {
            return new AutoLayoutPlaceholder("title", Mm(10, 5, 210, 20));
        }

        static AutoLayoutPlaceholder P(string cls, Rect2D box, bool vertical = false)
        {
            return new AutoLayoutPlaceholder(cls, box, vertical);
        }

        (string Name, AutoLayoutPlaceholder[] Placeholders, int Expected, string Token)[] rows =
        [
            ("blank", [], OdfAutoLayoutTable.Blank, "blank"),
            ("title only", [T()], OdfAutoLayoutTable.TitleOnly, "titleOnly"),
            ("title slide", [T(), P("subtitle", left)], OdfAutoLayoutTable.Title, "title"),
            ("title and content", [T(), P("outline", left)], OdfAutoLayoutTable.TitleContent, "obj"),
            ("title and chart", [T(), P("chart", left)], OdfAutoLayoutTable.TitleChart, "obj"),
            ("two text", [T(), P("outline", left), P("outline", right)], OdfAutoLayoutTable.TwoText, "twoObj"),
            ("text and chart", [T(), P("outline", left), P("chart", right)], OdfAutoLayoutTable.TextAndChart, "txAndObj"),
            ("organization chart", [T(), P("orgchart", left)], OdfAutoLayoutTable.TitleOrgChart, "obj"),
            ("text and picture", [T(), P("outline", left), P("graphic", right)], OdfAutoLayoutTable.TextAndPicture, "txAndObj"),
            ("chart and text", [T(), P("chart", left), P("outline", right)], OdfAutoLayoutTable.ChartAndText, "objAndTx"),
            ("title and table", [T(), P("table", left)], OdfAutoLayoutTable.TitleTable, "obj"),
            ("picture and text", [T(), P("graphic", left), P("outline", right)], OdfAutoLayoutTable.PictureAndText, "objAndTx"),
            ("text and object", [T(), P("outline", left), P("object", right)], OdfAutoLayoutTable.TextAndObject, "txAndObj"),
            ("title and object", [T(), P("object", left)], OdfAutoLayoutTable.TitleObject, "obj"),
            ("text and two objects", [T(), P("outline", left), P("object", right), P("object", right)], OdfAutoLayoutTable.TextAndTwoObjects, "cust"),
            ("object and text", [T(), P("object", left), P("outline", right)], OdfAutoLayoutTable.ObjectAndText, "objAndTx"),
            ("object over text", [T(), P("object", top), P("outline", below)], OdfAutoLayoutTable.ObjectOverText, "objOverTx"),
            ("two objects and text", [T(), P("object", left), P("chart", left), P("outline", right)], OdfAutoLayoutTable.TwoObjectsAndText, "cust"),
            ("two objects over text", [T(), P("object", top), P("chart", top), P("outline", below)], OdfAutoLayoutTable.TwoObjectsOverText, "cust"),
            ("text over object", [T(), P("outline", top), P("object", below)], OdfAutoLayoutTable.TextOverObject, "txOverObj"),
            ("four objects", [T(), P("object", left), P("object", right), P("chart", left), P("table", right)], OdfAutoLayoutTable.FourObjects, "fourObj"),
            ("text only", [P("outline", left)], OdfAutoLayoutTable.TextOnly, "cust"),
            ("two objects", [T(), P("object", left), P("graphic", right)], OdfAutoLayoutTable.TwoObjects, "twoObj"),
            ("vertical title and text", [P("title", right, vertical: true), P("outline", left, vertical: true)], OdfAutoLayoutTable.VerticalTitleAndText, "vertTitleAndTx"),
            ("vertical text", [T(), P("outline", left, vertical: true)], OdfAutoLayoutTable.VerticalText, "vertTx"),
            ("subtitle alone", [P("subtitle", left)], OdfAutoLayoutTable.Custom, "cust"),
            ("two titles", [T(), T()], OdfAutoLayoutTable.Custom, "cust"),
            ("footers are not part of a layout", [T(), P("date-time", left), P("footer", left), P("page-number", right)], OdfAutoLayoutTable.TitleOnly, "titleOnly"),
        ];
        foreach ((string name, AutoLayoutPlaceholder[] placeholders, int expected, string token) in rows)
        {
            AutoLayoutEntry entry = OdfAutoLayoutTable.Select(placeholders);

            Assert.AreEqual(expected, entry.Id, name);
            Assert.AreEqual(token, entry.Token, name);
        }
    }

    [TestMethod]
    public void Entries_AreNumberedFromZeroWithoutGaps()
    {
        IReadOnlyList<AutoLayoutEntry> entries = OdfAutoLayoutTable.Entries;

        Assert.AreEqual(26, entries.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            Assert.AreEqual(i, entries[i].Id);
            Assert.AreSame(entries[i], OdfAutoLayoutTable.Get(i));
        }

        Assert.AreEqual("title", entries[0].Token);
        Assert.AreEqual("cust", entries[25].Token);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OdfAutoLayoutTable.Get(26));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OdfAutoLayoutTable.Get(-1));
    }

    // ---- Page layouts of the slide and notes sizes (FR-ODP-375) ----

    [TestMethod]
    public void Add_WritesPageLayoutsOfTheSlideAndNotesSizes()
    {
        using var run = new Run();
        var notes = new NotesPageSource([Ph(PlaceholderType.SlideImage, Mm(20, 20, 150, 100)), Ph(PlaceholderType.Body, Mm(20, 130, 150, 120))]);
        _ = run.Writer.Add(Page("M", "A", 1, Footers(), notes: notes));
        _ = run.Writer.Add(Page("M", "B", 2, Footers()));

        XElement part = run.Part();

        XElement[] layouts = [.. part.Element(XName.Get("automatic-styles", OfficeNs))!.Elements(s_style + "page-layout")];
        Assert.AreEqual(2, layouts.Length);
        XElement slide = layouts[0];
        Assert.AreEqual("PM1", Attr(slide, s_style, "name"));
        XElement slideProps = slide.Element(s_style + "page-layout-properties")!;

        // 12,192,000 / 360,000 = 33.866667 cm (rounded to six decimals), 6,858,000 / 360,000 = 19.05 cm.
        Assert.AreEqual("33.866667cm", Attr(slideProps, s_fo, "page-width"));
        Assert.AreEqual("19.05cm", Attr(slideProps, s_fo, "page-height"));
        Assert.AreEqual("landscape", Attr(slideProps, s_style, "print-orientation"));
        foreach (string margin in new[] { "margin-top", "margin-bottom", "margin-left", "margin-right" })
        {
            Assert.AreEqual("0cm", Attr(slideProps, s_fo, margin), margin);
        }

        XElement notesProps = layouts[1].Element(s_style + "page-layout-properties")!;
        Assert.AreEqual("PM2", Attr(layouts[1], s_style, "name"));
        Assert.AreEqual("19.05cm", Attr(notesProps, s_fo, "page-width"));
        Assert.AreEqual("25.4cm", Attr(notesProps, s_fo, "page-height"));
        Assert.AreEqual("portrait", Attr(notesProps, s_style, "print-orientation"));
        Assert.AreEqual("PM1", Attr(MasterPages(part)[0], s_style, "page-layout-name"));
        Assert.AreEqual("PM2", run.Writer.Pages[0].NotesPageLayoutName);
        Assert.IsNull(run.Writer.Pages[1].NotesPageLayoutName);
        AssertNames(run.Writer.PageLayoutNames, "PM1", "PM2");
    }

    [TestMethod]
    public void Add_NotesPageOfTheSlideSize_SharesTheSlidePageLayout()
    {
        using var run = new Run(slideSize: new SlideSize(new Length(6_858_000), new Length(9_144_000)));
        _ = run.Writer.Add(Page("M", "A", 1, Footers(), notes: new NotesPageSource([Ph(PlaceholderType.Body, Mm(20, 130, 150, 120))])));

        XElement part = run.Part();

        Assert.AreEqual(1, part.Element(XName.Get("automatic-styles", OfficeNs))!.Elements(s_style + "page-layout").Count());
        XElement props = part.Element(XName.Get("automatic-styles", OfficeNs))!.Element(s_style + "page-layout")!.Element(s_style + "page-layout-properties")!;
        Assert.AreEqual("portrait", Attr(props, s_style, "print-orientation"));
        Assert.AreEqual("PM1", run.Writer.Pages[0].NotesPageLayoutName);
    }

    [TestMethod]
    public void Add_NotesPage_IsWrittenIntoThePageWithItsFrames()
    {
        using var run = new Run();
        var notes = new NotesPageSource([Ph(PlaceholderType.SlideImage, Mm(20, 20, 150, 100)), Ph(PlaceholderType.Body, Mm(20, 130, 150, 120), "Click to edit the notes format")]);
        _ = run.Writer.Add(Page("M", "A", 1, Footers(), notes: notes));

        XElement part = run.Part();

        XElement page = MasterPages(part).Single();
        XElement element = page.Element(s_presentation + "notes")!;
        Assert.AreEqual("PM2", Attr(element, s_style, "page-layout-name"));
        Assert.AreEqual(page.LastNode, element);
        XElement thumbnail = element.Element(s_draw + "page-thumbnail")!;
        Assert.AreEqual("page", Attr(thumbnail, s_presentation, "class"));
        Assert.AreEqual("M_20_-_20_A-title", Attr(thumbnail, s_presentation, "style-name"));
        Assert.AreEqual("backgroundobjects", Attr(thumbnail, s_draw, "layer"));
        XElement body = element.Element(s_draw + "frame")!;
        Assert.AreEqual("notes", Attr(body, s_presentation, "class"));
        Assert.AreEqual("M_20_-_20_A-notes", Attr(body, s_presentation, "style-name"));
        Assert.AreEqual("Click to edit the notes format", body.Element(s_draw + "text-box")!.Element(s_text + "p")!.Value);
    }

    // ---- Round-trip markers (FR-ODP-374, FR-ODP-089) ----

    [TestMethod]
    public void Add_WithMarkers_WritesMasterAndLayoutIdsAndNames()
    {
        using var run = new Run();
        foreach (MasterPageSource source in ThreeLayouts())
        {
            _ = run.Writer.Add(source);
        }

        XElement part = run.Part();

        XElement[] pages = MasterPages(part);
        AssertNames(pages.Select(static p => Attr(p, s_ps, "master-id")), "2147483648", "2147483648", "2147483648");
        AssertNames(pages.Select(static p => Attr(p, s_ps, "layout-id")), "2147483649", "2147483650", "2147483651");
        AssertNames(pages.Select(static p => Attr(p, s_ps, "layout-name")), "Title Slide", "Title and Content", "Blank");
        Assert.AreEqual("Office Theme", Attr(pages[0], s_ps, "master-name"));
        Assert.IsNotNull(part.Attribute(XNamespace.Xmlns + "ps"));
    }

    [TestMethod]
    public void Add_WithoutMarkers_WritesNoForeignAttributeOrDeclaration()
    {
        using var run = new Run(OdfExtensions.None);
        var shapes = new MasterPageShapeWriter(static (xml, context) =>
        {
            xml.WriteStartElement("draw", "rect", "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0");
            context.WriteShapeAttributes(xml);
            xml.WriteEndElement();
        });
        _ = run.Writer.Add(Page("M", "L", 7, Footers(), layoutShapes: shapes));

        XElement part = run.Part();

        XElement page = MasterPages(part).Single();
        Assert.IsFalse(page.Attributes().Any(static a => a.Name.Namespace == s_ps));
        Assert.IsFalse(page.Descendants().Attributes().Any(static a => a.Name.Namespace == s_ps));
        Assert.IsNull(part.Attribute(XNamespace.Xmlns + "ps"));
        Assert.AreEqual("backgroundobjects", Attr(page.Element(s_draw + "rect")!, s_draw, "layer"));
    }

    // ---- The shape seam and the backgroundobjects layer (FR-ODP-442) ----

    [TestMethod]
    public void Add_ShapeCallbacks_WriteIntoThePageInOrderWithTheLayerAndTheLayoutMarker()
    {
        using var run = new Run();
        var calls = new List<string>();
        var masterShapes = new MasterPageShapeWriter((xml, context) =>
        {
            calls.Add("master " + context.PageName + " " + context.IsLayoutShape);
            xml.WriteStartElement("draw", "rect", "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0");
            context.WriteShapeAttributes(xml);
            xml.WriteAttributeString("draw", "name", "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0", "master rule");
            xml.WriteEndElement();
        });
        var layoutShapes = new MasterPageShapeWriter((xml, context) =>
        {
            calls.Add("layout " + context.PageName + " " + context.IsLayoutShape);
            xml.WriteStartElement("draw", "ellipse", "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0");
            context.WriteShapeAttributes(xml);
            xml.WriteEndElement();
        });

        MasterPageEntry entry = run.Writer.Add(Page("M", "L", 5, [Ph(PlaceholderType.Title, Mm(0, 0, 100, 20))], masterShapes: masterShapes, layoutShapes: layoutShapes));

        // The callbacks run while the page is added, before anything is written, so that their automatic styles are known in time.
        AssertNames(calls, "master M_20_-_20_L False", "layout M_20_-_20_L True");
        Assert.AreEqual("M_20_-_20_L", entry.Name);
        XElement part = run.Part();

        XElement page = MasterPages(part).Single();
        string[] order = [.. page.Elements().Select(static e => e.Name.LocalName)];
        AssertNames(order, "rect", "ellipse", "frame");
        XElement master = page.Element(s_draw + "rect")!;
        XElement layout = page.Element(s_draw + "ellipse")!;
        Assert.AreEqual("backgroundobjects", Attr(master, s_draw, "layer"));
        Assert.AreEqual("backgroundobjects", Attr(layout, s_draw, "layer"));
        Assert.IsNull(master.Attribute(s_ps + "layout-shape"));
        Assert.AreEqual("true", Attr(layout, s_ps, "layout-shape"));
        Assert.AreEqual(2, calls.Count);
    }

    [TestMethod]
    public void Add_LayoutThatHidesMasterShapes_DoesNotWriteThem()
    {
        using var run = new Run();
        var masterShapes = new MasterPageShapeWriter(static (xml, context) =>
        {
            xml.WriteStartElement("draw", "rect", "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0");
            context.WriteShapeAttributes(xml);
            xml.WriteEndElement();
        });
        _ = run.Writer.Add(Page("M", "Shown", 1, Footers(), masterShapes: masterShapes));
        _ = run.Writer.Add(Page("M", "Hidden", 2, Footers(), showMasterShapes: false, masterShapes: masterShapes));

        XElement part = run.Part();

        XElement[] pages = MasterPages(part);
        Assert.AreEqual(1, pages[0].Elements(s_draw + "rect").Count());
        Assert.AreEqual(0, pages[1].Elements(s_draw + "rect").Count());
    }

    [TestMethod]
    public void Add_ShapeCallbackStyles_AreInTheAutomaticStyleTableBeforeWriting()
    {
        using var run = new Run();
        var shapes = new MasterPageShapeWriter((xml, context) =>
        {
            string? name = context.AutomaticStyles.GetName(
                AutomaticStyleFamily.Graphic,
                new AutomaticStyleSpec(properties: [new AutomaticStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill", "solid")]));
            xml.WriteStartElement("draw", "rect", "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0");
            context.WriteShapeAttributes(xml);
            xml.WriteAttributeString("draw", "style-name", "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0", name!);
            xml.WriteEndElement();
        });
        _ = run.Writer.Add(Page("M", "L", 1, Footers(), layoutShapes: shapes));

        Assert.AreEqual(1, run.Automatic.Count);
        XElement part = run.Part();

        XElement automatic = part.Element(XName.Get("automatic-styles", OfficeNs))!;
        Assert.AreEqual("Mgr1", Attr(automatic.Elements(s_style + "style").Single(), s_style, "name"));
        Assert.AreEqual("Mgr1", Attr(MasterPages(part).Single().Element(s_draw + "rect")!, s_draw, "style-name"));
    }

    // ---- Background, report, determinism ----

    [TestMethod]
    public void Add_SolidBackground_BecomesTheDrawingPageStyleOfTheMasterPage()
    {
        using var run = new Run();
        _ = run.Writer.Add(Page("M", "Dark", 1, Footers(), background: ColorSpec.FromHex("1F2D3A")));
        _ = run.Writer.Add(Page("M", "Same", 2, Footers(), background: ColorSpec.FromHex("1F2D3A")));
        _ = run.Writer.Add(Page("M", "None", 3, Footers()));

        XElement part = run.Part();

        XElement[] pages = MasterPages(part);
        Assert.AreEqual("Mdp1", Attr(pages[0], s_draw, "style-name"));
        Assert.AreEqual("Mdp1", Attr(pages[1], s_draw, "style-name"));
        Assert.IsNull(pages[2].Attribute(s_draw + "style-name"));
        XElement style = part.Element(XName.Get("automatic-styles", OfficeNs))!.Elements(s_style + "style").Single();
        Assert.AreEqual("drawing-page", Attr(style, s_style, "family"));
        XElement properties = style.Element(s_style + "drawing-page-properties")!;
        Assert.AreEqual("solid", Attr(properties, s_draw, "fill"));
        Assert.AreEqual("#1f2d3a", Attr(properties, s_draw, "fill-color"));
    }

    [TestMethod]
    public void Add_ReportsLayoutsWrittenAsMasterPagesOnce()
    {
        using var run = new Run();
        foreach (MasterPageSource source in ThreeLayouts())
        {
            _ = run.Writer.Add(source);
        }

        Assert.AreEqual(1, run.Count("PS2341"));
        Assert.AreEqual(0, run.Count("PS2340"));
    }

    [TestMethod]
    public void Part_IsIdenticalForIdenticalInput()
    {
        string Render()
        {
            using var run = new Run();
            foreach (MasterPageSource source in ThreeLayouts())
            {
                _ = run.Writer.Add(source);
            }

            return run.Part().ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
        }

        Assert.AreEqual(Render(), Render());
    }

    [TestMethod]
    public void WriteMasterPages_DeclaresTheFiveLayersBeforeThePages()
    {
        using var run = new Run();
        _ = run.Writer.Add(Page("M", "L", 1, Footers()));

        XElement part = run.Part();

        XElement masterStyles = part.Element(XName.Get("master-styles", OfficeNs))!;
        var set = (XElement)masterStyles.FirstNode!;
        Assert.AreEqual("layer-set", set.Name.LocalName);
        AssertNames(set.Elements(s_draw + "layer").Select(static l => Attr(l, s_draw, "name")), "layout", "background", "backgroundobjects", "controls", "measurelines");
    }

    [TestMethod]
    public void WriteMasterPages_WithoutPages_WritesNothing()
    {
        using var run = new Run();

        XElement part = run.Part();

        Assert.IsFalse(part.Element(XName.Get("master-styles", OfficeNs))!.HasElements);
        Assert.IsFalse(part.Element(XName.Get("automatic-styles", OfficeNs))!.HasElements);
    }

    // ---- Arguments ----

    [TestMethod]
    public void Constructor_And_Add_RejectNull()
    {
        using var run = new Run();

        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new MasterPageWriter(null!, run.Automatic, run.Profile, SlideSize.Default, default, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new MasterPageWriter(run.Outline, null!, run.Profile, SlideSize.Default, default, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new MasterPageWriter(run.Outline, run.Automatic, null!, SlideSize.Default, default, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new MasterPageWriter(run.Outline, run.Automatic, run.Profile, SlideSize.Default, default, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => run.Writer.Add(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => run.Writer.Add(Page("M", "L", 1, null!)));
        Assert.ThrowsExactly<ArgumentNullException>(() => run.Writer.WriteMasterPages(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => run.Writer.WritePageLayouts(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => run.Writer.WritePresentationLayouts(null!));
    }

    [TestMethod]
    public void Add_PromptTextWithForbiddenCharactersAndTabs_IsWrittenAsValidXml()
    {
        using var run = new Run();
        _ = run.Writer.Add(Page("M", "L", 1, [Ph(PlaceholderType.Title, Mm(0, 0, 100, 20), " lead\tmid\u0001 \u00e9\U0001F600 trail ")]));

        XElement part = run.Part();

        XElement paragraph = MasterPages(part).Single().Element(s_draw + "frame")!.Element(s_draw + "text-box")!.Element(s_text + "p")!;
        string[] kinds = [.. paragraph.Nodes().Select(static n => n is XElement e ? e.Name.LocalName : "text")];
        AssertNames(kinds, "s", "text", "tab", "text", "s");
        Assert.AreEqual("lead", ((XText)paragraph.Nodes().ElementAt(1)).Value);
        Assert.AreEqual("mid \u00e9\U0001F600 trail", ((XText)paragraph.Nodes().ElementAt(3)).Value);
    }
}
