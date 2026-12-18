// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the part table of spec 21 section 5.2 (<see cref="PptxPartTable"/>, T21.01.01): every row, the lookups by content type and by
/// relationship type, and both conformance forms. The expected values are typed from the spec table, the relationship-type prefixes in full
/// and not through the constants of the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-021")]
[Requirement("SR-PPTX-002")]
public sealed class PptxPartTableTests
{
    // The Transitional and Strict prefixes of the Office document relationship types, and the OPC prefix (spec 21 section 5.2 legend).
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string OdrStrict = "http://purl.oclc.org/ooxml/officeDocument/relationships/";
    private const string Pkr = "http://schemas.openxmlformats.org/package/2006/relationships/";

    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string MsXml2007 = "http://schemas.microsoft.com/office/2007/relationships/";

    private static readonly int[] s_slideOwners = [21, 7];

    private sealed record Expected(
        PartKind Kind,
        string[] ContentTypes,
        string[] Shared,
        string? Prefix,
        string[] Relationships,
        string[] StrictRelationships,
        string? Pattern,
        PartNamingFamily Naming,
        int[] Owners,
        PartPayload Payload);

    private static Expected Row(
        PartKind kind,
        string[] contentTypes,
        string[] relationships,
        string[] strict,
        string? pattern,
        PartNamingFamily naming,
        int[] owners,
        PartPayload payload = PartPayload.Xml,
        string[]? shared = null,
        string? prefix = null)
    {
        return new Expected(kind, contentTypes, shared ?? [], prefix, relationships, strict, pattern, naming, owners, payload);
    }

