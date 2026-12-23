// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Tables.Effective;

namespace PowerSharp.Tables;

/// <summary>
/// The text properties that the table style gives a cell or region (spec 13 section 6.5). A null value is not declared by the style. Theme
/// fonts are references such as <c>+mn-lt</c>; colors are unresolved.
/// </summary>
/// <remarks>What <c>a:tcPr</c> of a cell and the <c>a:tblStyle</c> of the table give (ECMA-376 Part 1).</remarks>
public sealed record EffectiveTableTextStyle
{
    internal EffectiveTableTextStyle()
    {
    }

    /// <summary>Gets whether the text is bold.</summary>
    public EffectiveValue<bool?> Bold { get; internal init; }

    /// <summary>Gets whether the text is italic.</summary>
    public EffectiveValue<bool?> Italic { get; internal init; }

    /// <summary>Gets the Latin font.</summary>
    public EffectiveValue<TextFont?> Latin { get; internal init; }

    /// <summary>Gets the East Asian font.</summary>
    public EffectiveValue<TextFont?> EastAsian { get; internal init; }

    /// <summary>Gets the complex script font.</summary>
    public EffectiveValue<TextFont?> ComplexScript { get; internal init; }

    /// <summary>Gets the text color.</summary>
    public EffectiveValue<ColorSpec?> Color { get; internal init; }
}

/// <summary>
/// The formatting of one grid cell as it is shown (FR-TBL-080 to FR-TBL-086): direct values first, then the table style, then defaults. In a
/// merge area every cell has the fill, box and text of the origin; borders are of the grid cell, and edges inside the area have none. A null
/// border is no border.
/// </summary>
/// <remarks>What <c>a:tcPr</c> of a cell and the <c>a:tblStyle</c> of the table give (ECMA-376 Part 1).</remarks>
public sealed record EffectiveCellFormat
{
    internal EffectiveCellFormat()
    {
    }

    /// <summary>Gets the fill; no fill when nothing defines one.</summary>
    public EffectiveValue<Fill> Fill { get; internal init; }

    /// <summary>Gets the left border.</summary>
    public EffectiveValue<LineProperties?> BorderLeft { get; internal init; }

    /// <summary>Gets the right border.</summary>
    public EffectiveValue<LineProperties?> BorderRight { get; internal init; }

    /// <summary>Gets the top border.</summary>
    public EffectiveValue<LineProperties?> BorderTop { get; internal init; }

    /// <summary>Gets the bottom border.</summary>
    public EffectiveValue<LineProperties?> BorderBottom { get; internal init; }

    /// <summary>Gets the diagonal from the top left corner; only the origin of a merge area has it.</summary>
    public EffectiveValue<LineProperties?> BorderDiagonalDown { get; internal init; }

    /// <summary>Gets the diagonal from the bottom left corner; only the origin of a merge area has it.</summary>
    public EffectiveValue<LineProperties?> BorderDiagonalUp { get; internal init; }

    /// <summary>Gets the left margin.</summary>
    public EffectiveValue<Length> MarginLeft { get; internal init; }

    /// <summary>Gets the right margin.</summary>
    public EffectiveValue<Length> MarginRight { get; internal init; }

    /// <summary>Gets the top margin.</summary>
    public EffectiveValue<Length> MarginTop { get; internal init; }

    /// <summary>Gets the bottom margin.</summary>
    public EffectiveValue<Length> MarginBottom { get; internal init; }

    /// <summary>Gets the vertical position of the text.</summary>
    public EffectiveValue<TextAnchor> Anchor { get; internal init; }

    /// <summary>Gets whether the text block is centred across the other axis.</summary>
    public EffectiveValue<bool> AnchorCenter { get; internal init; }

    /// <summary>Gets the direction of the text.</summary>
    public EffectiveValue<VerticalTextKind> Vertical { get; internal init; }

    /// <summary>Gets whether wide text is clipped.</summary>
    public EffectiveValue<TextHorizontalOverflow> HorizontalOverflow { get; internal init; }

