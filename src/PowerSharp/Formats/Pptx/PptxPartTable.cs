// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx;

/// <summary>One row of the part table of spec 21 section 5.2 (FR-PPTX-021, SR-PPTX-002).</summary>
/// <remarks>
/// The relationship types are those of the table's "relationship type" column, written in full. <see cref="RelationshipTypes"/> holds the
/// Transitional forms and <see cref="StrictRelationshipTypes"/> the Strict forms (SR-PPTX-004): the two lists are equal for the types
/// of the OPC (<c>pkr:</c>) and of Microsoft (<c>msr:</c>), which are the same in both conformance classes.
/// </remarks>
internal sealed class PptxPartRow
{
    /// <summary>Initializes a row.</summary>
    /// <param name="kind">The part kind.</param>
    /// <param name="displayName">The name of the row, for diagnostics and the inventory of preserved content.</param>
    /// <param name="contentTypes">The content types that identify the kind, the one a writer writes first; empty when no type identifies it.</param>
    /// <param name="sharedContentTypes">The content types that the table gives for the kind but that other kinds share, so they do not identify it; a writer writes the first when <paramref name="contentTypes"/> is empty.</param>
    /// <param name="contentTypePrefix">A media type prefix such as <c>image/</c> that identifies the kind, or <see langword="null"/>.</param>
    /// <param name="relationshipTypes">The Transitional relationship types, the one a writer writes first.</param>
    /// <param name="namePattern">The name pattern of the table, or <see langword="null"/> when the table says "preserved name".</param>
    /// <param name="naming">The naming family.</param>
    /// <param name="owners">The numbers of the owner chapters, the one that defines the part first.</param>
    /// <param name="payload">Whether the part is XML or binary.</param>
    public PptxPartRow(
        PartKind kind,
        string displayName,
        ImmutableArray<string> contentTypes,
        ImmutableArray<string> sharedContentTypes,
        string? contentTypePrefix,
        ImmutableArray<string> relationshipTypes,
        string? namePattern,
        PartNamingFamily naming,
        ImmutableArray<int> owners,
        PartPayload payload)
    {
        Kind = kind;
        DisplayName = displayName;
        ContentTypes = contentTypes;
        SharedContentTypes = sharedContentTypes;
        ContentTypePrefix = contentTypePrefix;
        RelationshipTypes = relationshipTypes;
        StrictRelationshipTypes = ImmutableArray.CreateRange(relationshipTypes, static type => OoxmlNamespaces.ToStrictRelationshipType(type));
        NamePattern = namePattern;
        Naming = naming;
        Owners = owners;
        Payload = payload;
    }

    /// <summary>Gets the part kind of the row.</summary>
    public PartKind Kind { get; }

    /// <summary>Gets the name of the row.</summary>
    public string DisplayName { get; }

    /// <summary>Gets the content types that identify the kind; the first one is the one a writer writes. For the presentation part these are the six main content types of section 5.1.</summary>
    public ImmutableArray<string> ContentTypes { get; }

    /// <summary>Gets the content types of the table that other kinds share (<c>application/xml</c>, <c>image/jpeg</c>), which therefore find no row by themselves.</summary>
    public ImmutableArray<string> SharedContentTypes { get; }

    /// <summary>Gets the media type prefix (<c>image/</c>, <c>audio/</c>, <c>video/</c>) of a kind whose content type is "by media type", or <see langword="null"/>.</summary>
    public string? ContentTypePrefix { get; }

    /// <summary>Gets the relationship types in the Transitional class, the first being the one a writer writes; empty for the row "any other part" and for the parts of the owner chapters whose type the table does not fix.</summary>
    public ImmutableArray<string> RelationshipTypes { get; }

    /// <summary>Gets the relationship types in the Strict class, in the order of <see cref="RelationshipTypes"/>.</summary>
    public ImmutableArray<string> StrictRelationshipTypes { get; }

    /// <summary>Gets the name pattern of the table, with <c>{n}</c> for the number of a family, or <see langword="null"/> when parts keep their name.</summary>
    public string? NamePattern { get; }