    /// <summary>Every row of the table, in the order of section 5.2, typed from the spec.</summary>
    private static readonly Expected[] s_expected =
    [
        Row(
            PartKind.Presentation,
            [
                Pml + "presentation.main+xml",
                "application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml",
                Pml + "slideshow.main+xml",
                "application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml",
                Pml + "template.main+xml",
                "application/vnd.ms-powerpoint.template.macroEnabled.main+xml",
            ],
            [Odr + "officeDocument"],
            [OdrStrict + "officeDocument"],
            "/ppt/presentation.xml",
            PartNamingFamily.Fixed,
            [21, 7]),
        Row(PartKind.Slide, [Pml + "slide+xml"], [Odr + "slide"], [OdrStrict + "slide"], "/ppt/slides/slide{n}.xml", PartNamingFamily.Numbered, [21, 7]),
        Row(PartKind.SlideLayout, [Pml + "slideLayout+xml"], [Odr + "slideLayout"], [OdrStrict + "slideLayout"], "/ppt/slideLayouts/slideLayout{n}.xml", PartNamingFamily.Numbered, [21, 7]),
        Row(PartKind.SlideMaster, [Pml + "slideMaster+xml"], [Odr + "slideMaster"], [OdrStrict + "slideMaster"], "/ppt/slideMasters/slideMaster{n}.xml", PartNamingFamily.Numbered, [21, 7]),
        Row(PartKind.NotesSlide, [Pml + "notesSlide+xml"], [Odr + "notesSlide"], [OdrStrict + "notesSlide"], "/ppt/notesSlides/notesSlide{n}.xml", PartNamingFamily.Numbered, [21, 7]),
        Row(PartKind.NotesMaster, [Pml + "notesMaster+xml"], [Odr + "notesMaster"], [OdrStrict + "notesMaster"], "/ppt/notesMasters/notesMaster{n}.xml", PartNamingFamily.Numbered, [21, 7]),
        Row(PartKind.HandoutMaster, [Pml + "handoutMaster+xml"], [Odr + "handoutMaster"], [OdrStrict + "handoutMaster"], "/ppt/handoutMasters/handoutMaster{n}.xml", PartNamingFamily.Numbered, [21, 7]),
        Row(PartKind.Theme, ["application/vnd.openxmlformats-officedocument.theme+xml"], [Odr + "theme"], [OdrStrict + "theme"], "/ppt/theme/theme{n}.xml", PartNamingFamily.Numbered, [8]),
        Row(PartKind.ThemeOverride, ["application/vnd.openxmlformats-officedocument.themeOverride+xml"], [Odr + "themeOverride"], [OdrStrict + "themeOverride"], "/ppt/theme/themeOverride{n}.xml", PartNamingFamily.Numbered, [8]),
        Row(PartKind.PresentationProperties, [Pml + "presProps+xml"], [Odr + "presProps"], [OdrStrict + "presProps"], "/ppt/presProps.xml", PartNamingFamily.Fixed, [21, 7]),
        Row(PartKind.ViewProperties, [Pml + "viewProps+xml"], [Odr + "viewProps"], [OdrStrict + "viewProps"], "/ppt/viewProps.xml", PartNamingFamily.Fixed, [21, 7]),
        Row(PartKind.TableStyles, [Pml + "tableStyles+xml"], [Odr + "tableStyles"], [OdrStrict + "tableStyles"], "/ppt/tableStyles.xml", PartNamingFamily.Fixed, [13]),
        Row(PartKind.CommentAuthors, [Pml + "commentAuthors+xml"], [Odr + "commentAuthors"], [OdrStrict + "commentAuthors"], "/ppt/commentAuthors.xml", PartNamingFamily.Fixed, [7]),
        Row(PartKind.LegacyComments, [Pml + "comments+xml"], [Odr + "comments"], [OdrStrict + "comments"], "/ppt/comments/comment{n}.xml", PartNamingFamily.Numbered, [7]),
        Row(
            PartKind.ModernAuthors,
            ["application/vnd.ms-powerpoint.authors+xml"],
            ["http://schemas.microsoft.com/office/2018/10/relationships/authors"],
            ["http://schemas.microsoft.com/office/2018/10/relationships/authors"],
            "/ppt/authors.xml",
            PartNamingFamily.Fixed,
            [7]),
        Row(
            PartKind.ModernComments,
            ["application/vnd.ms-powerpoint.comments+xml"],
            ["http://schemas.microsoft.com/office/2018/10/relationships/comments"],
            ["http://schemas.microsoft.com/office/2018/10/relationships/comments"],
            "/ppt/comments/modernComment_{sldId}_{n:X8}.xml",
            PartNamingFamily.ModernComment,
            [7]),
        Row(PartKind.Tags, [Pml + "tags+xml"], [Odr + "tags"], [OdrStrict + "tags"], "/ppt/tags/tag{n}.xml", PartNamingFamily.Numbered, [7]),
        Row(PartKind.CustomXmlItem, [], [Odr + "customXml"], [OdrStrict + "customXml"], "/customXml/item{n}.xml", PartNamingFamily.Numbered, [7], shared: ["application/xml"]),
        Row(
            PartKind.CustomXmlProperties,
            ["application/vnd.openxmlformats-officedocument.customXmlProperties+xml"],
            [Odr + "customXmlProps"],
            [OdrStrict + "customXmlProps"],
            "/customXml/itemProps{n}.xml",
            PartNamingFamily.Numbered,
            [7]),
        Row(
            PartKind.CoreProperties,
            ["application/vnd.openxmlformats-package.core-properties+xml"],
            [Pkr + "metadata/core-properties"],
            [Pkr + "metadata/core-properties"],
            "/docProps/core.xml",
            PartNamingFamily.Fixed,
            [7]),
        Row(
            PartKind.ExtendedProperties,
            ["application/vnd.openxmlformats-officedocument.extended-properties+xml"],
            [Odr + "extended-properties"],
            [OdrStrict + "extendedProperties"],
            "/docProps/app.xml",
            PartNamingFamily.Fixed,
            [7]),
        Row(
            PartKind.CustomProperties,
            ["application/vnd.openxmlformats-officedocument.custom-properties+xml"],
            [Odr + "custom-properties"],
            [OdrStrict + "customProperties"],
            "/docProps/custom.xml",
            PartNamingFamily.Fixed,
            [7]),
        Row(
            PartKind.Thumbnail,
            [],
            [Pkr + "metadata/thumbnail"],
            [Pkr + "metadata/thumbnail"],
            "/docProps/thumbnail.jpeg",
            PartNamingFamily.Fixed,
            [21],
            PartPayload.Binary,
            shared: ["image/jpeg"]),
        Row(PartKind.Image, [], [Odr + "image"], [OdrStrict + "image"], "/ppt/media/image{n}.{ext}", PartNamingFamily.Numbered, [14], PartPayload.Binary, prefix: "image/"),
        Row(PartKind.Audio, [], [Odr + "audio"], [OdrStrict + "audio"], "/ppt/media/media{n}.{ext}", PartNamingFamily.Numbered, [15], PartPayload.Binary, prefix: "audio/"),
        Row(PartKind.Video, [], [Odr + "video"], [OdrStrict + "video"], "/ppt/media/media{n}.{ext}", PartNamingFamily.Numbered, [15], PartPayload.Binary, prefix: "video/"),
        Row(PartKind.MediaFile, [], [MsXml2007 + "media"], [MsXml2007 + "media"], "/ppt/media/media{n}.{ext}", PartNamingFamily.Numbered, [15], PartPayload.Binary),
        Row(
            PartKind.OleObject,
            ["application/vnd.openxmlformats-officedocument.oleObject"],
            [Odr + "oleObject"],
            [OdrStrict + "oleObject"],
            "/ppt/embeddings/…",
            PartNamingFamily.OwnerDefined,
            [15, 16],
            PartPayload.Binary),
        Row(
            PartKind.EmbeddedPackage,
            [
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "application/vnd.ms-excel.sheet.macroEnabled.12",
                "application/vnd.openxmlformats-officedocument.spreadsheetml.template",
                "application/vnd.ms-excel.template.macroEnabled.12",
                "application/vnd.ms-excel.sheet.binary.macroEnabled.12",
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                "application/vnd.openxmlformats-officedocument.presentationml.presentation",
            ],
            [Odr + "package"],
            [OdrStrict + "package"],
            "/ppt/embeddings/…",
            PartNamingFamily.OwnerDefined,
            [15, 16],
            PartPayload.Binary),
        Row(
            PartKind.Chart,
            ["application/vnd.openxmlformats-officedocument.drawingml.chart+xml"],
            [Odr + "chart"],
            [OdrStrict + "chart"],
            "/ppt/charts/chart{n}.xml",
            PartNamingFamily.Numbered,
            [16]),
        Row(
            PartKind.ChartEx,
            ["application/vnd.ms-office.chartex+xml"],
            ["http://schemas.microsoft.com/office/2014/relationships/chartEx"],
            ["http://schemas.microsoft.com/office/2014/relationships/chartEx"],
            "/ppt/charts/chartEx{n}.xml",
            PartNamingFamily.Numbered,
            [16]),
        Row(
            PartKind.ChartStyle,
            ["application/vnd.ms-office.chartstyle+xml"],
            ["http://schemas.microsoft.com/office/2011/relationships/chartStyle"],
            ["http://schemas.microsoft.com/office/2011/relationships/chartStyle"],
            "/ppt/charts/style{n}.xml",
            PartNamingFamily.Numbered,
            [16]),
        Row(
            PartKind.ChartColorStyle,
            ["application/vnd.ms-office.chartcolorstyle+xml"],
            ["http://schemas.microsoft.com/office/2011/relationships/chartColorStyle"],
            ["http://schemas.microsoft.com/office/2011/relationships/chartColorStyle"],
            "/ppt/charts/colors{n}.xml",
            PartNamingFamily.Numbered,
            [16]),
        Row(
            PartKind.ChartUserShapes,
            ["application/vnd.openxmlformats-officedocument.drawingml.chartshapes+xml"],
            [Odr + "chartUserShapes"],
            [OdrStrict + "chartUserShapes"],
            "/ppt/drawings/drawing{n}.xml",
            PartNamingFamily.Numbered,
            [16]),
        Row(
            PartKind.DiagramData,
            ["application/vnd.openxmlformats-officedocument.drawingml.diagramData+xml"],
            [Odr + "diagramData"],
            [OdrStrict + "diagramData"],
            "/ppt/diagrams/data{n}.xml",
            PartNamingFamily.Numbered,
            [18]),
        Row(
            PartKind.DiagramLayout,
            ["application/vnd.openxmlformats-officedocument.drawingml.diagramLayout+xml"],
            [Odr + "diagramLayout"],
            [OdrStrict + "diagramLayout"],
            "/ppt/diagrams/layout{n}.xml",
            PartNamingFamily.Numbered,
            [18]),
        Row(
            PartKind.DiagramQuickStyle,
            ["application/vnd.openxmlformats-officedocument.drawingml.diagramStyle+xml"],
            [Odr + "diagramQuickStyle"],
            [OdrStrict + "diagramQuickStyle"],
            "/ppt/diagrams/quickStyle{n}.xml",
            PartNamingFamily.Numbered,
            [18]),
        Row(
            PartKind.DiagramColors,
            ["application/vnd.openxmlformats-officedocument.drawingml.diagramColors+xml"],
            [Odr + "diagramColors"],
            [OdrStrict + "diagramColors"],
            "/ppt/diagrams/colors{n}.xml",
            PartNamingFamily.Numbered,
            [18]),
        Row(
            PartKind.DiagramDrawing,
            ["application/vnd.ms-office.drawingml.diagramDrawing+xml"],
            [MsXml2007 + "diagramDrawing"],
            [MsXml2007 + "diagramDrawing"],
            "/ppt/diagrams/drawing{n}.xml",
            PartNamingFamily.Numbered,
            [18]),
        Row(
            PartKind.EmbeddedFont,
            [
                "application/x-fontdata",
                "application/x-font-ttf",
                "application/x-font-otf",
                "font/ttf",
                "font/otf",
                "font/sfnt",
                "application/vnd.openxmlformats-officedocument.obfuscatedFont",
            ],
            [Odr + "font"],
            [OdrStrict + "font"],
            "/ppt/fonts/font{n}.fntdata",
            PartNamingFamily.Numbered,
            [12],
            PartPayload.Binary),
        Row(
            PartKind.VbaProject,
            ["application/vnd.ms-office.vbaProject"],
            ["http://schemas.microsoft.com/office/2006/relationships/vbaProject"],
            ["http://schemas.microsoft.com/office/2006/relationships/vbaProject"],
            "/ppt/vbaProject.bin",
            PartNamingFamily.Fixed,
            [33],
            PartPayload.Binary),
        Row(
            PartKind.ActiveXControl,
            ["application/vnd.ms-office.activeX+xml"],
            [Odr + "control"],
            [OdrStrict + "control"],
            "/ppt/activeX/…",
            PartNamingFamily.OwnerDefined,
            [15]),
        Row(
            PartKind.ActiveXBinary,
            ["application/vnd.ms-office.activeX"],
            ["http://schemas.microsoft.com/office/2006/relationships/activeXControlBinary"],
            ["http://schemas.microsoft.com/office/2006/relationships/activeXControlBinary"],
            "/ppt/activeX/…",
            PartNamingFamily.OwnerDefined,
            [15],
            PartPayload.Binary),
        Row(PartKind.Ink, ["application/inkml+xml"], [], [], "/ppt/ink/ink{n}.xml", PartNamingFamily.Numbered, [15]),
        Row(
            PartKind.VmlDrawing,
            ["application/vnd.openxmlformats-officedocument.vmlDrawing"],
            [Odr + "vmlDrawing"],
            [OdrStrict + "vmlDrawing"],
            "/ppt/drawings/vmlDrawing{n}.vml",
            PartNamingFamily.Numbered,
            [15]),
        Row(PartKind.PrinterSettings, [Pml + "printerSettings"], [Odr + "printerSettings"], [OdrStrict + "printerSettings"], null, PartNamingFamily.Preserved, [21], PartPayload.Binary),
        Row(PartKind.SlideUpdateInfo, [Pml + "slideUpdateInfo+xml"], [Odr + "slideUpdateInfo"], [OdrStrict + "slideUpdateInfo"], null, PartNamingFamily.Preserved, [21]),
        Row(
            PartKind.SensitivityLabels,
            ["application/vnd.ms-office.classificationlabels+xml"],
            ["http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels"],
            ["http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels"],
            "/docMetadata/LabelInfo.xml",
            PartNamingFamily.Fixed,
            [32],
            shared: ["application/xml"]),
        Row(
            PartKind.SignatureOrigin,
            ["application/vnd.openxmlformats-package.digital-signature-origin"],
            [Pkr + "digital-signature/origin"],
            [Pkr + "digital-signature/origin"],
            "/_xmlsignatures/…",
            PartNamingFamily.OwnerDefined,
            [32],
            PartPayload.Binary),
        Row(
            PartKind.Signature,
            ["application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml"],
            [Pkr + "digital-signature/signature"],
            [Pkr + "digital-signature/signature"],
            "/_xmlsignatures/…",
            PartNamingFamily.OwnerDefined,
            [32]),
        Row(PartKind.Unknown, [], [], [], null, PartNamingFamily.Preserved, [21], PartPayload.AsRead),
    ];

