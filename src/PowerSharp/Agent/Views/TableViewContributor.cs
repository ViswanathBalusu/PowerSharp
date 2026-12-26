// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Formatting;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>The table fields of a DeckView (spec 13 section 12.1, FR-TBL-430, FR-TBL-431), on the node of the table frame.</summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>
/// Content: <c>table</c> {<c>rows</c>, <c>columns</c>, <c>header</c>, <c>cells</c>, <c>merges</c>}. <c>cells</c> has one array per row with the agent text of each
/// cell and <c>null</c> for the cells that a merged area covers, so the item [r][c] is the cell with the ref <c>…/cell:r{r}c{c}</c>; <c>merges</c>
/// [{<c>row</c>, <c>column</c>, <c>rowSpan</c>, <c>columnSpan</c>}] is left out without merged areas. A token budget
/// keeps the first rows that fit and marks the node truncated; <c>rows</c> stays the number of rows of the table (FR-TBL-432).
/// </description></item>
/// <item><description>
/// Layout: <c>tableLayout</c> {<c>columnWidths</c>, <c>rowHeights</c>, <c>width</c>, <c>height</c>} in EMU. The heights are the declared ones, as no layout provider
/// takes part in a description yet (T38.12.07); for the same reason there are no overflow flags (FR-AIX-213).
/// </description></item>
/// <item><description>
/// Style: <c>tableStyle</c> {<c>name</c>, <c>id</c>, <c>inline</c>, <c>options</c>, <c>regions</c>, <c>directCells</c>}: the options that are on, the fill that the style gives
/// each region that the table shows, and the cells with a fill or borders of their own.
/// </description></item>
/// <item><description>
/// Full: <c>tableDetails</c> {<c>definition</c>, <c>columnIds</c>, <c>rowIds</c>, <c>cell3D</c>}: which regions an inline or custom style defines, the identifiers of columns
/// and rows, and the cells with 3D formatting. Content kept as read is in the field <c>preserved</c> of the frame (<see cref="FullContributor"/>).
/// </description></item>
/// </list>
/// </remarks>
internal sealed class TableViewContributor : DeckViewContributor<Table>
{
    private static readonly DeckViewField s_table = new("table", DetailLevel.Content, DeckViewFieldKind.DocumentText);
    private static readonly DeckViewField s_layout = new("tableLayout", DetailLevel.Layout);
    private static readonly DeckViewField s_style = new("tableStyle", DetailLevel.Style, DeckViewFieldKind.DocumentText);
    private static readonly DeckViewField s_details = new("tableDetails", DetailLevel.Full, DeckViewFieldKind.DocumentText);

    private TableViewContributor()
    {
    }

    internal static IDeckViewContributor[] All { get; } = [new TableViewContributor()];

    /// <inheritdoc/>
    public override IReadOnlyList<DeckViewField> Fields { get; } = [s_table, s_layout, s_style, s_details];

    /// <inheritdoc/>
    protected override void ContributeCore(Table node, DeckViewNodeBuilder builder)
    {
        if (builder.Includes(s_table))
        {
            _ = builder.Set(s_table, Content(node));
        }

        if (builder.Includes(s_layout))
        {
            _ = builder.Set(s_layout, Layout(node, builder.Options.Layout));
        }

        if (builder.Includes(s_style) && LayoutContributor.PageOf(node) is { } page)
        {
            _ = builder.Set(s_style, Style(node, ColorScope.Of(page.GetEffectiveTheme(), builder)));
        }

        if (builder.Includes(s_details) && Details(node) is { } details)
        {
            _ = builder.Set(s_details, details);
        }
    }

    /// <summary>Counts the rows that the table field of a node lists; 0 for a node without one.</summary>
    internal static int RowsOf(DeckViewNode node)
    {
        return node.TryGetField(s_table.Name, out DeckViewValue? table) ? table.AsObject()["cells"].AsArray().Count : ChartViewBuilder.PointsOf(node);
    }