    /// <summary>Gets the naming family.</summary>
    public PartNamingFamily Naming { get; }

    /// <summary>Gets the numbers of the owner chapters, the first being the chapter that maps the part.</summary>
    public ImmutableArray<int> Owners { get; }

    /// <summary>Gets whether the part is XML or binary.</summary>
    public PartPayload Payload { get; }

    /// <summary>Gets the content type a writer writes for the part, or <see langword="null"/> when it depends on the part (media types, the presentation variants).</summary>
    public string? WriteContentType
    {
        get
        {
            if (ContentTypePrefix is not null || Kind == PartKind.Presentation)
            {
                return null;
            }

            if (!ContentTypes.IsEmpty)
            {
                return ContentTypes[0];
            }

            return SharedContentTypes.IsEmpty ? null : SharedContentTypes[0];
        }
    }

    /// <summary>Gets the relationship types of the row in a conformance class.</summary>
    /// <param name="conformance">The class.</param>
    /// <returns>The Transitional or the Strict forms.</returns>
    public ImmutableArray<string> GetRelationshipTypes(ConformanceClass conformance)
    {
        return conformance == ConformanceClass.Strict ? StrictRelationshipTypes : RelationshipTypes;
    }
}

/// <summary>
/// The static part table of the PPTX family (spec 21 section 5.2, FR-PPTX-021, SR-PPTX-002, IR-PPTX-003) with its lookups by part kind, by
/// content type and by relationship type. Area epics add a row by editing <see cref="Rows"/> and <see cref="PartKind"/>; nothing is discovered
/// by reflection (AP6).
/// </summary>
/// <remarks>
/// <para>
/// <b>By content type.</b> A content type finds a row when it is one of the row's <see cref="PptxPartRow.ContentTypes"/>, compared as a media
/// type (the case of ASCII letters, parameters and surrounding spaces do not matter), or when it falls under the
/// <see cref="PptxPartRow.ContentTypePrefix"/> of a row. The exact content types win over the prefixes. A content type that several kinds
/// share, such as <c>application/xml</c> (custom XML items, sensitivity labels), identifies no kind; the dispatcher then goes by relationship
/// type (FR-PPTX-022). <c>image/jpeg</c> finds <see cref="PartKind.Image"/>, and the thumbnail is found by its package relationship.
/// </para>
/// <para>
/// <b>By relationship type.</b> The Transitional and the Strict form of each type find the row; the comparison is case-sensitive as
/// FR-PKG-156 requires, and <see cref="TryGetByRelationshipTypeIgnoringCase"/> is the lenient lookup. The media relationship of Microsoft finds
/// <see cref="PartKind.MediaFile"/>, whose content type then decides between <see cref="PartKind.Audio"/> and <see cref="PartKind.Video"/>.
/// </para>
/// </remarks>
internal static class PptxPartTable
{
    // Transitional relationship types of the Office document vocabulary ("odr:" in the spec), the OPC ("pkr:") and Microsoft ("msr:").
    private const string Odr = OoxmlNamespaces.TransitionalRelationshipTypePrefix;
    private const string Pkr = "http://schemas.openxmlformats.org/package/2006/relationships/";
    private const string Msr2006 = "http://schemas.microsoft.com/office/2006/relationships/";
    private const string Msr2007 = "http://schemas.microsoft.com/office/2007/relationships/";

    // Content types: "pml:x" of the spec, the DrawingML content types, and the content types of Microsoft.
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string Ooxml = "application/vnd.openxmlformats-officedocument.";
    private const string Opc = "application/vnd.openxmlformats-package.";
    private const string MsOffice = "application/vnd.ms-office.";

    private const string GenericXml = "application/xml";

