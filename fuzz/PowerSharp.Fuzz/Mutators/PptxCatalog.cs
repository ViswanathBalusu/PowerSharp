// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// The vocabulary of a PPTX package that the PPTX mutator draws from (spec 21, T21.18.01): content types, relationship types, part names,
/// namespaces, element names and attribute values of the part kinds of chapter 21 section 4, and the damaged variants of them. Every entry is a
/// token a reader meets in a real package or a close, hostile neighbour of one; nothing here is read from a file.
/// </summary>
internal static class PptxCatalog
{
    /// <summary>The markup compatibility namespace (ECMA-376 part 3).</summary>
    public const string Mce = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>The PresentationML main namespace.</summary>
    public const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";

    /// <summary>The DrawingML main namespace.</summary>
    public const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    /// <summary>The relationships namespace of attributes such as <c>r:id</c>.</summary>
    public const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>The prefix of the relationship types of the Office document family.</summary>
    public const string OfficeRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";

    /// <summary>Gets the content types a part of a presentation package has, those of other documents and the ones that are none.</summary>
    public static IReadOnlyList<string> ContentTypes { get; } =
    [
        Pml + "presentation.main+xml", Pml + "slideshow.main+xml", Pml + "template.main+xml",
        "application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml", "application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml",
        "application/vnd.ms-powerpoint.template.macroEnabled.main+xml", "application/vnd.ms-powerpoint.addin.macroEnabled.main+xml",
        Pml + "slide+xml", Pml + "slideLayout+xml", Pml + "slideMaster+xml", Pml + "notesSlide+xml", Pml + "notesMaster+xml", Pml + "handoutMaster+xml",
        Pml + "presProps+xml", Pml + "viewProps+xml", Pml + "tableStyles+xml", Pml + "commentAuthors+xml", Pml + "comments+xml", Pml + "tags+xml",
        "application/vnd.ms-powerpoint.comments+xml", "application/vnd.ms-powerpoint.authors+xml",
        "application/vnd.openxmlformats-officedocument.theme+xml", "application/vnd.openxmlformats-officedocument.drawingml.chart+xml",
        "application/vnd.openxmlformats-officedocument.vmlDrawing", "application/vnd.openxmlformats-package.relationships+xml",
        "application/vnd.openxmlformats-package.core-properties+xml", "application/vnd.openxmlformats-officedocument.extended-properties+xml",
        "application/vnd.openxmlformats-officedocument.custom-properties+xml", "application/vnd.openxmlformats-officedocument.customXmlProperties+xml",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml",
        "application/vnd.ms-visio.drawing.main+xml", "application/xml", "text/xml", "image/png", "image/jpeg", "image/x-emf", "video/mp4",
        "application/octet-stream", string.Empty, " ", "APPLICATION/XML", " application/xml", "application/xml; charset=utf-8", "text/xml;charset=\"utf-8", "a/b/c", "*/*",
        "application/", "/xml", "application/vnd.openxmlformats-officedocument.presentationml.slide+xml; x=y", new string('a', 130) + "/" + new string('b', 130),
    ];

