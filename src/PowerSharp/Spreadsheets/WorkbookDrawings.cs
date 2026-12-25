// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>A chart of a worksheet or chart sheet.</summary>
/// <param name="Index">The zero-based position among the charts of the sheet, in the order of the drawing.</param>
/// <param name="Name">The name of the chart; empty when the file has none.</param>
/// <param name="ChartKind">What the chart is, for example <c>bar</c>, <c>line</c>, <c>pie</c> or <c>waterfall</c>; <c>combo</c> when it has several kinds.</param>
/// <param name="AnchorBounds">The place and size on the worksheet, from the widths of the columns and the heights of the rows.</param>
public sealed record WorkbookChartInfo(int Index, string Name, string ChartKind, Rect2D AnchorBounds);

/// <summary>Names a chart of a workbook, by its name or its position on the sheet.</summary>
/// <param name="Sheet">The name of the worksheet or chart sheet.</param>
/// <param name="Name">The name of the chart, compared without regard to case; the first one with the name is taken.</param>
/// <param name="Index">The zero-based position, which counts when there is no <paramref name="Name"/>; without both, the first chart is taken.</param>
public readonly record struct WorkbookChartSelector(string Sheet, string? Name = null, int? Index = null);

/// <summary>A chart with its part.</summary>
/// <param name="Info">What the view shows of it.</param>
/// <param name="AnchorRange">The cells that the chart covers, or <see langword="null"/> when it is not bound to cells.</param>
/// <param name="Part">The chart part.</param>
/// <param name="IsExtended">Whether the part is one of the newer kinds of chart (<c>cx:chartSpace</c>).</param>
/// <param name="Description">The alternative text, or <see langword="null"/>.</param>
internal sealed record WorkbookChart(WorkbookChartInfo Info, GridRange? AnchorRange, OpcPart Part, bool IsExtended, string? Description);

