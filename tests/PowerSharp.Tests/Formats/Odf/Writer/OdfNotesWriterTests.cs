// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The expected lists are one-off literals of single tests.
#pragma warning disable CA1861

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
/// Tests of <see cref="OdfNotesWriter"/> (T23.17.04, FR-ODP-387, FR-ODP-320 to FR-ODP-322, FR-ODP-127): the notes page of a slide, the notes master that is
/// copied into each master page and the handout master. The expected values are the literals of the specification and of the ODF attribute names; lengths
/// are computed by hand from whole millimeters (36,000 EMU each); the XML is parsed with the framework, and the read-back tests rebuild the notes from the
/// written XML by an independent reader.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-387")]
[Requirement("FR-ODP-320")]
[Requirement("FR-ODP-321")]
[Requirement("FR-ODP-322")]
public sealed class OdfNotesWriterTests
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
            return null;
        }
    }

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Theme = new OdfThemeResolver(new FakeTheme(), static _ => null, Scope.Diagnostics);
            Profile = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip);
            StylesAutomatic = new AutomaticStyleTable("M");
            Masters = new MasterPageWriter(
                new OutlineStyleWriter(Theme, Scope),
                StylesAutomatic,
                Profile,
                SlideSize.FromPreset(SlideSizePreset.Widescreen),
                new Size2D(new Length(6_858_000), new Length(9_144_000)),
                Scope);
            Notes = new OdfNotesWriter(Masters, StylesAutomatic, Theme, Profile, Scope);
            ContentAutomatic = new AutomaticStyleTable();
            Pages = new PageWriter(ContentAutomatic, Theme, Profile, Scope);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OdfThemeResolver Theme { get; }

        public OdfTargetProfile Profile { get; }

        public AutomaticStyleTable StylesAutomatic { get; }

        public MasterPageWriter Masters { get; }

        public OdfNotesWriter Notes { get; }

        public AutomaticStyleTable ContentAutomatic { get; }

        public PageWriter Pages { get; }

        public MasterPageEntry AddMaster(string layout, NotesPageSource? notes)
        {
            return Masters.Add(new MasterPageSource("Office Theme", layout, 2_147_483_648, 2_147_483_649, new MasterTextStyles(), [new MasterPagePlaceholder(PlaceholderType.Title, Mm(25, 10, 300, 25))], Notes: notes));
        }

        public XElement StylesPart()
        {
            using var buffer = new MemoryStream();
            OdfXmlPartWriter.Write(
                buffer,
                OdfRootKind.Styles,
                OdfVersion.Odf13,
                xml =>
                {
                    xml.WriteStartElement("office", "automatic-styles", OfficeNs);
                    StylesAutomatic.Write(xml);
                    Masters.WritePageLayouts(xml);
                    xml.WriteEndElement();
                    xml.WriteStartElement("office", "master-styles", OfficeNs);
                    Masters.WriteMasterPages(xml);
                    Notes.WriteHandoutMaster(xml);
                    xml.WriteEndElement();
                },
                Scope);
            return XElement.Parse(Encoding.UTF8.GetString(buffer.ToArray()));
        }

        public XElement ContentPart()
        {
            using var buffer = new MemoryStream();
            OdfXmlPartWriter.Write(
                buffer,
                OdfRootKind.Content,
                OdfVersion.Odf13,
                xml =>
                {
                    xml.WriteStartElement("office", "automatic-styles", OfficeNs);
                    ContentAutomatic.Write(xml);
                    xml.WriteEndElement();
                    xml.WriteStartElement("office", "body", OfficeNs);
                    xml.WriteStartElement("office", "presentation", OfficeNs);
                    Pages.WriteDeclarations(xml);
                    Pages.WritePages(xml);
                    xml.WriteEndElement();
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

    private static Rect2D Mm(long x, long y, long width, long height)
    {
        return new Rect2D(new Length(x * EmuPerMillimeter), new Length(y * EmuPerMillimeter), new Length(width * EmuPerMillimeter), new Length(height * EmuPerMillimeter));
    }

    private static MasterPagePlaceholder Ph(PlaceholderType type, Rect2D bounds)
    {
        return new MasterPagePlaceholder(type, bounds);
    }

    private static IReadOnlyList<MasterPagePlaceholder> NotesMasterPlaceholders()
    {
        return
        [
            Ph(PlaceholderType.SlideImage, Mm(20, 20, 150, 84)),
            Ph(PlaceholderType.Body, Mm(20, 110, 150, 120)),
            Ph(PlaceholderType.Header, Mm(0, 0, 80, 12)),
            Ph(PlaceholderType.DateTime, Mm(110, 0, 80, 12)),
            Ph(PlaceholderType.Footer, Mm(0, 242, 80, 12)),
            Ph(PlaceholderType.SlideNumber, Mm(110, 242, 80, 12)),
        ];
    }

    private static string Attr(XElement element, XNamespace ns, string name)
    {
        return (string?)element.Attribute(ns + name) ?? "(missing)";
    }

    // A length attribute in whole hundredths of a millimeter: "2.5cm" is 2500, so tests compare with millimeters * 100 / 10.
    private static long Hundredths(string length)
    {
        Assert.IsTrue(length.EndsWith("cm", StringComparison.Ordinal), length);
        return (long)Math.Round(double.Parse(length[..^2], System.Globalization.CultureInfo.InvariantCulture) * 1000);
    }

    private static Rect2D BoundsOf(XElement element)
    {
        long x = Hundredths(Attr(element, s_svg, "x")) * 360;
        long y = Hundredths(Attr(element, s_svg, "y")) * 360;
        long width = Hundredths(Attr(element, s_svg, "width")) * 360;
        long height = Hundredths(Attr(element, s_svg, "height")) * 360;
        return new Rect2D(new Length(x), new Length(y), new Length(width), new Length(height));
    }

    // The independent reader of a text box: one line per text:p, text:s as spaces, text:tab as a tab.
    private static string ReadLines(XElement textBox)
    {
        var lines = new List<string>();
        foreach (XElement paragraph in textBox.Elements(s_text + "p"))
        {
            var line = new StringBuilder();
            foreach (XNode node in paragraph.Nodes())
            {
                switch (node)
                {
                    case XText text:
                        _ = line.Append(text.Value);
                        break;
                    case XElement { Name.LocalName: "s" } space:
                        _ = line.Append(' ', int.Parse((string?)space.Attribute(s_text + "c") ?? "1", System.Globalization.CultureInfo.InvariantCulture));
                        break;
                    case XElement { Name.LocalName: "tab" }:
                        _ = line.Append('\t');
                        break;
                    default:
                        break;
                }
            }

            lines.Add(line.ToString());
        }

        return string.Join('\n', lines);
    }

    // ---- The notes master, copied into each master page (FR-ODP-387, FR-ODP-321) ----

    [TestMethod]
    public void MasterNotes_CopiedIntoEveryMasterPage_WritesTheSameNotesLayoutIntoEach()
    {
        using var run = new Run();
        NotesPageSource notes = OdfNotesWriter.MasterNotes(NotesMasterPlaceholders());

        _ = run.AddMaster("Title Slide", notes);
        _ = run.AddMaster("Title and Content", notes);
        XElement styles = run.StylesPart();

        XElement[] masterPages = [.. styles.Element(s_office + "master-styles")!.Elements(s_style + "master-page")];
        Assert.AreEqual(2, masterPages.Length);
        foreach (XElement page in masterPages)
        {
            XElement written = page.Element(s_presentation + "notes")!;
            Assert.AreEqual("PM2", Attr(written, s_style, "page-layout-name"));
            XElement thumbnail = written.Element(s_draw + "page-thumbnail")!;
            Assert.AreEqual("page", Attr(thumbnail, s_presentation, "class"));
            Assert.AreEqual(Mm(20, 20, 150, 84), BoundsOf(thumbnail));
            string[] classes = [.. written.Elements(s_draw + "frame").Select(static f => Attr(f, s_presentation, "class"))];
            CollectionAssert.AreEqual(new[] { "notes", "header", "date-time", "footer", "page-number" }, classes);
            XElement body = written.Elements(s_draw + "frame").First();
            Assert.AreEqual(Mm(20, 110, 150, 120), BoundsOf(body));
        }

        // Both master pages share one notes page layout of 190.5 by 254 millimeters.
        XElement layout = styles.Element(s_office + "automatic-styles")!.Elements(s_style + "page-layout").Single(static l => Attr(l, s_style, "name") == "PM2");
        XElement properties = layout.Element(s_style + "page-layout-properties")!;
        Assert.AreEqual("19.05cm", Attr(properties, s_fo, "page-width"));
        Assert.AreEqual("25.4cm", Attr(properties, s_fo, "page-height"));
        Assert.AreEqual("portrait", Attr(properties, s_style, "print-orientation"));
    }

    [TestMethod]
    public void MasterNotes_RejectsNullPlaceholders()
    {
        Assert.ThrowsExactly<ArgumentNullException>(static () => OdfNotesWriter.MasterNotes(null!));
        Assert.ThrowsExactly<ArgumentNullException>(static () => OdfNotesWriter.MasterNotes([null!]));
    }

    // ---- The notes page of a slide (FR-ODP-320, FR-ODP-387) ----

    private static NotesSlideSource Slide(params PageElement[] elements)
    {
        return new NotesSlideSource(elements);
    }

    [TestMethod]
    public void ForSlide_WritesTheSlideImageAndTheNotesBody_AndReadsBackEqual()
    {
        using var run = new Run();
        MasterPageEntry master = run.AddMaster("Title Slide", OdfNotesWriter.MasterNotes(NotesMasterPlaceholders()));
        string text = "First line\nSecond  line with two spaces\n\tTabbed & <escaped>\n";
        var image = new NotesPlaceholder(PlaceholderType.SlideImage, Mm(20, 20, 150, 84));
        var body = new NotesPlaceholder(PlaceholderType.Body, Mm(20, 110, 150, 120), Text: text);

        _ = run.Pages.Add(new PageSource(null, master, [], Notes: run.Notes.ForSlide(Slide(image, body))));
        _ = run.Pages.Add(new PageSource(null, master, [], Notes: run.Notes.ForSlide(Slide(image, body with { Text = "Other" }))));
        XElement content = run.ContentPart();

        XElement[] pages = [.. content.Element(s_office + "body")!.Element(s_office + "presentation")!.Elements(s_draw + "page")];
        XElement firstNotes = pages[0].Element(s_presentation + "notes")!;
        Assert.AreEqual("PM2", Attr(firstNotes, s_style, "page-layout-name"));
        Assert.IsNull(firstNotes.Attribute(s_draw + "style-name"));
        XElement[] children = [.. firstNotes.Elements()];
        CollectionAssert.AreEqual(new[] { s_draw + "page-thumbnail", s_draw + "frame" }, children.Select(static c => c.Name).ToArray());

        // The slide image refers to its slide: page 1 and page 2.
        Assert.AreEqual("1", Attr(children[0], s_draw, "page-number"));
        Assert.AreEqual("2", Attr(pages[1].Element(s_presentation + "notes")!.Element(s_draw + "page-thumbnail")!, s_draw, "page-number"));
        Assert.AreEqual("page", Attr(children[0], s_presentation, "class"));
        Assert.AreEqual(image.Bounds, BoundsOf(children[0]));

        XElement frame = children[1];
        Assert.AreEqual("notes", Attr(frame, s_presentation, "class"));
        Assert.AreEqual(body.Bounds, BoundsOf(frame));
        Assert.IsNull(frame.Attribute(s_presentation + "placeholder"));
        Assert.IsNull(frame.Attribute(s_presentation + "user-transformed"));
        Assert.AreEqual(master.TextStyles.NameOf(OutlineStyleRole.Notes), Attr(frame, s_presentation, "style-name"));

        // The independent reader: lines, spaces, tabs. The trailing empty line is a line of its own.
        Assert.AreEqual(text, ReadLines(frame.Element(s_draw + "text-box")!));
        Assert.AreEqual("Other", ReadLines(pages[1].Element(s_presentation + "notes")!.Elements(s_draw + "frame").Single().Element(s_draw + "text-box")!));
    }

    [TestMethod]
    public void ForSlide_AnEmptyPlaceholderIsMarked_AndDeclaredBoundsAreFlagged()
    {
        using var run = new Run();
        MasterPageEntry master = run.AddMaster("Title Slide", OdfNotesWriter.MasterNotes(NotesMasterPlaceholders()));
        var body = new NotesPlaceholder(PlaceholderType.Body, Mm(20, 110, 150, 120), HasDeclaredBounds: true);
        var footer = new NotesPlaceholder(PlaceholderType.Footer, Mm(0, 242, 80, 12), Text: "Confidential");

        _ = run.Pages.Add(new PageSource("n", master, [], Notes: run.Notes.ForSlide(Slide(body, footer))));
        XElement[] frames = [.. run.ContentPart().Descendants(s_presentation + "notes").Single().Elements(s_draw + "frame")];

        Assert.AreEqual("true", Attr(frames[0], s_presentation, "placeholder"));
        Assert.AreEqual("true", Attr(frames[0], s_presentation, "user-transformed"));
        Assert.IsFalse(frames[0].Element(s_draw + "text-box")!.HasElements);
        Assert.AreEqual("footer", Attr(frames[1], s_presentation, "class"));
        Assert.IsNull(frames[1].Attribute(s_presentation + "placeholder"));
        Assert.AreEqual("Confidential", ReadLines(frames[1].Element(s_draw + "text-box")!));
    }

    [TestMethod]
    public void ForSlide_DirectFormattingBecomesAnAutomaticPresentationStyleOfTheNotesStyle()
    {
        using var run = new Run();
        MasterPageEntry master = run.AddMaster("Title Slide", OdfNotesWriter.MasterNotes(NotesMasterPlaceholders()));
        AutomaticStyleProperty[] direct = [new(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill", "solid"), new(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill-color", "#ffee00", OdfValueKind.Color)];
        var body = new NotesPlaceholder(PlaceholderType.Body, Mm(20, 110, 150, 120), Text: "x", DirectProperties: direct);

        _ = run.Pages.Add(new PageSource("n", master, [], Notes: run.Notes.ForSlide(Slide(body))));
        XElement content = run.ContentPart();

        string styleName = Attr(content.Descendants(s_draw + "frame").Single(), s_presentation, "style-name");
        XElement style = content.Element(s_office + "automatic-styles")!.Elements(s_style + "style").Single(s => Attr(s, s_style, "name") == styleName);
        Assert.AreEqual("presentation", Attr(style, s_style, "family"));
        Assert.AreEqual(master.TextStyles.NameOf(OutlineStyleRole.Notes), Attr(style, s_style, "parent-style-name"));
    }

    [TestMethod]
    public void ForSlide_HiddenMasterShapesAndABackgroundBecomeADrawingPageStyle()
    {
        using var run = new Run();
        MasterPageEntry master = run.AddMaster("Title Slide", OdfNotesWriter.MasterNotes(NotesMasterPlaceholders()));
        var source = new NotesSlideSource([new NotesPlaceholder(PlaceholderType.SlideImage, Mm(20, 20, 150, 84))], ShowMasterShapes: false, Background: ColorSpec.FromHex("FF8800"));

        _ = run.Pages.Add(new PageSource("n", master, [], Notes: run.Notes.ForSlide(source)));
        XElement content = run.ContentPart();

        string styleName = Attr(content.Descendants(s_presentation + "notes").Single(), s_draw, "style-name");
        XElement style = content.Element(s_office + "automatic-styles")!.Elements(s_style + "style").Single(s => Attr(s, s_style, "name") == styleName);
        Assert.AreEqual("drawing-page", Attr(style, s_style, "family"));
        XElement properties = style.Element(s_style + "drawing-page-properties")!;
        Assert.AreEqual("solid", Attr(properties, s_draw, "fill"));
        Assert.AreEqual("#ff8800", Attr(properties, s_draw, "fill-color"));
        Assert.AreEqual("false", Attr(properties, s_presentation, "background-objects-visible"));
        Assert.IsNull(properties.Attribute(s_presentation + "background-visible"));
    }

    [TestMethod]
    public void ForSlide_ANotesPageWithoutBackgroundOrFlagsHasNoStyle_AndAMasterWithoutNotesNoLayoutName()
    {
        using var run = new Run();
        MasterPageEntry withoutNotes = run.AddMaster("Blank", null);

        _ = run.Pages.Add(new PageSource("n", withoutNotes, [], Notes: run.Notes.ForSlide(Slide(new NotesPlaceholder(PlaceholderType.SlideImage, Mm(1, 2, 3, 4))))));
        XElement notes = run.ContentPart().Descendants(s_presentation + "notes").Single();

        Assert.IsNull(notes.Attribute(s_style + "page-layout-name"));
        Assert.IsNull(notes.Attribute(s_draw + "style-name"));
    }

    [TestMethod]
    public void ForSlide_OtherShapesAndContentCallbacksAreWrittenInZOrder()
    {
        using var run = new Run();
        MasterPageEntry master = run.AddMaster("Title Slide", OdfNotesWriter.MasterNotes(NotesMasterPlaceholders()));
        var calls = new List<string>();
        var shapes = new PageShapes((xml, context) =>
        {
            calls.Add("shapes:" + context.PageName + ":" + context.Index);
            xml.WriteStartElement("draw", "custom-shape", "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0");
            xml.WriteEndElement();
        });
        var body = new NotesPlaceholder(
            PlaceholderType.Body,
            Mm(20, 110, 150, 120),
            Content: (xml, _) =>
            {
                calls.Add("content");
                xml.WriteStartElement("draw", "text-box", "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0");
                xml.WriteEndElement();
            });

        _ = run.Pages.Add(new PageSource("only", master, [], Notes: run.Notes.ForSlide(Slide(shapes, body))));
        XElement notes = run.ContentPart().Descendants(s_presentation + "notes").Single();

        CollectionAssert.AreEqual(new[] { "shapes:only:1", "content" }, calls);
        CollectionAssert.AreEqual(new[] { s_draw + "custom-shape", s_draw + "frame" }, notes.Elements().Select(static e => e.Name).ToArray());
    }

    [TestMethod]
    public void ForSlide_RejectsElementsThatAreNotNotesElements()
    {
        using var run = new Run();

        Assert.ThrowsExactly<ArgumentException>(() => run.Notes.ForSlide(Slide(new PagePlaceholder(PlaceholderType.Body, Mm(1, 1, 1, 1), false, true))));
        Assert.ThrowsExactly<ArgumentNullException>(() => run.Notes.ForSlide(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => run.Notes.ForSlide(Slide(null!)));
    }

    // ---- The handout master (FR-ODP-322, FR-ODP-387) ----

    private static HandoutMasterSource Handout(int slidesPerPage, ColorSpec? background = null, Size2D? size = null)
    {
        var placeholders = new List<MasterPagePlaceholder>();
        for (int i = 0; i < slidesPerPage; i++)
        {
            placeholders.Add(Ph(PlaceholderType.SlideImage, Mm(10 + (i % 2 * 95), 20 + (i / 2 * 60), 90, 50)));
        }

        placeholders.Add(Ph(PlaceholderType.Header, Mm(0, 0, 80, 12)));
        placeholders.Add(Ph(PlaceholderType.DateTime, Mm(110, 0, 80, 12)));
        placeholders.Add(Ph(PlaceholderType.Footer, Mm(0, 285, 80, 12)));
        placeholders.Add(Ph(PlaceholderType.SlideNumber, Mm(110, 285, 80, 12)));
        return new HandoutMasterSource(size ?? new Size2D(new Length(210 * EmuPerMillimeter), new Length(297 * EmuPerMillimeter)), placeholders, background);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(4)]
    [DataRow(9)]
    public void AddHandoutMaster_WritesOneSlideImagePerSlideOfThePage_AndTheFooterFrames(int slidesPerPage)
    {
        using var run = new Run();
        _ = run.AddMaster("Title Slide", null);
        HandoutMasterSource source = Handout(slidesPerPage);

        run.Notes.AddHandoutMaster(source);
        XElement styles = run.StylesPart();

        Assert.IsTrue(run.Notes.HasHandoutMaster);
        XElement handout = styles.Element(s_office + "master-styles")!.Element(s_style + "handout-master")!;
        XElement[] thumbnails = [.. handout.Elements(s_draw + "page-thumbnail")];
        Assert.AreEqual(slidesPerPage, thumbnails.Length);
        Assert.IsTrue(thumbnails.All(static t => Attr(t, s_presentation, "class") == "handout"));
        CollectionAssert.AreEqual(
            source.Placeholders.Where(static p => p.Type == PlaceholderType.SlideImage).Select(static p => p.Bounds).ToArray(),
            thumbnails.Select(BoundsOf).ToArray());
        string[] classes = [.. handout.Elements(s_draw + "frame").Select(static f => Attr(f, s_presentation, "class"))];
        CollectionAssert.AreEqual(new[] { "header", "date-time", "footer", "page-number" }, classes);
        Assert.AreEqual("<number>", handout.Elements(s_draw + "frame").Last().Descendants(s_text + "page-number").Single().Value);
        Assert.AreEqual(1, handout.Elements(s_draw + "frame").First().Descendants(s_presentation + "header").Count());
    }

    [TestMethod]
    public void AddHandoutMaster_HasItsOwnPageLayoutOfTheHandoutSize_AndSharesOneOfTheSameSize()
    {
        using var run = new Run();
        _ = run.AddMaster("Title Slide", OdfNotesWriter.MasterNotes(NotesMasterPlaceholders()));

        run.Notes.AddHandoutMaster(Handout(4));
        XElement styles = run.StylesPart();

        XElement handout = styles.Element(s_office + "master-styles")!.Element(s_style + "handout-master")!;
        string layoutName = Attr(handout, s_style, "page-layout-name");
        XElement layout = styles.Element(s_office + "automatic-styles")!.Elements(s_style + "page-layout").Single(l => Attr(l, s_style, "name") == layoutName);
        XElement properties = layout.Element(s_style + "page-layout-properties")!;
        Assert.AreEqual("21cm", Attr(properties, s_fo, "page-width"));
        Assert.AreEqual("29.7cm", Attr(properties, s_fo, "page-height"));
        Assert.AreEqual("portrait", Attr(properties, s_style, "print-orientation"));
        CollectionAssert.AreEqual(new[] { "PM1", "PM2", layoutName }, run.Masters.PageLayoutNames.ToArray());
        Assert.AreEqual("PM3", layoutName);

        using var shared = new Run();
        _ = shared.AddMaster("Title Slide", OdfNotesWriter.MasterNotes(NotesMasterPlaceholders()));
        shared.Notes.AddHandoutMaster(Handout(2, size: new Size2D(new Length(6_858_000), new Length(9_144_000))));
        XElement sharedHandout = shared.StylesPart().Element(s_office + "master-styles")!.Element(s_style + "handout-master")!;
        Assert.AreEqual("PM2", Attr(sharedHandout, s_style, "page-layout-name"));
        Assert.AreEqual(2, shared.Masters.PageLayoutNames.Count);
    }

    [TestMethod]
    public void AddHandoutMaster_ABackgroundBecomesADrawingPageStyleOfStylesXml()
    {
        using var run = new Run();
        _ = run.AddMaster("Title Slide", null);

        run.Notes.AddHandoutMaster(Handout(6, ColorSpec.FromHex("336699")));
        XElement styles = run.StylesPart();

        XElement handout = styles.Element(s_office + "master-styles")!.Element(s_style + "handout-master")!;
        string styleName = Attr(handout, s_draw, "style-name");
        XElement style = styles.Element(s_office + "automatic-styles")!.Elements(s_style + "style").Single(s => Attr(s, s_style, "name") == styleName);
        Assert.AreEqual("drawing-page", Attr(style, s_style, "family"));
        Assert.AreEqual("#336699", Attr(style.Element(s_style + "drawing-page-properties")!, s_draw, "fill-color"));
    }

    [TestMethod]
    public void AddHandoutMaster_WithoutBackgroundHasNoStyle_AndOtherShapesComeFirst()
    {
        using var run = new Run();
        _ = run.AddMaster("Title Slide", null);
        HandoutMasterSource source = Handout(1) with
        {
            Shapes = (xml, table) =>
            {
                Assert.AreSame(run.StylesAutomatic, table);
                xml.WriteStartElement("draw", "line", "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0");
                xml.WriteEndElement();
            },
        };

        run.Notes.AddHandoutMaster(source);
        XElement handout = run.StylesPart().Element(s_office + "master-styles")!.Element(s_style + "handout-master")!;

        Assert.IsNull(handout.Attribute(s_draw + "style-name"));
        Assert.AreEqual(s_draw + "line", handout.Elements().First().Name);
    }

    [TestMethod]
    public void AddHandoutMaster_PlaceholdersWithoutAHandoutFormAreOmittedAndRecorded()
    {
        using var run = new Run();
        _ = run.AddMaster("Title Slide", null);
        var source = new HandoutMasterSource(
            new Size2D(new Length(210 * EmuPerMillimeter), new Length(297 * EmuPerMillimeter)),
            [Ph(PlaceholderType.SlideImage, Mm(10, 10, 90, 50)), Ph(PlaceholderType.Title, Mm(0, 0, 10, 10))]);

        run.Notes.AddHandoutMaster(source);
        XElement handout = run.StylesPart().Element(s_office + "master-styles")!.Element(s_style + "handout-master")!;

        Assert.AreEqual(1, handout.Elements().Count(static e => e.Name.LocalName == "page-thumbnail"));
        Assert.IsFalse(handout.Elements(s_draw + "frame").Any());
        Assert.AreEqual("handout.placeholder.Title", run.Profile.GetOmissions().Single().Feature);
    }

    [TestMethod]
    public void AddHandoutMaster_AtMostOne_AndNothingIsWrittenWithoutOne()
    {
        using var run = new Run();
        _ = run.AddMaster("Title Slide", null);
        Assert.IsFalse(run.Notes.HasHandoutMaster);
        Assert.IsNull(run.StylesPart().Element(s_office + "master-styles")!.Element(s_style + "handout-master"));

        run.Notes.AddHandoutMaster(Handout(1));

        Assert.ThrowsExactly<InvalidOperationException>(() => run.Notes.AddHandoutMaster(Handout(2)));
        Assert.ThrowsExactly<ArgumentNullException>(() => run.Notes.AddHandoutMaster(null!));
    }

    [TestMethod]
    public void Constructor_AndWriters_RejectNullArguments()
    {
        using var run = new Run();

        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfNotesWriter(null!, run.StylesAutomatic, run.Theme, run.Profile, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfNotesWriter(run.Masters, null!, run.Theme, run.Profile, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfNotesWriter(run.Masters, run.StylesAutomatic, null!, run.Profile, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfNotesWriter(run.Masters, run.StylesAutomatic, run.Theme, null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfNotesWriter(run.Masters, run.StylesAutomatic, run.Theme, run.Profile, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => run.Notes.WriteHandoutMaster(null!));
    }
}