    private static PptxPartRow[] CreateRows()
    {
        return
        [
            // Presentation and page parts: owners 21 and 07.
            Row(PartKind.Presentation, "Presentation", PptxVariants.MainContentTypes, [Odr + "officeDocument"], "/ppt/presentation.xml", PartNamingFamily.Fixed, [21, 7]),
            Row(PartKind.Slide, "Slide", [Pml + "slide+xml"], [Odr + "slide"], "/ppt/slides/slide{n}.xml", PartNamingFamily.Numbered, [21, 7]),
            Row(PartKind.SlideLayout, "Slide layout", [Pml + "slideLayout+xml"], [Odr + "slideLayout"], "/ppt/slideLayouts/slideLayout{n}.xml", PartNamingFamily.Numbered, [21, 7]),
            Row(PartKind.SlideMaster, "Slide master", [Pml + "slideMaster+xml"], [Odr + "slideMaster"], "/ppt/slideMasters/slideMaster{n}.xml", PartNamingFamily.Numbered, [21, 7]),
            Row(PartKind.NotesSlide, "Notes slide", [Pml + "notesSlide+xml"], [Odr + "notesSlide"], "/ppt/notesSlides/notesSlide{n}.xml", PartNamingFamily.Numbered, [21, 7]),
            Row(PartKind.NotesMaster, "Notes master", [Pml + "notesMaster+xml"], [Odr + "notesMaster"], "/ppt/notesMasters/notesMaster{n}.xml", PartNamingFamily.Numbered, [21, 7]),
            Row(PartKind.HandoutMaster, "Handout master", [Pml + "handoutMaster+xml"], [Odr + "handoutMaster"], "/ppt/handoutMasters/handoutMaster{n}.xml", PartNamingFamily.Numbered, [21, 7]),

            // Themes: owner 08.
            Row(PartKind.Theme, "Theme", [Ooxml + "theme+xml"], [Odr + "theme"], "/ppt/theme/theme{n}.xml", PartNamingFamily.Numbered, [8]),
            Row(PartKind.ThemeOverride, "Theme override", [Ooxml + "themeOverride+xml"], [Odr + "themeOverride"], "/ppt/theme/themeOverride{n}.xml", PartNamingFamily.Numbered, [8]),

            // Settings, tables, comments, tags and custom XML.
            Row(PartKind.PresentationProperties, "Presentation properties", [Pml + "presProps+xml"], [Odr + "presProps"], "/ppt/presProps.xml", PartNamingFamily.Fixed, [21, 7]),
            Row(PartKind.ViewProperties, "View properties", [Pml + "viewProps+xml"], [Odr + "viewProps"], "/ppt/viewProps.xml", PartNamingFamily.Fixed, [21, 7]),
            Row(PartKind.TableStyles, "Table styles", [Pml + "tableStyles+xml"], [Odr + "tableStyles"], "/ppt/tableStyles.xml", PartNamingFamily.Fixed, [13]),
            Row(PartKind.CommentAuthors, "Comment authors", [Pml + "commentAuthors+xml"], [Odr + "commentAuthors"], "/ppt/commentAuthors.xml", PartNamingFamily.Fixed, [7]),
            Row(PartKind.LegacyComments, "Legacy comments", [Pml + "comments+xml"], [Odr + "comments"], "/ppt/comments/comment{n}.xml", PartNamingFamily.Numbered, [7]),
            Row(PartKind.ModernAuthors, "Modern authors", ["application/vnd.ms-powerpoint.authors+xml"], ["http://schemas.microsoft.com/office/2018/10/relationships/authors"], "/ppt/authors.xml", PartNamingFamily.Fixed, [7]),
            Row(PartKind.ModernComments, "Modern comments", ["application/vnd.ms-powerpoint.comments+xml"], ["http://schemas.microsoft.com/office/2018/10/relationships/comments"], "/ppt/comments/modernComment_{sldId}_{n:X8}.xml", PartNamingFamily.ModernComment, [7]),
            Row(PartKind.Tags, "Tags", [Pml + "tags+xml"], [Odr + "tags"], "/ppt/tags/tag{n}.xml", PartNamingFamily.Numbered, [7]),
            Row(PartKind.CustomXmlItem, "Custom XML item", [], [Odr + "customXml"], "/customXml/item{n}.xml", PartNamingFamily.Numbered, [7], shared: [GenericXml]),
            Row(PartKind.CustomXmlProperties, "Custom XML properties", [Ooxml + "customXmlProperties+xml"], [Odr + "customXmlProps"], "/customXml/itemProps{n}.xml", PartNamingFamily.Numbered, [7]),

            // Document properties and the thumbnail (package relationships).
            Row(PartKind.CoreProperties, "Core properties", [Opc + "core-properties+xml"], [Pkr + "metadata/core-properties"], "/docProps/core.xml", PartNamingFamily.Fixed, [7]),
            Row(PartKind.ExtendedProperties, "Extended properties", [Ooxml + "extended-properties+xml"], [Odr + "extended-properties"], "/docProps/app.xml", PartNamingFamily.Fixed, [7]),
            Row(PartKind.CustomProperties, "Custom properties", [Ooxml + "custom-properties+xml"], [Odr + "custom-properties"], "/docProps/custom.xml", PartNamingFamily.Fixed, [7]),
            Row(PartKind.Thumbnail, "Thumbnail", [], [Pkr + "metadata/thumbnail"], "/docProps/thumbnail.jpeg", PartNamingFamily.Fixed, [21], PartPayload.Binary, shared: ["image/jpeg"]),

            // Media, OLE objects and embedded packages (content type by media type for the media).
            Row(PartKind.Image, "Image", [], [Odr + "image"], "/ppt/media/image{n}.{ext}", PartNamingFamily.Numbered, [14], PartPayload.Binary, prefix: "image/"),
            Row(PartKind.Audio, "Audio", [], [Odr + "audio"], "/ppt/media/media{n}.{ext}", PartNamingFamily.Numbered, [15], PartPayload.Binary, prefix: "audio/"),
            Row(PartKind.Video, "Video", [], [Odr + "video"], "/ppt/media/media{n}.{ext}", PartNamingFamily.Numbered, [15], PartPayload.Binary, prefix: "video/"),
            Row(PartKind.MediaFile, "Media file (Microsoft media relationship)", [], [Msr2007 + "media"], "/ppt/media/media{n}.{ext}", PartNamingFamily.Numbered, [15], PartPayload.Binary),
            Row(PartKind.OleObject, "OLE object", [Ooxml + "oleObject"], [Odr + "oleObject"], "/ppt/embeddings/…", PartNamingFamily.OwnerDefined, [15, 16], PartPayload.Binary),
            Row(
                PartKind.EmbeddedPackage,
                "Embedded package",
                [
                    // The workbook families of spec 16 section 5.1 and the document and presentation types that PowerPoint embeds.
                    Ooxml + "spreadsheetml.sheet",
                    "application/vnd.ms-excel.sheet.macroEnabled.12",
                    Ooxml + "spreadsheetml.template",
                    "application/vnd.ms-excel.template.macroEnabled.12",
                    "application/vnd.ms-excel.sheet.binary.macroEnabled.12",
                    Ooxml + "wordprocessingml.document",
                    Ooxml + "presentationml.presentation",
                ],
                [Odr + "package"],
                "/ppt/embeddings/…",
                PartNamingFamily.OwnerDefined,
                [15, 16],
                PartPayload.Binary),

            // Charts (spec 16 section 5.1): owner 16.
            Row(PartKind.Chart, "Chart", [Ooxml + "drawingml.chart+xml"], [Odr + "chart"], "/ppt/charts/chart{n}.xml", PartNamingFamily.Numbered, [16]),
            Row(PartKind.ChartEx, "Extended chart", [MsOffice + "chartex+xml"], ["http://schemas.microsoft.com/office/2014/relationships/chartEx"], "/ppt/charts/chartEx{n}.xml", PartNamingFamily.Numbered, [16]),
            Row(PartKind.ChartStyle, "Chart style", [MsOffice + "chartstyle+xml"], ["http://schemas.microsoft.com/office/2011/relationships/chartStyle"], "/ppt/charts/style{n}.xml", PartNamingFamily.Numbered, [16]),
            Row(PartKind.ChartColorStyle, "Chart color style", [MsOffice + "chartcolorstyle+xml"], ["http://schemas.microsoft.com/office/2011/relationships/chartColorStyle"], "/ppt/charts/colors{n}.xml", PartNamingFamily.Numbered, [16]),
            Row(PartKind.ChartUserShapes, "Chart drawing (user shapes)", [Ooxml + "drawingml.chartshapes+xml"], [Odr + "chartUserShapes"], "/ppt/drawings/drawing{n}.xml", PartNamingFamily.Numbered, [16]),

            // SmartArt (spec 18 section 5): owner 18.
            Row(PartKind.DiagramData, "SmartArt data model", [Ooxml + "drawingml.diagramData+xml"], [Odr + "diagramData"], "/ppt/diagrams/data{n}.xml", PartNamingFamily.Numbered, [18]),
            Row(PartKind.DiagramLayout, "SmartArt layout definition", [Ooxml + "drawingml.diagramLayout+xml"], [Odr + "diagramLayout"], "/ppt/diagrams/layout{n}.xml", PartNamingFamily.Numbered, [18]),
            Row(PartKind.DiagramQuickStyle, "SmartArt quick style", [Ooxml + "drawingml.diagramStyle+xml"], [Odr + "diagramQuickStyle"], "/ppt/diagrams/quickStyle{n}.xml", PartNamingFamily.Numbered, [18]),
            Row(PartKind.DiagramColors, "SmartArt colors", [Ooxml + "drawingml.diagramColors+xml"], [Odr + "diagramColors"], "/ppt/diagrams/colors{n}.xml", PartNamingFamily.Numbered, [18]),
            Row(PartKind.DiagramDrawing, "SmartArt drawing", ["application/vnd.ms-office.drawingml.diagramDrawing+xml"], [Msr2007 + "diagramDrawing"], "/ppt/diagrams/drawing{n}.xml", PartNamingFamily.Numbered, [18]),

            // Fonts, macros, controls, ink, legacy drawings and preserved parts.
            Row(
                PartKind.EmbeddedFont,
                "Embedded font",
                [
                    // Spec 12 SR-LYT-004: a writer writes the first; a reader accepts all.
                    "application/x-fontdata",
                    "application/x-font-ttf",
                    "application/x-font-otf",
                    "font/ttf",
                    "font/otf",
                    "font/sfnt",
                    Ooxml + "obfuscatedFont",
                ],
                [Odr + "font"],
                "/ppt/fonts/font{n}.fntdata",
                PartNamingFamily.Numbered,
                [12],
                PartPayload.Binary),
            Row(PartKind.VbaProject, "VBA project", [MsOffice + "vbaProject"], [Msr2006 + "vbaProject"], "/ppt/vbaProject.bin", PartNamingFamily.Fixed, [33], PartPayload.Binary),
            Row(PartKind.ActiveXControl, "ActiveX control", [MsOffice + "activeX+xml"], [Odr + "control"], "/ppt/activeX/…", PartNamingFamily.OwnerDefined, [15]),
            Row(PartKind.ActiveXBinary, "ActiveX control binary", [MsOffice + "activeX"], [Msr2006 + "activeXControlBinary"], "/ppt/activeX/…", PartNamingFamily.OwnerDefined, [15], PartPayload.Binary),
            Row(PartKind.Ink, "Ink", ["application/inkml+xml"], [], "/ppt/ink/ink{n}.xml", PartNamingFamily.Numbered, [15]),
            Row(PartKind.VmlDrawing, "VML drawing", [Ooxml + "vmlDrawing"], [Odr + "vmlDrawing"], "/ppt/drawings/vmlDrawing{n}.vml", PartNamingFamily.Numbered, [15]),
            Row(PartKind.PrinterSettings, "Printer settings", [Pml + "printerSettings"], [Odr + "printerSettings"], null, PartNamingFamily.Preserved, [21], PartPayload.Binary),
            Row(PartKind.SlideUpdateInfo, "Slide synchronization data", [Pml + "slideUpdateInfo+xml"], [Odr + "slideUpdateInfo"], null, PartNamingFamily.Preserved, [21]),

            // Security parts (package relationships): owner 32.
            Row(
                PartKind.SensitivityLabels,
                "Sensitivity labels",
                [MsOffice + "classificationlabels+xml"],
                ["http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels"],
                "/docMetadata/LabelInfo.xml",
                PartNamingFamily.Fixed,
                [32],
                shared: [GenericXml]),
            Row(PartKind.SignatureOrigin, "Digital signature origin", [Opc + "digital-signature-origin"], [Pkr + "digital-signature/origin"], "/_xmlsignatures/…", PartNamingFamily.OwnerDefined, [32], PartPayload.Binary),
            Row(PartKind.Signature, "Digital signature", [Opc + "digital-signature-xmlsignature+xml"], [Pkr + "digital-signature/signature"], "/_xmlsignatures/…", PartNamingFamily.OwnerDefined, [32]),

            // Any other part: kept as read.
            Row(PartKind.Unknown, "Any other part", [], [], null, PartNamingFamily.Preserved, [21], PartPayload.AsRead),
        ];
    }