    [TestMethod]
    public void Rows_HoldEverySpecRowInOrder()
    {
        Assert.AreEqual(s_expected.Length, PptxPartTable.Rows.Length);
        for (int i = 0; i < s_expected.Length; i++)
        {
            Expected expected = s_expected[i];
            PptxPartRow actual = PptxPartTable.Rows[i];
            string label = expected.Kind.ToString();

            Assert.AreEqual(expected.Kind, actual.Kind, label);
            CollectionAssert.AreEqual(expected.ContentTypes, actual.ContentTypes.ToArray(), label + " content types");
            CollectionAssert.AreEqual(expected.Shared, actual.SharedContentTypes.ToArray(), label + " shared content types");
            Assert.AreEqual(expected.Prefix, actual.ContentTypePrefix, label + " prefix");
            CollectionAssert.AreEqual(expected.Relationships, actual.RelationshipTypes.ToArray(), label + " transitional relationship types");
            CollectionAssert.AreEqual(expected.StrictRelationships, actual.StrictRelationshipTypes.ToArray(), label + " strict relationship types");
            CollectionAssert.AreEqual(expected.Relationships, actual.GetRelationshipTypes(ConformanceClass.Transitional).ToArray(), label);
            CollectionAssert.AreEqual(expected.StrictRelationships, actual.GetRelationshipTypes(ConformanceClass.Strict).ToArray(), label);
            Assert.AreEqual(expected.Pattern, actual.NamePattern, label + " name pattern");
            Assert.AreEqual(expected.Naming, actual.Naming, label + " naming family");
            CollectionAssert.AreEqual(expected.Owners, actual.Owners.ToArray(), label + " owners");
            Assert.AreEqual(expected.Payload, actual.Payload, label + " payload");
            Assert.IsFalse(string.IsNullOrWhiteSpace(actual.DisplayName), label);
        }
    }

