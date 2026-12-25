// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Binding.Expressions;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.Binding;

/// <summary>
/// Binds the cells of a table, and repeats the rows whose first cell starts with <c>{{#each path}}</c> and whose last cell ends with the <c>{{/each}}</c> of that tag (FR-ENH-042,
/// FR-ENH-052).
/// </summary>
internal static class TableRowRepeater
{
    /// <summary>Binds a table.</summary>
    /// <param name="table">The table.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="session">The binding.</param>
    /// <param name="depth">The number of blocks around the table.</param>
    public static void Bind(Table table, BindingScope scope, BindingSession session, int depth)
    {
        if (!TableText.CellsWithText(table, includeContinuations: false).Any(static cell => ShapeBinder.HasTags(cell.TextBody!)))
        {
            return;
        }

        session.Touch(table);
        int row = 0;
        while (row < table.Rows.Count)
        {
            session.ThrowIfCancelled();
            if (RowBlock.Find(table.Rows[row]) is not { } block)
            {
                BindRow(table, row, scope, session, depth);
                row++;
                continue;
            }

            session.Limits.RequireDepth(depth + 1);
            BindingOutcome outcome = session.GetItems(block.Tag.Path, scope, null, out IEnumerable<BindingScope> scopes);
            if (outcome == BindingOutcome.Kept)
            {
                row++;
                continue;
            }

            BindingScope[] items = [.. scopes];
            if (items.Length == 0)
            {
                if (table.Rows.Count == 1)
                {
                    // A table has at least one row.
                    session.Remove(table);
                    return;
                }

                table.DeleteRows(row, 1);
                continue;
            }

            session.Limits.AddParagraphs(Math.Max(1L, CountParagraphs(table.Rows[row])) * items.Length);
            block.RemoveTags();
            for (int have = 1; have < items.Length;)
            {
                int count = Math.Min(have, items.Length - have);
                _ = table.CloneRows(row, count, row + have);
                have += count;
            }

            for (int i = 0; i < items.Length; i++)
            {
                session.ThrowIfCancelled();
                BindRow(table, row + i, items[i], session, depth + 1);
            }

            row += items.Length;
        }
    }

    private static void BindRow(Table table, int row, BindingScope scope, BindingSession session, int depth)
    {
        foreach (TableCell cell in table.Rows[row].CellList)
        {
            if (!cell.MergeState.IsContinuation && cell.TextBody is { } body)
            {
                ShapeBinder.BindText(table, body, scope, session, depth);
            }
        }
    }

    private static long CountParagraphs(TableRow row)
    {
        return row.CellList.Where(static cell => !cell.MergeState.IsContinuation).Sum(static cell => (long)(cell.TextBody?.Paragraphs.Count ?? 0));
    }
}

/// <summary>The two tags that repeat a row.</summary>
internal sealed class RowBlock
{
    private readonly Place _open;
    private readonly Place _close;

    private RowBlock(Place open, Place close)
    {
        _open = open;
        _close = close;
    }

    /// <summary>Gets the open tag.</summary>
    public BindingBlockOpenNode Tag => (BindingBlockOpenNode)_open.Node!;

    /// <summary>Finds the block of a row.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The block, or <see langword="null"/> when the row is not repeated. An expression that is not valid is reported when its cell is bound.</returns>
    public static RowBlock? Find(TableRow row)
    {
        TextBody[] bodies = [.. row.CellList.Where(static cell => !cell.MergeState.IsContinuation && cell.TextBody is not null).Select(static cell => cell.TextBody!)];
        if (bodies.Length == 0 || !ShapeBinder.HasTags(bodies[0]) || !ShapeBinder.HasTags(bodies[^1]))
        {
            return null;
        }

        List<Place> places = [];
        try
        {
            foreach (TextBody body in bodies)
            {
                foreach (Paragraph paragraph in body.Paragraphs)
                {
                    AddPlaces(body, paragraph, places);
                }
            }
        }
        catch (BindingSyntaxException)
        {
            return null;
        }

        if (places is not [{ Node: BindingBlockOpenNode { Block: BindingBlockKind.Each } } open, .., { Node: BindingCloseNode { Block: BindingBlockKind.Each } } close]
            || !ReferenceEquals(open.Body, bodies[0]) || !ReferenceEquals(close.Body, bodies[^1]))
        {
            return null;
        }

        // The last tag closes the first one, and not a block that starts later.
        int depth = 0;
        for (int i = 0; i < places.Count - 1; i++)
        {
            depth += places[i].Node switch
            {
                BindingBlockOpenNode => 1,
                BindingCloseNode => -1,
                _ => 0,
            };
            if (depth <= 0)
            {
                return null;
            }
        }

        return depth == 1 ? new RowBlock(open, close) : null;
    }

    /// <summary>Takes the two tags out of the row. A paragraph that had nothing else goes with its tag when its cell has others.</summary>
    public void RemoveTags()
    {
        if (ReferenceEquals(_open.Paragraph, _close.Paragraph))
        {
            RemoveRanges(_open, (_open.Node!.Offset, _open.Node.End), (_close.Node!.Offset, _close.Node.End));
            return;
        }

        RemoveRanges(_open, (_open.Node!.Offset, _open.Node.End));
        RemoveRanges(_close, (_close.Node!.Offset, _close.Node.End));
    }

    private static void RemoveRanges(Place place, params ReadOnlySpan<(int Start, int End)> ranges)
    {
        ParagraphScan scan = place.Scan!;
        var pieces = new List<TextPiece>();
        int start = 0;
        bool isBlank = true;
        foreach ((int from, int to) in ranges)
        {
            pieces.Add(new TextPiece(start, from, null));
            isBlank &= scan.IsBlank(start, from);
            start = to;
        }

        pieces.Add(new TextPiece(start, scan.Text.Length, null));
        if (isBlank && scan.IsBlank(start, scan.Text.Length) && place.Body.Paragraphs.Count > 1)
        {
            place.Body.RemoveParagraphAt(place.Body.Paragraphs.TakeWhile(paragraph => !ReferenceEquals(paragraph, place.Paragraph)).Count());
            return;
        }

        TokenReplacer.Replace(place.Paragraph, scan, pieces);
    }

    // Everything of a paragraph but white space. A paragraph without tags is one place without a node.
    private static void AddPlaces(TextBody body, Paragraph paragraph, List<Place> places)
    {
        if (ParagraphTokenScanner.Scan(paragraph) is not { } scan)
        {
            if (paragraph.Items.Any(static item => item is not Run run || !string.IsNullOrWhiteSpace(run.Text)))
            {
                places.Add(new Place(body, paragraph, null, null));
            }

            return;
        }

        foreach (BindingNode node in scan.Nodes)
        {
            if (node.Kind != BindingNodeKind.Text || !scan.IsBlank(node.Offset, node.End))
            {
                places.Add(new Place(body, paragraph, scan, node));
            }
        }
    }

    private readonly record struct Place(TextBody Body, Paragraph Paragraph, ParagraphScan? Scan, BindingNode? Node);
}
