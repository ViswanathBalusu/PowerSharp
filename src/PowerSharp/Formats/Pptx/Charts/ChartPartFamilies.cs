// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>The part families of a chart (spec 16 section 5.1, table 5.1): one value for each row of the table.</summary>
internal enum ChartPartFamily
{
    /// <summary>A chart part (<c>c:chartSpace</c>).</summary>
    Chart = 0,

    /// <summary>An extended chart part (<c>cx:chartSpace</c>).</summary>
    ChartEx,

    /// <summary>The style part of a chart or chartEx part (<c>cs:chartStyle</c>).</summary>
    ChartStyle,

    /// <summary>The color style part of a chart or chartEx part (<c>cs:colorStyle</c>).</summary>
    ChartColorStyle,

    /// <summary>The drawing of a chart, its user shapes (<c>cdr:userShapes</c>).</summary>
    ChartUserShapes,

    /// <summary>The theme override of a chart or chartEx part (<c>a:themeOverride</c>).</summary>
    ThemeOverride,

    /// <summary>An embedded workbook of the format <see cref="WorkbookFormat.Xlsx"/>.</summary>
    WorkbookXlsx,

    /// <summary>An embedded workbook of the format <see cref="WorkbookFormat.Xlsm"/>.</summary>
    WorkbookXlsm,

    /// <summary>An embedded workbook of the format <see cref="WorkbookFormat.Xltx"/>.</summary>
    WorkbookXltx,

    /// <summary>An embedded workbook of the format <see cref="WorkbookFormat.Xltm"/>.</summary>
    WorkbookXltm,

    /// <summary>An embedded workbook of the format <see cref="WorkbookFormat.Xlsb"/>. It exists in loaded charts and is never created.</summary>
    WorkbookXlsb,

    /// <summary>An embedded legacy workbook, an OLE compound file with a BIFF workbook. It exists in loaded charts and is never created.</summary>
    LegacyWorkbook,

    /// <summary>An external workbook: no part, a relationship with <c>TargetMode="External"</c>.</summary>
    ExternalWorkbook,

    /// <summary>An image of a picture fill or a picture marker.</summary>
    Image,

    /// <summary>The header and footer drawing of a chart (<c>c:legacyDrawingHF</c>), a VML part kept under its name.</summary>
    HeaderFooterDrawing,

    /// <summary>A hyperlink: no part, an external relationship.</summary>
    Hyperlink,
}

/// <summary>The parts that can hold the relationship to a part of a family (the "source part" of table 5.1).</summary>
[Flags]
internal enum ChartPartSources
{
    /// <summary>No part: not a relationship of a part.</summary>
    None = 0,

    /// <summary>Any part with a shape tree: slide, layout, master, notes slide, notes master and handout master.</summary>
    ShapeTree = 1,

    /// <summary>A chart part.</summary>
    Chart = 2,

    /// <summary>An extended chart part.</summary>
    ChartEx = 4,

    /// <summary>A chart drawing part.</summary>
    ChartDrawing = 8,
}

