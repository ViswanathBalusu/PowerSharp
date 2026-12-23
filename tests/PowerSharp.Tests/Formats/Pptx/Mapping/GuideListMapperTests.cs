// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Mapping;

/// <summary>
/// Tests of the guide lists of every kind of page and of the presentation through a load, an edit and a save (T21.23.02; SR-DOM-013, SR-DOM-027, SR-DOM-028). A position is in master units of
/// 1/576 inch, which is 1,587.5 EMU.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-013")]
[Requirement("SR-DOM-027")]
[Requirement("SR-DOM-028")]
public sealed class GuideListMapperTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string P15 = "http://schemas.microsoft.com/office/powerpoint/2012/main";
    private const string PresentationPart = MinimalPptx.PresentationPartName;
    private const string Guides =
        "<p15:guide id=\"5\" name=\"Left\" pos=\"576\" userDrawn=\"1\"><p15:clr><a:srgbClr val=\"F26B43\"/></p15:clr></p15:guide>"
        + "<p15:guide id=\"2\" orient=\"horz\" pos=\"2160\"><p15:clr><a:schemeClr val=\"accent1\"/></p15:clr></p15:guide>";

    private static readonly Dictionary<string, (string Part, string Uri, Func<Presentation, DrawingGuideCollection> Get)> s_pages = new()
    {
        ["layout"] = (MinimalPptx.SlideLayoutPartName, "{DCECCB84-F9BA-43D5-87BE-67443E8EF086}", static p => p.Masters[0].Layouts[0].Guides),
        ["master"] = (MinimalPptx.SlideMasterPartName, "{27BBF7A9-308A-43DC-89C8-2F10F3537804}", static p => p.Masters[0].Guides),
        ["notesMaster"] = ("/ppt/notesMasters/notesMaster1.xml", "{620B2872-D7B9-4A21-9093-7833F8D536E1}", static p => p.NotesMaster!.Guides),
        ["handoutMaster"] = ("/ppt/handoutMasters/handoutMaster1.xml", "{56416CCD-93CA-4268-BC5B-53C4BB910035}", static p => p.HandoutMaster!.Guides),
        ["slideView"] = (PresentationPart, "{EFAFB233-063F-42B5-8137-9DF3F51BA10A}", static p => p.ViewProperties.Slide!.Guides),
        ["notesView"] = (PresentationPart, "{2D200454-40CA-4A62-9FC3-DE9A4176ACB9}", static p => p.ViewProperties.Notes!.Guides),
    };

    public static IEnumerable<object[]> Pages => s_pages.Keys.Select(static key => new object[] { key });

    [TestMethod]
    [DynamicData(nameof(Pages))]
    public void Load_AGuideList_IsInTheModelWithoutADiagnostic(string page)
    {
        var sink = new RecordingDiagnosticsSink();
        using Presentation presentation = Load(Deck(page, Guides), sink);

        DrawingGuideCollection guides = s_pages[page].Get(presentation);
        Assert.AreEqual(2, guides.Count);
        Assert.AreEqual(5u, guides[0].Id);
        Assert.AreEqual("Left", guides[0].Name);
        Assert.AreEqual(DrawingGuideOrientation.Vertical, guides[0].Orientation);
        Assert.AreEqual(new Length(914_400), guides[0].Position);
        Assert.AreEqual(new Rgb24(0xF2, 0x6B, 0x43), guides[0].Color);
        Assert.IsTrue(guides[0].UserDrawn);
        Assert.AreEqual(DrawingGuideOrientation.Horizontal, guides[1].Orientation);
        Assert.AreEqual(new Length(3_429_000), guides[1].Position);
        Assert.IsNull(guides[1].Color);
        Assert.IsFalse(sink.Diagnostics.Any(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning), string.Join('|', sink.Diagnostics));
    }

    [TestMethod]
    [DynamicData(nameof(Pages))]
    public void Save_AnEditedGuide_IsInTheFileOnceWithWhatTheModelDoesNotHold(string page)
    {
        (string part, string uri, Func<Presentation, DrawingGuideCollection> get) = s_pages[page];
        using Presentation presentation = Load(Deck(page, Guides));
        get(presentation)[0].Position = new Length(1_828_800);
        get(presentation).Add(DrawingGuideOrientation.Horizontal, new Length(0)).Name = "Top";

        byte[] saved = Save(presentation);

        XElement extension = Read(saved, part).Descendants(XName.Get("ext", P)).Single(element => element.Attribute("uri")!.Value == uri);
        XElement[] written = [.. extension.Descendants(XName.Get("guide", P15))];
        Assert.AreEqual("5,2,1", string.Join(',', written.Select(static guide => guide.Attribute("id")!.Value)));
        Assert.AreEqual("1152,2160,0", string.Join(',', written.Select(static guide => guide.Attribute("pos")!.Value)));
        Assert.AreEqual("accent1", written[1].Descendants(XName.Get("schemeClr", A)).Single().Attribute("val")!.Value);
        using Presentation again = Load(saved);
        Assert.AreEqual(3, get(again).Count);
        Assert.AreEqual(new Length(1_828_800), get(again)[0].Position);
        Assert.AreEqual("Top", get(again)[2].Name);
    }

    [TestMethod]
    [DynamicData(nameof(Pages))]
    public void Save_TheFirstGuideOfAPage_IsInTheFile(string page)
    {
        using Presentation presentation = Load(Deck(page, null));
        if (page is "slideView")
        {
            presentation.ViewProperties.Slide = new CommonSlideViewProperties();
        }
        else if (page is "notesView")
        {
            presentation.ViewProperties.Notes = new CommonSlideViewProperties();
        }

        _ = s_pages[page].Get(presentation).Add(DrawingGuideOrientation.Vertical, new Length(914_400));

        byte[] saved = Save(presentation);

        // PowerPoint rejects a guide without p15:clr; these are the colors that it gives to new guides itself (16.0 build 20625).
        string expected = page is "slideView" or "notesView" ? "A4A3A4" : page.Contains("ayout", StringComparison.Ordinal) ? "FBAE40" : "F26B43";
        XElement color = Read(saved, s_pages[page].Part).Descendants(XName.Get("guide", P15)).Single().Elements().First();
        Assert.AreEqual(XName.Get("clr", P15), color.Name);
        Assert.AreEqual(expected, color.Element(XName.Get("srgbClr", A))!.Attribute("val")!.Value);
        using Presentation again = Load(saved);

        Assert.AreEqual(new Length(914_400), s_pages[page].Get(again).Single().Position);
        Assert.AreEqual(1u, s_pages[page].Get(again).Single().Id);
    }

    [TestMethod]
    [DynamicData(nameof(Pages))]
    public void Save_EveryGuideRemoved_LeavesAnEmptyList(string page)
    {
        using Presentation presentation = Load(Deck(page, Guides));
        s_pages[page].Get(presentation).Clear();

        byte[] saved = Save(presentation);

        XDocument part = Read(saved, s_pages[page].Part);
        Assert.IsFalse(part.Descendants(XName.Get("guide", P15)).Any());
        using Presentation again = Load(saved);
        Assert.AreEqual(0, s_pages[page].Get(again).Count);
    }

    [TestMethod]
    [Requirement("FR-PPTX-101")]
    public void Save_UnknownContentOfTheListAndOfAGuide_GoesBackWhereItWas()
    {
        const string X = "http://example.com/x";
        string guides = $"<p15:guide xmlns:x=\"{X}\" id=\"1\" pos=\"576\" x:mark=\"a&amp;b\"><p15:extLst><p:ext uri=\"{{1}}\"><x:one/></p:ext></p15:extLst></p15:guide><p15:extLst><p:ext uri=\"{{2}}\"/></p15:extLst>";
        using Presentation presentation = Load(Deck("master", guides));
        presentation.Masters[0].Guides[0].Name = "Edited";

        XDocument part = Read(Save(presentation), MinimalPptx.SlideMasterPartName);

        XElement guide = part.Descendants(XName.Get("guide", P15)).Single();
        Assert.AreEqual("Edited", guide.Attribute("name")!.Value);
        Assert.AreEqual("a&b", guide.Attribute(XName.Get("mark", X))!.Value);
        Assert.IsNotNull(guide.Element(XName.Get("extLst", P15))!.Descendants(XName.Get("one", X)).Single());
        Assert.AreEqual("{2}", guide.Parent!.Element(XName.Get("extLst", P15))!.Elements().Single().Attribute("uri")!.Value);
    }

    // A deck with a notes and a handout master; the page has a list with the guides, unless they are null.
    private static byte[] Deck(string page, string? guides)
    {
        byte[] package;
        using (Presentation presentation = Load(MinimalPptx.CreateBuilder().Build()))
        {
            _ = presentation.SetNotesMaster(new NotesMaster(presentation));
            _ = presentation.SetHandoutMaster(new HandoutMaster(presentation));
            package = Save(presentation);
        }

        if (guides is null)
        {
            return package;
        }

        (string part, string uri, _) = s_pages[page];
        string list = page == "notesView" ? "notesGuideLst" : "sldGuideLst";
        string extension = $"<p:ext xmlns:p=\"{P}\" xmlns:a=\"{A}\" uri=\"{uri}\"><p15:{list} xmlns:p15=\"{P15}\">{guides}</p15:{list}></p:ext>";
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry(part[1..])!;
            XDocument xml;
            using (Stream content = entry.Open())
            {
                xml = XDocument.Load(content);
            }

            XElement? extensions = xml.Root!.Element(XName.Get("extLst", P));
            if (extensions is null)
            {
                extensions = new XElement(XName.Get("extLst", P));
                xml.Root.Add(extensions);
            }

            extensions.Add(XElement.Parse(extension));
            entry.Delete();
            using Stream changed = zip.CreateEntry(part[1..]).Open();
            changed.Write(Encoding.UTF8.GetBytes(xml.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)));
        }

        return stream.ToArray();
    }

    private static Presentation Load(byte[] package, RecordingDiagnosticsSink? sink = null)
    {
        var options = new LoadOptions { Format = DocumentFormat.Pptx };
        return Presentation.Load(new MemoryStream(package, writable: false), sink is null ? options : options with { Diagnostics = new DiagnosticsOptions { Sink = sink } });
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static XDocument Read(byte[] package, string part)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using Stream stream = zip.GetEntry(part[1..])!.Open();
        return XDocument.Load(stream);
    }
}
