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
/// Tests of <see cref="PageWriter"/> (T23.16.05, FR-ODP-376, FR-ODP-377, FR-ODP-444, FR-ODP-082 to FR-ODP-084): slides become <c>draw:page</c> elements with
/// unique names, drawing-page styles, master page and layout references, declarations and placeholder frames. The expected values are the literals of the
/// specification and of the ODF attribute names; lengths are computed by hand from whole millimeters (36,000 EMU each; 10 mm per centimeter); the XML is parsed
/// with the framework, and the read-back test rebuilds slides from the written XML by an independent reader.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-376")]
[Requirement("FR-ODP-377")]
[Requirement("FR-ODP-444")]
public sealed class PageWriterTests
{
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const long EmuPerMillimeter = 36_000;

    private static readonly XNamespace s_style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace s_draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private static readonly XNamespace s_text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private static readonly XNamespace s_svg = "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0";
    private static readonly XNamespace s_fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    private static readonly XNamespace s_presentation = "urn:oasis:names:tc:opendocument:xmlns:presentation:1.0";
    private static readonly XNamespace s_office = OfficeNs;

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
        public Run(ResourceLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Theme = new OdfThemeResolver(new FakeTheme(), static _ => null, Scope.Diagnostics);
            Profile = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip);
            MasterAutomatic = new AutomaticStyleTable("M");
            Masters = new MasterPageWriter(
                new OutlineStyleWriter(Theme, Scope),
                MasterAutomatic,
                Profile,
                SlideSize.FromPreset(SlideSizePreset.Widescreen),
                new Size2D(new Length(6_858_000), new Length(9_144_000)),
                Scope);
            TitleSlide = Masters.Add(MasterPage("Title Slide", [Ph(PlaceholderType.CenteredTitle, Mm(25, 30, 300, 60)), Ph(PlaceholderType.Subtitle, Mm(25, 95, 300, 40))]));
            TitleAndContent = Masters.Add(MasterPage("Title and Content", [Ph(PlaceholderType.Title, Mm(25, 10, 300, 25)), Ph(PlaceholderType.Body, Mm(25, 40, 300, 120))]));
            Automatic = new AutomaticStyleTable();
            Pages = new PageWriter(Automatic, Theme, Profile, Scope);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OdfThemeResolver Theme { get; }

        public OdfTargetProfile Profile { get; }

        public AutomaticStyleTable MasterAutomatic { get; }

        public MasterPageWriter Masters { get; }

        public MasterPageEntry TitleSlide { get; }

        public MasterPageEntry TitleAndContent { get; }

        public AutomaticStyleTable Automatic { get; }

        public PageWriter Pages { get; }

        public int Count(string code)
        {
            return Sink.Diagnostics.Count(d => d.Code.Value == code);
        }

        // The whole content part in the order a save writes it: automatic styles, then the presentation with declarations and pages.
        public byte[] PartBytes()
        {
            using var buffer = new MemoryStream();
            OdfXmlPartWriter.Write(
                buffer,
                OdfRootKind.Content,
                OdfVersion.Odf13,
                xml =>
                {
                    xml.WriteStartElement("office", "automatic-styles", OfficeNs);
                    Automatic.Write(xml);
                    xml.WriteEndElement();
                    xml.WriteStartElement("office", "body", OfficeNs);
                    xml.WriteStartElement("office", "presentation", OfficeNs);
                    Pages.WriteDeclarations(xml);
                    Pages.WritePages(xml);
                    xml.WriteEndElement();
                    xml.WriteEndElement();
                },
                Scope);
            return buffer.ToArray();
        }

