// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// Code outside the workbook that keeps reference text into it and must follow its structural edits and worksheet renames (spec 16 FR-CHM-277,
/// FR-CHM-278, section 6.11.10): above all the owning chart, whose <c>c:f</c> and <c>cx:f</c> references move with the cells they address. The
/// interface lets the workbook reach those references without the <c>PowerSharp.Spreadsheet</c> namespace naming anything of
/// <c>PowerSharp.Charts</c> (IR-CHM-003).
/// </summary>
/// <remarks>
/// <para>
/// A holder registers with <see cref="ChartWorkbook.AddReferenceHolder(IWorkbookReferenceHolder)"/>. After rows or columns were inserted or deleted,
/// or a worksheet was renamed, the workbook calls <see cref="RewriteReferences(ReferenceRewriter)"/> once on every holder, after it rewrote its own
/// formulas and names and before it tells its change listeners. The holder passes each of its reference texts through
/// <see cref="ReferenceRewriter.RewriteChartReference(string)"/> (chart references, in which a reference without a worksheet addresses the first
/// worksheet) or <see cref="ReferenceRewriter.RewriteFormula(string, Worksheet?)"/>, stores the texts that changed and marks what depends on them,
/// such as the caches of the chart. A holder must not edit the workbook from the call.
/// </para>
/// </remarks>
internal interface IWorkbookReferenceHolder
{
    /// <summary>Rewrites the reference texts that the holder keeps.</summary>
    /// <param name="rewriter">The rewriter of the edit; its texts are unchanged (the same instance) when the edit does not touch them.</param>
    void RewriteReferences(ReferenceRewriter rewriter);
}

/// <summary>One structural edit of a worksheet: rows or columns inserted or deleted (spec 16 FR-CHM-278).</summary>
/// <param name="IsColumns"><see langword="true"/> for columns, <see langword="false"/> for rows.</param>
/// <param name="Index">The zero-based first row or column inserted or deleted.</param>
/// <param name="Count">The number of rows or columns, at least 1.</param>
/// <param name="IsInsert"><see langword="true"/> for an insertion, <see langword="false"/> for a deletion.</param>
internal readonly record struct WorksheetStructureEdit(bool IsColumns, int Index, int Count, bool IsInsert)
{
    /// <summary>Gets the number of rows or columns of the grid along the axis of the edit.</summary>
    internal int Limit => IsColumns ? SpreadsheetGrid.MaxColumns : SpreadsheetGrid.MaxRows;

    /// <summary>
    /// Gets where a row or column of the axis is after the edit: rows and columns before <see cref="Index"/> stay, those after it move by
    /// <see cref="Count"/>; a deleted one, or one that an insertion pushes past the edge of the grid, is gone.
    /// </summary>
    /// <param name="index">The zero-based row or column before the edit.</param>
    /// <returns>The zero-based row or column after the edit, or -1 when it is gone.</returns>
    internal int Map(int index)
    {
        if (index < Index)
        {
            return index;
        }

        if (IsInsert)
        {
            long moved = (long)index + Count;
            return moved < Limit ? (int)moved : -1;
        }

        return index < Index + Count ? -1 : index - Count;
    }

    /// <summary>
    /// Moves a span of rows or columns of the axis as Excel moves a range (FR-CHM-278): a span after the edit moves; an insertion inside the span
    /// (after its first row or column, up to its last) widens it; a deletion that removes rows or columns at an edge or inside narrows it; a span
    /// that the deletion removes whole is gone. A span that an insertion pushes past the edge of the grid keeps the last row or column of the
    /// grid as its end, and is gone when its start leaves the grid.
    /// </summary>
    /// <param name="first">The first row or column, not after <paramref name="last"/>; receives the new one.</param>
    /// <param name="last">The last row or column; receives the new one.</param>
    /// <returns><see langword="false"/> when the span is gone.</returns>
    internal bool TryMapSpan(ref int first, ref int last)
    {
        if (last < Index)
        {
            return true;
        }

        if (IsInsert)
        {
            if (first >= Index)
            {
                long movedFirst = (long)first + Count;
                if (movedFirst >= Limit)
                {
                    return false;
                }

                first = (int)movedFirst;
            }

            last = (int)Math.Min((long)last + Count, Limit - 1);
            return true;
        }

        int end = Index + Count - 1;
        if (first > end)
        {
            first -= Count;
            last -= Count;
            return true;
        }

        if (first >= Index && last <= end)
        {
            return false;
        }

        first = first < Index ? first : Index;
        last = last > end ? last - Count : Index - 1;
        return true;
    }

    /// <summary>Moves a rectangle of the grid: its rows by a row edit, its columns by a column edit.</summary>
    /// <param name="range">The rectangle; receives the new one.</param>
    /// <returns><see langword="false"/> when the rectangle is gone.</returns>
    internal bool TryMapRange(ref GridRange range)
    {
        int first = IsColumns ? range.FirstColumn : range.FirstRow;
        int last = IsColumns ? range.LastColumn : range.LastRow;
        if (!TryMapSpan(ref first, ref last))
        {
            return false;
        }

        range = IsColumns ? range with { FirstColumn = first, LastColumn = last } : range with { FirstRow = first, LastRow = last };
        return true;
    }
}
