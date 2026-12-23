// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;

namespace PowerSharp.Formats.Odf.Tables;

/// <summary>A table template of the document as a table style.</summary>
/// <param name="Style">The style in the presentation.</param>
/// <param name="CellStyles">The name of the cell style that each region was made from.</param>
internal sealed record OdfTableTemplate(TableStyle Style, IReadOnlyDictionary<TableRegion, string> CellStyles)
{
    /// <summary>Finds the cell style that the template gives a cell.</summary>
    /// <param name="table">The table, with its options and merged areas.</param>
    /// <param name="row">The row of the cell.</param>
    /// <param name="column">The column of the cell.</param>
    /// <returns>The name of the cell style, or <see langword="null"/> when the template has none for the cell.</returns>
    public string? StyleOf(Table table, int row, int column)
    {
        IReadOnlyList<TableRegion> regions = RegionClassifier.Classify(table, row, column);
        for (int i = regions.Count - 1; i >= 0; i--)
        {
            if (CellStyles.TryGetValue(regions[i], out string? name))
            {
                return name;
            }
        }

        return null;
    }
}

/// <summary>
/// Maps <c>table:table-template</c> and the <c>table:use-*-styles</c> flags to table styles and table options (T23.09.03, FR-ODP-235, FR-ODP-236).
/// </summary>
/// <remarks>
/// A template has one cell style for each part of a table. Where parts meet, the cell style of one part is all that counts, while the regions of a table
/// style are merged property by property; every region is therefore given a fill and borders, a missing one as none.
/// </remarks>
internal sealed class TableTemplateMapper
{
    private static readonly (string LocalName, TableRegion Region)[] s_parts =
    [
        ("body", TableRegion.WholeTable),
        ("odd-rows", TableRegion.Band1Horizontal),
        ("even-rows", TableRegion.Band2Horizontal),
        ("odd-columns", TableRegion.Band1Vertical),
        ("even-columns", TableRegion.Band2Vertical),
        ("first-row", TableRegion.FirstRow),
        ("last-row", TableRegion.LastRow),
        ("first-column", TableRegion.FirstColumn),
        ("last-column", TableRegion.LastColumn),
    ];

    // Whether a corner belongs to its row, as in the model, or to its column (table:first-row-start-column and its companions).
    private static readonly (string Attribute, TableRegion Corner, TableRegion Column)[] s_corners =
    [
        ("first-row-start-column", TableRegion.NorthWestCell, TableRegion.FirstColumn),
        ("first-row-end-column", TableRegion.NorthEastCell, TableRegion.LastColumn),
        ("last-row-start-column", TableRegion.SouthWestCell, TableRegion.FirstColumn),
        ("last-row-end-column", TableRegion.SouthEastCell, TableRegion.LastColumn),
    ];

    private readonly OdfReadContext _document;
    private readonly OdfCellStyleMapper _cells;
    private readonly Dictionary<string, OdfTableTemplate?> _templates = new(StringComparer.Ordinal);