    [TestMethod]
    public void Rows_HaveOneRowForEveryPartKind()
    {
        PartKind[] kinds = Enum.GetValues<PartKind>();
        Assert.AreEqual(kinds.Length, PptxPartTable.Rows.Length);
        foreach (PartKind kind in kinds)
        {
            PptxPartRow row = PptxPartTable.Get(kind);
            Assert.AreEqual(kind, row.Kind);
            Assert.AreEqual(1, PptxPartTable.Rows.Count(candidate => candidate.Kind == kind), kind.ToString());
        }
    }

    [TestMethod]
    public void Rows_NameFamiliesAreConsistentWithTheirPatterns()
    {
        foreach (PptxPartRow row in PptxPartTable.Rows)
        {
            string label = row.Kind.ToString();
            switch (row.Naming)
            {
                case PartNamingFamily.Fixed:
                    Assert.IsNotNull(row.NamePattern, label);
                    Assert.IsFalse(row.NamePattern.Contains('{', StringComparison.Ordinal), label);
                    break;
                case PartNamingFamily.Numbered:
                    Assert.IsTrue(row.NamePattern!.Contains("{n}", StringComparison.Ordinal), label);
                    break;
                case PartNamingFamily.ModernComment:
                    Assert.IsTrue(row.NamePattern!.Contains("{n:X8}", StringComparison.Ordinal), label);
                    break;
                case PartNamingFamily.OwnerDefined:
                    Assert.IsTrue(row.NamePattern!.EndsWith('…'), label);
                    break;
                case PartNamingFamily.Preserved:
                    Assert.IsNull(row.NamePattern, label);
                    break;
                default:
                    Assert.Fail(label);
                    break;
            }
        }
    }

