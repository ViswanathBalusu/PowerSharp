// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Settings;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Limits;
using PowerSharp.Security.Protection;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Settings;

/// <summary>
/// Tests of <see cref="PresentationSettingsReader"/> and <see cref="OdfSettingsReader"/> (T23.13.05): each setting, the custom shows and what is preserved. The item
/// names are those of a document that LibreOffice 26.8 wrote.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-326")]
[Requirement("FR-ODP-327")]
[Requirement("FR-ODP-328")]
[Requirement("FR-ODP-329")]
public sealed class PresentationSettingsReaderTests
{
    private const string Pages =
        "<draw:page draw:name=\"Intro\" draw:master-page-name=\"Default\"/><draw:page draw:name=\"Plan\" draw:master-page-name=\"Default\"/><draw:page draw:name=\"A,B\" draw:master-page-name=\"Default\"/>"
        + "<draw:page draw:name=\"page4\" draw:master-page-name=\"Default\"/>";

    private static OdfReadRun Read(string attributes, string shows = "")
    {
        return new OdfReadRun().ReadStyles(string.Empty, OdfReadRun.Master).ReadContent(Pages + "<presentation:settings " + attributes + ">" + shows + "</presentation:settings>");
    }

    private static string Item(string name, string type, string value)
    {
        return "<config:config-item config:name=\"" + name + "\" config:type=\"" + type + "\">" + value + "</config:config-item>";
    }

    private static string Configuration(string items)
    {
        return "<config:config-item-set config:name=\"ooo:configuration-settings\">" + items + "</config:config-item-set>";
    }

    private static string View(string items, string outer = "")
    {
        return "<config:config-item-set config:name=\"ooo:view-settings\">" + outer + "<config:config-item-map-indexed config:name=\"Views\"><config:config-item-map-entry>" + Item("ViewId", "string", "view1") + items
            + "</config:config-item-map-entry></config:config-item-map-indexed></config:config-item-set>";
    }

    // ---- presentation:settings ----

    [TestMethod]
    [DataRow("presentation:endless=\"true\" presentation:pause=\"PT15S\"", SlideShowMode.Kiosk, 15)]
    [DataRow("presentation:endless=\"true\" presentation:pause=\"P0D\"", SlideShowMode.Presenter, null)]
    [DataRow("presentation:endless=\"true\"", SlideShowMode.Presenter, null)]
    [DataRow("presentation:endless=\"true\" presentation:full-screen=\"false\"", SlideShowMode.Browsed, null)]
    public void Read_EndlessAndPause_AreLoopAndKiosk(string attributes, SlideShowMode mode, int? restart)
    {
        using OdfReadRun run = Read(attributes);
        SlideShowSettings show = run.Presentation.SlideShow;
        Assert.AreEqual(mode, show.Mode);
        Assert.IsTrue(show.Loop);
        Assert.AreEqual(restart, (int?)show.KioskRestart?.TotalSeconds);
        Assert.IsFalse(show.HasPreserved);
    }

    [TestMethod]
    public void Read_ManualAndAnimations()
    {
        using OdfReadRun off = Read("presentation:force-manual=\"true\" presentation:animations=\"disabled\"");
        Assert.IsFalse(off.Presentation.SlideShow.UseTimings);
        Assert.IsFalse(off.Presentation.SlideShow.ShowAnimation);
        using OdfReadRun on = Read("presentation:force-manual=\"false\" presentation:animations=\"enabled\" presentation:full-screen=\"true\"");
        Assert.IsTrue(on.Presentation.SlideShow.UseTimings);
        Assert.IsTrue(on.Presentation.SlideShow.ShowAnimation);
        Assert.AreEqual(SlideShowMode.Presenter, on.Presentation.SlideShow.Mode);
        using OdfReadRun wrong = Read("presentation:force-manual=\"maybe\" presentation:animations=\"some\"");
        Assert.IsNull(wrong.Presentation.SlideShow.UseTimings);
        Assert.IsNull(wrong.Presentation.SlideShow.ShowAnimation);
        Assert.AreEqual(2, wrong.Count("PS2308"));
    }

