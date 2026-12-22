// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Pptx.Themes;

/// <summary>The color maps of the pages of a load and a save: <c>p:clrMap</c> of the masters and <c>p:clrMapOvr</c> of the other pages.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PageColorMapTests
{
    private const string Accents = " accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"";
    private const string Dark = "bg1=\"dk1\" tx1=\"lt1\" bg2=\"dk2\" tx2=\"lt2\"" + Accents;
    private const string Light = "bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\"" + Accents;
    private const string Tree = "<p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree></p:cSld>";
    private const string Extension = "<a:extLst><a:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:kept xmlns:x=\"http://example.com/x\"/></a:ext></a:extLst>";

    private static readonly XNamespace s_p = RepairDeck.P;
    private static readonly XNamespace s_a = RepairDeck.A;

    // Master 1 is dark; slide 2 goes back to the light map, and layout 1 and the notes slide say that they use the map of the master.
    private static RepairDeck DarkDeck()
    {
        return new RepairDeck()
            .With(RepairDeck.Master1, Page("sldMaster", "<p:clrMap " + Dark + ">" + Extension + "</p:clrMap><p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/><p:sldLayoutId id=\"2147483650\" r:id=\"rId2\"/></p:sldLayoutIdLst>"))
            .With(RepairDeck.Layout1, Page("sldLayout", "<p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>"))
            .With(RepairDeck.Slide2, Page("sld", "<p:clrMapOvr><a:overrideClrMapping " + Light + "/></p:clrMapOvr>"))
            .With(RepairDeck.Notes1, Page("notes", "<p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>"))
            .With(RepairDeck.NotesMaster1, Page("notesMaster", "<p:clrMap " + Dark + "/>"))
            .With(RepairDeck.HandoutMaster1, Page("handoutMaster", "<p:clrMap " + Dark + "/>"));
    }

    private static string Page(string root, string rest)
    {
        return "<p:" + root + " xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\">" + Tree + rest + "</p:" + root + ">";
    }

    [TestMethod]
    [Requirement("SR-THM-030")]
    [Requirement("SR-THM-031")]
    [Requirement("FR-THM-122")]
    public void Load_DarkMaster_ResolvesTheColorsOfItsPages()
    {
        using Presentation presentation = PageRoundTrip.Load(DarkDeck().Build().Build());

        AssertDark(presentation.Masters[0].ColorMap);
        AssertDark(presentation.NotesMaster!.ColorMap);
        AssertDark(presentation.HandoutMaster!.ColorMap);
        Assert.AreEqual(ThemeColorSlot.Light1, presentation.Masters[1].ColorMap.Background1);
        Assert.IsNull(presentation.Slides[0].ColorMapOverride);
        Assert.IsNull(presentation.Slides[0].Layout!.ColorMapOverride);
        Assert.IsNull(presentation.Slides[0].Notes!.ColorMapOverride);
        Assert.AreEqual(ThemeColorSlot.Light1, presentation.Slides[1].ColorMapOverride!.Background1);

        // The slots of the theme of the deck: dk1 is 102000 and lt1 FFFFFF.
        Assert.AreEqual(ThemeColorSlot.Dark1, presentation.Slides[0].GetEffectiveTheme().ColorMap.Map(SchemeColor.Background1));
        Assert.AreEqual(ThemeColorSlot.Light1, presentation.Slides[1].GetEffectiveTheme().ColorMap.Map(SchemeColor.Background1));
        Assert.IsEmpty(presentation.LoadReport.Repairs);
    }

    [TestMethod]
    [Requirement("SR-THM-030")]
    [Requirement("SR-THM-031")]
    public void UneditedPages_AreWrittenBackUnchanged()
    {
        using Presentation presentation = PageRoundTrip.Load(DarkDeck().Build().Build());

        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, PageRoundTrip.FindDifferences(presentation)));
    }

    [TestMethod]
    public void AnEditedMap_IsTheOnlyChangeOfTheSave()
    {
        using Presentation presentation = PageRoundTrip.Load(DarkDeck().Build().Build());
        presentation.Masters[0].ColorMap.Background1 = ThemeColorSlot.Dark2;
        presentation.Slides[0].ColorMapOverride = ColorMap.Default;
        presentation.Slides[1].ColorMapOverride = null;
        using var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx);
        using Presentation loaded = PageRoundTrip.Load(saved.ToArray());

        Assert.AreEqual(ThemeColorSlot.Dark2, loaded.Masters[0].ColorMap.Background1);
        Assert.IsTrue(loaded.Masters[0].ColorMap.HasPreserved, "The extension of the map is kept.");
        Assert.AreEqual(ThemeColorSlot.Light1, loaded.Slides[0].ColorMapOverride!.Background1);
        Assert.IsNull(loaded.Slides[1].ColorMapOverride);
        AssertDark(loaded.NotesMaster!.ColorMap);
    }

    [TestMethod]
    [Requirement("SR-THM-032")]
    public void NewPages_AreWrittenWithTheirMap()
    {
        using Presentation presentation = PageRoundTrip.Load(new RepairDeck().Build().Build());
        SlideMaster master = presentation.Masters[0];
        var layout = new SlideLayout(presentation);
        presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        var slide = new Slide(presentation) { ColorMapOverride = ColorMap.Inverted };
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        slide.Layout = layout;
        using var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx);
        using Presentation loaded = PageRoundTrip.Load(saved.ToArray());

        AssertDark(loaded.Slides[2].ColorMapOverride!);
        XElement written = PageRoundTrip.ReadSource(loaded.Slides[2].Layout!);
        Assert.IsNotNull(written.Element(s_p + "clrMapOvr")!.Element(s_a + "masterClrMapping"));
    }

    [TestMethod]
    [Requirement("FR-THM-125")]
    public void DamagedMap_KeepsTheDefaultsAndIsReported()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] package = new RepairDeck()
            .With(RepairDeck.Master1, Page("sldMaster", "<p:clrMap bg1=\"dk1\" tx1=\"pink\"/>"))
            .With(RepairDeck.Slide2, Page("sld", "<p:clrMapOvr/>"))
            .Build().Build();
        using Presentation presentation = PageRoundTrip.Load(package, new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });

        Assert.AreEqual(ThemeColorSlot.Dark1, presentation.Masters[0].ColorMap.Background1);
        Assert.AreEqual(ThemeColorSlot.Dark1, presentation.Masters[0].ColorMap.Text1);
        Assert.IsNull(presentation.Slides[1].ColorMapOverride);
        CollectionAssert.AreEquivalent(
            new[] { RepairDeck.Master1, RepairDeck.Slide2 },
            sink.Diagnostics.Where(static d => d.Code.Value == "PS0803").Select(static d => d.Location!.PartName).ToArray());
    }

    private static void AssertDark(ColorMap map)
    {
        Assert.AreEqual(ThemeColorSlot.Dark1, map.Background1);
        Assert.AreEqual(ThemeColorSlot.Light1, map.Text1);
        Assert.AreEqual(ThemeColorSlot.Dark2, map.Background2);
        Assert.AreEqual(ThemeColorSlot.Light2, map.Text2);
    }
}
