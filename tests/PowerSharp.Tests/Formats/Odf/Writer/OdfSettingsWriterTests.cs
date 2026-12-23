// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The expected lists are one-off literals of single tests.
#pragma warning disable CA1861

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>
/// Tests of <see cref="OdfSettingsWriter"/> (T23.17.05, FR-ODP-389, the reverse of FR-ODP-326 to FR-ODP-328): <c>settings.xml</c>, the
/// <c>presentation:settings</c> element and the custom shows. The expected values are literals (hundredths of a millimeter computed by hand, the ODF
/// attribute values); the read-back tests rebuild the settings with an independent reader of the written XML.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-389")]
[Requirement("FR-ODP-326")]
[Requirement("FR-ODP-327")]
[Requirement("FR-ODP-328")]
public sealed class OdfSettingsWriterTests
{
    private static readonly XNamespace s_office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private static readonly XNamespace s_config = "urn:oasis:names:tc:opendocument:xmlns:config:1.0";
    private static readonly XNamespace s_presentation = "urn:oasis:names:tc:opendocument:xmlns:presentation:1.0";

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Profile = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.LibreOffice);
            Writer = new OdfSettingsWriter(Profile, Scope);
            Presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid("6c1f0a3e-2b7d-4e58-9a41-d3e5f7081b26") });
        }

        public Presentation Presentation { get; }

        public Slide AddSlide()
        {
            var slide = new Slide(Presentation);
            Presentation.PageIds.AssignNewId(slide);
            Presentation.Slides.AttachLast(slide);
            return slide;
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OdfTargetProfile Profile { get; }

        public OdfSettingsWriter Writer { get; }

        public XElement? Settings(OdfViewSettings? view, PrintSettings? print = null, bool? readOnly = null, IReadOnlyList<OdfConfigNode>? preserved = null)
        {
            using var buffer = new MemoryStream();
            bool written = false;
            OdfXmlPartWriter.Write(buffer, OdfRootKind.Settings, OdfVersion.Odf13, xml => written = Writer.WriteSettings(xml, view, print, readOnly, preserved), Scope, OdfSettingsWriter.AlsoDeclare);
            var root = XElement.Parse(Encoding.UTF8.GetString(buffer.ToArray()));
            XElement? settings = root.Element(s_office + "settings");
            Assert.AreEqual(written, settings is not null);
            return settings;
        }

        public XElement? PresentationSettings(SlideShowSettings? show, string[] pageNames, OdfCustomShow[] shows, KeyValuePair<string, string>[]? preserved = null)
        {
            using var buffer = new MemoryStream();
            bool written = false;
            OdfXmlPartWriter.Write(
                buffer,
                OdfRootKind.Content,
                OdfVersion.Odf13,
                xml =>
                {
                    xml.WriteStartElement("office", "body", s_office.NamespaceName);
                    xml.WriteStartElement("office", "presentation", s_office.NamespaceName);
                    written = Writer.WritePresentationSettings(xml, show, pageNames, shows, preserved);
                    xml.WriteEndElement();
                    xml.WriteEndElement();
                },
                Scope);
            var root = XElement.Parse(Encoding.UTF8.GetString(buffer.ToArray()));
            XElement? settings = root.Descendants(s_presentation + "settings").SingleOrDefault();
            Assert.AreEqual(written, settings is not null);
            return settings;
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    // The independent reader: the config tree as nested dictionaries of "name" -> text.
    private static Dictionary<string, string> Items(XElement set)
    {
        return set.Elements(s_config + "config-item").ToDictionary(static e => (string)e.Attribute(s_config + "name")!, static e => e.Value);
    }

    private static XElement Set(XElement settings, string name)
    {
        return settings.Elements(s_config + "config-item-set").Single(e => (string?)e.Attribute(s_config + "name") == name);
    }

    private static Rect2D AreaMm(long x, long y, long w, long h)
    {
        return new Rect2D(new Length(x * 36_000), new Length(y * 36_000), new Length(w * 36_000), new Length(h * 36_000));
    }

    // ---- settings.xml: view settings (FR-ODP-326) ----

    [TestMethod]
    public void WriteSettings_ViewSettings_AreWrittenUnderTheViewSetAndTheViewsMap()
    {
        using var run = new Run();
        var view = new OdfViewSettings(
            VisibleArea: AreaMm(1, 2, 280, 158),
            GridVisible: true,
            SnapToGrid: false,
            SnapToGuides: true,
            SnapToPageMargins: false,
            SnapToObjectFrame: true,
            SnapToObjectPoints: false,
            GridSpacing: new Size2D(new Length(10 * 36_000), new Length(5 * 36_000)),
            ZoomPercent: 75,
            SelectedPageIndex: 3,
            Guides: [new OdfGuide(true, new Length(100 * 36_000)), new OdfGuide(false, new Length(50 * 36_000))]);

        XElement settings = run.Settings(view)!;

        XElement viewSet = Set(settings, "ooo:view-settings");
        Dictionary<string, string> top = Items(viewSet);
        Assert.AreEqual("200", top["VisibleAreaTop"]);
        Assert.AreEqual("100", top["VisibleAreaLeft"]);
        Assert.AreEqual("28000", top["VisibleAreaWidth"]);
        Assert.AreEqual("15800", top["VisibleAreaHeight"]);
        XElement views = viewSet.Element(s_config + "config-item-map-indexed")!;
        Assert.AreEqual("Views", (string?)views.Attribute(s_config + "name"));
        XElement entry = views.Elements(s_config + "config-item-map-entry").Single();
        Dictionary<string, string> items = Items(entry);
        Assert.AreEqual("view1", items["ViewId"]);
        Assert.AreEqual("true", items["GridIsVisible"]);
        Assert.AreEqual("false", items["IsSnapToGrid"]);
        Assert.AreEqual("true", items["IsSnapToSnapLines"]);
        Assert.AreEqual("false", items["IsSnapToPageMargins"]);
        Assert.AreEqual("true", items["IsSnapToObjectFrame"]);
        Assert.AreEqual("false", items["IsSnapToObjectPoints"]);
        Assert.AreEqual("1000", items["GridCoarseWidth"]);
        Assert.AreEqual("500", items["GridCoarseHeight"]);
        Assert.AreEqual("0", items["ZoomType"]);
        Assert.AreEqual("75", items["ZoomFactor"]);
        Assert.AreEqual("3", items["SelectedPage"]);
        Assert.AreEqual("V10000H5000", items["SnapLinesDrawing"]);
        Assert.AreEqual("short", (string?)entry.Elements(s_config + "config-item").Single(e => (string?)e.Attribute(s_config + "name") == "ZoomFactor").Attribute(s_config + "type"));
        Assert.AreEqual("boolean", (string?)entry.Elements(s_config + "config-item").Single(e => (string?)e.Attribute(s_config + "name") == "GridIsVisible").Attribute(s_config + "type"));
        Assert.AreEqual("int", (string?)viewSet.Elements(s_config + "config-item").First().Attribute(s_config + "type"));
        Assert.AreEqual(0, run.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void WriteSettings_NothingDeclaredWritesNothing()
    {
        using var run = new Run();

        Assert.IsNull(run.Settings(null));
        Assert.IsNull(run.Settings(new OdfViewSettings(), run.Presentation.Print));
    }

    // ---- settings.xml: configuration, print settings (FR-ODP-326) ----

    [TestMethod]
    public void WriteSettings_PrintSettingsAndReadOnlyBecomeConfigurationItems()
    {
        using var run = new Run();
        PrintSettings print = run.Presentation.Print;
        print.What = PrintWhat.Notes;
        print.ColorMode = PrintColorMode.Grayscale;
        print.PrintHiddenSlides = true;
        print.ScaleToFitPaper = false;

        XElement settings = run.Settings(null, print, readOnly: true)!;

        Dictionary<string, string> items = Items(Set(settings, "ooo:configuration-settings"));
        Assert.AreEqual("true", items["LoadReadonly"]);
        Assert.AreEqual("false", items["IsPrintDrawing"]);
        Assert.AreEqual("true", items["IsPrintNotes"]);
        Assert.AreEqual("false", items["IsPrintHandout"]);
        Assert.AreEqual("false", items["IsPrintOutline"]);
        Assert.AreEqual("1", items["PrintQuality"]);
        Assert.AreEqual("true", items["IsPrintHiddenPages"]);
        Assert.AreEqual("false", items["IsPrintFitPage"]);
        Assert.AreEqual(0, settings.Elements(s_config + "config-item-set").Count(static e => (string?)e.Attribute(s_config + "name") == "ooo:view-settings"));
    }

    [TestMethod]
    [DataRow(PrintWhat.Slides, true, false, false, false)]
    [DataRow(PrintWhat.Handouts6, false, false, true, false)]
    [DataRow(PrintWhat.Outline, false, false, false, true)]
    public void WriteSettings_WhatIsPrintedSetsExactlyOneFlag(PrintWhat what, bool drawing, bool notes, bool handout, bool outline)
    {
        using var run = new Run();

        run.Presentation.Print.What = what;
        XElement settings = run.Settings(null, run.Presentation.Print)!;

        Dictionary<string, string> items = Items(Set(settings, "ooo:configuration-settings"));
        Assert.AreEqual(drawing ? "true" : "false", items["IsPrintDrawing"]);
        Assert.AreEqual(notes ? "true" : "false", items["IsPrintNotes"]);
        Assert.AreEqual(handout ? "true" : "false", items["IsPrintHandout"]);
        Assert.AreEqual(outline ? "true" : "false", items["IsPrintOutline"]);
    }

    [TestMethod]
    [DataRow(PrintColorMode.Color, "0")]
    [DataRow(PrintColorMode.Grayscale, "1")]
    [DataRow(PrintColorMode.BlackAndWhite, "2")]
    public void WriteSettings_ColorModeIsThePrintQuality(PrintColorMode mode, string expected)
    {
        using var run = new Run();

        run.Presentation.Print.ColorMode = mode;
        XElement settings = run.Settings(null, run.Presentation.Print)!;

        Assert.AreEqual(expected, Items(Set(settings, "ooo:configuration-settings"))["PrintQuality"]);
    }

    // ---- settings.xml: preserved items ----

    [TestMethod]
    public void WriteSettings_PreservedItemsAreMergedByName_AndOurItemsWin()
    {
        using var run = new Run();
        OdfConfigNode[] preserved =
        [
            OdfConfigNode.Set(
                "ooo:configuration-settings",
                OdfConfigNode.Item("LoadReadonly", "boolean", "false"),
                OdfConfigNode.Item("PrinterName", "string", "Office Printer & Co")),
            OdfConfigNode.Set("ooo:view-settings", OdfConfigNode.Item("VisibleAreaTop", "int", "99")),
            OdfConfigNode.Set("ooo:other-settings", OdfConfigNode.Item("Odd", "short", "5")),
            new OdfConfigNode(OdfConfigKind.MapNamed, "ignored", Children: []),
        ];

        XElement settings = run.Settings(new OdfViewSettings(VisibleArea: AreaMm(0, 0, 10, 10)), readOnly: true, preserved: preserved)!;

        Dictionary<string, string> configuration = Items(Set(settings, "ooo:configuration-settings"));
        Assert.AreEqual("true", configuration["LoadReadonly"]);
        Assert.AreEqual("Office Printer & Co", configuration["PrinterName"]);
        Assert.AreEqual("0", Items(Set(settings, "ooo:view-settings"))["VisibleAreaTop"]);
        Assert.AreEqual("5", Items(Set(settings, "ooo:other-settings"))["Odd"]);
        CollectionAssert.AreEqual(
            new[] { "ooo:view-settings", "ooo:configuration-settings", "ooo:other-settings" },
            settings.Elements(s_config + "config-item-set").Select(static e => (string)e.Attribute(s_config + "name")!).ToArray());
    }

    [TestMethod]
    public void WriteSettings_PreservedOnlyIsWrittenBack_IncludingNestedMaps()
    {
        using var run = new Run();
        OdfConfigNode[] preserved =
        [
            OdfConfigNode.Set(
                "ooo:view-settings",
                new OdfConfigNode(
                    OdfConfigKind.MapNamed,
                    "Printers",
                    Children: [new OdfConfigNode(OdfConfigKind.MapEntry, "P1", Children: [OdfConfigNode.Item("Copies", "int", "2")])])),
        ];

        XElement settings = run.Settings(null, preserved: preserved)!;

        XElement map = Set(settings, "ooo:view-settings").Element(s_config + "config-item-map-named")!;
        Assert.AreEqual("Printers", (string?)map.Attribute(s_config + "name"));
        XElement entry = map.Element(s_config + "config-item-map-entry")!;
        Assert.AreEqual("P1", (string?)entry.Attribute(s_config + "name"));
        Assert.AreEqual("2", Items(entry)["Copies"]);
    }

    [TestMethod]
    public void WriteSettings_InvalidPreservedNodesAreRejected()
    {
        using var run = new Run();
        var tooDeep = OdfConfigNode.Item("x", "int", "1");
        for (int i = 0; i < 20; i++)
        {
            tooDeep = new OdfConfigNode(OdfConfigKind.Set, "s" + i, Children: [tooDeep]);
        }

        Assert.ThrowsExactly<ArgumentException>(() => run.Settings(null, preserved: [OdfConfigNode.Set("ooo:view-settings", new OdfConfigNode(OdfConfigKind.Item, "NoType"))]));
        Assert.ThrowsExactly<ArgumentException>(() => run.Settings(null, preserved: [OdfConfigNode.Set("ooo:view-settings", new OdfConfigNode(OdfConfigKind.Item, null, "int", "1"))]));
        Assert.ThrowsExactly<ArgumentException>(() => run.Settings(null, preserved: [OdfConfigNode.Set("ooo:view-settings", tooDeep)]));
        Assert.ThrowsExactly<ArgumentNullException>(() => run.Settings(null, preserved: [null!]));
    }

    [TestMethod]
    public void WriteSettings_DeclaresTheOooPrefixThoughOnlyValuesUseIt()
    {
        using var run = new Run();
        using var buffer = new MemoryStream();

        OdfXmlPartWriter.Write(buffer, OdfRootKind.Settings, OdfVersion.Odf13, xml => run.Writer.WriteSettings(xml, null, null, true), run.Scope, OdfSettingsWriter.AlsoDeclare);
        var root = XElement.Parse(Encoding.UTF8.GetString(buffer.ToArray()));

        Assert.AreEqual("http://openoffice.org/2004/office", (string?)root.Attribute(XNamespace.Xmlns + "ooo"));
    }

    // ---- presentation:settings (FR-ODP-327) ----

    [TestMethod]
    public void WritePresentationSettings_SlideShowSettingsBecomeAttributes()
    {
        using var run = new Run();
        string[] pages = ["Intro", "Middle", "End"];
        SlideShowSettings show = run.Presentation.SlideShow;
        show.Mode = SlideShowMode.Kiosk;
        show.Range = SlideShowRange.FromSlides(2, 3);
        show.UseTimings = false;
        show.ShowAnimation = false;
        show.KioskRestart = TimeSpan.FromSeconds(90);

        XElement settings = run.PresentationSettings(show, pages, [])!;

        Assert.AreEqual("Middle", (string?)settings.Attribute(s_presentation + "start-page"));
        Assert.AreEqual("true", (string?)settings.Attribute(s_presentation + "full-screen"));
        Assert.AreEqual("true", (string?)settings.Attribute(s_presentation + "endless"));
        Assert.AreEqual("PT90S", (string?)settings.Attribute(s_presentation + "pause"));
        Assert.AreEqual("true", (string?)settings.Attribute(s_presentation + "force-manual"));
        Assert.AreEqual("disabled", (string?)settings.Attribute(s_presentation + "animations"));
        Assert.IsNull(settings.Attribute(s_presentation + "show"));
        Assert.IsFalse(settings.HasElements);
        Assert.AreEqual(0, run.Profile.GetOmissions().Count);
    }

    [TestMethod]
    public void WritePresentationSettings_BrowsedLoopedShowWithTimings()
    {
        using var run = new Run();
        SlideShowSettings show = run.Presentation.SlideShow;
        show.Mode = SlideShowMode.Browsed;
        show.Loop = true;
        show.UseTimings = true;
        show.ShowAnimation = true;

        XElement settings = run.PresentationSettings(show, ["A"], [])!;

        Assert.AreEqual("false", (string?)settings.Attribute(s_presentation + "full-screen"));
        Assert.AreEqual("true", (string?)settings.Attribute(s_presentation + "endless"));
        Assert.AreEqual("false", (string?)settings.Attribute(s_presentation + "force-manual"));
        Assert.AreEqual("enabled", (string?)settings.Attribute(s_presentation + "animations"));
        Assert.IsNull(settings.Attribute(s_presentation + "pause"));
        Assert.IsNull(settings.Attribute(s_presentation + "start-page"));
    }

    [TestMethod]
    public void WritePresentationSettings_ARangeThatEndsEarlyIsRecordedAsAnOmission()
    {
        using var run = new Run();
        SlideShowSettings show = run.Presentation.SlideShow;
        show.Range = SlideShowRange.FromSlides(1, 2);

        XElement settings = run.PresentationSettings(show, ["A", "B", "C"], [])!;

        Assert.AreEqual("A", (string?)settings.Attribute(s_presentation + "start-page"));
        Assert.AreEqual("show.range.end", run.Profile.GetOmissions().Single().Feature);
    }

    [TestMethod]
    public void WritePresentationSettings_ACustomShowRangeNamesTheShow()
    {
        using var run = new Run();
        Slide slide = run.AddSlide();
        SlideShowSettings show = run.Presentation.SlideShow;
        show.Range = SlideShowRange.FromCustomShow(run.Presentation.CustomShows.Add("Short & sweet", [slide]));

        XElement settings = run.PresentationSettings(show, ["A"], [])!;

        Assert.AreEqual("Short & sweet", (string?)settings.Attribute(s_presentation + "show"));
    }

    [TestMethod]
    public void WritePresentationSettings_CustomShowsAreWrittenInOrderWithTheirPageNames_AndReadBackEqual()
    {
        using var run = new Run();
        OdfCustomShow[] shows =
        [
            new OdfCustomShow("Overview", ["Intro", "End"]),
            new OdfCustomShow("Empty", []),
            new OdfCustomShow("A \"quoted\" & <show>", ["Middle"]),
        ];

        XElement settings = run.PresentationSettings(null, ["Intro", "Middle", "End"], shows)!;

        XElement[] written = [.. settings.Elements(s_presentation + "show")];
        Assert.AreEqual(3, written.Length);
        Assert.AreEqual("Overview", (string?)written[0].Attribute(s_presentation + "name"));
        Assert.AreEqual("Intro,End", (string?)written[0].Attribute(s_presentation + "pages"));
        Assert.AreEqual("Empty", (string?)written[1].Attribute(s_presentation + "name"));
        Assert.AreEqual(string.Empty, (string?)written[1].Attribute(s_presentation + "pages"));
        Assert.AreEqual("A \"quoted\" & <show>", (string?)written[2].Attribute(s_presentation + "name"));
        Assert.AreEqual("Middle", (string?)written[2].Attribute(s_presentation + "pages"));
        Assert.AreEqual(0, settings.Attributes().Count());

        // The reader: split on the comma and look the names up in the page names.
        string[] pageNames = ["Intro", "Middle", "End"];
        int[] indices = [.. ((string)written[0].Attribute(s_presentation + "pages")!).Split(',').Select(n => Array.IndexOf(pageNames, n))];
        CollectionAssert.AreEqual(new[] { 0, 2 }, indices);
    }

    [TestMethod]
    public void WritePresentationSettings_APageNameWithACommaIsReportedAsAmbiguous()
    {
        using var run = new Run();

        XElement settings = run.PresentationSettings(null, ["a,b"], [new OdfCustomShow("S", ["a,b"])])!;

        Assert.AreEqual("a,b", (string?)settings.Element(s_presentation + "show")!.Attribute(s_presentation + "pages"));
        Assert.AreEqual(1, run.Sink.Diagnostics.Count(static d => d.Code.Value == "PS2306"));
    }

    [TestMethod]
    public void WritePresentationSettings_PreservedAttributesAreWrittenBack_WithoutOverridingOurs()
    {
        using var run = new Run();
        SlideShowSettings show = run.Presentation.SlideShow;
        show.Mode = SlideShowMode.Browsed;
        KeyValuePair<string, string>[] preserved =
        [
            new("mouse-visible", "false"),
            new("full-screen", "true"),
            new("stay-on-top", "true"),
        ];

        XElement settings = run.PresentationSettings(show, ["A"], [], preserved)!;

        Assert.AreEqual("false", (string?)settings.Attribute(s_presentation + "full-screen"));
        Assert.AreEqual("false", (string?)settings.Attribute(s_presentation + "mouse-visible"));
        Assert.AreEqual("true", (string?)settings.Attribute(s_presentation + "stay-on-top"));
    }

    [TestMethod]
    public void WritePresentationSettings_NothingToWriteWritesNothing()
    {
        using var run = new Run();

        Assert.IsNull(run.PresentationSettings(null, [], []));
        Assert.IsNull(run.PresentationSettings(null, [], [], []));
    }

    // ---- The custom show of the model ----

    [TestMethod]
    public void OdfCustomShow_From_NamesTheSlidesByTheirPages_InTheOrderOfTheShow()
    {
        using var run = new Run();
        Slide[] slides = [run.AddSlide(), run.AddSlide(), run.AddSlide()];
        CustomShow show = run.Presentation.CustomShows.Add("Reordered", [slides[2], slides[0]]);

        var result = OdfCustomShow.From(show, slides, ["one", "two", "three"]);

        Assert.AreEqual("Reordered", result.Name);
        CollectionAssert.AreEqual(new[] { "three", "one" }, result.PageNames.ToArray());
        Assert.ThrowsExactly<ArgumentException>(() => OdfCustomShow.From(show, slides, ["one"]));
        Assert.ThrowsExactly<ArgumentNullException>(() => OdfCustomShow.From(null!, slides, ["one", "two", "three"]));
    }

    [TestMethod]
    public void Constructor_RejectsNullArguments()
    {
        using var run = new Run();

        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfSettingsWriter(null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfSettingsWriter(run.Profile, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => run.Writer.WriteSettings(null!, null, null, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => run.Writer.WritePresentationSettings(null!, null, [], []));
    }
}
