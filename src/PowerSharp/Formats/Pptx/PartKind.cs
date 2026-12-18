// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The kind of a part of a PPTX-family package: one row of the part table of spec 21 section 5.2 (FR-PPTX-021, SR-PPTX-002). The kind
/// decides which reader and writer serve a part, its naming family and its owner chapter.
/// </summary>
/// <remarks>
/// <para>
/// A row of the spec table that covers several parts with different content types is split into one kind per content type: the images, audio
/// and video media, the OLE object and the embedded package, the chart families of spec 16 section 5.1, the SmartArt parts of spec 18
/// section 5 and the two OPC digital-signature parts each have their own kind, because the dispatch of a part by content type (FR-PPTX-021)
/// needs one kind per content type.
/// </para>
/// <para>
/// <see cref="Unknown"/> is the row "any other part": a part whose content type and relationship type no row claims. It is preserved as
/// read, with its relationships (FR-PPTX-021, FR-PPTX-032). The values are internal and are never written to a file or to a view, so they
/// may be renumbered when an owning chapter adds a row.
/// </para>
/// </remarks>
internal enum PartKind
{
    /// <summary>Any other part: preserved as read, with its name, content type and relationships.</summary>
    Unknown = 0,

    /// <summary>The presentation part, the target of the package relationship <c>officeDocument</c>; its content type is one of the six variants of section 5.1.</summary>
    Presentation,

    /// <summary>A slide (<c>p:sld</c>).</summary>
    Slide,

    /// <summary>A slide layout (<c>p:sldLayout</c>).</summary>
    SlideLayout,

    /// <summary>A slide master (<c>p:sldMaster</c>).</summary>
    SlideMaster,

    /// <summary>A notes slide (<c>p:notes</c>).</summary>
    NotesSlide,

    /// <summary>The notes master (<c>p:notesMaster</c>).</summary>
    NotesMaster,

    /// <summary>The handout master (<c>p:handoutMaster</c>).</summary>
    HandoutMaster,

    /// <summary>A theme (<c>a:theme</c>), related from the masters.</summary>
    Theme,

    /// <summary>A theme override (<c>a:themeOverride</c>), related from a slide, layout, notes slide or chart.</summary>
    ThemeOverride,

    /// <summary>The presentation properties (<c>p:presentationPr</c>).</summary>
    PresentationProperties,

    /// <summary>The view properties (<c>p:viewPr</c>).</summary>
    ViewProperties,

    /// <summary>The table styles (<c>a:tblStyleLst</c>).</summary>
    TableStyles,

    /// <summary>The comment authors of the legacy comments (<c>p:cmAuthorLst</c>).</summary>
    CommentAuthors,

    /// <summary>The legacy comments of one slide (<c>p:cmLst</c>).</summary>
    LegacyComments,

    /// <summary>The authors of the modern comments (<c>p188:authorLst</c>).</summary>
    ModernAuthors,

    /// <summary>The modern comments of one slide (<c>p188:cmLst</c>).</summary>
    ModernComments,

    /// <summary>A tag list (<c>p:tagLst</c>).</summary>
    Tags,

    /// <summary>A custom XML data item; its content type <c>application/xml</c> does not identify it, so it is found by its relationship type.</summary>
    CustomXmlItem,

    /// <summary>The properties part of a custom XML item (<c>ds:datastoreItem</c>).</summary>
    CustomXmlProperties,

    /// <summary>The core properties (<c>/docProps/core.xml</c>), a package-level part.</summary>
    CoreProperties,

    /// <summary>The extended properties (<c>/docProps/app.xml</c>), a package-level part.</summary>
    ExtendedProperties,

    /// <summary>The custom properties (<c>/docProps/custom.xml</c>), a package-level part.</summary>
    CustomProperties,

    /// <summary>The package thumbnail (<c>/docProps/thumbnail.jpeg</c>); its content type <c>image/jpeg</c> does not identify it, so it is found by its relationship type.</summary>
    Thumbnail,

    /// <summary>An image of any media type <c>image/*</c>.</summary>
    Image,

    /// <summary>An audio file of any media type <c>audio/*</c>.</summary>
    Audio,

    /// <summary>A video file of any media type <c>video/*</c>.</summary>
    Video,

    /// <summary>A media file related through the Microsoft media relationship (<c>p14:media</c>); its content type is an audio or video type.</summary>
    MediaFile,