    /// <summary>Gets the relationship types of a presentation package, in both conformance classes, with damaged ones.</summary>
    public static IReadOnlyList<string> RelationshipTypes { get; } =
    [
        OfficeRelationships + "officeDocument", OfficeRelationships + "slide", OfficeRelationships + "slideLayout", OfficeRelationships + "slideMaster",
        OfficeRelationships + "notesSlide", OfficeRelationships + "notesMaster", OfficeRelationships + "handoutMaster", OfficeRelationships + "theme",
        OfficeRelationships + "themeOverride", OfficeRelationships + "presProps", OfficeRelationships + "viewProps", OfficeRelationships + "tableStyles",
        OfficeRelationships + "commentAuthors", OfficeRelationships + "comments", OfficeRelationships + "tags", OfficeRelationships + "image",
        OfficeRelationships + "oleObject", OfficeRelationships + "hyperlink", OfficeRelationships + "audio", OfficeRelationships + "video",
        OfficeRelationships + "chart", OfficeRelationships + "diagramData", OfficeRelationships + "diagramLayout", OfficeRelationships + "vmlDrawing",
        OfficeRelationships + "customXml", OfficeRelationships + "customXmlProps", OfficeRelationships + "extended-properties",
        OfficeRelationships + "custom-properties", OfficeRelationships + "font", OfficeRelationships + "package", OfficeRelationships + "slideUpdateInfo",
        "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail",
        "http://schemas.microsoft.com/office/2007/relationships/media", "http://schemas.microsoft.com/office/2011/relationships/commentAuthors",
        "http://schemas.microsoft.com/office/2018/10/relationships/comments", "http://schemas.microsoft.com/office/2018/10/relationships/authors",
        "http://schemas.microsoft.com/office/2006/relationships/vbaProject",
        "http://purl.oclc.org/ooxml/officeDocument/relationships/officeDocument", "http://purl.oclc.org/ooxml/officeDocument/relationships/slide",
        "http://purl.oclc.org/ooxml/officeDocument/relationships/slideMaster", "http://purl.oclc.org/ooxml/officeDocument/relationships/slideLayout",
        OfficeRelationships + "SLIDE", OfficeRelationships + "slide/", OfficeRelationships + "slide ", "urn:powersharp:fuzz", "http://", string.Empty, " ",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships", new string('t', 300),
    ];

    /// <summary>Gets part names for parts that are added and for overrides of the content types.</summary>
    public static IReadOnlyList<string> PartNames { get; } =
    [
        "ppt/slides/slide2.xml", "ppt/slides/slide99.xml", "ppt/slideLayouts/slideLayout2.xml", "ppt/slideMasters/slideMaster2.xml", "ppt/notesSlides/notesSlide1.xml",
        "ppt/notesMasters/notesMaster1.xml", "ppt/handoutMasters/handoutMaster1.xml", "ppt/theme/theme2.xml", "ppt/presProps.xml", "ppt/viewProps.xml", "ppt/tableStyles.xml",
        "ppt/commentAuthors.xml", "ppt/comments/comment1.xml", "ppt/tags/tag1.xml", "ppt/media/image1.png", "ppt/media/media1.mp4", "ppt/embeddings/oleObject1.bin",
        "ppt/charts/chart1.xml", "ppt/diagrams/data1.xml", "ppt/drawings/vmlDrawing1.vml", "customXml/item1.xml", "docProps/core.xml", "docProps/app.xml",
        "docProps/thumbnail.jpeg", "ppt/presentation2.xml", "ppt/slides/_rels/slide2.xml.rels", "ppt/slideLayouts/_rels/slideLayout2.xml.rels",
    ];

    /// <summary>Gets names of the part kinds whose XML the reader maps, in the order of the weights of the mutator: the parts that hold most of the structure first.</summary>
    public static IReadOnlyList<string> CorePartMarkers { get; } =
    [
        "ppt/slides/", "ppt/slideLayouts/", "ppt/slideMasters/", "ppt/presentation.xml", "ppt/notesSlides/", "ppt/notesMasters/", "ppt/handoutMasters/", "ppt/comments/",
        "ppt/theme/",
    ];

    /// <summary>Gets element names whose duplicate, removal or move changes the structure of a part: shapes, text, lists of IDs and the containers around them.</summary>
    public static IReadOnlyList<string> ShapeElements { get; } =
        ["sp", "pic", "grpSp", "graphicFrame", "cxnSp", "contentPart", "p", "r", "br", "fld", "tbl", "tr", "tc", "sldId", "sldLayoutId", "sldMasterId", "notesMasterId", "ph"];

    /// <summary>Gets element names that a part needs to be readable; removing one tests the repair.</summary>
    public static IReadOnlyList<string> StructuralElements { get; } =
    [
        "cSld", "spTree", "nvGrpSpPr", "grpSpPr", "txBody", "bodyPr", "lstStyle", "nvSpPr", "cNvPr", "nvPr", "spPr", "xfrm", "clrMap", "clrMapOvr", "sldIdLst", "sldMasterIdLst",
        "sldLayoutIdLst", "sldSz", "notesSz", "extLst", "ext", "bg", "bgPr", "bgRef", "txStyles", "titleStyle", "bodyStyle", "themeElements", "timing", "transition", "hf",
    ];

