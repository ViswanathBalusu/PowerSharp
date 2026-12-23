// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Conversion.Tables;

/// <summary>A table whose rows and columns are known before its lines: from the structure of the document, or from the places of the texts.</summary>
/// <param name="Rows">The number of rows.</param>
/// <param name="Columns">The number of columns.</param>
/// <param name="Cells">The cells in the order of their first places.</param>
/// <param name="CellIndex">The index of the cell of each place, by row and column.</param>
/// <param name="Lines">The lines of each cell.</param>
/// <param name="Groups">The groups that the lines come from; none for a table that was found by the places of the texts.</param>
internal sealed record TaggedTable(int Rows, int Columns, IReadOnlyList<GridCell> Cells, int[,] CellIndex, IReadOnlyList<TextLine>[] Lines, IReadOnlyList<TextGroup> Groups)
{
    /// <summary>Gets a value that tells whether all cells of the first row are headers.</summary>
    public required bool HasHeaderRow { get; init; }

    /// <summary>Gets all lines before they were joined.</summary>
    public required IReadOnlyList<TextLine> Parts { get; init; }

    /// <summary>Gets a value that tells whether all cells of the first column below a header row are headers.</summary>
    public required bool HasHeaderColumn { get; init; }
}

/// <summary>
/// Reads the tables of the structure whose text is on a page (spec 31 FR-IMP-333, T31.21.05). Rows, columns and spans come from the elements, and only the places of the
/// lines between them from the page. A table whose cells are not where their rows and columns say stays text.
/// </summary>
/// <param name="structure">The structure.</param>
/// <param name="maxCells">The largest number of cells.</param>
/// <param name="guard">Receives PS3119, and checks for cancellation.</param>
internal sealed class TaggedTableBuilder(StructureTree structure, long maxCells, LimitGuard guard)
{
    // The margin at the sides of cells next to which nothing is drawn.
    private const double Margin = 3.6;

    // Letters reach from this far above the baseline to this far below it, relative to their size. The boxes of fonts are higher and overlap in tight rows.
    private const double LetterTop = 0.7;
    private const double LetterBottom = 0.1;

    /// <summary>Finds the tables.</summary>
    /// <param name="groups">The text of the page.</param>
    /// <returns>The tables in the order of the structure.</returns>
    public IReadOnlyList<TaggedTable> Build(IEnumerable<TextGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        Dictionary<StructureElement, Dictionary<StructureElement, List<TextGroup>>> tables = [];
        foreach (TextGroup group in groups)
        {
            guard.Tick();
            if (FindCell(group.Element) is not { } cell)
            {
                continue;
            }

            StructureElement table = cell.Find(StructureKind.Table)!;
            if (!tables.TryGetValue(table, out Dictionary<StructureElement, List<TextGroup>>? cells))
            {
                tables.Add(table, cells = []);
            }

            if (!cells.TryGetValue(cell, out List<TextGroup>? texts))
            {
                cells.Add(cell, texts = []);
            }

            texts.Add(group);
        }

        return [.. tables.Select(table => Read(table.Key, table.Value)).OfType<TaggedTable>()];
    }

    /// <summary>Finds where the lines between the rows and columns are.</summary>
    /// <param name="table">The table.</param>
    /// <param name="rules">The rules of the page.</param>
    /// <returns>The places from left to right and from the top to the bottom, or <see langword="null"/> when the text of the cells is not in rows and columns.</returns>
    public static (double[] Columns, double[] Rows)? Place(TaggedTable table, IReadOnlyList<Rule> rules)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(rules);
        (double Low, double High)?[] across = new (double, double)?[table.Cells.Count];
        (double Low, double High)?[] down = new (double, double)?[table.Cells.Count];
        for (int i = 0; i < across.Length; i++)
        {
            if (table.Lines[i].Count != 0)
            {
                across[i] = (table.Lines[i].Min(static line => line.Start), table.Lines[i].Max(static line => line.End));
                down[i] = (table.Lines[i].Min(static line => line.Baseline - (LetterTop * line.Size)), table.Lines[i].Max(static line => line.Baseline + (LetterBottom * line.Size)));
            }
        }