    private static readonly Lazy<Lookups> s_lookups = new(static () => new Lookups(CreateRows()));

    /// <summary>Gets every row of the table, in the order of spec 21 section 5.2 (the presentation part first, the row "any other part" last).</summary>
    public static ImmutableArray<PptxPartRow> Rows => s_lookups.Value.Rows;

    /// <summary>Gets the row of a part kind.</summary>
    /// <param name="kind">The part kind.</param>
    /// <returns>The row.</returns>
    /// <exception cref="KeyNotFoundException"><paramref name="kind"/> is not a value of <see cref="PartKind"/>.</exception>
    public static PptxPartRow Get(PartKind kind)
    {
        return s_lookups.Value.ByKind[kind];
    }

    /// <summary>Finds the row that a content type identifies.</summary>
    /// <param name="contentType">The content type as read; the case of its letters, its parameters and the spaces around it do not matter.</param>
    /// <param name="row">The row, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the content type identifies a part kind: an exact content type of a row, or a type under the media type prefix of a row. <see langword="false"/> for a missing, empty or shared content type (such as <c>application/xml</c>) and for a content type that no row claims.</returns>
    public static bool TryGetByContentType(string? contentType, [NotNullWhen(true)] out PptxPartRow? row)
    {
        return TryGetByContentType(contentType.AsSpan(), out row);
    }

