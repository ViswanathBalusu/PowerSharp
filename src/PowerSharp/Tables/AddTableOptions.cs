// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Primitives;

namespace PowerSharp.Tables;

/// <summary>What <see cref="Shapes.ShapeCollection.AddTable(int, int, Primitives.Geometry.Rect2D?, AddTableOptions?)"/> fits to the content of a new table (spec 13 section 6.10, FR-TBL-153).</summary>
/// <remarks>The <c>a:tbl</c> element of ECMA-376 Part 1.</remarks>
public enum TableFitMode
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>The widths of the columns; the table keeps its width.</summary>
    Columns,

    /// <summary>The sizes of the text, so that the table is not higher than its bounds, or ends at the bottom of the slide when they have no height.</summary>
    ShrinkText,

    /// <summary>The widths, then the sizes of the text.</summary>
    Both,
}

/// <summary>The options of a new table.</summary>
/// <example>
/// <code>
/// Table table = slide.Shapes.Shapes.AddTableFromData(
///     [["Region", "Sales"], ["North", "12"], ["South", "9"]],
///     options: new AddTableOptions { Style = new BuiltInTableStyleReference(BuiltInTableStyle.LightStyle2Accent1) });
/// </code>
/// </example>
/// <remarks>The <c>a:tbl</c> element of ECMA-376 Part 1.</remarks>
public sealed record AddTableOptions
{
    /// <summary>Gets the style, or <see langword="null"/> for the one of new tables of the presentation (<see cref="TableStyleCollection.DefaultStyleId"/>).</summary>
    public TableStyleReference? Style { get; init; }

    /// <summary>Gets the regions of the style that apply; by default the header row and the row bands, as in PowerPoint.</summary>
    public TableOptions Options { get; init; } = new(true, false, false, false, true, false, false);

    /// <summary>Gets the width of each column, or <see langword="null"/> for equal ones. The width of the bounds does not count when it is set.</summary>
    public IReadOnlyList<Length>? ColumnWidths { get; init; }

    /// <summary>Gets what is fitted to the content after the table is filled; it needs <see cref="Layout"/>. The fit is a change of its own after the one that adds the table.</summary>
    public TableFitMode Fit { get; init; }

    /// <summary>Gets the layout services that <see cref="Fit"/> measures with: <c>RenderingLayoutServices.Default</c> of the package <c>PowerSharp.Rendering</c>.</summary>
    public LayoutServices Layout { get; init; } = LayoutServices.None;

    internal static AddTableOptions Default { get; } = new();
}
