// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Import.Markdown.Syntax;

namespace PowerSharp.Import.Markdown.Parsing;

// GFM tables (GitHub Flavored Markdown spec, section 4.10), at block level.
//
// A table starts when a line is a delimiter row and the last line of the open paragraph is a header row with the
// same number of cells; the lines of the paragraph above the header row stay a paragraph. The table goes on until a
// blank line or the start of another block. Cells are split at pipes that a backslash does not escape, so a pipe
// in a code span splits the cell unless it is escaped. Rows are not padded to the number of columns and cells
// beyond it are dropped: padding would make the tree larger than the source.
internal sealed partial class BlockParser
{
    private bool TryStartTable(BlockState container)
    {
        char first = CharAt(_nextNonspace);
        if (_indented || container.Kind != BlockKind.Paragraph || (first != '|' && first != ':' && first != '-'))
        {
            return false;
        }

        // A paragraph of link reference definitions only has no lines left once a possible setext heading underline has taken them out of it.
        if (container.Lines is not { Count: > 0 } lines)
        {
            return false;
        }

        LineSlice header = lines[^1];

        int delimiterStart = _lineStart + _nextNonspace;
        int delimiterEnd = _lineStart + _lineEndColumn;
        int delimiterCells = ScanRow(delimiterStart, delimiterEnd, out bool delimiterHasPipe);
        if (delimiterCells == 0 || delimiterCells > _limits.MaxTableColumns)
        {
            return false;
        }

        var alignments = new TableAlignment[delimiterCells];
        for (int i = 0; i < delimiterCells; i++)
        {
            if (!TryReadAlignment(_cells[i], out alignments[i]))
            {
                return false;
            }
        }

        int headerCells = ScanRow(header.Start, header.Start + TrimmedLength(header), out bool headerHasPipe);
        if (headerCells != delimiterCells || (!delimiterHasPipe && !headerHasPipe))
        {
            return false;
        }

        // The header row leaves the paragraph; the paragraph closes (or disappears when it was only the header row).
        CloseUnmatchedBlocks();
        lines.RemoveAt(lines.Count - 1);
        if (lines.Count > 0)
        {
            // What remains of the paragraph ends with the line above the header row.
            LineSlice last = lines[^1];
            container.EndLine = last.Line;
            container.EndColumn = Math.Max(last.Column, last.Column + TrimmedLength(last) - 1);
        }

        BlockState table = AddChild(BlockKind.Table, 0);
        table.StartLine = header.Line;
        table.StartColumn = header.Column;
        table.Alignments = alignments;
        TableNode node = new(SourceSpan.None, alignments);
        Attach(table, node);
        AppendRow(table, header.Start, header.Start + TrimmedLength(header), header.Line, header.Column, isHeader: true);
        AdvanceOffset(_lineLength - _offset, false);
        return true;
    }

    private void AddTableBodyRow(BlockState table)
    {
        int start = _lineStart + _offset;
        AppendRow(table, start, _lineStart + _lineEndColumn, _lineNumber, _offset + 1, isHeader: false);
        AdvanceOffset(_lineLength - _offset, false);
    }

    private void AppendRow(BlockState table, int start, int end, int line, int column, bool isHeader)
    {
        TableAlignment[] alignments = table.Alignments!;
        int count = ScanRow(start, end, out _);
        int used = Math.Min(count, alignments.Length);
        int endColumn = column + Math.Max(end - start, 1) - 1;
        TableRowNode row = new(new SourceSpan(line, column, line, endColumn), isHeader);
        for (int i = 0; i < used; i++)
        {
            CellRange range = _cells[i];
            int cellStartColumn = column + ((range.End > range.Start ? range.Start : range.RawStart) - start);
            int cellEndColumn = range.End > range.Start ? column + (range.End - 1 - start) : cellStartColumn;
            TableCellNode cell = new(new SourceSpan(line, cellStartColumn, line, Math.Max(cellEndColumn, cellStartColumn)), alignments[i])
            {
                RawContent = BuildCellContent(range, line, start, column),
            };
            row.Append(cell);
        }

        ((TableNode)table.Node!).Append(row);
    }