    /// <summary>
    /// Makes a node whose table lists only the first rows, and the merged areas that start in them (FR-TBL-432). <c>rows</c> keeps the number of rows of the table.
    /// </summary>
    internal static DeckViewNode WithRows(DeckViewNode node, int count)
    {
        if (!node.TryGetField(s_table.Name, out _))
        {
            return ChartViewBuilder.WithPoints(node, count);
        }

        var fields = new List<KeyValuePair<DeckViewField, DeckViewValue>>(node.Fields.Count);
        foreach ((DeckViewField field, DeckViewValue value) in node.Fields)
        {
            fields.Add(new(field, ReferenceEquals(field, s_table) ? FirstRows(value.AsObject(), count) : value));
        }

        return new DeckViewNode(node.Ref, [.. fields]);
    }

    private static DeckViewValue FirstRows(DeckViewObject table, int count)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>(table.Members.Count);
        foreach ((string name, DeckViewValue value) in table.Members)
        {
            switch (name)
            {
                case "cells":
                    members.Add(new(name, DeckViewValue.FromArray(value.AsArray().Take(count))));
                    break;
                case "merges":
                    AddList(members, name, [.. value.AsArray().Where(merge => merge.AsObject()["row"].AsInteger() < count)]);
                    break;
                default:
                    members.Add(new(name, value));
                    break;
            }
        }