    [TestMethod]
    public void WriteContentType_IsTheFirstContentTypeOrTheSharedOneOrNone()
    {
        Assert.AreEqual(Pml + "slide+xml", PptxPartTable.Get(PartKind.Slide).WriteContentType);
        Assert.AreEqual("application/xml", PptxPartTable.Get(PartKind.CustomXmlItem).WriteContentType);
        Assert.AreEqual("image/jpeg", PptxPartTable.Get(PartKind.Thumbnail).WriteContentType);
        Assert.AreEqual("application/x-fontdata", PptxPartTable.Get(PartKind.EmbeddedFont).WriteContentType);
        Assert.AreEqual("application/vnd.ms-office.classificationlabels+xml", PptxPartTable.Get(PartKind.SensitivityLabels).WriteContentType);

        // By media type, by variant, or none at all.
        Assert.IsNull(PptxPartTable.Get(PartKind.Image).WriteContentType);
        Assert.IsNull(PptxPartTable.Get(PartKind.Presentation).WriteContentType);
        Assert.IsNull(PptxPartTable.Get(PartKind.MediaFile).WriteContentType);
        Assert.IsNull(PptxPartTable.Get(PartKind.Unknown).WriteContentType);
    }

    [TestMethod]
    public void TryGetByContentType_FindsEveryContentTypeOfEveryRow()
    {
        foreach (Expected expected in s_expected)
        {
            foreach (string contentType in expected.ContentTypes)
            {
                Assert.IsTrue(PptxPartTable.TryGetByContentType(contentType, out PptxPartRow? row), contentType);
                Assert.AreEqual(expected.Kind, row.Kind, contentType);
            }
        }
    }