    [TestMethod]
    public void Read_SettingsWithoutAnEquivalent_ArePreserved()
    {
        using OdfReadRun run = Read("presentation:mouse-visible=\"false\" presentation:mouse-as-pen=\"true\" presentation:stay-on-top=\"true\" presentation:end-slide-display=\"false\" presentation:transition-on-click=\"disabled\"");
        Assert.AreEqual("mouse-visible|mouse-as-pen|stay-on-top|end-slide-display|transition-on-click", string.Join('|', run.Presentation.SlideShow.Preserved.Select(static p => p.LocalName)));
    }

    [TestMethod]
    [DataRow("Plan", 2)]
    [DataRow("page4", 4)]
    public void Read_StartPage_IsARangeToTheEnd(string page, int start)
    {
        using OdfReadRun run = Read("presentation:start-page=\"" + page + "\"");
        Assert.AreEqual(SlideShowRange.FromSlides(start, 4), run.Presentation.SlideShow.Range);
    }

    [TestMethod]
    [DataRow("presentation:start-page=\"Intro\"", 0)]
    [DataRow("presentation:start-page=\"Gone\"", 1)]
    [DataRow("presentation:show=\"Gone\"", 1)]
    public void Read_FirstOrUnknownPage_ShowsEverySlide(string attributes, int reports)
    {
        using OdfReadRun run = Read(attributes);
        Assert.AreEqual(SlideShowRange.All, run.Presentation.SlideShow.Range);
        Assert.AreEqual(reports, run.Count("PS2306"));
    }

    [TestMethod]
    public void Read_CustomShows_KeepOrderAndRepeats()
    {
        using OdfReadRun run = Read(
            "presentation:show=\"Short\"",
            "<presentation:show presentation:name=\"Long\" presentation:pages=\"page4,A,B,Intro\"/><presentation:show presentation:name=\"Short\" presentation:pages=\"Plan,Intro,Plan\"/>");
        CustomShowCollection shows = run.Presentation.CustomShows;
        Assert.AreEqual("4,3,1", Numbers(shows[0]), "a name with a comma is found");
        Assert.AreEqual("2,1,2", Numbers(shows[1]));
        Assert.AreEqual(SlideShowRange.FromCustomShow(shows[1]), run.Presentation.SlideShow.Range);
        Assert.AreEqual(0, run.Count("PS2306"));
    }

    [TestMethod]
    public void Read_ShowNamingAMissingPage_DropsItWithPS2306()
    {
        using OdfReadRun run = Read(string.Empty, "<presentation:show presentation:name=\"S\" presentation:pages=\"Intro,Gone,Plan\"/>");
        Assert.AreEqual("1,2", Numbers(run.Presentation.CustomShows.Single()));
        Assert.AreEqual(1, run.Count("PS2306"));
    }

    [TestMethod]
    public void Read_ShowNames_AreMadeUnique()
    {
        using OdfReadRun run = Read(string.Empty, "<presentation:show presentation:name=\"S\" presentation:pages=\"Intro\"/><presentation:show presentation:name=\"s\" presentation:pages=\"Plan\"/><presentation:show/>");
        Assert.AreEqual("S|s 2", string.Join('|', run.Presentation.CustomShows.Select(static s => s.Name)));
        Assert.HasCount(1, run.Presentation.SlideShow.Preserved);
    }