        public XElement Part()
        {
            return XElement.Parse(Encoding.UTF8.GetString(PartBytes()));
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private static Rect2D Mm(long x, long y, long width, long height)
    {
        return new Rect2D(new Length(x * EmuPerMillimeter), new Length(y * EmuPerMillimeter), new Length(width * EmuPerMillimeter), new Length(height * EmuPerMillimeter));
    }

    private static MasterPagePlaceholder Ph(PlaceholderType type, Rect2D bounds)
    {
        return new MasterPagePlaceholder(type, bounds);
    }

    private static MasterPageSource MasterPage(string layout, IReadOnlyList<MasterPagePlaceholder> placeholders)
    {
        return new MasterPageSource("Office Theme", layout, 2_147_483_648, 2_147_483_649, new MasterTextStyles(), placeholders);
    }

    private static PagePlaceholder Slot(PlaceholderType type, Rect2D bounds, bool declared = false, bool empty = true, PageShapeWriter? content = null, IReadOnlyList<AutomaticStyleProperty>? direct = null)
    {
        return new PagePlaceholder(type, bounds, declared, empty, content, direct);
    }

    private static PageSource Slide(MasterPageEntry master, string? name = null, params PageElement[] elements)
    {
        return new PageSource(name, master, elements);
    }

    private static XElement[] PageElements(XElement part)
    {
        return [.. part.Element(s_office + "body")!.Element(s_office + "presentation")!.Elements(s_draw + "page")];
    }

    private static XElement[] Declarations(XElement part, string localName)
    {
        return [.. part.Element(s_office + "body")!.Element(s_office + "presentation")!.Elements(s_presentation + localName)];
    }

    private static XElement AutomaticStyle(XElement part, string name)
    {
        return part.Element(s_office + "automatic-styles")!.Elements(s_style + "style").Single(e => Attr(e, s_style, "name") == name);
    }

    private static string Attr(XElement element, XNamespace ns, string name)
    {
        return (string?)element.Attribute(ns + name) ?? "(missing)";
    }

    private static void AssertNames(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    // ---- Names (FR-ODP-376) ----

    [TestMethod]
    public void Add_NamesPagesAfterTheSlidesAndMakesDuplicatesUnique()
    {
        using var run = new Run();
        string?[] slideNames = ["Intro", null, "Intro", "page2", "  ", "Intro"];

        foreach (string? slideName in slideNames)
        {
            _ = run.Pages.Add(Slide(run.TitleSlide, slideName));
        }

        XElement part = run.Part();

        // Slide 2 has no name and is page2; the fourth slide asks for page2 and finds it taken; the fifth is blank and is page5; "Intro (2)" is taken for the sixth.
        string[] expected = ["Intro", "page2", "Intro (2)", "page2 (2)", "page5", "Intro (3)"];
        AssertNames(PageElements(part).Select(static p => Attr(p, s_draw, "name")), expected);
        AssertNames(run.Pages.Pages.Select(static p => p.Name), expected);
        CollectionAssert.AreEqual(Enumerable.Range(1, 6).ToArray(), run.Pages.Pages.Select(static p => p.Index).ToArray());
    }

    [TestMethod]
    public void PlanNames_GivesTheNamesThatAddReturnsAndAddKeepsPlannedNames()
    {
        using var run = new Run();
        string?[] slideNames = ["A", "A", null, "page3", string.Empty];

        IReadOnlyList<string> planned = PageWriter.PlanNames(slideNames);
        foreach (string name in planned)
        {
            _ = run.Pages.Add(Slide(run.TitleSlide, name));
        }

        AssertNames(planned, "A", "A (2)", "page3", "page3 (2)", "page5");
        AssertNames(run.Pages.Pages.Select(static p => p.Name), "A", "A (2)", "page3", "page3 (2)", "page5");
    }

    [TestMethod]
    public void Add_NamesAreComparedAsGivenAndKeepCharactersXmlAllows()
    {
        using var run = new Run();

        _ = run.Pages.Add(Slide(run.TitleSlide, "Q&A \"1\""));
        _ = run.Pages.Add(Slide(run.TitleSlide, "q&a \"1\""));
        _ = run.Pages.Add(Slide(run.TitleSlide, "bad\u0001name\ud800"));

        XElement part = run.Part();

        // Case differs, so both are kept as given; the control character and the lone surrogate are dropped.
        AssertNames(PageElements(part).Select(static p => Attr(p, s_draw, "name")), "Q&A \"1\"", "q&a \"1\"", "badname");
    }

    // ---- Master page, layout and style references (FR-ODP-376) ----

    [TestMethod]
    public void Add_ReferencesTheMasterPageAndThePresentationLayoutOfTheSlide()
    {
        using var run = new Run();
        _ = run.Pages.Add(Slide(run.TitleSlide, "One"));
        _ = run.Pages.Add(Slide(run.TitleAndContent, "Two"));

        XElement part = run.Part();

        XElement[] pages = PageElements(part);
        Assert.AreEqual("Office_20_Theme_20_-_20_Title_20_Slide", Attr(pages[0], s_draw, "master-page-name"));
        Assert.AreEqual("AL1T0", Attr(pages[0], s_presentation, "presentation-page-layout-name"));
        Assert.AreEqual("Office_20_Theme_20_-_20_Title_20_and_20_Content", Attr(pages[1], s_draw, "master-page-name"));
        Assert.AreEqual("AL2T1", Attr(pages[1], s_presentation, "presentation-page-layout-name"));
        Assert.AreEqual(run.TitleAndContent.Name, Attr(pages[1], s_draw, "master-page-name"));
        Assert.AreEqual(run.TitleAndContent.PresentationLayoutName, Attr(pages[1], s_presentation, "presentation-page-layout-name"));
    }

    // ---- Drawing-page styles (FR-ODP-376, FR-ODP-082 to FR-ODP-084) ----

    [TestMethod]
    public void Add_DrawingPageStyles_CarryFlagsBackgroundVisibilityAndAreShared()
    {
        using var run = new Run();
        var footerAndNumber = new PageHeaderFooter(SlideNumberVisible: true, FooterVisible: true);
        PageSource plain = Slide(run.TitleSlide, "A") with { HeaderFooter = footerAndNumber };
        _ = run.Pages.Add(plain);
        _ = run.Pages.Add(plain with { Name = "B" });
        _ = run.Pages.Add(Slide(run.TitleSlide, "C") with { Hidden = true, ShowMasterShapes = false, Background = ColorSpec.FromScheme(SchemeColor.Accent1) });
        _ = run.Pages.Add(Slide(run.TitleSlide, "D") with { BackgroundVisible = false });

        XElement part = run.Part();

        // Two equal slides share dp1; the hidden slide with a theme background is dp2; the slide with a background of no fill is dp3.
        AssertNames(PageElements(part).Select(static p => Attr(p, s_draw, "style-name")), "dp1", "dp1", "dp2", "dp3");
        XElement dp1 = AutomaticStyle(part, "dp1");
        Assert.AreEqual("drawing-page", Attr(dp1, s_style, "family"));
        XElement properties1 = dp1.Element(s_style + "drawing-page-properties")!;
        Assert.AreEqual(4, properties1.Attributes().Count());
        Assert.AreEqual("false", Attr(properties1, s_presentation, "display-header"));
        Assert.AreEqual("true", Attr(properties1, s_presentation, "display-footer"));
        Assert.AreEqual("true", Attr(properties1, s_presentation, "display-page-number"));
        Assert.AreEqual("false", Attr(properties1, s_presentation, "display-date-time"));

        XElement properties2 = AutomaticStyle(part, "dp2").Element(s_style + "drawing-page-properties")!;
        Assert.AreEqual("solid", Attr(properties2, s_draw, "fill"));
        Assert.AreEqual("#4472c4", Attr(properties2, s_draw, "fill-color"));
        Assert.AreEqual("false", Attr(properties2, s_presentation, "background-objects-visible"));
        Assert.AreEqual("hidden", Attr(properties2, s_presentation, "visibility"));
        Assert.AreEqual("(missing)", Attr(properties2, s_presentation, "background-visible"));

        XElement properties3 = AutomaticStyle(part, "dp3").Element(s_style + "drawing-page-properties")!;
        Assert.AreEqual("false", Attr(properties3, s_presentation, "background-visible"));
        Assert.AreEqual("(missing)", Attr(properties3, s_draw, "fill"));
        Assert.AreEqual("(missing)", Attr(properties3, s_presentation, "visibility"));
        Assert.AreEqual(1, run.Count("PS2340"));
    }

    [TestMethod]
    public void Add_DrawingPageProperties_ReplaceWhatTheWriterDerived()
    {
        using var run = new Run();
        AutomaticStyleProperty[] extra =
        [
            new(OdfPropertyGroup.DrawingPage, OdfNamespace.Draw, "fill", "gradient"),
            new(OdfPropertyGroup.DrawingPage, OdfNamespace.Presentation, "transition-type", "automatic"),
            new(OdfPropertyGroup.DrawingPage, OdfNamespace.Presentation, "display-footer", "true", OdfValueKind.Boolean),
            new(OdfPropertyGroup.Paragraph, OdfNamespace.Fo, "text-align", "center"),
        ];

        _ = run.Pages.Add(Slide(run.TitleSlide, "A") with { Background = ColorSpec.FromHex("112233"), DrawingPageProperties = extra });

        XElement part = run.Part();

        // The caller's fill replaces the derived one, its footer flag replaces the derived false, and a property of another group is not a drawing-page property.
        XElement properties = AutomaticStyle(part, "dp1").Element(s_style + "drawing-page-properties")!;
        Assert.AreEqual("gradient", Attr(properties, s_draw, "fill"));
        Assert.AreEqual("#112233", Attr(properties, s_draw, "fill-color"));
        Assert.AreEqual("automatic", Attr(properties, s_presentation, "transition-type"));
        Assert.AreEqual("true", Attr(properties, s_presentation, "display-footer"));
        Assert.IsNull(AutomaticStyle(part, "dp1").Element(s_style + "paragraph-properties"));
    }

    // ---- Header, footer and date-time declarations (FR-ODP-376, FR-ODP-084, FR-ODP-201) ----

    [TestMethod]
    public void Add_HeaderFooterAndDateTime_AreDeclaredOnceAndReferencedByName()
    {
        using var run = new Run();
        _ = run.Pages.Add(Slide(run.TitleSlide, "One") with { HeaderFooter = new PageHeaderFooter(FooterVisible: true, DateTimeVisible: true, FooterText: "Confidential", DateTime: new PageDateTime(true, "1 May 2026")) });
        _ = run.Pages.Add(Slide(run.TitleSlide, "Two") with { HeaderFooter = new PageHeaderFooter(FooterVisible: true, DateTimeVisible: true, FooterText: "Confidential", DateTime: new PageDateTime(false, "ignored", "N10")) });
        _ = run.Pages.Add(Slide(run.TitleSlide, "Three") with { HeaderFooter = new PageHeaderFooter(HeaderVisible: true, FooterText: "Other", HeaderText: "Notes head", DateTime: new PageDateTime(true, "1 May 2026")) });
        _ = run.Pages.Add(Slide(run.TitleSlide, "Four"));

        XElement part = run.Part();

        XElement[] footers = Declarations(part, "footer-decl");
        AssertNames(footers.Select(static d => Attr(d, s_presentation, "name")), "ftd1", "ftd2");
        AssertNames(footers.Select(static d => d.Value), "Confidential", "Other");
        XElement header = Declarations(part, "header-decl").Single();
        Assert.AreEqual("hd1", Attr(header, s_presentation, "name"));
        Assert.AreEqual("Notes head", header.Value);
        XElement[] dates = Declarations(part, "date-time-decl");
        AssertNames(dates.Select(static d => Attr(d, s_presentation, "name")), "dtd1", "dtd2");
        Assert.AreEqual("fixed", Attr(dates[0], s_presentation, "source"));
        Assert.AreEqual("1 May 2026", dates[0].Value);
        Assert.AreEqual("(missing)", Attr(dates[0], s_style, "data-style-name"));
        Assert.AreEqual("current-date", Attr(dates[1], s_presentation, "source"));
        Assert.AreEqual("N10", Attr(dates[1], s_style, "data-style-name"));
        Assert.AreEqual(string.Empty, dates[1].Value);

        XElement[] pages = PageElements(part);
        AssertNames(pages.Select(static p => Attr(p, s_presentation, "use-footer-name")), "ftd1", "ftd1", "ftd2", "(missing)");
        AssertNames(pages.Select(static p => Attr(p, s_presentation, "use-header-name")), "(missing)", "(missing)", "hd1", "(missing)");
        AssertNames(pages.Select(static p => Attr(p, s_presentation, "use-date-time-name")), "dtd1", "dtd2", "dtd1", "(missing)");
        Assert.AreEqual("ftd1", run.Pages.Pages[0].FooterDeclarationName);
        Assert.AreEqual("hd1", run.Pages.Pages[2].HeaderDeclarationName);
        Assert.AreEqual("dtd2", run.Pages.Pages[1].DateTimeDeclarationName);

        // The declarations come before the first page.
        XElement presentation = part.Element(s_office + "body")!.Element(s_office + "presentation")!;
        Assert.AreEqual("header-decl", ((XElement)presentation.FirstNode!).Name.LocalName);
        Assert.AreEqual("page", ((XElement)presentation.LastNode!).Name.LocalName);
    }

    [TestMethod]
    public void Add_InvalidDataStyleNameOrNoTexts_WriteNoDeclarationAttributes()
    {
        using var run = new Run();
        _ = run.Pages.Add(Slide(run.TitleSlide, "One") with { HeaderFooter = new PageHeaderFooter(FooterVisible: true, FooterText: string.Empty, HeaderText: null, DateTime: new PageDateTime(false, null, "not a name")) });

        XElement part = run.Part();

        Assert.AreEqual(0, Declarations(part, "footer-decl").Length);
        Assert.AreEqual(0, Declarations(part, "header-decl").Length);
        XElement date = Declarations(part, "date-time-decl").Single();
        Assert.AreEqual("current-date", Attr(date, s_presentation, "source"));
        Assert.AreEqual("(missing)", Attr(date, s_style, "data-style-name"));
        XElement page = PageElements(part).Single();
        Assert.AreEqual("(missing)", Attr(page, s_presentation, "use-footer-name"));
        Assert.AreEqual("dtd1", Attr(page, s_presentation, "use-date-time-name"));
    }

    // ---- Placeholders (FR-ODP-377, FR-ODP-444) ----

    [TestMethod]
    public void Add_Placeholders_CarryClassStyleBoundsEmptinessAndTheUserTransformedFlag()
    {
        using var run = new Run();
        static void Hello(XmlWriter xml, PageShapeContext context)
        {
            xml.WriteStartElement("draw", "text-box", "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0");
            xml.WriteStartElement("text", "p", "urn:oasis:names:tc:opendocument:xmlns:text:1.0");
            xml.WriteString("Hello on " + context.PageName);
            xml.WriteEndElement();
            xml.WriteEndElement();
        }

        _ = run.Pages.Add(Slide(
            run.TitleAndContent,
            "Content",
            Slot(PlaceholderType.Title, Mm(30, 12, 290, 20), declared: true, empty: false, content: Hello),
            Slot(PlaceholderType.Body, Mm(25, 40, 300, 120)),
            Slot(PlaceholderType.DateTime, Mm(10, 175, 80, 12)),
            Slot(PlaceholderType.SlideNumber, Mm(250, 175, 80, 12)),
            Slot(PlaceholderType.Footer, Mm(120, 175, 100, 12)),
            Slot(PlaceholderType.Header, Mm(120, 5, 100, 12))));

        XElement part = run.Part();

        XElement page = PageElements(part).Single();
        XElement[] frames = [.. page.Elements(s_draw + "frame")];
        Assert.AreEqual(2, frames.Length, "date, slide number, footer and header are declarations and flags, not frames");
        string baseName = run.TitleAndContent.Name;

        // The slide declares the bounds of the title: 30 mm = 3 cm, 12 mm = 1.2 cm, 290 mm = 29 cm, 20 mm = 2 cm.
        XElement title = frames[0];
        Assert.AreEqual("title", Attr(title, s_presentation, "class"));
        Assert.AreEqual(baseName + "-title", Attr(title, s_presentation, "style-name"));
        Assert.AreEqual("true", Attr(title, s_presentation, "user-transformed"));
        Assert.AreEqual("(missing)", Attr(title, s_presentation, "placeholder"));
        Assert.AreEqual("3cm", Attr(title, s_svg, "x"));
        Assert.AreEqual("1.2cm", Attr(title, s_svg, "y"));
        Assert.AreEqual("29cm", Attr(title, s_svg, "width"));
        Assert.AreEqual("2cm", Attr(title, s_svg, "height"));
        Assert.AreEqual("Hello on Content", title.Element(s_draw + "text-box")!.Element(s_text + "p")!.Value);

        // The body inherits its bounds: they are written, the flag is not, and the empty placeholder says so.
        XElement body = frames[1];
        Assert.AreEqual("outline", Attr(body, s_presentation, "class"));
        Assert.AreEqual(baseName + "-outline1", Attr(body, s_presentation, "style-name"));
        Assert.AreEqual("true", Attr(body, s_presentation, "placeholder"));
        Assert.AreEqual("(missing)", Attr(body, s_presentation, "user-transformed"));
        Assert.AreEqual("2.5cm", Attr(body, s_svg, "x"));
        Assert.AreEqual("4cm", Attr(body, s_svg, "y"));
        Assert.AreEqual("30cm", Attr(body, s_svg, "width"));
        Assert.AreEqual("12cm", Attr(body, s_svg, "height"));
        Assert.IsTrue(body.Element(s_draw + "text-box")!.IsEmpty);
    }

    [TestMethod]
    public void Add_EveryDeclaredPlaceholder_CarriesUserTransformedAndNoOtherDoes()
    {
        using var run = new Run();
        PlaceholderType[] types = [PlaceholderType.CenteredTitle, PlaceholderType.Subtitle, PlaceholderType.Picture, PlaceholderType.Chart, PlaceholderType.Table, PlaceholderType.Object];
        PageElement[] elements = [.. types.Select((type, i) => (PageElement)Slot(type, Mm(10 * i, 10, 50, 50), declared: i % 2 == 0))];

        _ = run.Pages.Add(new PageSource("Mixed", run.TitleSlide, elements));

        XElement part = run.Part();

        XElement[] frames = [.. PageElements(part).Single().Elements(s_draw + "frame")];
        AssertNames(frames.Select(static f => Attr(f, s_presentation, "class")), "title", "subtitle", "graphic", "chart", "table", "object");
        AssertNames(frames.Select(static f => Attr(f, s_presentation, "user-transformed")), "true", "(missing)", "true", "(missing)", "true", "(missing)");
        AssertNames(frames.Select(static f => Attr(f, s_presentation, "placeholder")), "true", "true", "true", "true", "true", "true");
        AssertNames(frames.Select(static f => Attr(f, s_presentation, "style-name")), run.TitleSlide.Name + "-title", run.TitleSlide.Name + "-subtitle", run.TitleSlide.Name + "-backgroundobjects", run.TitleSlide.Name + "-backgroundobjects", run.TitleSlide.Name + "-backgroundobjects", run.TitleSlide.Name + "-backgroundobjects");
    }

    [TestMethod]
    public void Add_DirectProperties_BecomeAnAutomaticPresentationStyleOfTheOutlineStyle()
    {
        using var run = new Run();
        AutomaticStyleProperty[] centered = [new(OdfPropertyGroup.Paragraph, OdfNamespace.Fo, "text-align", "center")];
        _ = run.Pages.Add(Slide(run.TitleSlide, "A", Slot(PlaceholderType.Subtitle, Mm(25, 95, 300, 40), direct: centered)));
        _ = run.Pages.Add(Slide(run.TitleSlide, "B", Slot(PlaceholderType.Subtitle, Mm(25, 95, 300, 40), direct: centered), Slot(PlaceholderType.CenteredTitle, Mm(25, 30, 300, 60))));

        XElement part = run.Part();

        XElement[] pages = PageElements(part);
        Assert.AreEqual("pr1", Attr(pages[0].Element(s_draw + "frame")!, s_presentation, "style-name"));
        Assert.AreEqual("pr1", Attr(pages[1].Elements(s_draw + "frame").First(), s_presentation, "style-name"));
        Assert.AreEqual(run.TitleSlide.Name + "-title", Attr(pages[1].Elements(s_draw + "frame").Last(), s_presentation, "style-name"));
        XElement style = AutomaticStyle(part, "pr1");
        Assert.AreEqual("presentation", Attr(style, s_style, "family"));
        Assert.AreEqual(run.TitleSlide.Name + "-subtitle", Attr(style, s_style, "parent-style-name"));
        Assert.AreEqual("center", Attr(style.Element(s_style + "paragraph-properties")!, s_fo, "text-align"));
        Assert.AreEqual(1, part.Element(s_office + "automatic-styles")!.Elements(s_style + "style").Count(e => Attr(e, s_style, "family") == "presentation"));
    }

    [TestMethod]
    public void Add_PlaceholdersWithoutAnOdfClass_AreWrittenAsTheNearestClassAndReported()
    {
        using var run = new Run();
        PlaceholderType[] types = [PlaceholderType.ClipArt, PlaceholderType.Media, PlaceholderType.Unknown, PlaceholderType.Unknown, PlaceholderType.SlideImage, PlaceholderType.Diagram];

        _ = run.Pages.Add(new PageSource("Odd", run.TitleSlide, [.. types.Select(static type => (PageElement)Slot(type, Mm(0, 0, 10, 10)))]));

        XElement part = run.Part();

        XElement[] frames = [.. PageElements(part).Single().Elements(s_draw + "frame")];
        AssertNames(frames.Select(static f => Attr(f, s_presentation, "class")), "graphic", "object", "object", "object", "object", "orgchart");
        Assert.AreEqual(4, run.Count("PS2360"), "one report per type that has no class of its own: clip art, media, unknown and slide image");
    }

    [TestMethod]
    public void Add_NotEmptyPlaceholderWithoutAWriter_GetsAnEmptyTextBoxAndNoPlaceholderFlag()
    {
        using var run = new Run();

        _ = run.Pages.Add(Slide(run.TitleSlide, "A", Slot(PlaceholderType.Title, Mm(0, 0, 10, 10), empty: false)));

        XElement frame = PageElements(run.Part()).Single().Element(s_draw + "frame")!;
        Assert.AreEqual("(missing)", Attr(frame, s_presentation, "placeholder"));
        Assert.IsTrue(frame.Element(s_draw + "text-box")!.IsEmpty);
    }

    // ---- Shapes, animations and notes seams ----

    [TestMethod]
    public void Add_ShapesAndPlaceholders_KeepTheirZOrder_AndAnimationsAndNotesComeLast()
    {
        using var run = new Run();
        var calls = new List<string>();
        PageShapeWriter rectangle = (xml, context) =>
        {
            calls.Add("shape " + context.PageName + " " + context.Index + " " + context.Master.Name);
            xml.WriteStartElement("draw", "rect", "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0");
            xml.WriteAttributeString("draw", "style-name", "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0", context.AutomaticStyles.GetName(
                AutomaticStyleFamily.Graphic,
                new AutomaticStyleSpec(properties: [new AutomaticStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill", "solid")])));
            xml.WriteEndElement();
        };
        PageShapeWriter Marker(string name)
        {
            return (xml, _) =>
            {
                calls.Add(name);
                xml.WriteStartElement("anim", name, "urn:oasis:names:tc:opendocument:xmlns:animation:1.0");
                xml.WriteEndElement();
            };
        }

        var slide = new PageSource(
            "Z",
            run.TitleAndContent,
            [Slot(PlaceholderType.Title, Mm(0, 0, 10, 10)), new PageShapes(rectangle), Slot(PlaceholderType.Body, Mm(0, 20, 10, 10)), new PageShapes(rectangle)],
            Animations: Marker("par"),
            Notes: Marker("notes"));
        _ = run.Pages.Add(slide);

        XElement part = run.Part();

        XElement page = PageElements(part).Single();
        AssertNames(page.Elements().Select(static e => e.Name.LocalName), "frame", "rect", "frame", "rect", "par", "notes");
        Assert.AreEqual("gr1", Attr(page.Elements(s_draw + "rect").First(), s_draw, "style-name"));
        Assert.AreEqual("gr1", Attr(page.Elements(s_draw + "rect").Last(), s_draw, "style-name"));
        string masterName = run.TitleAndContent.Name;
        CollectionAssert.AreEqual(new[] { "shape Z 1 " + masterName, "shape Z 1 " + masterName, "par", "notes" }, calls);
        Assert.AreEqual(1, part.Element(s_office + "automatic-styles")!.Elements(s_style + "style").Count(e => Attr(e, s_style, "family") == "graphic"));
    }

    // ---- Read-back, determinism, limits, arguments ----

    private sealed record SlideModel(string Name, string Master, string Layout, bool Hidden, bool ShowMasterShapes, string? Footer, string? Header, PlaceholderModel[] Placeholders);

    private sealed record PlaceholderModel(string Class, bool Empty, bool Declared, long X, long Y, long Width, long Height);

    // An independent reader: it rebuilds what a consumer sees of the slides from the written XML, with bounds in whole millimeters.
    private static SlideModel[] ReadBack(XElement part)
    {
        var styles = part.Element(s_office + "automatic-styles")!.Elements(s_style + "style").ToDictionary(static e => Attr(e, s_style, "name"));
        string? Declaration(string kind, string? name)
        {
            return name is null ? null : Declarations(part, kind).Single(d => Attr(d, s_presentation, "name") == name).Value;
        }

        static long Millimeters(string text)
        {
            Assert.IsTrue(text.EndsWith("cm", StringComparison.Ordinal), text);
            return (long)Math.Round(double.Parse(text[..^2], System.Globalization.CultureInfo.InvariantCulture) * 10);
        }

        return
        [
            .. PageElements(part).Select(page =>
            {
                XElement properties = styles[Attr(page, s_draw, "style-name")].Element(s_style + "drawing-page-properties")!;
                string? footer = Declaration("footer-decl", (string?)page.Attribute(s_presentation + "use-footer-name"));
                string? header = Declaration("header-decl", (string?)page.Attribute(s_presentation + "use-header-name"));
                PlaceholderModel[] placeholders =
                [
                    .. page.Elements(s_draw + "frame").Select(frame => new PlaceholderModel(
                        Attr(frame, s_presentation, "class"),
                        Attr(frame, s_presentation, "placeholder") == "true",
                        Attr(frame, s_presentation, "user-transformed") == "true",
                        Millimeters(Attr(frame, s_svg, "x")),
                        Millimeters(Attr(frame, s_svg, "y")),
                        Millimeters(Attr(frame, s_svg, "width")),
                        Millimeters(Attr(frame, s_svg, "height")))),
                ];
                return new SlideModel(
                    Attr(page, s_draw, "name"),
                    Attr(page, s_draw, "master-page-name"),
                    Attr(page, s_presentation, "presentation-page-layout-name"),
                    Attr(properties, s_presentation, "visibility") == "hidden",
                    Attr(properties, s_presentation, "background-objects-visible") != "false",
                    footer,
                    header,
                    placeholders);
            }),
        ];
    }

    [TestMethod]
    public void ReadBack_WrittenPagesEqualTheSlides()
    {
        using var run = new Run();
        _ = run.Pages.Add(new PageSource(
            "Welcome",
            run.TitleSlide,
            [Slot(PlaceholderType.CenteredTitle, Mm(25, 30, 300, 60), declared: true, empty: false), Slot(PlaceholderType.Subtitle, Mm(25, 95, 300, 40))],
            new PageHeaderFooter(FooterVisible: true, FooterText: "Acme")));
        _ = run.Pages.Add(new PageSource(
            null,
            run.TitleAndContent,
            [Slot(PlaceholderType.Title, Mm(25, 10, 300, 25)), Slot(PlaceholderType.Body, Mm(30, 45, 250, 100), declared: true, empty: false)],
            new PageHeaderFooter(HeaderVisible: true, HeaderText: "Draft"),
            Hidden: true));
        _ = run.Pages.Add(new PageSource("Closing", run.TitleAndContent, [], ShowMasterShapes: false));

        SlideModel[] read = ReadBack(run.Part());

        SlideModel[] expected =
        [
            new("Welcome", run.TitleSlide.Name, "AL1T0", false, true, "Acme", null, [new("title", false, true, 25, 30, 300, 60), new("subtitle", true, false, 25, 95, 300, 40)]),
            new("page2", run.TitleAndContent.Name, "AL2T1", true, true, null, "Draft", [new("title", true, false, 25, 10, 300, 25), new("outline", false, true, 30, 45, 250, 100)]),
            new("Closing", run.TitleAndContent.Name, "AL2T1", false, false, null, null, []),
        ];
        Assert.AreEqual(expected.Length, read.Length);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i].Name, read[i].Name);
            Assert.AreEqual(expected[i].Master, read[i].Master);
            Assert.AreEqual(expected[i].Layout, read[i].Layout);
            Assert.AreEqual(expected[i].Hidden, read[i].Hidden, expected[i].Name);
            Assert.AreEqual(expected[i].ShowMasterShapes, read[i].ShowMasterShapes, expected[i].Name);
            Assert.AreEqual(expected[i].Footer, read[i].Footer);
            Assert.AreEqual(expected[i].Header, read[i].Header);
            CollectionAssert.AreEqual(expected[i].Placeholders, read[i].Placeholders, expected[i].Name);
        }
    }

    [TestMethod]
    public void Save_TwiceWithTheSameSlides_ProducesIdenticalBytes()
    {
        byte[] Write()
        {
            using var run = new Run();
            for (int i = 0; i < 5; i++)
            {
                _ = run.Pages.Add(new PageSource(
                    i % 2 == 0 ? "S" : null,
                    i % 2 == 0 ? run.TitleSlide : run.TitleAndContent,
                    [Slot(PlaceholderType.Title, Mm(25, 10 + i, 300, 25), declared: i > 2), Slot(PlaceholderType.Body, Mm(25, 40, 300, 120))],
                    new PageHeaderFooter(FooterVisible: i > 1, FooterText: "F" + (i / 2), DateTime: new PageDateTime(true, "d")),
                    i == 1 ? ColorSpec.FromScheme(SchemeColor.Accent1) : null,
                    Hidden: i == 4));
            }

            return run.PartBytes();
        }

        CollectionAssert.AreEqual(Write(), Write());
    }

    [TestMethod]
    public void Add_PagesLargerThanMaxXmlPartBytes_FailWithPS0511()
    {
        using var run = new Run(ResourceLimits.Server with { MaxXmlPartBytes = 6_000 });
        ResourceLimitExceededException? exception = null;

        for (int i = 0; i < 40 && exception is null; i++)
        {
            try
            {
                _ = run.Pages.Add(Slide(run.TitleSlide, "Slide " + i, Slot(PlaceholderType.Title, Mm(0, 0, 10, 10)), Slot(PlaceholderType.Subtitle, Mm(0, 20, 10, 10))));
            }
            catch (ResourceLimitExceededException caught)
            {
                exception = caught;
            }
        }

        Assert.IsNotNull(exception);
        Assert.IsTrue(run.Pages.Pages.Count > 0, "one page fits; it is the sum of the pages that exceeds the limit");
        Assert.AreEqual(LimitIds.MaxXmlPartBytes, exception.LimitId);
        Assert.AreEqual("PS0511", exception.Code.Value);
    }

    [TestMethod]
    public void WriteDeclarationsAndPages_WithNoPage_WriteNothing()
    {
        using var run = new Run();

        XElement part = run.Part();

        Assert.IsFalse(part.Element(s_office + "body")!.Element(s_office + "presentation")!.HasElements);
        Assert.AreEqual(0, run.Pages.Pages.Count);
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        using var run = new Run();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => run.Pages.Add(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => run.Pages.Add(new PageSource("A", null!, [])));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => run.Pages.Add(new PageSource("A", run.TitleSlide, null!)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => run.Pages.Add(new PageSource("A", run.TitleSlide, [null!])));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PageWriter.PlanNames(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => run.Pages.WritePages(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => run.Pages.WriteDeclarations(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new PageWriter(null!, run.Theme, run.Profile, run.Scope));
        Assert.AreEqual(0, run.Pages.Pages.Count, "a refused slide leaves nothing behind");
    }
}