    [TestMethod]
    public void TryGetByContentType_IgnoresCaseParametersAndSpaces()
    {
        string slide = Pml + "slide+xml";
        string[] spellings =
        [
            slide.ToUpperInvariant(),
            "Application/Vnd.OpenXMLFormats-OfficeDocument.PresentationML.Slide+XML",
            slide + "; charset=utf-8",
            "  " + slide + " \t;charset=\"utf-8\"",
        ];

        foreach (string spelling in spellings)
        {
            Assert.IsTrue(PptxPartTable.TryGetByContentType(spelling, out PptxPartRow? row), spelling);
            Assert.AreEqual(PartKind.Slide, row.Kind, spelling);
            Assert.IsTrue(PptxPartTable.TryGetByContentType(spelling.AsSpan(), out row), spelling);
            Assert.AreEqual(PartKind.Slide, row.Kind, spelling);
        }
    }

    [TestMethod]
    [DataRow("image/png", "Image")]
    [DataRow("IMAGE/SVG+XML", "Image")]
    [DataRow("image/x-emf", "Image")]
    [DataRow("image/jpeg", "Image")]
    [DataRow("audio/mpeg", "Audio")]
    [DataRow("Audio/x-ms-wma", "Audio")]
    [DataRow("video/mp4", "Video")]
    [DataRow("video/x-ms-wmv; codecs=\"x\"", "Video")]
    public void TryGetByContentType_MediaTypesFallUnderTheirPrefix(string contentType, string expectedKind)
    {
        Assert.IsTrue(PptxPartTable.TryGetByContentType(contentType, out PptxPartRow? row));
        Assert.AreEqual(expectedKind, row.Kind.ToString());
    }