    /// <summary>Builds the text of a cell, with each <c>\|</c> turned into <c>|</c>.</summary>
    private RawInlineContent BuildCellContent(CellRange range, int line, int lineStartIndex, int lineStartColumn)
    {
        if (range.End <= range.Start)
        {
            return RawInlineContent.Empty;
        }

        StringBuilder builder = new(range.End - range.Start);
        List<RawSegment> segments = [];
        int segmentStart = range.Start;
        int i = range.Start;
        while (i < range.End)
        {
            char c = _text[i];
            if (c == '\\' && i + 1 < range.End && CharacterReferences.IsEscapable(_text[i + 1]))
            {
                if (_text[i + 1] == '|')
                {
                    Flush(segmentStart, i);
                    segmentStart = i + 1;
                }

                i += 2;
            }
            else
            {
                i++;
            }
        }

        Flush(segmentStart, range.End);
        return new RawInlineContent(builder.ToString(), segments);

        void Flush(int from, int to)
        {
            if (to > from)
            {
                segments.Add(new RawSegment(builder.Length, to - from, line, lineStartColumn + (from - lineStartIndex)));
                builder.Append(_text, from, to - from);
            }
        }
    }

    /// <summary>
    /// Splits the row <c>[start, end)</c> into cells and leaves their ranges in <c>_cells</c>. A leading and a
    /// trailing pipe are optional. Scanning stops once the cells exceed <see cref="MarkdownLimits.MaxTableColumns"/>.
    /// </summary>
    private int ScanRow(int start, int end, out bool hasPipe)
    {
        _cells.Clear();
        hasPipe = false;
        int i = start;
        if (i < end && _text[i] == '|')
        {
            hasPipe = true;
            i++;
        }

        int cellStart = i;
        while (_cells.Count <= _limits.MaxTableColumns)
        {
            int j = i;
            while (j < end)
            {
                char c = _text[j];
                if (c == '\\' && j + 1 < end && CharacterReferences.IsEscapable(_text[j + 1]))
                {
                    j += 2;
                }
                else if (c == '|')
                {
                    break;
                }
                else
                {
                    j++;
                }
            }

            if (j >= end)
            {
                if (cellStart < end)
                {
                    AddCell(cellStart, end);
                }

                break;
            }

            AddCell(cellStart, j);
            hasPipe = true;
            i = cellStart = j + 1;
            if (cellStart >= end)
            {
                break;
            }
        }

        return _cells.Count;
    }

    private void AddCell(int rawStart, int rawEnd)
    {
        int start = rawStart;
        int end = rawEnd;
        while (start < end && IsSpaceOrTab(_text[start]))
        {
            start++;
        }

        while (end > start && IsSpaceOrTab(_text[end - 1]))
        {
            end--;
        }

        _cells.Add(new CellRange(start, end, rawStart));
    }

    /// <summary>Reads a delimiter cell: optional colon, one or more hyphens, optional colon.</summary>
    private bool TryReadAlignment(CellRange range, out TableAlignment alignment)
    {
        alignment = TableAlignment.None;
        int start = range.Start;
        int end = range.End;
        bool left = start < end && _text[start] == ':';
        if (left)
        {
            start++;
        }

        bool right = end > start && _text[end - 1] == ':';
        if (right)
        {
            end--;
        }

        if (end <= start)
        {
            return false;
        }

        for (int i = start; i < end; i++)
        {
            if (_text[i] != '-')
            {
                return false;
            }
        }

        alignment = (left, right) switch
        {
            (true, true) => TableAlignment.Center,
            (true, false) => TableAlignment.Left,
            (false, true) => TableAlignment.Right,
            _ => TableAlignment.None,
        };
        return true;
    }
}