/// <summary>
/// Finds the charts of the sheets of a workbook (spec 31 FR-IMP-450, FR-IMP-453, SR-IMP-110, SR-IMP-111): the graphic frames of the drawing part that name a chart, in the
/// order of the document.
/// </summary>
internal static class WorkbookDrawings
{
    private const string DrawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
    private const string ChartNamespace = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string ExtendedChartNamespace = "http://schemas.microsoft.com/office/drawing/2014/chartex";
    private const string CompatibilityNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>Reads the charts of a sheet. Call it inside <see cref="Workbook.Read{T}"/>.</summary>
    internal static IReadOnlyList<WorkbookChart> Read(Workbook workbook, WorkbookSheet sheet)
    {
        if (workbook.Book.Source is not { Package: { } package } source || sheet.Entry?.Part is not { } sheetName || package.GetPart(sheetName) is not { } sheetPart)
        {
            return [];
        }

        string? id = sheet.Cells is null ? ReadChartSheetDrawing(source, sheetPart) : sheet.Cells.Layout?.DrawingRelationshipId;
        if (id is null || Target(package, sheetPart, id) is not { } drawing)
        {
            return [];
        }

        var frames = new List<Frame>();
        try
        {
            using Stream stream = drawing.OpenRead();
            using XmlReader reader = new NamespaceNormalizingReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, source.Scope, drawing.Name.Value));
            ReadAnchors(reader, frames);
        }
        catch (Exception exception) when (exception is XmlException || WorkbookPackageReader.IsDamage(exception))
        {
            SpreadsheetXml.Corrupt(source.Scope.Diagnostics, drawing.Name.Value, null, "/xdr:wsDr", "drawing");
        }

        var charts = new List<WorkbookChart>();
        foreach (Frame frame in frames)
        {
            if (Target(package, drawing, frame.RelationshipId) is { } part)
            {
                (Rect2D bounds, GridRange? cells) = Place(sheet, frame.Anchor);
                charts.Add(new WorkbookChart(new WorkbookChartInfo(charts.Count, frame.Name, ReadKind(source, part), bounds), cells, part, frame.IsExtended, frame.Description));
            }
        }

        return charts;
    }

    /// <summary>Finds a chart by a selector.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="selector">The selector.</param>
    /// <param name="sheet">The sheet, or <see langword="null"/> when the workbook does not have it.</param>
    /// <returns>The chart, or <see langword="null"/> when there is no sheet or no such chart.</returns>
    internal static WorkbookChart? Find(Workbook workbook, WorkbookChartSelector selector, out WorkbookSheet? sheet)
    {
        sheet = workbook.FindWorksheet(selector.Sheet);
        if (sheet is null)
        {
            return null;
        }

        IReadOnlyList<WorkbookChart> charts = sheet.ReadCharts();
        return selector.Name is { } name
            ? charts.FirstOrDefault(chart => string.Equals(chart.Info.Name, name, StringComparison.OrdinalIgnoreCase))
            : charts.ElementAtOrDefault(selector.Index ?? 0);
    }

    /// <summary>Finds a chart by what the provenance of an import has: the name of its sheet, <c>!</c>, and its name, or its index when it has no name.</summary>
    internal static (WorkbookSheet Sheet, WorkbookChart Chart)? Find(Workbook workbook, string reference)
    {
        // Both names can have an exclamation mark.
        for (int i = reference.IndexOf('!', StringComparison.Ordinal); i >= 0; i = reference.IndexOf('!', i + 1))
        {
            string name = reference[(i + 1)..];
            if (Find(workbook, new WorkbookChartSelector(reference[..i], name), out WorkbookSheet? sheet) is { } chart)
            {
                return (sheet!, chart);
            }

            if (sheet is not null && int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
                && Find(workbook, new WorkbookChartSelector(sheet.Name, Index: index), out _) is { Info.Name.Length: 0 } unnamed)
            {
                return (sheet, unnamed);
            }
        }

        return null;
    }

    /// <summary>Gets the part that an internal relationship of a part leads to.</summary>
    internal static OpcPart? Target(OpcPackage package, OpcPart part, string id)
    {
        return part.Relationships.GetById(id) is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } ? package.GetPart(target) : null;
    }

    // The place of an anchor on the sheet. Hidden rows and columns have no size, as on the screen.
    private static (Rect2D Bounds, GridRange? Cells) Place(WorkbookSheet sheet, Anchor anchor)
    {
        if (anchor.From is not { } from)
        {
            return (new Rect2D(anchor.X, anchor.Y, anchor.Width, anchor.Height), null);
        }

        Length left = sheet.Columns.OffsetOf(from.Column) + from.ColumnOffset;
        Length top = sheet.Rows.OffsetOf(from.Row) + from.RowOffset;
        if (anchor.To is not { } to)
        {
            return (new Rect2D(left, top, anchor.Width, anchor.Height), new GridRange(from.Row, from.Column, from.Row, from.Column));
        }

        Length right = sheet.Columns.OffsetOf(to.Column) + to.ColumnOffset;
        Length bottom = sheet.Rows.OffsetOf(to.Row) + to.RowOffset;
        var cells = new GridRange(Math.Min(from.Row, to.Row), Math.Min(from.Column, to.Column), Math.Max(from.Row, to.Row), Math.Max(from.Column, to.Column));
        return (Rect2D.FromEdges(left, top, right, bottom).Normalize(), cells);
    }

    private static string? ReadChartSheetDrawing(WorkbookPackageSource source, OpcPart part)
    {
        try
        {
            using Stream stream = part.OpenRead();
            using XmlReader reader = new NamespaceNormalizingReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, source.Scope, part.Name.Value));
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "drawing" && reader.NamespaceURI == SpreadsheetXml.Main)
                {
                    return reader.GetAttribute("id", WorkbookPartReader.RelationshipsNamespace);
                }
            }
        }
        catch (Exception exception) when (exception is XmlException || WorkbookPackageReader.IsDamage(exception))
        {
            SpreadsheetXml.Corrupt(source.Scope.Diagnostics, part.Name.Value, null, "/x:chartsheet", "damaged");
        }

        return null;
    }

    private static void ReadAnchors(XmlReader reader, List<Frame> frames)
    {
        if (reader.MoveToContent() != XmlNodeType.Element || reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        reader.Read();
        while (!SpreadsheetXml.AtEnd(reader, depth))
        {
            if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == DrawingNamespace && reader.LocalName is ("twoCellAnchor" or "oneCellAnchor" or "absoluteAnchor"))
            {
                ReadAnchor(reader, frames);
            }
            else if (reader.NodeType == XmlNodeType.Element)
            {
                reader.Skip();
            }
            else
            {
                reader.Read();
            }
        }
    }

    // One anchor with everything below it: a chart can be in a group, and a chart of a newer kind is in the first branch of an AlternateContent.
    private static void ReadAnchor(XmlReader reader, List<Frame> frames)
    {
        var anchor = new Anchor();
        string name = string.Empty;
        string? description = null;
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return;
        }

        int depth = reader.Depth;
        reader.Read();
        while (!SpreadsheetXml.AtEnd(reader, depth))
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            bool direct = reader.Depth == depth + 1;
            switch (reader.NamespaceURI)
            {
                case CompatibilityNamespace when reader.LocalName == "Fallback":
                    reader.Skip();
                    continue;
                case DrawingNamespace when direct && reader.LocalName == "from":
                    anchor = anchor with { From = ReadCorner(reader) };
                    continue;
                case DrawingNamespace when direct && reader.LocalName == "to":
                    anchor = anchor with { To = ReadCorner(reader) };
                    continue;
                case DrawingNamespace when direct && reader.LocalName == "pos":
                    anchor = anchor with { X = ReadLength(reader, "x"), Y = ReadLength(reader, "y") };
                    break;
                case DrawingNamespace when direct && reader.LocalName == "ext":
                    anchor = anchor with { Width = ReadLength(reader, "cx"), Height = ReadLength(reader, "cy") };
                    break;
                case DrawingNamespace when reader.LocalName == "cNvPr":
                    name = reader.GetAttribute("name") ?? string.Empty;
                    description = reader.GetAttribute("descr");
                    break;
                case ChartNamespace or ExtendedChartNamespace when reader.LocalName == "chart":
                    if (reader.GetAttribute("id", WorkbookPartReader.RelationshipsNamespace) is { } id)
                    {
                        frames.Add(new Frame(id, name, description, reader.NamespaceURI == ExtendedChartNamespace, anchor));
                    }

                    break;
                default:
                    break;
            }

            reader.Read();
        }

        reader.Read();
    }

    private static Corner ReadCorner(XmlReader reader)
    {
        long column = 0;
        long row = 0;
        long columnOffset = 0;
        long rowOffset = 0;
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return default;
        }

        int depth = reader.Depth;
        reader.Read();
        while (!SpreadsheetXml.AtEnd(reader, depth))
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            string part = reader.LocalName;
            _ = long.TryParse(SpreadsheetXml.ReadText(reader).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long value);
            switch (part)
            {
                case "col":
                    column = value;
                    break;
                case "row":
                    row = value;
                    break;
                case "colOff":
                    columnOffset = value;
                    break;
                case "rowOff":
                    rowOffset = value;
                    break;
                default:
                    break;
            }
        }

        reader.Read();
        return new Corner(
            (int)Math.Clamp(column, 0, SpreadsheetGrid.MaxColumns - 1),
            (int)Math.Clamp(row, 0, SpreadsheetGrid.MaxRows - 1),
            Bound(columnOffset),
            Bound(rowOffset));
    }

    private static Length ReadLength(XmlReader reader, string attribute)
    {
        return long.TryParse(reader.GetAttribute(attribute), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long value) ? Bound(value) : Length.Zero;
    }

    private static Length Bound(long emu)
    {
        return new Length(emu).Clamp(Length.MinCoordinate, Length.MaxCoordinate);
    }

    // The kinds of the plot area without reading the model of the chart: the element names of c:plotArea, or the layoutId of the series of cx:plotArea.
    private static string ReadKind(WorkbookPackageSource source, OpcPart part)
    {
        string? kind = null;
        try
        {
            using Stream stream = part.OpenRead();
            using XmlReader reader = new NamespaceNormalizingReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, source.Scope, part.Name.Value));
            while (reader.Read())
            {
                string? found = null;
                if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == ChartNamespace && reader.LocalName.EndsWith("Chart", StringComparison.Ordinal))
                {
                    found = reader.LocalName[..^"Chart".Length];
                }
                else if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == ExtendedChartNamespace && reader.LocalName == "series")
                {
                    found = reader.GetAttribute("layoutId");
                }

                if (found is not null && kind is not null && found != kind)
                {
                    return "combo";
                }

                kind ??= found;
            }
        }
        catch (Exception exception) when (exception is XmlException || WorkbookPackageReader.IsDamage(exception))
        {
            SpreadsheetXml.Corrupt(source.Scope.Diagnostics, part.Name.Value, null, "/c:chartSpace", "chart");
        }

        return kind ?? "unknown";
    }

    private readonly record struct Corner(int Column, int Row, Length ColumnOffset, Length RowOffset);

    private readonly record struct Anchor(Corner? From, Corner? To, Length X, Length Y, Length Width, Length Height);

    private readonly record struct Frame(string RelationshipId, string Name, string? Description, bool IsExtended, Anchor Anchor);
}
