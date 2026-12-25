// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>The width and the outline state that one <c>x:col</c> gives to the columns <c>FirstColumn</c> to <c>LastColumn</c> (zero-based, inclusive).</summary>
/// <param name="FirstColumn">The first column.</param>
/// <param name="LastColumn">The last column.</param>
/// <param name="Width">The width in characters, or <see langword="null"/> when the element has none.</param>
/// <param name="OutlineLevel">The outline level; 0 when the columns are in no group.</param>
/// <param name="Collapsed">Whether the group next to the columns is collapsed.</param>
internal readonly record struct ColumnLayout(int FirstColumn, int LastColumn, double? Width, int OutlineLevel, bool Collapsed);

/// <summary>The height and the outline state of one row.</summary>
/// <param name="Height">The height in points, or <see langword="null"/> when the row has the default height.</param>
/// <param name="OutlineLevel">The outline level; 0 when the row is in no group.</param>
/// <param name="Collapsed">Whether the group next to the row is collapsed.</param>
internal readonly record struct RowLayout(double? Height, int OutlineLevel, bool Collapsed);

/// <summary>
/// What a worksheet part says about the look of its grid and not about its values (spec 31 SR-IMP-101): sizes, outlines, the drawing and the rich
/// inline strings. The worksheet reader fills it only for a workbook that is opened to be imported (<see cref="WorkbookPackageSource.KeepLayout"/>);
/// the workbook of a chart does not need it and does not pay for it.
/// </summary>
internal sealed class SheetLayout
{
    private readonly Dictionary<long, SharedStringEntry> _inlineStrings = [];

    /// <summary>Gets or sets <c>x:sheetFormatPr@defaultColWidth</c> in characters.</summary>
    internal double? DefaultColumnWidth { get; set; }

    /// <summary>Gets or sets <c>x:sheetFormatPr@baseColWidth</c> in characters.</summary>
    internal int BaseColumnWidth { get; set; } = 8;

    /// <summary>Gets or sets <c>x:sheetFormatPr@defaultRowHeight</c> in points.</summary>
    internal double? DefaultRowHeight { get; set; }

    /// <summary>Gets or sets <c>x:sheetFormatPr@zeroHeight</c>: the rows that the part does not list are hidden.</summary>
    internal bool HidesUnlistedRows { get; set; }

    /// <summary>Gets the columns in document order.</summary>
    internal List<ColumnLayout> Columns { get; } = [];

    /// <summary>Gets the rows that have a height or an outline state of their own, by zero-based row.</summary>
    internal Dictionary<int, RowLayout> Rows { get; } = [];

    /// <summary>Gets the rows that the part lists, which are kept only when <see cref="HidesUnlistedRows"/> is set.</summary>
    internal HashSet<int> ListedRows { get; } = [];

    /// <summary>Gets or sets the range of <c>x:autoFilter</c>.</summary>
    internal GridRange? FilterRange { get; set; }

    /// <summary>Gets or sets a value that tells whether the part has conditional formats, which the import does not evaluate.</summary>
    internal bool HasConditionalFormatting { get; set; }

    /// <summary>Gets or sets the relationship of the drawing part (<c>x:drawing@r:id</c>).</summary>
    internal string? DrawingRelationshipId { get; set; }

    /// <summary>Keeps the runs of an inline string.</summary>
    internal void AddInlineString(int row, int column, SharedStringEntry entry)
    {
        _inlineStrings[((long)row << 16) | (uint)column] = entry;
    }

    /// <summary>Gets the inline string of a cell, or <see langword="null"/> when it has none with runs.</summary>
    internal SharedStringEntry? FindInlineString(int row, int column)
    {
        return _inlineStrings.GetValueOrDefault(((long)row << 16) | (uint)column);
    }
}