        (double left, double right) = (across.Min(static cell => cell?.Low) ?? 0, across.Max(static cell => cell?.High) ?? 0);
        (double top, double bottom) = (down.Min(static cell => cell?.Low) ?? 0, down.Max(static cell => cell?.High) ?? 0);
        Rule[] vertical = [.. rules.Where(rule => !rule.IsHorizontal && Shares(rule, top, bottom))];
        Rule[] horizontal = [.. rules.Where(rule => rule.IsHorizontal && Shares(rule, left, right))];
        double[]? columns = PlaceLines(table.Columns, table.Cells.Select(static (cell, i) => (cell.Column, cell.ColumnSpan, i)), across, vertical, horizontal);
        double[]? rows = PlaceLines(table.Rows, table.Cells.Select(static (cell, i) => (cell.Row, cell.RowSpan, i)), down, horizontal, vertical);
        return columns is null || rows is null ? null : (columns, rows);
    }

    // The cell of the outermost table around an element: a table in a cell is text of the cell.
    private static StructureElement? FindCell(StructureElement? element)
    {
        StructureElement? result = null;
        StructureElement? cell = null;
        for (; element is not null; element = element.Parent)
        {
            if (element.Kind is StructureKind.TableData or StructureKind.TableHeader)
            {
                cell = element;
            }
            else if (element.Kind == StructureKind.Table)
            {
                result = cell ?? result;
                cell = null;
            }
        }

        return result;
    }

    // Whether a rule is as long as half of the table at least.
    private static bool Shares(Rule rule, double from, double to)
    {
        return rule.Thickness <= GridBuilder.MaxThickness && 2 * (Math.Min(rule.To, to) - Math.Max(rule.From, from)) >= to - from;
    }

    private static double[]? PlaceLines(int count, IEnumerable<(int First, int Span, int Index)> cells, (double Low, double High)?[] places, Rule[] rules, Rule[] crossing)
    {
        // The end of the text in front of each line, and the start of the text after it.
        double[] ends = new double[count + 1];
        double[] starts = new double[count + 1];
        Array.Fill(ends, double.NegativeInfinity);
        Array.Fill(starts, double.PositiveInfinity);
        foreach ((int first, int span, int index) in cells)
        {
            if (places[index] is { } place)
            {
                ends[first + span] = Math.Max(ends[first + span], place.High);
                starts[first] = Math.Min(starts[first], place.Low);
            }
        }

        for (int i = 1; i <= count; i++)
        {
            ends[i] = Math.Max(ends[i], ends[i - 1]);
            starts[count - i] = Math.Min(starts[count - i], starts[count - i + 1]);
        }

        double low = starts[0];
        double high = ends[count];
        (double from, double to) = FindEdges(low, high, rules, crossing);
        double[] lines = new double[count + 1];
        (lines[0], lines[count]) = (from, to);
        double[] positions = [.. rules.Select(static rule => rule.Position).Order()];
        for (int i = 1; i < count;)
        {
            // Lines between the same texts, next to columns without any.
            int last = i;
            while (last + 1 < count && ends[last + 1] == ends[i] && starts[last + 1] == starts[i])
            {
                last++;
            }

            double begin = double.IsInfinity(ends[i]) ? from : ends[i];
            double end = double.IsInfinity(starts[i]) ? to : starts[i];
            if (end < begin - RuleCollector.Tolerance)
            {
                return null;
            }

            double[] between = [.. positions.Where(position => position > begin - RuleCollector.Tolerance && position < end + RuleCollector.Tolerance && position > from + RuleCollector.Tolerance
                && position < to - RuleCollector.Tolerance)];
            for (int k = i; k <= last; k++)
            {
                lines[k] = between.Length > last - i ? between[(k - i) * between.Length / (last - i + 1)] : begin + ((end - begin) * (k - i + 1) / (last - i + 2));
            }

            i = last + 1;
        }

        for (int i = 1; i <= count; i++)
        {
            if (!(lines[i] > lines[i - 1]))
            {
                return null;
            }
        }

        return lines;
    }

    // The outermost rules, else the ends of the rules that cross, else a margin.
    private static (double From, double To) FindEdges(double low, double high, Rule[] rules, Rule[] crossing)
    {
        double reach = Math.Max(4 * Margin, (high - low) / 4);
        double[] before = [.. rules.Select(static rule => rule.Position).Where(position => position <= low + RuleCollector.Tolerance && position >= low - reach)];
        double[] after = [.. rules.Select(static rule => rule.Position).Where(position => position >= high - RuleCollector.Tolerance && position <= high + reach)];
        double[] starts = [.. crossing.Select(static rule => rule.From).Where(position => position <= low + RuleCollector.Tolerance)];
        double[] ends = [.. crossing.Select(static rule => rule.To).Where(position => position >= high - RuleCollector.Tolerance)];
        return (before.Length != 0 ? before.Max() : starts.Length != 0 ? starts.Max() : low - Margin, after.Length != 0 ? after.Min() : ends.Length != 0 ? ends.Min() : high + Margin);
    }

    private TaggedTable? Read(StructureElement table, Dictionary<StructureElement, List<TextGroup>> texts)
    {
        TextGroup[] groups = [.. texts.Values.SelectMany(static list => list)];
        if (Array.Exists(groups, static group => group.Frame is not { Angle: 0, IsVertical: false, IsInvisible: false }))
        {
            return null;
        }

        List<StructureElement> rows = [];
        foreach (StructureElement child in structure.GetChildren(table))
        {
            if (child.Kind == StructureKind.TableRow)
            {
                rows.Add(child);
            }
            else if (child.Type is "THead" or "TBody" or "TFoot")
            {
                rows.AddRange(structure.GetChildren(child).Where(static row => row.Kind == StructureKind.TableRow));
            }
        }

        // A long table goes on over pages; only the rows with text on this page are here.
        StructureElement[][] content = [.. rows.Select(row => structure.GetChildren(row).Where(static cell => cell.Kind is StructureKind.TableData or StructureKind.TableHeader).ToArray())];
        int first = Array.FindIndex(content, row => Array.Exists(row, texts.ContainsKey));
        int last = Array.FindLastIndex(content, row => Array.Exists(row, texts.ContainsKey));
        if (first < 0)
        {
            return null;
        }

        content = content[first..(last + 1)];
        ResourceLimits limits = ResourceLimits.Server;
        long most = Math.Min(maxCells, limits.MaxTableCells);
        Dictionary<(int Row, int Column), int> places = [];
        List<(GridCell Cell, StructureElement? Element)> cells = [];
        int columns = 0;
        for (int row = 0; row < content.Length; row++)
        {
            int column = 0;
            foreach (StructureElement element in content[row])
            {
                while (places.ContainsKey((row, column)))
                {
                    column++;
                }

                int rowSpan = (int)Math.Clamp(ReadSpan(element, "RowSpan"u8), 1, content.Length - row);
                long stated = ReadSpan(element, "ColSpan"u8);
                int columnSpan = 1;
                while (columnSpan < stated && columnSpan <= limits.MaxTableColumns && !places.ContainsKey((row, column + columnSpan)))
                {
                    columnSpan++;
                }

                columns = Math.Max(columns, column + columnSpan);
                if (columns > limits.MaxTableColumns || content.Length > limits.MaxTableRows || (long)columns * content.Length > most)
                {
                    guard.Aggregator?.Report(DiagnosticDescriptors.PdfLimitReached);
                    return null;
                }

                // A cell from above can stand in the way.
                for (int i = 1; i < rowSpan; i++)
                {
                    if (Enumerable.Range(column, columnSpan).Any(place => places.ContainsKey((row + i, place))))
                    {
                        rowSpan = i;
                    }
                }

                for (int i = 0; i < rowSpan * columnSpan; i++)
                {
                    guard.Tick();
                    places.Add((row + (i / columnSpan), column + (i % columnSpan)), cells.Count);
                }

                cells.Add((new GridCell(row, column, rowSpan, columnSpan), element));
                column += columnSpan;
            }
        }

        if ((long)columns * content.Length < 2)
        {
            return null;
        }

        // Rows can end early.
        for (int row = 0; row < content.Length; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                if (places.TryAdd((row, column), cells.Count))
                {
                    cells.Add((new GridCell(row, column, 1, 1), null));
                }
            }
        }

        cells = [.. cells.OrderBy(static cell => cell.Cell.Row).ThenBy(static cell => cell.Cell.Column)];
        int[,] index = new int[content.Length, columns];
        for (int i = 0; i < cells.Count; i++)
        {
            GridCell cell = cells[i].Cell;
            for (int k = 0; k < cell.RowSpan * cell.ColumnSpan; k++)
            {
                index[cell.Row + (k / cell.ColumnSpan), cell.Column + (k % cell.ColumnSpan)] = i;
            }
        }

        return new TaggedTable(
            content.Length,
            columns,
            [.. cells.Select(static cell => cell.Cell)],
            index,
            [.. cells.Select(cell => cell.Element is { } element && texts.TryGetValue(element, out List<TextGroup>? parts) ? CellAssigner.JoinRows(parts.SelectMany(static part => part.All)) : [])],
            groups)
        {
            HasHeaderRow = IsHeader(cells.Where(static cell => cell.Cell.Row == 0)) && content.Length > 1 && cells.TrueForAll(static cell => cell.Cell.Row != 0 || cell.Cell.RowSpan == 1),
            Parts = [.. groups.SelectMany(static group => group.All)],
            HasHeaderColumn = columns > 1 && content.Length > 1 && IsHeader(cells.Where(static cell => cell.Cell.Column == 0 && cell.Cell.Row > 0)),
        };

        static bool IsHeader(IEnumerable<(GridCell Cell, StructureElement? Element)> cells)
        {
            StructureElement?[] elements = [.. cells.Select(static cell => cell.Element)];
            return elements.Any(static element => element is not null) && elements.All(static element => element is null or { Kind: StructureKind.TableHeader });
        }
    }

    private long ReadSpan(StructureElement cell, ReadOnlySpan<byte> name)
    {
        return Math.Max(1, cell.GetAttribute("Table"u8, name, structure.Classes) ?? 1);
    }
}