    /// <summary>An OLE object stored as a compound file (<c>.bin</c>).</summary>
    OleObject,

    /// <summary>An embedded OOXML package, such as the workbook of a chart or an embedded document.</summary>
    EmbeddedPackage,

    /// <summary>A chart (<c>c:chartSpace</c>).</summary>
    Chart,

    /// <summary>An extended chart (<c>cx:chartSpace</c>).</summary>
    ChartEx,

    /// <summary>The style of a chart (<c>cs:chartStyle</c>).</summary>
    ChartStyle,

    /// <summary>The color style of a chart (<c>cs:colorStyle</c>).</summary>
    ChartColorStyle,

    /// <summary>The user shapes of a chart (<c>cdr:userShapes</c>).</summary>
    ChartUserShapes,

    /// <summary>The data model of a SmartArt diagram (<c>dgm:dataModel</c>).</summary>
    DiagramData,

    /// <summary>The layout definition of a SmartArt diagram (<c>dgm:layoutDef</c>).</summary>
    DiagramLayout,

    /// <summary>The quick style of a SmartArt diagram (<c>dgm:styleDef</c>).</summary>
    DiagramQuickStyle,

    /// <summary>The colors of a SmartArt diagram (<c>dgm:colorsDef</c>).</summary>
    DiagramColors,

    /// <summary>The pre-computed drawing of a SmartArt diagram (<c>dsp:drawing</c>).</summary>
    DiagramDrawing,

    /// <summary>An embedded font (<c>.fntdata</c>).</summary>
    EmbeddedFont,

    /// <summary>The VBA project (<c>vbaProject.bin</c>).</summary>
    VbaProject,

    /// <summary>An ActiveX control (<c>ax:ocx</c>).</summary>
    ActiveXControl,

    /// <summary>The binary persistence of an ActiveX control.</summary>
    ActiveXBinary,

    /// <summary>An ink part (InkML).</summary>
    Ink,

    /// <summary>A VML drawing (legacy shapes, form controls, header and footer pictures).</summary>
    VmlDrawing,

    /// <summary>Printer settings, a binary part preserved under its name.</summary>
    PrinterSettings,

    /// <summary>Slide synchronization data (<c>p:sldSyncPr</c>).</summary>
    SlideUpdateInfo,

    /// <summary>The sensitivity-label metadata (<c>/docMetadata/LabelInfo.xml</c>), a package-level part.</summary>
    SensitivityLabels,

    /// <summary>The origin part of the OPC digital signatures (<c>/_xmlsignatures/origin.sigs</c>).</summary>
    SignatureOrigin,

    /// <summary>An OPC digital signature (<c>/_xmlsignatures/sig{n}.xml</c>).</summary>
    Signature,
}

/// <summary>
/// How the part names of a <see cref="PartKind"/> are allocated when a part is created or renumbered (spec 21 section 6.4, FR-PPTX-063);
/// the "name pattern" column of the part table.
/// </summary>
internal enum PartNamingFamily
{
    /// <summary>One part per package with a fixed name, such as <c>/ppt/presentation.xml</c>.</summary>
    Fixed = 0,

    /// <summary>A family of parts that differ by a number: the smallest free positive number in the family is taken for a new part, as in <c>/ppt/slides/slide{n}.xml</c>.</summary>
    Numbered,

    /// <summary>The modern comments, <c>/ppt/comments/modernComment_{sldId}_{n:X8}.xml</c> (spec 21 section 6.4).</summary>
    ModernComment,

    /// <summary>The names of the family are chosen by the owning chapter, as the table gives them with an ellipsis (<c>/ppt/embeddings/…</c>, <c>/ppt/activeX/…</c>, <c>/_xmlsignatures/…</c>).</summary>
    OwnerDefined,

    /// <summary>The name is kept as read and no name is generated for a new part.</summary>
    Preserved,
}

/// <summary>Whether the bytes of a part are an XML document that the reader parses, or data that is registered in the blob store and not read (FR-PPTX-028).</summary>
internal enum PartPayload
{
    /// <summary>An XML part: parsed with the streaming reader, or kept as raw bytes when it is malformed (PS2103).</summary>
    Xml = 0,

    /// <summary>A binary part: registered in the blob store without reading its bytes (NFR-ARC-002).</summary>
    Binary,

    /// <summary>The payload is whatever the part has: only the row "any other part".</summary>
    AsRead,
}