    /// <summary>Gets attribute names of PresentationML and DrawingML parts, with the kind of value they hold.</summary>
    public static IReadOnlyList<string> AttributeNames { get; } =
    [
        "id", "idx", "name", "type", "sz", "lvl", "x", "y", "cx", "cy", "w", "h", "rot", "flipH", "flipV", "l", "t", "r", "b", "val", "algn", "anchor", "prst", "marL", "marR",
        "indent", "spc", "kern", "cap", "strike", "baseline", "u", "i", "lang", "dirty", "err", "show", "showMasterSp", "showMasterPhAnim", "firstSlideNum", "saveSubsetFonts",
        "autoCompressPictures", "rtl", "removePersonalInfoOnSave", "embedTrueTypeFonts", "preserve", "userDrawn", "matchingName", "showSpecialPlsOnTitleSld", "custom", "sldNum",
        "r:id", "r:embed", "r:link", "r:pict", "r:dm", "r:lo", "r:qs", "r:cs", "bwMode", "dur", "advTm", "spd", "dir", "order", "hasCustomPrompt", "numCol", "spcCol", "vert",
        "wrap", "lIns", "tIns", "rIns", "bIns", "rtlCol", "fromWordArt", "forceAA", "compatLnSpc", "bg1", "tx1", "bg2", "tx2", "accent1", "accent2", "hlink", "folHlink",
    ];

    /// <summary>Gets enumeration tokens of the attribute types, valid ones next to unknown ones.</summary>
    public static IReadOnlyList<string> EnumTokens { get; } =
    [
        "title", "body", "ctrTitle", "subTitle", "dt", "sldNum", "ftr", "hdr", "obj", "chart", "tbl", "clipArt", "dgm", "media", "sldImg", "pic", "unknown", "Title", " title",
        "l", "ctr", "r", "just", "justLow", "dist", "thaiDist", "t", "b", "ctr ", "rect", "ellipse", "roundRect", "line", "customGeom", "wedgeRectCallout", "flowChartProcess",
        "none", "sng", "dbl", "heavy", "dotted", "sngStrike", "dblStrike", "all", "small", "horz", "vert", "vert270", "eaVert", "wordArtVert", "mongolianVert", "clr", "var",
        "tile", "stretch", "norm", "autofit", "normAutofit", "spAutoFit", "noAutofit", "true", "false", "1", "0", "on", "off", "TRUE", "yes", "tail", "dkEdge", "mc:Ignorable",
        "screen4x3", "custom", "A3", "banner", "slide", "notes", "handout", "master", "layout", "blank", "tx", "titleOnly", "twoObj", "obj ", "cust",
    ];

    /// <summary>Gets the namespaces of extensions that readers understand or skip, and one that no reader knows.</summary>
    public static IReadOnlyList<(string Prefix, string Namespace)> ExtensionNamespaces { get; } =
    [
        ("p14", "http://schemas.microsoft.com/office/powerpoint/2010/main"), ("p15", "http://schemas.microsoft.com/office/powerpoint/2012/main"),
        ("a14", "http://schemas.microsoft.com/office/drawing/2010/main"), ("a16", "http://schemas.microsoft.com/office/drawing/2014/main"),
        ("p188", "http://schemas.microsoft.com/office/powerpoint/2018/8/main"), ("fz", "urn:powersharp:fuzz"), ("w14", "http://schemas.microsoft.com/office/word/2010/wordml"),
        ("v", "urn:schemas-microsoft-com:vml"), ("o", "urn:schemas-microsoft-com:office:office"),
    ];

    /// <summary>Gets the values of <c>Requires</c> of <c>mc:Choice</c> and the tokens of the lists of prefixes (<c>mc:Ignorable</c> and the others).</summary>
    public static IReadOnlyList<string> PrefixLists { get; } =
    [
        "p14", "a14", "p15", "a16", "p188", "fz", "p14 a14", "a14 p14 fz", "undeclared", string.Empty, " ", "mc", "xml", "xmlns", "a", "p", "r", "p14 p14", " p14", "p14\ta14", "p14\na14",
        "p14,a14", "p14:foo", "1bad", "p14 undeclared", "w14 w15 w16se", "fz fz fz fz fz fz fz fz",
    ];
}
