// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.RichText;

namespace PowerSharp.Tables;

/// <summary>What <see cref="Table.MergeCells"/> does with the text of the cells it covers.</summary>
/// <remarks>The <c>gridSpan</c>, <c>rowSpan</c>, <c>hMerge</c> and <c>vMerge</c> attributes of <c>a:tc</c> (ECMA-376 Part 1).</remarks>
public enum MergeTextMode
{
    /// <summary>The paragraphs of every cell that has text follow those of the origin, row by row, as in PowerPoint (FR-TBL-024).</summary>
    Concatenate,

    /// <summary>Only the text of the origin stays.</summary>
    KeepOrigin,
}

/// <summary>How <see cref="Table.MergeCells"/> merges (spec 13 section 6.6).</summary>
/// <remarks>The <c>gridSpan</c>, <c>rowSpan</c>, <c>hMerge</c> and <c>vMerge</c> attributes of <c>a:tc</c> (ECMA-376 Part 1).</remarks>
public sealed record MergeOptions
{
    /// <summary>Gets a value indicating whether merged areas that reach out of the range are unmerged first; off by default, so the merge fails (FR-TBL-025).</summary>
    public bool AllowSplitting { get; init; }

    /// <summary>Gets what happens to the text of the covered cells.</summary>
    public MergeTextMode Text { get; init; }
}

public sealed partial class Table
{
    /// <summary>
    /// Gets the merged area that contains a grid position, or <see langword="null"/> for a cell that is not merged (spec 13 section 3.3, FR-TBL-021). The answer is the
    /// same for the origin and for every continuation of an area, and it always describes a complete, consistent area (spec 13 section 3.2): a cell whose markup
    /// is broken, which only a table that was not repaired on read can have, counts as not merged.
    /// </summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column in the logical order.</param>
    /// <returns>The area as its origin and spans, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> or <paramref name="column"/> is outside the grid.</exception>
    public TableRange? GetMergeArea(int row, int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Rows.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Columns.Count);
        return MergeMap.Find(this, row, column);
    }

    /// <summary>
    /// Merges a range into its top-left cell (FR-TBL-023). Areas inside the range are absorbed. The paragraphs of the covered cells move to the origin
    /// unless the options say otherwise, and each covered cell keeps one empty paragraph with its end-of-paragraph properties (spec 13 section 6.6). The call
    /// is one change.
    /// </summary>
    /// <param name="range">At least two cells.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The origin cell.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is not inside the grid, or has fewer than two cells.</exception>
    /// <exception cref="InvalidOperationException">A merged area reaches out of the range and <see cref="MergeOptions.AllowSplitting"/> is off; nothing changes.</exception>
    public TableCell MergeCells(TableRange range, MergeOptions? options = null)
    {
        CheckInside(range);
        if (range.CellCount < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(range), range, "A merged area has at least two cells.");
        }

        options ??= new MergeOptions();
        ModelProperty.ThrowIfUndefined(options.Text, nameof(options));
        TableRange[] partial = [.. MergeMap.Build(this).Areas.Where(area => area.IntersectsWith(range) && !range.Contains(area))];
        if (partial.Length > 0 && !options.AllowSplitting)
        {
            throw new InvalidOperationException("The range overlaps a merged area without containing it; allow splitting or choose another range.");
        }

        TableCell origin = this[range.Row, range.Column];
        using var batch = ChangeBatch.Begin(this);
        foreach (TableRange area in partial)
        {
            _ = UnmergeCells(area.Row, area.Column);
        }

        var texts = new List<Paragraph>();
        foreach (TableCell cell in CellsOf(range))
        {
            if (ReferenceEquals(cell, origin) || cell.TextBody is not { } body)
            {
                continue;
            }

            Paragraph empty = body.Paragraphs[0].CreateEmptyWithSameEnd();
            if (options.Text == MergeTextMode.Concatenate && HasText(body))
            {
                texts.AddRange(body.Paragraphs);
            }

            ReplaceParagraphs(body, empty);
        }

        if (texts.Count > 0)
        {
            TextBody target = origin.EnsureTextBody();
            int replaced = HasText(target) ? 0 : target.Paragraphs.Count;
            foreach (Paragraph paragraph in texts)
            {
                _ = target.InsertParagraph(target.Paragraphs.Count, paragraph);
            }

            for (int i = 0; i < replaced; i++)
            {
                target.RemoveParagraphAt(0);
            }
        }

        MergeMap.SetArea(this, range);
        return origin;
    }

    /// <summary>
    /// Splits the merged area at a position back into single cells (FR-TBL-028). The origin keeps the text; the other cells get an empty body with its paragraph and
    /// run defaults and, as in PowerPoint, its cell formatting. A position that is not merged changes nothing. The call is one change.
    /// </summary>
    /// <param name="row">The zero-based row of any position of the area.</param>
    /// <param name="column">The zero-based column of any position of the area.</param>
    /// <returns>The cells of the former area in row-major order; only the cell itself when it is not merged.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The position is outside the grid.</exception>
    public IReadOnlyList<TableCell> UnmergeCells(int row, int column)
    {
        if (GetMergeArea(row, column) is not { } area)
        {
            return [this[row, column]];
        }

        using var batch = ChangeBatch.Begin(this);
        _ = MergeMap.ClearArea(this, row, column);
        DressAfterSplit(area);
        return [.. CellsOf(area)];
    }

    private static bool HasText(TextBody body)
    {
        return body.Paragraphs.Any(static paragraph => paragraph.Items.Any(static item => item is not Run run || run.Text.Length > 0));
    }

    private static void ReplaceParagraphs(TextBody body, Paragraph paragraph)
    {
        _ = body.InsertParagraph(0, paragraph);
        while (body.Paragraphs.Count > 1)
        {
            body.RemoveParagraphAt(body.Paragraphs.Count - 1);
        }
    }

    // The cells of a former or split area other than its first one: empty text with the defaults of the first one, and its formatting. An edge inside the area
    // takes the far border of the first cell on both of its sides, which is what PowerPoint writes.
    private void DressAfterSplit(TableRange area)
    {
        TableCell origin = this[area.Row, area.Column];
        Paragraph? last = origin.TextBody is { } text ? text.Paragraphs[^1] : null;
        CellFormat? source = origin.FormatOrNull;
        for (int r = area.Row; r <= area.LastRow; r++)
        {
            for (int c = area.Column; c <= area.LastColumn; c++)
            {
                if (r == area.Row && c == area.Column)
                {
                    continue;
                }

                TableCell cell = this[r, c];
                Paragraph empty = last?.CreateEmptyWithSameFormatting() ?? new Paragraph();
                if (cell.TextBody is { } body)
                {
                    ReplaceParagraphs(body, empty);
                }
                else
                {
                    TextBody created = cell.EnsureTextBody();
                    ReplaceParagraphs(created, empty);
                }

                if (source is null)
                {
                    cell.FormatOrNull?.ClearDeclared();
                    continue;
                }

                CellFormat format = cell.Format;
                format.CopyDeclaredFrom(source);
                CellCopy.CopyImages(this, source, format);
                if (c > area.Column)
                {
                    format.SetDeclaredBorder(Effective.CellEdge.Left, source.BorderRight);
                }

                if (r > area.Row)
                {
                    format.SetDeclaredBorder(Effective.CellEdge.Top, source.BorderBottom);
                }
            }
        }
    }
}