/// <summary>One row of table 5.1 (spec 16 section 5.1): a chart part family with its content type, its relationship types and the pattern of its names.</summary>
/// <param name="Family">The family.</param>
/// <param name="DisplayName">The name of the family in messages.</param>
/// <param name="ContentType">The content type of a part of the family; <see langword="null"/> for a family that has no part (an external target).</param>
/// <param name="RelationshipType">The Transitional relationship type from the source part.</param>
/// <param name="StrictRelationshipType">The relationship type in the Strict class: the Strict form of an Office document type, the Transitional type itself for a Microsoft type.</param>
/// <param name="Sources">The parts that hold the relationship.</param>
/// <param name="NamePattern">The name of a new part with <c>{n}</c> for the number and <c>{ext}</c> for the extension; <see langword="null"/> when the name is kept as given or there is no part.</param>
/// <param name="External">Whether the relationship has an external target and no part.</param>
/// <param name="Kind">The part kind of the part table (<see cref="PptxPartTable"/>) that a part of the family has.</param>
/// <param name="FirstUnnumbered">Whether the first name of the family has no number (<c>Microsoft_Excel_Worksheet.xlsx</c>, then <c>…1.xlsx</c>).</param>
internal sealed record ChartPartFamilyRow(
    ChartPartFamily Family,
    string DisplayName,
    string? ContentType,
    string RelationshipType,
    string StrictRelationshipType,
    ChartPartSources Sources,
    string? NamePattern,
    bool External,
    PartKind? Kind,
    bool FirstUnnumbered = false)
{
    /// <summary>Gets the relationship type in a conformance class.</summary>
    /// <param name="conformance">The class.</param>
    /// <returns>The Transitional or the Strict type.</returns>
    public string GetRelationshipType(ConformanceClass conformance)
    {
        return conformance == ConformanceClass.Strict ? StrictRelationshipType : RelationshipType;
    }

    /// <summary>Gets a value that tells whether the family is an embedded workbook of one of the five OOXML formats.</summary>
    public bool IsEmbeddedWorkbook => Family is >= ChartPartFamily.WorkbookXlsx and <= ChartPartFamily.WorkbookXlsb;
}

/// <summary>
/// Table 5.1 of spec 16 (SR-CHM-004, SR-CHM-005, SR-CHM-008): the chart part families with their content types, their Transitional and Strict
/// relationship types and the patterns of their names. It is the one table that the reader and the writer of chart parts use; the part table of
/// spec 21 (<see cref="PptxPartTable"/>) holds the same content types and relationship types for dispatching a part, and a test keeps the two equal.
/// </summary>
/// <remarks>
/// <para>
/// <b>Workbooks.</b> The content type of an embedded workbook follows <c>ChartData.WorkbookFormat</c> (<see cref="TryGetWorkbook"/>). The five OOXML
/// formats share the relationship type <c>odr:package</c> and are told apart by content type (<see cref="TryGetWorkbookByContentType"/>); the legacy
/// and the external workbook share <c>odr:oleObject</c> and are told apart by the target mode of the relationship
/// (<see cref="TryGetByRelationshipType"/>).
/// </para>
/// <para>
/// <b>Strict.</b> <see cref="ChartGraphicDataUriStrict"/> is the <c>a:graphicData@uri</c> of a classic chart in a Strict package; the URI of an
/// extended chart is the same in both classes. Microsoft relationship types and the <c>cs:</c> and <c>cx:</c> content are read and written unchanged
/// (SR-CHM-008).
/// </para>
/// </remarks>
internal static class ChartPartFamilies
{
    /// <summary>The <c>a:graphicData@uri</c> of a classic chart in a Transitional package.</summary>
    public const string ChartGraphicDataUri = GraphicDataUriTable.ChartUri;

    /// <summary>The <c>a:graphicData@uri</c> of an extended chart, which both conformance classes share.</summary>
    public const string ChartExGraphicDataUri = GraphicDataUriTable.ChartExUri;

    /// <summary>The <c>a:graphicData@uri</c> of a classic chart in a Strict package (to be verified by T16.16.01 observation).</summary>
    public const string ChartGraphicDataUriStrict = "http://purl.oclc.org/ooxml/drawingml/chart";

    private const string Ooxml = "application/vnd.openxmlformats-officedocument.";
    private const string MsOffice = "application/vnd.ms-office.";
    private const string EmbeddingsPrefix = "/ppt/embeddings/Microsoft_Excel_Worksheet";

    private static readonly ChartPartFamilyRow[] s_rows = BuildRows();

    /// <summary>Gets the rows of table 5.1 in the order of the table, which is the order of <see cref="ChartPartFamily"/>.</summary>
    public static ImmutableArray<ChartPartFamilyRow> Rows { get; } = [.. s_rows];