    [TestMethod]
    public void Read_FormsScriptsAndListenersOfTheDocument_ArePreserved()
    {
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master).ReadContent("<office:forms form:automatic-focus=\"false\"/><office:scripts/><office:event-listeners/>" + Pages);
        Assert.AreEqual("forms|scripts|event-listeners", string.Join('|', run.Presentation.Settings.Preserved.Select(static p => p.LocalName)));
        Assert.IsFalse(run.Presentation.Slides[0].Preserved.Any(static p => p.Kind == PreservedKind.Element));
    }

    // ---- settings.xml ----

    [TestMethod]
    [Requirement("FR-SEC-096")]
    public void Read_LoadReadonly_RecommendsReadOnly()
    {
        using var run = new OdfReadRun();
        _ = run.ReadSettings(Configuration(Item("LoadReadonly", "boolean", "true")));
        Assert.IsTrue(DocSecurityMapper.GetReadOnlyRecommended(run.Presentation.Properties));
        using var off = new OdfReadRun();
        _ = off.ReadSettings(Configuration(Item("LoadReadonly", "boolean", "false")));
        Assert.IsFalse(DocSecurityMapper.GetReadOnlyRecommended(off.Presentation.Properties));
        Assert.AreEqual(0, off.Count("PS2329"));
    }

    [TestMethod]
    [DataRow("IsPrintDrawing", 0, PrintWhat.Slides)]
    [DataRow("IsPrintNotes", 0, PrintWhat.Notes)]
    [DataRow("IsPrintOutline", 0, PrintWhat.Outline)]
    [DataRow("IsPrintHandout", 0, PrintWhat.Handouts6)]
    [DataRow("IsPrintHandout", 3, PrintWhat.Handouts3)]
    [DataRow("IsPrintHandout", 8, PrintWhat.Handouts9)]
    public void Read_WhatIsPrinted(string name, int slides, PrintWhat expected)
    {
        using var run = new OdfReadRun();
        _ = run.ReadSettings(Configuration(Item(name, "boolean", "true") + (slides > 0 ? Item("SlidesPerHandout", "short", slides.ToString(System.Globalization.CultureInfo.InvariantCulture)) : string.Empty)));
        Assert.AreEqual(expected, run.Presentation.Print.What);
        Assert.AreEqual(0, run.Count("PS2329"));
    }

    [TestMethod]
    public void Read_SeveralThingsPrinted_KeepsTheFlags()
    {
        using var run = new OdfReadRun();
        _ = run.ReadSettings(Configuration(Item("IsPrintDrawing", "boolean", "true") + Item("IsPrintNotes", "boolean", "true")));
        Assert.AreEqual(PrintWhat.Slides, run.Presentation.Print.What);
        Assert.HasCount(2, OdfSettingsReader.Preserved(run.Presentation, run.Scope)[0].Children!);
    }

    [TestMethod]
    [DataRow("0", PrintColorMode.Color)]
    [DataRow("1", PrintColorMode.Grayscale)]
    [DataRow("2", PrintColorMode.BlackAndWhite)]
    [DataRow("9", null)]
    public void Read_PrintOptions(string quality, PrintColorMode? expected)
    {
        using var run = new OdfReadRun();
        _ = run.ReadSettings(Configuration(Item("PrintQuality", "int", quality) + Item("IsPrintHiddenPages", "boolean", "true") + Item("IsPrintFitPage", "boolean", "false")));
        Assert.AreEqual(expected, run.Presentation.Print.ColorMode);
        Assert.IsTrue(run.Presentation.Print.PrintHiddenSlides);
        Assert.IsFalse(run.Presentation.Print.ScaleToFitPaper);
        Assert.AreEqual(expected is null ? 1 : 0, run.Count("PS2329"));
    }

    [TestMethod]
    public void Read_ViewSettings()
    {
        using var run = new OdfReadRun();
        _ = run.ReadSettings(View(
            Item("SnapLinesDrawing", "string", "V5000H3000P1000,2000") + Item("GridCoarseWidth", "int", "1000") + Item("GridCoarseHeight", "int", "500") + Item("IsSnapToGrid", "boolean", "false")
            + Item("IsSnapToObjectFrame", "boolean", "true") + Item("ZoomType", "short", "0") + Item("ZoomFactor", "short", "75") + Item("SelectedPage", "short", "2")));
        ViewProperties view = run.Presentation.ViewProperties;
        Assert.AreEqual("Vertical 1800000|Horizontal 1080000", string.Join('|', view.Slide!.Guides.Select(static g => g.Orientation + " " + g.Position.Emu.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        Assert.AreEqual(OdfReadRun.Cm(1), view.GridSpacing!.Value.Width.Emu);
        Assert.AreEqual(OdfReadRun.Cm(0.5), view.GridSpacing.Value.Height.Emu);
        Assert.IsFalse(view.Slide.SnapToGrid);
        Assert.IsTrue(view.Slide.SnapToObjects);
        Assert.AreEqual(0.75, view.Slide.ScaleX!.Value.ToDouble());
        IReadOnlyList<OdfConfigNode> left = OdfSettingsReader.Preserved(run.Presentation, run.Scope);
        Assert.AreEqual("ViewId|SelectedPage|SnapLinesDrawing", string.Join('|', left[0].Children![0].Children![0].Children!.Select(static n => n.Name)));
        Assert.AreEqual("P1000,2000", left[0].Children![0].Children![0].Children![2].Value);
        Assert.AreEqual(1, run.Count("PS2329"));
    }

    [TestMethod]
    [DataRow("V5000H", 1, 1)]
    [DataRow("x", 0, 1)]
    [DataRow("V99999999999999999999", 0, 1)]
    public void Read_DamagedGuides_AreReported(string lines, int guides, int reports)
    {
        using var run = new OdfReadRun();
        _ = run.ReadSettings(View(Item("SnapLinesDrawing", "string", lines)));
        Assert.AreEqual(guides, run.Presentation.ViewProperties.Slide?.Guides.Count ?? 0);
        Assert.AreEqual(reports, run.Count("PS2308"));
    }

    [TestMethod]
    public void Read_OtherItems_ArePreservedAndWrittenBack()
    {
        using var run = new OdfReadRun();
        _ = run.ReadSettings(
            View(Item("GridIsVisible", "boolean", "true") + Item("IsSnapToGrid", "boolean", "false"), Item("VisibleAreaTop", "int", "99"))
            + Configuration(Item("PrinterName", "string", "Office &amp; Co") + Item("LoadReadonly", "boolean", "true"))
            + "<config:config-item-set config:name=\"x:other\"><config:config-item-map-named config:name=\"M\"><config:config-item-map-entry config:name=\"e\">" + Item("i", "long", "5")
            + "</config:config-item-map-entry></config:config-item-map-named></config:config-item-set><config:config-item-set/>");
        using var buffer = new MemoryStream();
        var writer = new OdfSettingsWriter(new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.LibreOffice), run.Scope);
        OdfXmlPartWriter.Write(
            buffer,
            OdfRootKind.Settings,
            OdfVersion.Odf13,
            xml => writer.WriteSettings(xml, new OdfViewSettings(SnapToGrid: false), null, true, OdfSettingsReader.Preserved(run.Presentation, run.Scope)),
            run.Scope,
            OdfSettingsWriter.AlsoDeclare);
        XNamespace config = "urn:oasis:names:tc:opendocument:xmlns:config:1.0";
        string[] items = [.. XElement.Parse(Encoding.UTF8.GetString(buffer.ToArray())).Descendants(config + "config-item").Select(e => (string)e.Attribute(config + "name")! + "=" + e.Value).Order(StringComparer.Ordinal)];
        Assert.AreEqual("GridIsVisible=true|IsSnapToGrid=false|LoadReadonly=true|PrinterName=Office & Co|ViewId=view1|VisibleAreaTop=99|i=5", string.Join('|', items));
    }

    [TestMethod]
    public void Read_DeepTree_StopsAtTheDepthOfTheWriter()
    {
        string open = string.Concat(Enumerable.Repeat("<config:config-item-set config:name=\"s\">", 60));
        string close = string.Concat(Enumerable.Repeat("</config:config-item-set>", 60));
        using var run = new OdfReadRun();
        _ = run.ReadSettings(open + close);
        Assert.HasCount(1, OdfSettingsReader.Preserved(run.Presentation, run.Scope));
    }

    private static string Numbers(CustomShow show)
    {
        return string.Join(',', show.Slides.Select(static s => (s.Index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }
}
