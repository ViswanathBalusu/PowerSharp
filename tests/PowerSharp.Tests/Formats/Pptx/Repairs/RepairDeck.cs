// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx.Repairs;

/// <summary>
/// A hand-written deck for the repair tests of T21.11.02 and T21.11.03, with fixed parts and relationships that a test changes one at a time.
/// </summary>
/// <remarks>
/// The presentation lists master 1 (id 2147483648, rId1) and master 2 (id 2147483652, rId2), the notes master (rId3), the handout master (rId4) and slides 1 and 2
/// (ids 256 and 257, rId5 and rId6), and relates to the presentation-properties, view-properties and table-styles parts (rId7 to rId9). Master 1 lists layouts 1
/// and 2 (ids 2147483649 and 2147483650, rId1 and rId2) and relates to theme 1 (rId3); master 2 lists layout 3 (id 2147483653, rId1) and relates to theme 2
/// (rId2). Layouts 1, 2 and 4 relate to master 1, layout 3 to master 2; no master lists layout 4. Slide 1 relates to layout 1, notes slide 1 and legacy comments
/// 1; slide 2 to layout 2 and a tags part. Notes slide 1 relates to slide 1 and the notes master; the notes master to theme 3, the handout master to theme 4.
/// </remarks>
internal sealed class RepairDeck
{
    public const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    public const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    public const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public const string Main = "/ppt/presentation.xml";
    public const string Master1 = "/ppt/slideMasters/slideMaster1.xml";
    public const string Master2 = "/ppt/slideMasters/slideMaster2.xml";
    public const string Layout1 = "/ppt/slideLayouts/slideLayout1.xml";
    public const string Layout2 = "/ppt/slideLayouts/slideLayout2.xml";
    public const string Layout3 = "/ppt/slideLayouts/slideLayout3.xml";
    public const string Layout4 = "/ppt/slideLayouts/slideLayout4.xml";
    public const string Slide1 = "/ppt/slides/slide1.xml";
    public const string Slide2 = "/ppt/slides/slide2.xml";
    public const string Slide3 = "/ppt/slides/slide3.xml";
    public const string Notes1 = "/ppt/notesSlides/notesSlide1.xml";
    public const string NotesMaster1 = "/ppt/notesMasters/notesMaster1.xml";
    public const string HandoutMaster1 = "/ppt/handoutMasters/handoutMaster1.xml";
    public const string Comments1 = "/ppt/comments/comment1.xml";
    public const string Tags1 = "/ppt/tags/tag1.xml";
    public const string Theme1 = "/ppt/theme/theme1.xml";
    public const string Theme2 = "/ppt/theme/theme2.xml";
    public const string Theme3 = "/ppt/theme/theme3.xml";
    public const string Theme4 = "/ppt/theme/theme4.xml";
    public const string PresProps = "/ppt/presProps.xml";
    public const string ViewProps = "/ppt/viewProps.xml";
    public const string TableStyles = "/ppt/tableStyles.xml";

    private const string Odr = R + "/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string ThemeType = "application/vnd.openxmlformats-officedocument.theme+xml";
    private const string Tree = "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree>";
    private const string ClrMap = "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>";

    // A complete theme, as small as the schema allows, so that nothing in it needs a repair: twelve colors, two fonts and three styles of each kind.
    private static readonly string s_themeElements = "<a:themeElements><a:clrScheme name=\"C\">"
        + string.Concat(new[] { "dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink" }.Select(
            static (slot, i) => "<a:" + slot + "><a:srgbClr val=\"" + (slot == "lt1" ? "FFFFFF" : "1020" + (i * 16).ToString("X2", CultureInfo.InvariantCulture)) + "\"/></a:" + slot + ">"))
        + "</a:clrScheme><a:fontScheme name=\"F\">" + Font("majorFont") + Font("minorFont") + "</a:fontScheme><a:fmtScheme name=\"S\"><a:fillStyleLst>" + Three("<a:noFill/>") + "</a:fillStyleLst><a:lnStyleLst>"
        + Three("<a:ln/>") + "</a:lnStyleLst><a:effectStyleLst>" + Three("<a:effectStyle><a:effectLst/></a:effectStyle>") + "</a:effectStyleLst><a:bgFillStyleLst>" + Three("<a:noFill/>")
        + "</a:bgFillStyleLst></a:fmtScheme></a:themeElements>";