    /// <summary>Finds the row that a content type identifies.</summary>
    /// <param name="contentType">The content type as read.</param>
    /// <param name="row">The row, or <see langword="null"/>.</param>
    /// <returns>The same as <see cref="TryGetByContentType(string?, out PptxPartRow?)"/>.</returns>
    public static bool TryGetByContentType(ReadOnlySpan<char> contentType, [NotNullWhen(true)] out PptxPartRow? row)
    {
        row = null;
        ReadOnlySpan<char> mediaType = PptxVariants.MediaTypeOf(contentType);
        if (mediaType.IsEmpty)
        {
            return false;
        }

        if (s_lookups.Value.ByContentType.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(mediaType, out row))
        {
            return true;
        }

        foreach (PptxPartRow candidate in s_lookups.Value.PrefixRows)
        {
            string prefix = candidate.ContentTypePrefix!;
            if (mediaType.Length > prefix.Length && mediaType.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                row = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Finds the row of a relationship type, which may be written in the Transitional or in the Strict class. The comparison is case-sensitive
    /// (FR-PKG-156).
    /// </summary>
    /// <param name="relationshipType">The relationship type.</param>
    /// <param name="row">The row, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when a row lists the type; the rows "any other part" and ink list none.</returns>
    public static bool TryGetByRelationshipType(string? relationshipType, [NotNullWhen(true)] out PptxPartRow? row)
    {
        row = null;
        return !string.IsNullOrEmpty(relationshipType) && s_lookups.Value.ByRelationshipType.TryGetValue(relationshipType, out row);
    }

    /// <summary>
    /// Finds the row of a relationship type ignoring the case of its letters: the lenient lookup for a known type written in another case,
    /// which the caller reports (FR-PKG-156, PS0634).
    /// </summary>
    /// <param name="relationshipType">The relationship type.</param>
    /// <param name="row">The row, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when a row lists the type in some case.</returns>
    public static bool TryGetByRelationshipTypeIgnoringCase(string? relationshipType, [NotNullWhen(true)] out PptxPartRow? row)
    {
        row = null;
        return !string.IsNullOrEmpty(relationshipType) && s_lookups.Value.ByRelationshipTypeIgnoringCase.TryGetValue(relationshipType, out row);
    }

    private static PptxPartRow Row(
        PartKind kind,
        string displayName,
        ImmutableArray<string> contentTypes,
        ImmutableArray<string> relationshipTypes,
        string? namePattern,
        PartNamingFamily naming,
        ImmutableArray<int> owners,
        PartPayload payload = PartPayload.Xml,
        ImmutableArray<string> shared = default,
        string? prefix = null)
    {
        return new PptxPartRow(
            kind,
            displayName,
            contentTypes,
            shared.IsDefault ? ImmutableArray<string>.Empty : shared,
            prefix,
            relationshipTypes,
            namePattern,
            naming,
            owners,
            payload);
    }

    private static FrozenDictionary<string, PptxPartRow> BuildByContentType(PptxPartRow[] rows)
    {
        var map = new Dictionary<string, PptxPartRow>(StringComparer.OrdinalIgnoreCase);
        foreach (PptxPartRow row in rows)
        {
            foreach (string contentType in row.ContentTypes)
            {
                map.Add(contentType, row);
            }
        }

        return map.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static FrozenDictionary<string, PptxPartRow> BuildByRelationshipType(PptxPartRow[] rows, StringComparer comparer)
    {
        var map = new Dictionary<string, PptxPartRow>(comparer);
        foreach (PptxPartRow row in rows)
        {
            foreach (string type in row.RelationshipTypes)
            {
                map.Add(type, row);
            }

            for (int i = 0; i < row.StrictRelationshipTypes.Length; i++)
            {
                // The OPC and Microsoft types are the same in both classes: the Strict form is then the Transitional form, already added.
                if (!string.Equals(row.StrictRelationshipTypes[i], row.RelationshipTypes[i], StringComparison.Ordinal))
                {
                    map.Add(row.StrictRelationshipTypes[i], row);
                }
            }

            if (row.Kind == PartKind.Thumbnail)
            {
                // PowerPoint 16.0 writes the thumbnail relationship of a Strict package with the Strict Office prefix.
                map.Add(OoxmlNamespaces.StrictRelationshipTypePrefix + "metadata/thumbnail", row);
            }
        }

        return map.ToFrozenDictionary(comparer);
    }

    /// <summary>The rows and what finds them, built when the table is first read.</summary>
    private sealed class Lookups(PptxPartRow[] rows)
    {
        public ImmutableArray<PptxPartRow> Rows { get; } = [.. rows];

        public PptxPartRow[] PrefixRows { get; } = Array.FindAll(rows, static row => row.ContentTypePrefix is not null);

        public FrozenDictionary<PartKind, PptxPartRow> ByKind { get; } = rows.ToFrozenDictionary(static row => row.Kind);

        public FrozenDictionary<string, PptxPartRow> ByContentType { get; } = BuildByContentType(rows);

        public FrozenDictionary<string, PptxPartRow> ByRelationshipType { get; } = BuildByRelationshipType(rows, StringComparer.Ordinal);

        public FrozenDictionary<string, PptxPartRow> ByRelationshipTypeIgnoringCase { get; } = BuildByRelationshipType(rows, StringComparer.OrdinalIgnoreCase);
    }
}
