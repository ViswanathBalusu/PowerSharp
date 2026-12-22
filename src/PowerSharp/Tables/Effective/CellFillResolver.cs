// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Themes;

namespace PowerSharp.Tables.Effective;

/// <summary>
/// What the resolvers of a table read: its style definition, the theme of its page, and the merge areas with their regions. A table in no
/// presentation has no part styles and no theme.
/// </summary>
internal sealed class TableResolution
{
    internal TableResolution(Table table)
    {
        ArgumentNullException.ThrowIfNull(table);
        Table = table;
        Style = TableStyleResolver.Resolve(table);
        Theme = TableStyleResolver.PageOf(table)?.GetEffectiveTheme();
    }

    internal Table Table { get; }

    internal TableStyle? Style { get; }

    internal EffectiveTheme? Theme { get; }

    // The merge area of a grid cell, or the cell itself.
    internal TableRange AreaOf(int row, int column)
    {
        return Table.GetMergeArea(row, column) ?? new TableRange(row, column, 1, 1);
    }

    // A merge area has one set of regions: see RegionClassifier.
    internal IReadOnlyList<TableRegion> RegionsOf(TableRange area)
    {
        return RegionClassifier.Classify(area, Table.Rows.Count, Table.Columns.Count, Table.Options);
    }

    internal EffectiveValue<T> FromStyle<T>(T value, TableRegion? region)
    {
        return new EffectiveValue<T>(value, SourceLevel.ListStyle, Style, region);
    }

    internal static EffectiveValue<T> Default<T>(T value)
    {
        return new EffectiveValue<T>(value, SourceLevel.BuiltInDefault, null);
    }
}

/// <summary>The fills and effects of cells and of the table (spec 13 FR-TBL-082).</summary>
internal static class CellFillResolver
{
    // The area has the direct fill of its origin, else the fill of its regions (FR-TBL-086), else none.
    internal static EffectiveValue<Fill> Cell(TableResolution resolution, TableRange area)
    {
        CellFormat? format = resolution.Table[area.Row, area.Column].FormatOrNull;
        if (format?.Fill is { } declared)
        {
            return new EffectiveValue<Fill>(declared, SourceLevel.Declared, format);
        }

        return Region(resolution, resolution.RegionsOf(area));
    }

    internal static EffectiveValue<Fill> Region(TableResolution resolution, IReadOnlyList<TableRegion> regions)
    {
        return StylePartMerger.Find(resolution.Style, regions, static part => part.Cell?.Fill) is { } found
            ? resolution.FromStyle(TableStyleResolver.ResolveFill(found.Value, resolution.Theme), found.Region)
            : TableResolution.Default<Fill>(Fill.None);
    }

    internal static EffectiveValue<Cell3D?> Cell3D(TableResolution resolution, TableRange area)
    {
        CellFormat? format = resolution.Table[area.Row, area.Column].FormatOrNull;
        if (format?.Cell3D is { } declared)
        {
            return new EffectiveValue<Cell3D?>(declared, SourceLevel.Declared, format);
        }

        return StylePartMerger.Find(resolution.Style, resolution.RegionsOf(area), static part => part.Cell?.Cell3D) is { } found
            ? resolution.FromStyle<Cell3D?>(found.Value, found.Region)
            : TableResolution.Default<Cell3D?>(null);
    }

    // The background of the style (tblBg), which is painted first.
    internal static EffectiveValue<Fill> StyleBackground(TableResolution resolution)
    {
        return resolution.Style?.Background?.Fill is { } fill
            ? resolution.FromStyle(TableStyleResolver.ResolveFill(fill, resolution.Theme), null)
            : TableResolution.Default<Fill>(Fill.None);
    }

    // What shows beneath the cells: the fill of a:tblPr, which is painted over the style's background, unless it paints nothing.
    internal static EffectiveValue<Fill> Background(TableResolution resolution)
    {
        EffectiveValue<Fill> style = StyleBackground(resolution);
        Fill? declared = resolution.Table.Background;
        return declared is null || (declared is NoFill && style.Value is not NoFill)
            ? style
            : new EffectiveValue<Fill>(declared, SourceLevel.Declared, resolution.Table);
    }

    internal static EffectiveValue<EffectProperties> Effects(TableResolution resolution)
    {
        if (resolution.Table.Effects is { } declared)
        {
            return new EffectiveValue<EffectProperties>(declared, SourceLevel.Declared, resolution.Table);
        }

        return resolution.Style?.Background?.Effect is { } effect
            ? resolution.FromStyle(TableStyleResolver.ResolveEffects(effect, resolution.Theme), null)
            : TableResolution.Default<EffectProperties>(EffectList.Empty);
    }
}
