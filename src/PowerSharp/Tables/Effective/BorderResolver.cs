// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formatting;

namespace PowerSharp.Tables.Effective;

internal enum CellEdge
{
    Left,
    Top,
    Right,
    Bottom,
}

/// <summary>
/// The borders of grid cells (spec 13 section 6.4, FR-TBL-083, FR-TBL-086). A merge area is one box for its style: one set of regions for the
/// whole area, with the area's sides deciding whether a part's outer or inside line applies, as PowerPoint 16.0 does. A declaration on a grid cell of the
/// area counts for the segment along that cell. Interior edges of an area have no border.
/// </summary>
internal static class BorderResolver
{
    internal static EffectiveValue<LineProperties?> Edge(TableResolution resolution, int row, int column, CellEdge edge)
    {
        TableRange area = resolution.AreaOf(row, column);
        bool interior = edge switch
        {
            CellEdge.Left => column > area.Column,
            CellEdge.Top => row > area.Row,
            CellEdge.Right => column < area.LastColumn,
            _ => row < area.LastRow,
        };
        if (interior)
        {
            return TableResolution.Default<LineProperties?>(null);
        }

        bool before = edge is CellEdge.Left or CellEdge.Top;
        int otherRow = row + (edge == CellEdge.Top ? -1 : edge == CellEdge.Bottom ? 1 : 0);
        int otherColumn = column + (edge == CellEdge.Left ? -1 : edge == CellEdge.Right ? 1 : 0);
        CellEdge opposite = Opposite(edge);
        if (otherRow < 0 || otherColumn < 0 || otherRow >= resolution.Table.Rows.Count || otherColumn >= resolution.Table.Columns.Count)
        {
            return Declared(resolution, row, column, edge) ?? Style(resolution, area, edge)?.Value ?? TableResolution.Default<LineProperties?>(null);
        }

        // A shared edge: B is the cell below or right of it, A the one above or left.
        (int bRow, int bColumn, CellEdge bEdge) = before ? (row, column, edge) : (otherRow, otherColumn, opposite);
        (int aRow, int aColumn, CellEdge aEdge) = before ? (otherRow, otherColumn, opposite) : (row, column, edge);
        if ((Declared(resolution, bRow, bColumn, bEdge) ?? Declared(resolution, aRow, aColumn, aEdge)) is { } declared)
        {
            return declared;
        }

        (EffectiveValue<LineProperties?> Value, int Rank)? a = Style(resolution, resolution.AreaOf(aRow, aColumn), aEdge);
        (EffectiveValue<LineProperties?> Value, int Rank)? b = Style(resolution, resolution.AreaOf(bRow, bColumn), bEdge);
        (EffectiveValue<LineProperties?> Value, int Rank)? winner = a is { } left && (b is not { } right || left.Rank > right.Rank) ? a : b;
        return winner?.Value ?? TableResolution.Default<LineProperties?>(null);
    }

    // The diagonals of an area come from its origin and span the area; the other grid cells have none.
    internal static EffectiveValue<LineProperties?> Diagonal(TableResolution resolution, int row, int column, bool down)
    {
        TableRange area = resolution.AreaOf(row, column);
        if (row != area.Row || column != area.Column)
        {
            return TableResolution.Default<LineProperties?>(null);
        }

        CellFormat? format = resolution.Table[row, column].FormatOrNull;
        if ((down ? format?.BorderDiagonalDown : format?.BorderDiagonalUp) is { } declared)
        {
            return new EffectiveValue<LineProperties?>(Visible(declared), SourceLevel.Declared, format);
        }

        return StylePartMerger.Find(
            resolution.Style,
            resolution.RegionsOf(area),
            part => down ? part.Cell?.Borders?.DiagonalDown : part.Cell?.Borders?.DiagonalUp) is { } found
            ? resolution.FromStyle(Visible(TableStyleResolver.ResolveLine(found.Value, resolution.Theme)), found.Region)
            : TableResolution.Default<LineProperties?>(null);
    }

    private static CellEdge Opposite(CellEdge edge)
    {
        return edge switch
        {
            CellEdge.Left => CellEdge.Right,
            CellEdge.Top => CellEdge.Bottom,
            CellEdge.Right => CellEdge.Left,
            _ => CellEdge.Top,
        };
    }

    // A line without a fill means no border on that edge.
    private static LineProperties? Visible(LineProperties? line)
    {
        return line?.Fill is null or NoFill ? null : line;
    }

    private static EffectiveValue<LineProperties?>? Declared(TableResolution resolution, int row, int column, CellEdge edge)
    {
        CellFormat? format = resolution.Table[row, column].FormatOrNull;
        LineProperties? line = edge switch
        {
            CellEdge.Left => format?.BorderLeft,
            CellEdge.Top => format?.BorderTop,
            CellEdge.Right => format?.BorderRight,
            _ => format?.BorderBottom,
        };
        return line is null ? null : new EffectiveValue<LineProperties?>(Visible(line), SourceLevel.Declared, format);
    }

    // The line of the highest region of the area that defines this side, with the precedence of that region.
    private static (EffectiveValue<LineProperties?> Value, int Rank)? Style(TableResolution resolution, TableRange area, CellEdge edge)
    {
        if (resolution.Style is not { } style)
        {
            return null;
        }

        IReadOnlyList<TableRegion> regions = resolution.RegionsOf(area);
        for (int i = regions.Count - 1; i >= 0; i--)
        {
            TableRegion region = regions[i];
            if (style[region]?.Cell?.Borders is not { } borders)
            {
                continue;
            }

            bool outer = IsRegionBoundary(resolution.Table, region, area, edge);
            StyledLine? line = edge switch
            {
                CellEdge.Left => outer ? borders.Left : borders.InsideVertical,
                CellEdge.Right => outer ? borders.Right : borders.InsideVertical,
                CellEdge.Top => outer ? borders.Top : borders.InsideHorizontal,
                _ => outer ? borders.Bottom : borders.InsideHorizontal,
            };
            if (line is not null)
            {
                return (resolution.FromStyle(Visible(TableStyleResolver.ResolveLine(line, resolution.Theme)), region), StylePartMerger.Rank(region));
            }
        }

        return null;
    }

    // Whether the side of an area lies on the boundary of the rectangle of one of its regions.
    private static bool IsRegionBoundary(Table table, TableRegion region, TableRange area, CellEdge edge)
    {
        bool tableSide = edge switch
        {
            CellEdge.Left => area.Column == 0,
            CellEdge.Top => area.Row == 0,
            CellEdge.Right => area.LastColumn == table.Columns.Count - 1,
            _ => area.LastRow == table.Rows.Count - 1,
        };
        bool horizontal = edge is CellEdge.Top or CellEdge.Bottom;
        return region switch
        {
            TableRegion.WholeTable => tableSide,
            TableRegion.Band1Horizontal or TableRegion.Band2Horizontal or TableRegion.FirstRow or TableRegion.LastRow => horizontal || tableSide,
            TableRegion.Band1Vertical or TableRegion.Band2Vertical or TableRegion.FirstColumn or TableRegion.LastColumn => !horizontal || tableSide,
            _ => true,
        };
    }
}