        return Object(members);
    }

    private static DeckViewValue Content(Table table)
    {
        var rows = new List<DeckViewValue>(table.Rows.Count);
        var merges = new List<DeckViewValue>();
        foreach (TableRow row in table.Rows)
        {
            var cells = new List<DeckViewValue>(row.Cells.Count);
            foreach (TableCell cell in row.Cells)
            {
                bool covered = cell.IsHorizontalContinuation || cell.IsVerticalContinuation;
                cells.Add(covered ? DeckViewValue.Null : DeckViewValue.FromText(cell.TextBody is { } body ? AgentText.GetText(body) : string.Empty));
                if (cell.IsMergeOrigin)
                {
                    merges.Add(Object(
                    [
                        new("row", DeckViewValue.FromInteger(row.Index)),
                        new("column", DeckViewValue.FromInteger(cell.ColumnIndex)),
                        new("rowSpan", DeckViewValue.FromInteger(cell.RowSpan)),
                        new("columnSpan", DeckViewValue.FromInteger(cell.ColumnSpan)),
                    ]));
                }
            }

            rows.Add(DeckViewValue.FromArray(cells));
        }

        List<KeyValuePair<string, DeckViewValue>> members =
        [
            new("rows", DeckViewValue.FromInteger(table.Rows.Count)),
            new("columns", DeckViewValue.FromInteger(table.Columns.Count)),
            new("header", DeckViewValue.FromBoolean(table.Options.FirstRow)),
            new("cells", DeckViewValue.FromArray(rows)),
        ];
        AddList(members, "merges", merges);
        return Object(members);
    }

    private static DeckViewValue Layout(Table table, ILayoutProvider? provider)
    {
        long width = 0;
        long height = 0;
        var widths = new List<DeckViewValue>(table.Columns.Count);
        foreach (TableColumn column in table.Columns)
        {
            widths.Add(DeckViewValue.FromInteger(column.Width.Emu));
            width += column.Width.Emu;
        }

        var heights = new List<DeckViewValue>(table.Rows.Count);
        foreach (TableRow row in table.Rows)
        {
            heights.Add(DeckViewValue.FromInteger(row.Height.Emu));
            height += row.Height.Emu;
        }

        List<KeyValuePair<string, DeckViewValue>> members =
        [
            new("columnWidths", DeckViewValue.FromArray(widths)),
            new("rowHeights", DeckViewValue.FromArray(heights)),
            new("width", DeckViewValue.FromInteger(width)),
            new("height", DeckViewValue.FromInteger(height)),
        ];

        // The cells whose text does not fit, which only a layout engine knows (FR-AIX-213).
        if (provider is not null)
        {
            var overflow = new List<DeckViewValue>();
            var places = new Dictionary<ElementRef, TableCell>();
            foreach (TableRow row in table.Rows)
            {
                foreach (TableCell cell in row.Cells)
                {
                    if (ElementRef.TryOf(cell, out ElementRef? place))
                    {
                        places[place] = cell;
                    }
                }
            }

            foreach (ElementMeasurement part in provider.MeasureParts(table, CancellationToken.None))
            {
                if (part.Text is { OverflowPoints: > 0.5 } text && places.TryGetValue(part.Ref, out TableCell? cell))
                {
                    List<KeyValuePair<string, DeckViewValue>> at = Place(cell);
                    at.Add(new("overflowPt", DeckViewValue.FromNumber(Math.Round(text.OverflowPoints, 1, MidpointRounding.ToEven))));
                    overflow.Add(Object(at));
                }
            }

            members.Add(new("overflow", DeckViewValue.FromArray(overflow)));
        }

        return Object(members);
    }

    private static DeckViewValue Style(Table table, ColorScope theme)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>(6);
        TableStyle? style = TableStyleResolver.Resolve(table);
        Guid? id = table.Style switch
        {
            BuiltInTableStyleReference builtIn => BuiltInTableStyleIds.IdOf(builtIn.Style),
            TableStyleIdReference reference => reference.StyleId,
            InlineTableStyleReference inline => inline.Style.StyleId,
            _ => null,
        };
        if (style?.Name is { Length: > 0 } name)
        {
            members.Add(new("name", DeckViewValue.FromText(name)));
        }
        else if (id is null)
        {
            members.Add(new("name", DeckViewValue.FromToken("none")));
        }

        if (id is { } known)
        {
            members.Add(new("id", DeckViewValue.FromToken(known.ToString("B", CultureInfo.InvariantCulture).ToUpperInvariant())));
        }

        if (table.Style is InlineTableStyleReference)
        {
            members.Add(new("inline", DeckViewValue.FromBoolean(true)));
        }

        TableOptions options = table.Options;
        members.Add(new("options", DeckViewValue.FromArray(OptionTokens(options))));
        if (style is not null)
        {
            var regions = new List<KeyValuePair<string, DeckViewValue>>();
            foreach (TableRegion region in Enum.GetValues<TableRegion>())
            {
                if (Shows(options, region) && style[region]?.Cell?.Fill is not null)
                {
                    regions.Add(new(RegionToken(region), Object(StyleContributor.FillMembers(table.GetEffectiveRegionFormat(region).Fill.Value, theme))));
                }
            }

            if (regions.Count > 0)
            {
                members.Add(new("regions", Object(regions)));
            }
        }

        var direct = new List<DeckViewValue>();
        foreach (TableRow row in table.Rows)
        {
            foreach (TableCell cell in row.Cells)
            {
                if (cell.FormatOrNull is { } format && DirectCell(cell, format, theme) is { } described)
                {
                    direct.Add(described);
                }
            }
        }

        AddList(members, "directCells", direct);
        return Object(members);
    }

    private static DeckViewValue? DirectCell(TableCell cell, CellFormat format, ColorScope theme)
    {
        (string Name, LineProperties? Line)[] borders =
        [
            ("left", format.BorderLeft), ("right", format.BorderRight), ("top", format.BorderTop), ("bottom", format.BorderBottom),
            ("diagonalDown", format.BorderDiagonalDown), ("diagonalUp", format.BorderDiagonalUp),
        ];
        var lines = new List<KeyValuePair<string, DeckViewValue>>(borders.Length);
        foreach ((string name, LineProperties? line) in borders)
        {
            if (line is not null)
            {
                List<KeyValuePair<string, DeckViewValue>> members = line.Fill is { } lineFill ? StyleContributor.FillMembers(lineFill, theme) : [];
                if (line.Width is { } width)
                {
                    members.Add(new("width", DeckViewValue.FromNumber(width.ToPoints())));
                }

                lines.Add(new(name, Object(members)));
            }
        }

        if (format.Fill is null && lines.Count == 0)
        {
            return null;
        }

        List<KeyValuePair<string, DeckViewValue>> result = Place(cell);
        if (format.Fill is { } fill)
        {
            result.Add(new("fill", Object(StyleContributor.FillMembers(fill, theme))));
        }

        if (lines.Count > 0)
        {
            result.Add(new("borders", Object(lines)));
        }

        return Object(result);
    }

    private static DeckViewValue? Details(Table table)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>(4);
        TableStyle? style = TableStyleResolver.Resolve(table);
        if (style is not null && (style.BuiltIn is null || table.Style is InlineTableStyleReference))
        {
            var defined = new List<DeckViewValue>();
            foreach (TableRegion region in Enum.GetValues<TableRegion>())
            {
                if (style[region] is not null)
                {
                    defined.Add(DeckViewValue.FromToken(RegionToken(region)));
                }
            }

            members.Add(new("definition", Object(
            [
                new("name", DeckViewValue.FromText(style.Name)),
                new("regions", DeckViewValue.FromArray(defined)),
                new("background", DeckViewValue.FromBoolean(style.Background is not null)),
            ])));
        }

        var ids = new List<DeckViewValue>(table.Columns.Count);
        bool any = false;
        foreach (TableColumn column in table.Columns)
        {
            any |= column.ColumnId is not null;
            ids.Add(column.ColumnId is { } id ? DeckViewValue.FromInteger(id) : DeckViewValue.Null);
        }

        if (any)
        {
            members.Add(new("columnIds", DeckViewValue.FromArray(ids)));
        }

        ids = new List<DeckViewValue>(table.Rows.Count);
        any = false;
        var solid = new List<DeckViewValue>();
        foreach (TableRow row in table.Rows)
        {
            any |= row.RowId is not null;
            ids.Add(row.RowId is { } id ? DeckViewValue.FromInteger(id) : DeckViewValue.Null);
            foreach (TableCell cell in row.Cells)
            {
                if (cell.FormatOrNull?.Cell3D is not { } shape)
                {
                    continue;
                }

                List<KeyValuePair<string, DeckViewValue>> described = Place(cell);
                described.Add(new("bevel", DeckViewValue.FromBoolean(shape.Bevel is not null)));
                described.Add(new("light", DeckViewValue.FromBoolean(shape.LightRig is not null)));
                if (shape.Material is { } material)
                {
                    described.Add(new("material", TextStyleViewBuilder.TokenOf(material)));
                }

                solid.Add(Object(described));
            }
        }

        if (any)
        {
            members.Add(new("rowIds", DeckViewValue.FromArray(ids)));
        }

        AddList(members, "cell3D", solid);
        return members.Count == 0 ? null : Object(members);
    }

    private static List<KeyValuePair<string, DeckViewValue>> Place(TableCell cell)
    {
        return [new("row", DeckViewValue.FromInteger(cell.RowIndex)), new("column", DeckViewValue.FromInteger(cell.ColumnIndex))];
    }

    private static List<DeckViewValue> OptionTokens(TableOptions options)
    {
        (string Name, bool On)[] all =
        [
            ("firstRow", options.FirstRow), ("firstColumn", options.FirstColumn), ("lastRow", options.LastRow), ("lastColumn", options.LastColumn),
            ("bandedRows", options.BandedRows), ("bandedColumns", options.BandedColumns), ("rightToLeft", options.RightToLeft),
        ];
        var on = new List<DeckViewValue>(all.Length);
        foreach ((string name, bool set) in all)
        {
            if (set)
            {
                on.Add(DeckViewValue.FromToken(name));
            }
        }

        return on;
    }

    // A region of the style is on the slide only when the option that shows it is on; a corner needs its row and its column.
    private static bool Shows(TableOptions options, TableRegion region)
    {
        return region switch
        {
            TableRegion.Band1Horizontal or TableRegion.Band2Horizontal => options.BandedRows,
            TableRegion.Band1Vertical or TableRegion.Band2Vertical => options.BandedColumns,
            TableRegion.FirstRow => options.FirstRow,
            TableRegion.LastRow => options.LastRow,
            TableRegion.FirstColumn => options.FirstColumn,
            TableRegion.LastColumn => options.LastColumn,
            TableRegion.NorthWestCell => options.FirstRow && options.FirstColumn,
            TableRegion.NorthEastCell => options.FirstRow && options.LastColumn,
            TableRegion.SouthWestCell => options.LastRow && options.FirstColumn,
            TableRegion.SouthEastCell => options.LastRow && options.LastColumn,
            _ => true,
        };
    }

    private static string RegionToken(TableRegion region)
    {
        string name = region.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static DeckViewValue Object(List<KeyValuePair<string, DeckViewValue>> members)
    {
        return DeckViewValue.FromObject(new DeckViewObject(members));
    }

    private static void AddList(List<KeyValuePair<string, DeckViewValue>> members, string name, List<DeckViewValue> items)
    {
        if (items.Count > 0)
        {
            members.Add(new(name, DeckViewValue.FromArray(items)));
        }
    }
}