    /// <summary>Creates the mapper of a document.</summary>
    /// <param name="document">The document.</param>
    /// <param name="cells">The mapper of the cell styles.</param>
    public TableTemplateMapper(OdfReadContext document, OdfCellStyleMapper cells)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(cells);
        _document = document;
        _cells = cells;
    }

    /// <summary>Reads the options of a table from the flags of its element.</summary>
    /// <param name="reader">The reader, on the <c>table:table</c> element.</param>
    /// <param name="document">The document.</param>
    /// <param name="location">Where the element is, for reports.</param>
    /// <returns>The options, without the direction of the table.</returns>
    public static TableOptions ReadOptions(XmlReader reader, OdfReadContext document, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(document);
        return new TableOptions(
            Flag("use-first-row-styles"), Flag("use-first-column-styles"), Flag("use-last-row-styles"), Flag("use-last-column-styles"),
            Flag("use-banding-rows-styles"), Flag("use-banding-columns-styles"), false);

        bool Flag(string localName)
        {
            return OdfBoolean.TryRead(OdfNamespaces.GetAttribute(reader, OdfNamespace.Table, localName), document.Scope, "table:" + localName, location, out bool value) && value;
        }
    }

    /// <summary>Finds the table style of a template; the style is made when the first table asks for it.</summary>
    /// <param name="name">The value of <c>table:template-name</c>.</param>
    /// <param name="source">The part the name was read in.</param>
    /// <param name="location">Where the name is, for reports.</param>
    /// <returns>The style, or <see langword="null"/> when the document has no such template.</returns>
    public OdfTableTemplate? Map(string? name, OdfStyleSource source, DiagnosticLocation? location)
    {
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (_templates.TryGetValue(name, out OdfTableTemplate? known))
        {
            return known;
        }

        OdfTableTemplate? template = null;
        if (_document.Index.TryFindResource(OdfNamespace.Table, "table-template", name, source, out OdfStyleResource resource))
        {
            template = Create(name, resource, source);
        }
        else
        {
            _document.Scope.Diagnostics.Report(PowerSharp.Diagnostics.DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: "odf.table-template:" + name);
        }

        _templates.Add(name, template);
        return template;
    }

    /// <summary>Makes the table styles of all templates of the document (FR-ODP-236).</summary>
    public void MapAll()
    {
        foreach (OdfStyleResource resource in _document.Index.Resources)
        {
            if (resource.Element.Is(OdfNamespace.Table, "table-template"))
            {
                _ = Map(resource.Name, OdfStyleSource.Styles, resource.Location);
            }
        }
    }

    private OdfTableTemplate Create(string name, OdfStyleResource resource, OdfStyleSource source)
    {
        TableStyle style = _document.Presentation.TableStyles.AddCustom(name);
        var names = new Dictionary<TableRegion, string>();
        foreach ((string localName, TableRegion region) in s_parts)
        {
            if (resource.Element.FindChild(OdfNamespace.Table, localName) is { } part)
            {
                Add(region, StyleNameOf(part));
            }
        }

        foreach ((string attribute, TableRegion corner, TableRegion column) in s_corners)
        {
            if (resource.Element.GetAttribute(OdfNamespace.Table, attribute) == "column" && names.TryGetValue(column, out string? cell))
            {
                Add(corner, cell);
            }
        }

        if (resource.Element.FindChild(OdfNamespace.Table, "background") is { } background
            && _cells.Map(StyleNameOf(background), source, resource.Location) is { Fill: { } fill } && fill is not PictureFill)
        {
            style.Background = new TableBackgroundStyle(new DirectStyledFill(fill), null);
        }

        return new OdfTableTemplate(style, names);

        void Add(TableRegion region, string? cellStyle)
        {
            if (_cells.Map(cellStyle, source, resource.Location) is not { } mapped)
            {
                return;
            }

            style[region] = CreatePart(mapped);
            if (mapped.Fill is not PictureFill)
            {
                names[region] = cellStyle!;
            }
            else
            {
                // A table style has no pictures: the cells keep the picture themselves.
                _ = names.Remove(region);
            }
        }
    }

    private static string? StyleNameOf(OdfStyleElement part)
    {
        // Drafts of the standard and old files have the attribute in the text namespace.
        return part.GetAttribute(OdfNamespace.Table, "style-name") ?? part.GetAttribute(OdfNamespace.Text, "style-name");
    }

    private TableStylePart CreatePart(OdfCellStyle cell)
    {
        // The formatter of text says what the style adds to the defaults of the presentation.
        var formatter = new OdfTextFormatter(_document);
        formatter.BeginCell(cell.Text);
        var run = new Run("x");
        formatter.FormatRun(run.Properties, default, []);
        RunProperties text = run.Properties;
        TableFontStyle? font = text.Latin is null && text.EastAsian is null && text.ComplexScript is null ? null : new TypefaceTableFontStyle(text.Latin, text.EastAsian, text.ComplexScript);
        ColorSpec? color = (text.Fill as SolidFill)?.Color;
        return new TableStylePart(
            text.Bold is null && text.Italic is null && font is null && color is null ? null : new TableCellTextStyle(Switch(text.Bold), Switch(text.Italic), font, color),
            new TableCellStyle(
                new TableBorderStyle(
                    Line(cell.Left), Line(cell.Right), Line(cell.Top), Line(cell.Bottom),
                    Line(Wider(cell.Bottom, cell.Top)), Line(Wider(cell.Right, cell.Left)), null, null),
                new DirectStyledFill(cell.Fill is null or PictureFill ? Fill.None : cell.Fill),
                null));
    }

    /// <summary>Chooses the line of an edge that two cells share: a line wins over none, and the wider line wins.</summary>
    /// <param name="first">The border of the upper or left cell, which wins when both are as wide.</param>
    /// <param name="second">The border of the lower or right cell.</param>
    /// <returns>The border of the edge.</returns>
    internal static LineProperties? Wider(LineProperties? first, LineProperties? second)
    {
        if (IsNone(first))
        {
            return IsNone(second) ? first ?? second : second;
        }

        return IsNone(second) || (first!.Width ?? default) >= (second!.Width ?? default) ? first : second;
    }

    private static bool IsNone(LineProperties? line)
    {
        return line is null || line.Fill is NoFill;
    }

    private static DirectStyledLine Line(LineProperties? line)
    {
        return new DirectStyledLine(line ?? new LineProperties(fill: Fill.None));
    }

    private static OnOffStyle? Switch(bool? value)
    {
        return value switch
        {
            true => OnOffStyle.On,
            false => OnOffStyle.Off,
            null => null,
        };
    }
}
