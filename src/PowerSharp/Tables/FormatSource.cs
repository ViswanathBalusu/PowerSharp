// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Tables;

/// <summary>Which neighbour a new row or column copies its height or width, cell formatting and text defaults from (spec 13 sections 3.3 and 6.8).</summary>
/// <remarks>The <c>a:tcPr</c> of the cells that are copied (ECMA-376 Part 1).</remarks>
public enum FormatSource
{
    /// <summary>The row above, or the column before, the insertion point; at the start of the table the one after it.</summary>
    Before = 0,

    /// <summary>The row below, or the column after, the insertion point; at the end of the table the one before it.</summary>
    After = 1,

    /// <summary>No neighbour: the default height of 370,840 EMU, the average width of the columns, and no formatting.</summary>
    None = 2,
}
