// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Tables;

/// <summary>
/// The walk over the cells of a table that hold text, for the code that looks at the text of a page shape by shape (statistics, hyperlinks, translation, slide matching):
/// a table is not an <c>ITextBodyOwner</c>, its cells are (T13.19.01, FR-TXT-009).
/// </summary>
internal static class TableText
{
    /// <summary>
    /// Returns the cells of <paramref name="table"/> that have a text body, row by row from the top and left to right within a row.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="includeContinuations">
    /// <see langword="true"/> to include the continuation cells of merged areas, whose text the area does not show (FR-TBL-029): the walks that must reach every node of the model, such as
    /// the hyperlink walks, ask for them; the walks over what a reader sees leave them out.
    /// </param>
    /// <returns>The cells; enumeration is lazy and the table must not change while it runs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="table"/> is <see langword="null"/>.</exception>
    internal static IEnumerable<TableCell> CellsWithText(Table table, bool includeContinuations)
    {
        ArgumentNullException.ThrowIfNull(table);
        foreach (TableRow row in table.Rows)
        {
            foreach (TableCell cell in row.CellList)
            {
                if (cell.TextBody is not null && (includeContinuations || !cell.MergeState.IsContinuation))
                {
                    yield return cell;
                }
            }
        }
    }
}