    private readonly Dictionary<string, string> _xml = new(StringComparer.Ordinal);

    /// <summary>Gets or sets a value indicating whether the presentation relates to the three settings parts.</summary>
    public bool Settings { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the presentation also relates to slide 3 (rId10), which it does not list.</summary>
    public bool UnlistedSlide { get; set; }

    /// <summary>Gets or sets the layout that slide 2 relates to: <see cref="Layout2"/> by default.</summary>
    public string Slide2Layout { get; set; } = Layout2;

    /// <summary>Gets or sets a value indicating whether master 2 lists layout 3; otherwise its list is empty, although it still relates to layout 3.</summary>
    public bool Master2ListsLayout3 { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether slide 1 relates to notes slide 1, which the deck then has.</summary>
    public bool Slide1HasNotes { get; set; } = true;

    /// <summary>XML that is not well-formed: an element of the root's name whose first child is never closed (line 1).</summary>
    /// <param name="root">The local name of the root, in the PresentationML namespace.</param>
    /// <returns>The text.</returns>
    public static string Broken(string root)
    {
        return "<p:" + root + " xmlns:p=\"" + P + "\"><p:cSld></p:" + root + ">";
    }

    /// <summary>
    /// Gets or sets a value indicating whether the stage tests read the themes of the masters, which are complete; only the theme test does. The loader always reads them.
    /// </summary>
    public bool ReadThemes { get; set; }

    /// <summary>Gives a part other content, for example XML that is not well-formed.</summary>
    /// <param name="part">The name of the part.</param>
    /// <param name="xml">The content.</param>
    /// <returns>This deck.</returns>
    public RepairDeck With(string part, string xml)
    {
        _xml[part] = xml;
        return this;
    }

    public OpcBuilder Build()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");

        BuilderPart main = Part(Main, Pml + "presentation.main+xml",
            "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/>"
            + "<p:sldMasterId id=\"2147483652\" r:id=\"rId2\"/></p:sldMasterIdLst><p:notesMasterIdLst><p:notesMasterId r:id=\"rId3\"/></p:notesMasterIdLst>"
            + "<p:handoutMasterIdLst><p:handoutMasterId r:id=\"rId4\"/></p:handoutMasterIdLst><p:sldIdLst><p:sldId id=\"256\" r:id=\"rId5\"/>"
            + "<p:sldId id=\"257\" r:id=\"rId6\"/></p:sldIdLst><p:sldSz cx=\"12192000\" cy=\"6858000\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/></p:presentation>");
        main.AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml", id: "rId1");
        main.AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster2.xml", id: "rId2");
        main.AddRelationship(Odr + "notesMaster", "notesMasters/notesMaster1.xml", id: "rId3");
        main.AddRelationship(Odr + "handoutMaster", "handoutMasters/handoutMaster1.xml", id: "rId4");
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId5");
        main.AddRelationship(Odr + "slide", "slides/slide2.xml", id: "rId6");
        if (Settings)
        {
            main.AddRelationship(Odr + "presProps", "presProps.xml", id: "rId7");
            main.AddRelationship(Odr + "viewProps", "viewProps.xml", id: "rId8");
            main.AddRelationship(Odr + "tableStyles", "tableStyles.xml", id: "rId9");
            builder.AddPart(Part(PresProps, Pml + "presProps+xml", "<p:presentationPr xmlns:p=\"" + P + "\"/>"));
            builder.AddPart(Part(ViewProps, Pml + "viewProps+xml", "<p:viewPr xmlns:p=\"" + P + "\"/>"));
            builder.AddPart(Part(TableStyles, Pml + "tableStyles+xml", "<a:tblStyleLst xmlns:a=\"" + A + "\" def=\"{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}\"/>"));
        }

        if (UnlistedSlide)
        {
            main.AddRelationship(Odr + "slide", "slides/slide3.xml", id: "rId10");
            builder.AddPart(Page(Slide3, "slide+xml", "sld", string.Empty, ("slideLayout", "../slideLayouts/slideLayout1.xml")));
        }

        builder.AddPart(main);

        builder.AddPart(Page(
            Master1,
            "slideMaster+xml",
            "sldMaster",
            ClrMap + "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/><p:sldLayoutId id=\"2147483650\" r:id=\"rId2\"/></p:sldLayoutIdLst>",
            ("slideLayout", "../slideLayouts/slideLayout1.xml"),
            ("slideLayout", "../slideLayouts/slideLayout2.xml"),
            ("theme", "../theme/theme1.xml")));
        builder.AddPart(Page(
            Master2,
            "slideMaster+xml",
            "sldMaster",
            ClrMap + (Master2ListsLayout3 ? "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483653\" r:id=\"rId1\"/></p:sldLayoutIdLst>" : string.Empty),
            ("slideLayout", "../slideLayouts/slideLayout3.xml"),
            ("theme", "../theme/theme2.xml")));
        builder.AddPart(Page(Layout1, "slideLayout+xml", "sldLayout", string.Empty, ("slideMaster", "../slideMasters/slideMaster1.xml")));
        builder.AddPart(Page(Layout2, "slideLayout+xml", "sldLayout", string.Empty, ("slideMaster", "../slideMasters/slideMaster1.xml")));
        builder.AddPart(Page(Layout3, "slideLayout+xml", "sldLayout", string.Empty, ("slideMaster", "../slideMasters/slideMaster2.xml")));
        if (Slide2Layout == Layout4)
        {
            // Only slide 2 reaches layout 4; in a deck where it does not, the part would be unreachable (PS2113).
            builder.AddPart(Page(Layout4, "slideLayout+xml", "sldLayout", string.Empty, ("slideMaster", "../slideMasters/slideMaster1.xml")));
        }

        var slide1Relationships = new List<(string, string)> { ("slideLayout", "../slideLayouts/slideLayout1.xml") };
        if (Slide1HasNotes)
        {
            slide1Relationships.Add(("notesSlide", "../notesSlides/notesSlide1.xml"));
        }

        slide1Relationships.Add(("comments", "../comments/comment1.xml"));
        builder.AddPart(Page(Slide1, "slide+xml", "sld", string.Empty, [.. slide1Relationships]));
        builder.AddPart(Page(Slide2, "slide+xml", "sld", string.Empty, ("slideLayout", "../slideLayouts/" + Slide2Layout[(Slide2Layout.LastIndexOf('/') + 1)..]), ("tags", "../tags/tag1.xml")));
        if (Slide1HasNotes)
        {
            builder.AddPart(Page(Notes1, "notesSlide+xml", "notes", string.Empty, ("slide", "../slides/slide1.xml"), ("notesMaster", "../notesMasters/notesMaster1.xml")));
        }

        builder.AddPart(Page(NotesMaster1, "notesMaster+xml", "notesMaster", ClrMap, ("theme", "../theme/theme3.xml")));
        builder.AddPart(Page(HandoutMaster1, "handoutMaster+xml", "handoutMaster", ClrMap, ("theme", "../theme/theme4.xml")));
        builder.AddPart(Part(Comments1, Pml + "comments+xml", "<p:cmLst xmlns:p=\"" + P + "\"/>"));
        builder.AddPart(Part(Tags1, Pml + "tags+xml", "<p:tagLst xmlns:p=\"" + P + "\"/>"));
        foreach ((string name, string themeName) in new[] { (Theme1, "One"), (Theme2, "Two"), (Theme3, "Three"), (Theme4, "Four") })
        {
            builder.AddPart(Part(name, ThemeType, "<a:theme xmlns:a=\"" + A + "\" name=\"" + themeName + "\">" + s_themeElements + "</a:theme>"));
        }

        return builder;
    }

    private BuilderPart Part(string name, string contentType, string xml)
    {
        return new BuilderPart(name, contentType, _xml.GetValueOrDefault(name, xml));
    }

    private BuilderPart Page(string name, string contentType, string root, string afterCommonData, params (string Type, string Target)[] relationships)
    {
        string xml = "<p:" + root + " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\"><p:cSld>" + Tree + "</p:cSld>" + afterCommonData + "</p:" + root + ">";
        BuilderPart part = Part(name, Pml + contentType, xml);
        int id = 1;
        foreach ((string type, string target) in relationships)
        {
            part.AddRelationship(Odr + type, target, id: "rId" + id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            id++;
        }

        return part;
    }

    private static string Font(string name)
    {
        return "<a:" + name + "><a:latin typeface=\"Arial\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:" + name + ">";
    }

    private static string Three(string element)
    {
        return element + element + element;
    }
}