    [TestMethod]
    public void TryGetByContentType_ExactTypesWinOverPrefixes()
    {
        // The embedded-package types start with "application/", never with a prefix of a media row; none of them may be taken for media.
        Assert.IsTrue(PptxPartTable.TryGetByContentType("application/vnd.ms-excel.sheet.macroEnabled.12", out PptxPartRow? row));
        Assert.AreEqual(PartKind.EmbeddedPackage, row.Kind);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow(";charset=utf-8")]
    [DataRow("application/xml")]
    [DataRow("Application/XML; charset=utf-8")]
    [DataRow("text/xml")]
    [DataRow("text/plain")]
    [DataRow("image/")]
    [DataRow("image")]
    [DataRow("images/png")]
    [DataRow("application/vnd.openxmlformats-officedocument.presentationml.slide")]
    [DataRow("application/vnd.example.unknown+xml")]
    public void TryGetByContentType_ReportsNoRowForSharedMissingAndUnknownTypes(string? contentType)
    {
        Assert.IsFalse(PptxPartTable.TryGetByContentType(contentType, out PptxPartRow? row));
        Assert.IsNull(row);
    }

    [TestMethod]
    public void TryGetByRelationshipType_FindsEveryRelationshipTypeInBothConformanceForms()
    {
        foreach (Expected expected in s_expected)
        {
            foreach (string type in expected.Relationships.Concat(expected.StrictRelationships))
            {
                Assert.IsTrue(PptxPartTable.TryGetByRelationshipType(type, out PptxPartRow? row), type);
                Assert.AreEqual(expected.Kind, row.Kind, type);
                Assert.IsTrue(PptxPartTable.TryGetByRelationshipTypeIgnoringCase(type, out row), type);
                Assert.AreEqual(expected.Kind, row.Kind, type);
            }
        }
    }

    [TestMethod]
    public void Relationship_StrictFormsDifferOnlyForTheOfficeDocumentVocabulary()
    {
        foreach (PptxPartRow row in PptxPartTable.Rows)
        {
            Assert.AreEqual(row.RelationshipTypes.Length, row.StrictRelationshipTypes.Length, row.Kind.ToString());
            for (int i = 0; i < row.RelationshipTypes.Length; i++)
            {
                bool office = row.RelationshipTypes[i].StartsWith(Odr, StringComparison.Ordinal);
                Assert.AreEqual(office, row.RelationshipTypes[i] != row.StrictRelationshipTypes[i], row.RelationshipTypes[i]);
            }
        }

        // The two types that the schemas spell differently in the two classes.
        Assert.AreEqual(OdrStrict + "extendedProperties", PptxPartTable.Get(PartKind.ExtendedProperties).StrictRelationshipTypes[0]);
        Assert.AreEqual(OdrStrict + "customProperties", PptxPartTable.Get(PartKind.CustomProperties).StrictRelationshipTypes[0]);
    }