    /// <summary>Gets the 3D cell properties, or null for none.</summary>
    public EffectiveValue<Cell3D?> Cell3D { get; internal init; }

    /// <summary>Gets the text properties of the table style.</summary>
    public EffectiveTableTextStyle Text { get; internal init; } = null!;

    /// <summary>Gets the style regions of the cell, from the lowest to the highest precedence.</summary>
    public IReadOnlyList<TableRegion> Regions { get; internal init; } = [];
}

/// <summary>
/// What the table style gives a region, over its whole-table part (FR-TBL-087). Direct formatting of cells is not included.
/// </summary>
/// <remarks>What <c>a:tcPr</c> of a cell and the <c>a:tblStyle</c> of the table give (ECMA-376 Part 1).</remarks>
public sealed record EffectiveRegionFormat
{
    internal EffectiveRegionFormat()
    {
    }

    /// <summary>Gets the region.</summary>
    public TableRegion Region { get; internal init; }

    /// <summary>Gets the fill; no fill when the style defines none.</summary>
    public EffectiveValue<Fill> Fill { get; internal init; }

    /// <summary>Gets the lines of the region, with references to the theme resolved.</summary>
    public TableBorderStyle Borders { get; internal init; } = null!;

    /// <summary>Gets the text properties.</summary>
    public EffectiveTableTextStyle Text { get; internal init; } = null!;
}

/// <summary>The formatting of the table itself, beneath all cells (FR-TBL-082).</summary>
/// <remarks>What <c>a:tcPr</c> of a cell and the <c>a:tblStyle</c> of the table give (ECMA-376 Part 1).</remarks>
public sealed record EffectiveTableFormat
{
    internal EffectiveTableFormat()
    {
    }

    /// <summary>Gets the fill of <c>a:tblPr</c>, or the background of the style where the table declares none that paints.</summary>
    public EffectiveValue<Fill> Background { get; internal init; }

    /// <summary>Gets the background of the table style, which is painted first.</summary>
    public EffectiveValue<Fill> StyleBackground { get; internal init; }

    /// <summary>Gets the effects of the table as one layer.</summary>
    public EffectiveValue<EffectProperties> Effects { get; internal init; }
}

public sealed partial class Table
{
    /// <summary>Returns the effective formatting of a grid cell as an immutable snapshot.</summary>
    /// <param name="row">The row, from 0.</param>
    /// <param name="column">The column, from 0.</param>
    /// <returns>The formatting.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The cell is not in the grid.</exception>
    public EffectiveCellFormat GetEffectiveCellFormat(int row, int column)
    {
        _ = this[row, column];
        return TableFormatCache.Of(this).Cell(row, column);
    }

    /// <summary>Returns what the table style gives a region, as an immutable snapshot.</summary>
    /// <param name="region">The region.</param>
    /// <param name="index">The row or column of a row or column region; 0 for the others. The style gives every one the same formatting.</param>
    /// <returns>The formatting.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The region is not defined, or the index is outside the grid.</exception>
    public EffectiveRegionFormat GetEffectiveRegionFormat(TableRegion region, int index = 0)
    {
        ModelProperty.ThrowIfUndefined(region, nameof(region));
        int count = region switch
        {
            TableRegion.Band1Horizontal or TableRegion.Band2Horizontal or TableRegion.FirstRow or TableRegion.LastRow => Rows.Count,
            TableRegion.Band1Vertical or TableRegion.Band2Vertical or TableRegion.FirstColumn or TableRegion.LastColumn => Columns.Count,
            _ => 1,
        };
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Math.Max(count, 1));
        return TableFormatCache.Of(this).Region(region);
    }

    /// <summary>Returns the effective background and effects of the table as an immutable snapshot.</summary>
    /// <returns>The formatting.</returns>
    public EffectiveTableFormat GetEffectiveTableFormat()
    {
        return TableFormatCache.Of(this).Table();
    }
}