    /// <summary>Gets the row of a family.</summary>
    /// <param name="family">The family.</param>
    /// <returns>The row.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="family"/> is not a family.</exception>
    public static ChartPartFamilyRow Get(ChartPartFamily family)
    {
        if (!Enum.IsDefined(family))
        {
            throw new ArgumentOutOfRangeException(nameof(family), family, "The value is not a chart part family.");
        }

        return s_rows[(int)family];
    }

    /// <summary>
    /// Gets the family of a relationship by its type, which may be a Transitional or a Strict type; the comparison is case-sensitive as FR-PKG-156 requires.
    /// </summary>
    /// <param name="relationshipType">The relationship type as read.</param>
    /// <param name="external">Whether the relationship has an external target; it tells the legacy workbook from the external workbook.</param>
    /// <param name="row">The row for a type that has one row, and for <c>odr:package</c> the row of <see cref="ChartPartFamily.WorkbookXlsx"/>, which stands for the five formats (see <see cref="TryGetWorkbookByContentType"/>).</param>
    /// <returns><see langword="true"/> when the type is one of table 5.1.</returns>
    public static bool TryGetByRelationshipType(string? relationshipType, bool external, [NotNullWhen(true)] out ChartPartFamilyRow? row)
    {
        row = null;
        if (relationshipType is null)
        {
            return false;
        }

        string type = ChartRelationshipTypes.Translate(relationshipType);
        foreach (ChartPartFamilyRow candidate in s_rows)
        {
            if (candidate.External == external && string.Equals(candidate.RelationshipType, type, StringComparison.Ordinal))
            {
                row = candidate;
                return true;
            }
        }

        // An image may be linked and a hyperlink has an external target only; only odr:oleObject needs the target mode to choose its row.
        if (string.Equals(type, ChartRelationshipTypes.OleObject, StringComparison.Ordinal))
        {
            return false;
        }

        foreach (ChartPartFamilyRow candidate in s_rows)
        {
            if (string.Equals(candidate.RelationshipType, type, StringComparison.Ordinal))
            {
                row = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the family of a part by its content type, for the families that have a part (the content type is compared as a media type).</summary>
    /// <param name="contentType">The content type of the part.</param>
    /// <param name="row">The row.</param>
    /// <returns><see langword="true"/> when the content type is one of table 5.1 that is not an image: images have one content type for each media type.</returns>
    public static bool TryGetByContentType(string? contentType, [NotNullWhen(true)] out ChartPartFamilyRow? row)
    {
        row = null;
        if (contentType is null)
        {
            return false;
        }

        foreach (ChartPartFamilyRow candidate in s_rows)
        {
            if (candidate.ContentType is not null && SameContentType(candidate.ContentType, contentType))
            {
                row = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the embedded-workbook family of a content type.</summary>
    /// <param name="contentType">The content type of the target of an <c>odr:package</c> relationship.</param>
    /// <param name="row">The row of one of the five OOXML workbook families.</param>
    /// <returns><see langword="true"/> when the content type is that of an <c>xlsx</c>, <c>xlsm</c>, <c>xltx</c>, <c>xltm</c> or <c>xlsb</c> workbook.</returns>
    public static bool TryGetWorkbookByContentType(string? contentType, [NotNullWhen(true)] out ChartPartFamilyRow? row)
    {
        return TryGetByContentType(contentType, out row) && row.IsEmbeddedWorkbook;
    }

    /// <summary>Gets the family that the content type and the file name of a workbook follow from <c>ChartData.WorkbookFormat</c> (SR-CHM-004).</summary>
    /// <param name="format">The format of the workbook.</param>
    /// <param name="row">The row of the family.</param>
    /// <returns><see langword="false"/> for <see cref="WorkbookFormat.Unknown"/> and for a value that is not a format: the input is no workbook that PowerSharp writes.</returns>
    public static bool TryGetWorkbook(WorkbookFormat format, [NotNullWhen(true)] out ChartPartFamilyRow? row)
    {
        switch (format)
        {
            case WorkbookFormat.Xlsx:
                row = s_rows[(int)ChartPartFamily.WorkbookXlsx];
                return true;
            case WorkbookFormat.Xlsm:
                row = s_rows[(int)ChartPartFamily.WorkbookXlsm];
                return true;
            case WorkbookFormat.Xltx:
                row = s_rows[(int)ChartPartFamily.WorkbookXltx];
                return true;
            case WorkbookFormat.Xltm:
                row = s_rows[(int)ChartPartFamily.WorkbookXltm];
                return true;
            case WorkbookFormat.Xlsb:
                row = s_rows[(int)ChartPartFamily.WorkbookXlsb];
                return true;
            case WorkbookFormat.LegacyBiff:
                row = s_rows[(int)ChartPartFamily.LegacyWorkbook];
                return true;
            default:
                row = null;
                return false;
        }
    }

    /// <summary>Tells whether the value of <c>a:graphicData@uri</c> names a classic chart, in either conformance class.</summary>
    /// <param name="uri">The URI as read.</param>
    /// <returns><see langword="true"/> for the Transitional and the Strict URI; the comparison is ordinal.</returns>
    public static bool IsChartGraphicDataUri(string? uri)
    {
        return string.Equals(uri, ChartGraphicDataUri, StringComparison.Ordinal)
            || string.Equals(uri, ChartGraphicDataUriStrict, StringComparison.Ordinal);
    }

    /// <summary>Gives the <c>a:graphicData@uri</c> of a classic chart for a conformance class.</summary>
    /// <param name="conformance">The class of the package that is written.</param>
    /// <returns>The Transitional or the Strict URI.</returns>
    public static string GetChartGraphicDataUri(ConformanceClass conformance)
    {
        return conformance == ConformanceClass.Strict ? ChartGraphicDataUriStrict : ChartGraphicDataUri;
    }

    /// <summary>Registers the content type of a part that the writer writes (SR-CHM-004).</summary>
    /// <param name="builder">The builder of <c>[Content_Types].xml</c>.</param>
    /// <param name="part">The name of the part.</param>
    /// <param name="family">The family of the part: one that has a part and a content type, and is not an image (the content type of an image follows its media type).</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="family"/> has no content type of its own, or the part was added to the builder before.</exception>
    public static void RegisterContentType(ContentTypesBuilder builder, PartName part, ChartPartFamily family)
    {
        ArgumentNullException.ThrowIfNull(builder);
        string? contentType = Get(family).ContentType;
        if (contentType is null || family == ChartPartFamily.Image)
        {
            throw new ArgumentException("The family " + family + " has no content type of its own.", nameof(family));
        }

        builder.Add(part, contentType);
    }

    private static bool SameContentType(string left, string right)
    {
        if (!ContentType.TryParse(left, out ContentType parsedLeft) || !ContentType.TryParse(right, out ContentType parsedRight))
        {
            return false;
        }

        return parsedLeft.Equals(parsedRight);
    }

    private static ChartPartFamilyRow[] BuildRows()
    {
        const ChartPartSources FromStyleHolders = ChartPartSources.Chart | ChartPartSources.ChartEx;

        return
        [
            Row(ChartPartFamily.Chart, "Chart", Ooxml + "drawingml.chart+xml", ChartRelationshipTypes.Chart, ChartPartSources.ShapeTree, "/ppt/charts/chart{n}.xml", PartKind.Chart),
            Row(ChartPartFamily.ChartEx, "Extended chart", MsOffice + "chartex+xml", ChartRelationshipTypes.ChartEx, ChartPartSources.ShapeTree, "/ppt/charts/chartEx{n}.xml", PartKind.ChartEx),
            Row(ChartPartFamily.ChartStyle, "Chart style", MsOffice + "chartstyle+xml", ChartRelationshipTypes.ChartStyle, FromStyleHolders, "/ppt/charts/style{n}.xml", PartKind.ChartStyle),
            Row(ChartPartFamily.ChartColorStyle, "Chart color style", MsOffice + "chartcolorstyle+xml", ChartRelationshipTypes.ChartColorStyle, FromStyleHolders, "/ppt/charts/colors{n}.xml", PartKind.ChartColorStyle),
            Row(ChartPartFamily.ChartUserShapes, "Chart drawing", Ooxml + "drawingml.chartshapes+xml", ChartRelationshipTypes.ChartUserShapes, ChartPartSources.Chart, "/ppt/drawings/drawing{n}.xml", PartKind.ChartUserShapes),
            Row(ChartPartFamily.ThemeOverride, "Theme override", Ooxml + "themeOverride+xml", ChartRelationshipTypes.ThemeOverride, FromStyleHolders, "/ppt/theme/themeOverride{n}.xml", PartKind.ThemeOverride),
            Workbook(ChartPartFamily.WorkbookXlsx, "Embedded workbook (xlsx)", Ooxml + "spreadsheetml.sheet", "xlsx"),
            Workbook(ChartPartFamily.WorkbookXlsm, "Embedded workbook (xlsm)", "application/vnd.ms-excel.sheet.macroEnabled.12", "xlsm"),
            Workbook(ChartPartFamily.WorkbookXltx, "Embedded workbook (xltx)", Ooxml + "spreadsheetml.template", "xltx"),
            Workbook(ChartPartFamily.WorkbookXltm, "Embedded workbook (xltm)", "application/vnd.ms-excel.template.macroEnabled.12", "xltm"),
            Workbook(ChartPartFamily.WorkbookXlsb, "Embedded workbook (xlsb)", "application/vnd.ms-excel.sheet.binary.macroEnabled.12", "xlsb"),
            Row(ChartPartFamily.LegacyWorkbook, "Embedded legacy workbook", Ooxml + "oleObject", ChartRelationshipTypes.OleObject, ChartPartSources.Chart, "/ppt/embeddings/oleObject{n}.bin", PartKind.OleObject),
            Row(ChartPartFamily.ExternalWorkbook, "External workbook", null, ChartRelationshipTypes.OleObject, ChartPartSources.Chart, null, null, external: true),
            Row(ChartPartFamily.Image, "Image", null, ChartRelationshipTypes.Image, FromStyleHolders | ChartPartSources.ChartDrawing, "/ppt/media/image{n}.{ext}", PartKind.Image),
            Row(ChartPartFamily.HeaderFooterDrawing, "Header and footer drawing", Ooxml + "vmlDrawing", ChartRelationshipTypes.VmlDrawing, ChartPartSources.Chart, null, PartKind.VmlDrawing),
            Row(ChartPartFamily.Hyperlink, "Hyperlink", null, ChartRelationshipTypes.Hyperlink, ChartPartSources.Chart | ChartPartSources.ChartDrawing, null, null, external: true),
        ];
    }

    private static ChartPartFamilyRow Workbook(ChartPartFamily family, string displayName, string contentType, string extension)
    {
        return Row(family, displayName, contentType, ChartRelationshipTypes.Package, ChartPartSources.Chart | ChartPartSources.ChartEx, EmbeddingsPrefix + "{n}." + extension, PartKind.EmbeddedPackage, firstUnnumbered: true);
    }

    private static ChartPartFamilyRow Row(
        ChartPartFamily family,
        string displayName,
        string? contentType,
        string relationshipType,
        ChartPartSources sources,
        string? namePattern,
        PartKind? kind,
        bool external = false,
        bool firstUnnumbered = false)
    {
        return new ChartPartFamilyRow(
            family,
            displayName,
            contentType,
            relationshipType,
            OoxmlNamespaces.ToStrictRelationshipType(relationshipType),
            sources,
            namePattern,
            external,
            kind,
            firstUnnumbered);
    }
}