    [TestMethod]
    public void TryGetByRelationshipType_IsCaseSensitiveAndTheLenientLookupIsNot()
    {
        string lower = Odr.ToLowerInvariant() + "slide";
        string mixed = Odr + "SlideLayout";

        Assert.IsFalse(PptxPartTable.TryGetByRelationshipType(Odr + "SLIDE", out _));
        Assert.IsFalse(PptxPartTable.TryGetByRelationshipType(mixed, out _));
        Assert.IsFalse(PptxPartTable.TryGetByRelationshipType(OdrStrict + "Slide", out _));

        Assert.IsTrue(PptxPartTable.TryGetByRelationshipTypeIgnoringCase(Odr + "SLIDE", out PptxPartRow? row));
        Assert.AreEqual(PartKind.Slide, row.Kind);
        Assert.IsTrue(PptxPartTable.TryGetByRelationshipTypeIgnoringCase(mixed, out row));
        Assert.AreEqual(PartKind.SlideLayout, row.Kind);
        Assert.IsTrue(PptxPartTable.TryGetByRelationshipTypeIgnoringCase(OdrStrict + "Slide", out row));
        Assert.AreEqual(PartKind.Slide, row.Kind);
        Assert.IsTrue(PptxPartTable.TryGetByRelationshipTypeIgnoringCase(lower, out row));
        Assert.AreEqual(PartKind.Slide, row.Kind);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("http://schemas.openxmlformats.org/officeDocument/2006/relationships/")]
    [DataRow("http://schemas.openxmlformats.org/officeDocument/2006/relationships/unheardOf")]
    [DataRow("http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink")]
    [DataRow("http://schemas.openxmlformats.org/package/2006/relationships/metadata/other")]
    [DataRow("http://example.com/relationships/slide")]
    public void TryGetByRelationshipType_ReportsNoRowForUnknownTypes(string? type)
    {
        Assert.IsFalse(PptxPartTable.TryGetByRelationshipType(type, out PptxPartRow? row));
        Assert.IsNull(row);
        Assert.IsFalse(PptxPartTable.TryGetByRelationshipTypeIgnoringCase(type, out row));
        Assert.IsNull(row);
    }

    [TestMethod]
    public void SharedContentTypes_IdentifyNoKindButTheirRowsAreFoundByRelationshipType()
    {
        Assert.IsTrue(PptxPartTable.TryGetByRelationshipType(Odr + "customXml", out PptxPartRow? item));
        Assert.AreEqual(PartKind.CustomXmlItem, item.Kind);
        Assert.IsTrue(PptxPartTable.TryGetByRelationshipType(Pkr + "metadata/thumbnail", out PptxPartRow? thumbnail));
        Assert.AreEqual(PartKind.Thumbnail, thumbnail.Kind);
        Assert.IsTrue(PptxPartTable.TryGetByRelationshipType("http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels", out PptxPartRow? labels));
        Assert.AreEqual(PartKind.SensitivityLabels, labels.Kind);

        // The Microsoft media relationship targets audio or video, which the content type then tells apart.
        Assert.IsTrue(PptxPartTable.TryGetByRelationshipType(MsXml2007 + "media", out PptxPartRow? media));
        Assert.AreEqual(PartKind.MediaFile, media.Kind);
    }

    [TestMethod]
    public void Get_ReturnsTheRowOfAKind_AndThrowsForAnInvalidKind()
    {
        Assert.AreEqual(PartKind.NotesMaster, PptxPartTable.Get(PartKind.NotesMaster).Kind);
        Assert.ThrowsExactly<KeyNotFoundException>(() => PptxPartTable.Get((PartKind)9999));
    }

    [TestMethod]
    public void Rows_OwnersAreChapterNumbersOfTheSpec()
    {
        foreach (PptxPartRow row in PptxPartTable.Rows)
        {
            Assert.IsFalse(row.Owners.IsEmpty, row.Kind.ToString());
            foreach (int owner in row.Owners)
            {
                Assert.IsTrue(owner is >= 0 and <= 41, row.Kind.ToString());
            }
        }

        CollectionAssert.AreEqual(s_slideOwners, PptxPartTable.Get(PartKind.Slide).Owners.ToArray());
    }
}
