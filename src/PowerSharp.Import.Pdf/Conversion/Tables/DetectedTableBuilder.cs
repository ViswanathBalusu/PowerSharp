// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Import.Pdf.Conversion.Tables;

/// <summary>Writes detected tables as table shapes (T31.18.04, spec 31 FR-IMP-331, SR-IMP-018).</summary>
/// <param name="boxes">Writes the paragraphs.</param>
/// <param name="paint">Makes the fills.</param>
/// <param name="lines">Makes the borders.</param>
/// <param name="toSlide">The matrix from page space to slide points.</param>
/// <param name="detectBullets">Whether bullets and numbers become the format of their paragraphs.</param>
internal sealed class DetectedTableBuilder(TextBoxBuilder boxes, TextPaint paint, PaintMapper lines, PdfMatrix toSlide, bool detectBullets)
{
    // The margin at the top and bottom of new cells in PowerPoint (ECMA-376 part 1 section 21.1.3.17: 45,720 EMU). On the side to which text is not aligned no margin
    // shows, and this one leaves room to edit.
    private const double DefaultMargin = 3.6;

    // The room that keeps lines from breaking, relative to the size, as in text boxes (FR-IMP-317).
    private const double Room = 0.02;

    // Texts of a column are aligned where most of them are at the same place, which files give to a tenth of a point at least.
    private const double AlignmentTolerance = 0.5;

    // Text whose distances to the top and the bottom differ by less, relative to its size, is in the middle.
    private const double MiddleTolerance = 0.15;

    // An empty paragraph is about 1.2 times as high as its size, 18 points by default; in lower rows it needs a smaller one, or PowerPoint makes the row higher.
    private const double DefaultSize = 18;
    private const double LineHeight = 1.25;

    private static readonly TextFrame s_frame = new(0, false, false, false);

    /// <summary>Makes a table shape.</summary>
    /// <param name="table">The table.</param>
    /// <returns>The shape, which is not added yet.</returns>
    public TextItem Create(DetectedTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        IReadOnlyList<GridCell> cells = table.Grid.Cells;
        var blocks = new TextBlock?[cells.Count];
        for (int i = 0; i < blocks.Length; i++)
        {
            IReadOnlyList<TextLine> text = table.Text.Cells[i];
            blocks[i] = text.Count == 0 ? null : ParagraphBuilder.Build(text, detectBullets && text.Count > 1);
        }

        AlignColumns(table.Grid, blocks);
        return new TableItem(this, table, blocks);
    }

    // One line shows no alignment, but a column does.
    private static void AlignColumns(DetectedGrid grid, TextBlock?[] blocks)
    {
        var columns = new List<int>[grid.Columns.Length - 1];
        for (int i = 0; i < columns.Length; i++)
        {
            columns[i] = [];
        }

        for (int i = 0; i < blocks.Length; i++)
        {
            if (blocks[i] is { Paragraphs: [{ Lines.Count: 1, Marker: null }] })
            {
                columns[grid.Cells[i].Column].Add(i);
            }
        }

        foreach (List<int> column in columns)
        {
            int[] single = [.. column.Where(i => grid.Cells[i].ColumnSpan == 1)];
            (double left, int lefts) = FindCommon(single.Select(i => blocks[i]!.Left));
            (double right, int rights) = FindCommon(single.Select(i => blocks[i]!.Right));
            (double middle, int middles) = FindCommon(single.Select(i => (blocks[i]!.Left + blocks[i]!.Right) / 2));
            foreach (int i in column)
            {
                TextBlock block = blocks[i]!;
                bool isLeft = lefts > 1 && Math.Abs(block.Left - left) <= AlignmentTolerance;
                bool isRight = rights > 1 && Math.Abs(block.Right - right) <= AlignmentTolerance;
                bool isMiddle = middles > 1 && Math.Abs(((block.Left + block.Right) / 2) - middle) <= AlignmentTolerance;
                TextParagraph paragraph = block.Paragraphs[0];
                paragraph.Alignment = isLeft && lefts >= Math.Max(rights, middles) ? TextAlignment.Left
                    : isRight && rights >= middles ? TextAlignment.Right
                    : isMiddle ? TextAlignment.Center
                    : isLeft ? TextAlignment.Left
                    : isRight ? TextAlignment.Right
                    : GetAlignment(grid.GetBounds(grid.Cells[i]), block, paragraph.IsRightToLeft);
                paragraph.Margin = paragraph.EndMargin = paragraph.Indent = 0;
            }
        }
    }

    // A text on its own, such as a heading above numbers.
    private static TextAlignment GetAlignment(in PdfRectangle cell, TextBlock block, bool isRightToLeft)
    {
        double left = block.Left - cell.X0;
        double right = cell.X1 - block.Right;
        double size = block.Paragraphs[0].Lines[0].Size;
        return Math.Abs(left - right) > AlignmentTolerance ? (left <= size && right > size ? TextAlignment.Left : right <= size && left > size ? TextAlignment.Right : Start())
            : left > size ? TextAlignment.Center : Start();

        TextAlignment Start()
        {
            return isRightToLeft ? TextAlignment.Right : TextAlignment.Left;
        }
    }

    // The place that most of the values are at, and how many are.
    private static (double Value, int Count) FindCommon(IEnumerable<double> values)
    {
        double[] sorted = [.. values.Order()];
        (double Value, int Count) best = (0, 0);
        int first = 0;
        for (int i = 0; i < sorted.Length; i++)
        {
            while (sorted[i] - sorted[first] > AlignmentTolerance)
            {
                first++;
            }

            if (i - first + 1 > best.Count)
            {
                best = (sorted[(first + i) / 2], i - first + 1);
            }
        }

        return best;
    }

    private static CellLayout Place(in PdfRectangle cell, TextBlock block, TextFlow flow)
    {
        double size = block.Lines.Max(static line => line.Size);
        double room = Room * size;
        double left = Math.Max(0, block.Left - cell.X0);
        double right = Math.Max(0, cell.X1 - block.Right);
        TextAlignment alignment = block.Paragraphs[0].Alignment;
        if (block.Paragraphs.Any(paragraph => paragraph.Alignment != alignment) || alignment is not (TextAlignment.Left or TextAlignment.Right or TextAlignment.Center))
        {
            (left, right) = (Math.Max(0, left - (room / 2)), Math.Max(0, right - (room / 2)));
        }
        else if (alignment == TextAlignment.Center)
        {
            double tight = Math.Max(0, Math.Min(left, right) - (room / 2));
            double margin = Math.Min(DefaultMargin, tight);
            margin = WouldFit(block, 2 * (tight - margin)) ? tight : margin;
            (left, right) = (margin + Math.Max(0, left - right), margin + Math.Max(0, right - left));
        }
        else if (alignment == TextAlignment.Left)
        {
            right = GetEndMargin(left, right);
        }
        else
        {
            left = GetEndMargin(right, left);
        }

        double top = flow.Top - cell.Y0;
        double bottom = cell.Y1 - flow.Bottom;
        if (top < 0 || bottom < 0)
        {
            // The text needs more height than the cell has; the anchor keeps the side on which there is room.
            return new CellLayout(left, right, Math.Clamp(top, 0, DefaultMargin), Math.Clamp(bottom, 0, DefaultMargin), bottom < top ? TextAnchor.Bottom : TextAnchor.Top);
        }

        if (Math.Abs(top - bottom) <= MiddleTolerance * size)
        {
            double margin = Math.Min(DefaultMargin, Math.Min(top, bottom));
            return new CellLayout(left, right, margin + Math.Max(0, top - bottom), margin + Math.Max(0, bottom - top), TextAnchor.Center);
        }

        return bottom < top ? new CellLayout(left, right, Math.Min(top, DefaultMargin), bottom, TextAnchor.Bottom) : new CellLayout(left, right, top, Math.Min(bottom, DefaultMargin), TextAnchor.Top);

        // The margins of a cell are mostly alike, and then lines break where they did.
        double GetEndMargin(double start, double end)
        {
            double tight = Math.Max(0, end - room);
            double margin = Math.Min(start, tight);
            return WouldFit(block, tight - margin) ? tight : margin;
        }
    }

    // Whether the first word of a line would go to the end of the line before it if that line had more room.
    private static bool WouldFit(TextBlock block, double room)
    {
        double width = block.Right - block.Left + room;
        foreach (TextParagraph paragraph in block.Paragraphs)
        {
            for (int i = 1; i < paragraph.Lines.Count; i++)
            {
                TextLine last = paragraph.Lines[i - 1];
                GlyphBox[] word = [.. paragraph.Lines[i].Glyphs.TakeWhile(static glyph => !glyph.IsSpace)];
                if (word.Length != 0 && last.End - last.Start + word.Max(static glyph => glyph.InkEnd) - word.Min(static glyph => glyph.Start) <= width)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Later fills cover earlier ones, and transparent ones let them show.
    private Fill? CreateFill(IReadOnlyList<RuledPath> fills, in PdfRectangle bounds)
    {
        if (fills.Count == 0)
        {
            return null;
        }

        PathMark top = fills[^1].Mark;
        if (top.Alpha < 1 && top.Fill is { Pattern: null } over && fills.Count > 1 && fills.All(static path => path.Mark.Fill is { Pattern: null }))
        {
            (double r, double g, double b, double alpha) = (0, 0, 0, 0);
            foreach (RuledPath path in fills)
            {
                PdfRgb color = path.Mark.Fill!.Color;
                double part = Math.Clamp(path.Mark.Alpha, 0, 1);
                double sum = part + (alpha * (1 - part));
                if (sum > 0)
                {
                    r = ((color.R * part) + (r * alpha * (1 - part))) / sum;
                    g = ((color.G * part) + (g * alpha * (1 - part))) / sum;
                    b = ((color.B * part) + (b * alpha * (1 - part))) / sum;
                }

                alpha = sum;
            }

            return Fill.Solid(TextPaint.ToColor(new PdfRgb((byte)Math.Round(r), (byte)Math.Round(g), (byte)Math.Round(b)), alpha));
        }

        return top.Fill is null ? null : paint.CreateFill(top.Fill, top.Alpha, bounds, s_frame);
    }

    private LineProperties CreateBorder(GridBorder border)
    {
        RuleSegment segment = border.Segment;
        LineProperties line = segment.Stroke is { } stroke ? lines.MapLine(stroke, toSlide)
            : new LineProperties(TextPaint.ToWidth(segment.Thickness), LineCap.Flat, fill: PaintMapper.ToSolid(segment.Paint.Color, segment.Alpha), dash: LineDash.Solid);
        return border.IsDouble
            ? new LineProperties(TextPaint.ToWidth(border.Thickness), line.Cap, CompoundLine.Double, fill: line.Fill, dash: line.Dash, join: line.Join)
            : line;
    }

    private readonly record struct CellLayout(double Left, double Right, double Top, double Bottom, TextAnchor Anchor);

    private sealed class TableItem(DetectedTableBuilder builder, DetectedTable table, TextBlock?[] blocks)
        : TextItem(table.Order, GetText(table.Grid, blocks, builder), table.Text.Cells.SelectMany(static cell => cell).SelectMany(static line => line.Glyphs))
    {
        public override PdfRectangle Bounds => table.Grid.Bounds;

        public override Shape AddTo(ShapeCollection shapes)
        {
            ArgumentNullException.ThrowIfNull(shapes);
            DetectedGrid grid = table.Grid;
            Length[] x = [.. grid.Columns.Select(PageToSlideTransform.ToEmu)];
            Length[] y = [.. grid.Rows.Select(PageToSlideTransform.ToEmu)];
            int rows = y.Length - 1;
            int columns = x.Length - 1;
            Fill?[] fills = [.. grid.Cells.Select((cell, i) => builder.CreateFill(table.Fills[i], grid.GetBounds(cell)))];
            Table shape = shapes.AddTable(rows, columns, new Rect2D(x[0], y[0], x[^1] - x[0], y[^1] - y[0]), new AddTableOptions
            {
                Style = new NoTableStyle(),
                Options = new TableOptions { FirstRow = table.Source?.HasHeaderRow ?? HasHeader(fills), FirstColumn = table.Source?.HasHeaderColumn ?? false },
                ColumnWidths = [.. Enumerable.Range(0, columns).Select(i => x[i + 1] - x[i])],
                Fit = TableFitMode.None,
            });
            SetName(shape, "Table");
            for (int i = 0; i < rows; i++)
            {
                shape.Rows[i].Height = y[i + 1] - y[i];
            }

            Dictionary<GridBorder, LineProperties> borders = [];
            for (int i = 0; i < grid.Cells.Count; i++)
            {
                GridCell cell = grid.Cells[i];
                if (cell.RowSpan * cell.ColumnSpan > 1)
                {
                    _ = shape.MergeCells(new TableRange(cell.Row, cell.Column, cell.RowSpan, cell.ColumnSpan));
                }

                for (int row = cell.Row; row < cell.Row + cell.RowSpan; row++)
                {
                    for (int column = cell.Column; column < cell.Column + cell.ColumnSpan; column++)
                    {
                        bool isOrigin = row == cell.Row && column == cell.Column;
                        TableCell target = shape[row, column];
                        WriteFormat(target.Format, cell, row, column, isOrigin, fills[i]);
                        if (isOrigin && blocks[i] is { } block)
                        {
                            WriteText(target, block, grid.GetBounds(cell));
                        }
                        else
                        {
                            Shrink(target, grid.Rows[row + 1] - grid.Rows[row]);
                        }
                    }
                }
            }

            return shape;

            // The first cell of a merged area has the borders of all of it, the others those at their own sides.
            void WriteFormat(CellFormat format, GridCell cell, int row, int column, bool isOrigin, Fill? fill)
            {
                int bottom = cell.Row + cell.RowSpan;
                int right = cell.Column + cell.ColumnSpan;
                if (GetBorder(column == cell.Column ? grid.Vertical[row, column] : null) is { } leftLine)
                {
                    format.BorderLeft = leftLine;
                }

                if (GetBorder(isOrigin || column + 1 == right ? grid.Vertical[row, right] : null) is { } rightLine)
                {
                    format.BorderRight = rightLine;
                }

                if (GetBorder(row == cell.Row ? grid.Horizontal[row, column] : null) is { } topLine)
                {
                    format.BorderTop = topLine;
                }

                if (GetBorder(isOrigin || row + 1 == bottom ? grid.Horizontal[bottom, column] : null) is { } bottomLine)
                {
                    format.BorderBottom = bottomLine;
                }

                if (fill is not null)
                {
                    format.Fill = fill;
                }
            }

            LineProperties? GetBorder(GridBorder? border)
            {
                if (border is null)
                {
                    return null;
                }

                if (!borders.TryGetValue(border, out LineProperties? line))
                {
                    borders.Add(border, line = builder.CreateBorder(border));
                }

                return line;
            }
        }

        private static string GetText(DetectedGrid grid, TextBlock?[] blocks, DetectedTableBuilder builder)
        {
            // Cells are in the order of their first rectangles, so those that begin in one row follow each other.
            return string.Join('\n', grid.Cells.Select(static (cell, i) => (cell.Row, Index: i)).GroupBy(static cell => cell.Row)
                .Select(row => string.Join('\t', row.Select(cell => blocks[cell.Index] is { } block ? builder.GetText(block) : string.Empty))));
        }

        private static void Shrink(TableCell cell, double height)
        {
            if (height >= (LineHeight * DefaultSize) + (2 * DefaultMargin))
            {
                return;
            }

            cell.Format.MarginTop = cell.Format.MarginBottom = Length.Zero;
            double size = Math.Clamp(Math.Floor(height / LineHeight), 1, DefaultSize);
            cell.EnsureTextBody().Paragraphs[0].EndProperties.Size = Length.FromPoints(size);
        }

        private void WriteText(TableCell cell, TextBlock block, in PdfRectangle bounds)
        {
            TextFlow flow = builder.PlaceLines(block);
            CellLayout layout = Place(bounds, block, flow);
            CellFormat format = cell.Format;
            format.MarginLeft = Length.FromPoints(layout.Left);
            format.MarginRight = Length.FromPoints(layout.Right);
            format.MarginTop = Length.FromPoints(layout.Top);
            format.MarginBottom = Length.FromPoints(layout.Bottom);
            format.Anchor = layout.Anchor;
            builder.Write(cell.EnsureTextBody(), block, flow);
        }

        // SR-IMP-018: the first row is a header when its text is bold or its cells are filled, and the next row is different.
        private bool HasHeader(Fill?[] fills)
        {
            IReadOnlyList<GridCell> cells = table.Grid.Cells;
            int[] first = [.. Enumerable.Range(0, cells.Count).Where(i => cells[i].Row == 0)];
            int[] second = [.. Enumerable.Range(0, cells.Count).Where(i => cells[i].Row == 1)];
            return second.Length != 0 && first.All(i => cells[i].RowSpan == 1)
                && ((IsBold(first) && !IsBold(second)) || (first.All(i => fills[i] is not null) && !second.Any(i => first.Any(k => Equals(fills[k], fills[i])))));
        }

        private bool IsBold(int[] cells)
        {
            TextBlock[] texts = [.. cells.Select(i => blocks[i]).OfType<TextBlock>()];
            return texts.Length != 0 && texts.All(static block => block.Lines.All(static line => line.Glyphs.All(static glyph => glyph.IsSpace || glyph.IsBold)));
        }
    }

    private string GetText(TextBlock block)
    {
        return boxes.GetText(block);
    }

    private TextFlow PlaceLines(TextBlock block)
    {
        return boxes.PlaceLines(block);
    }

    private void Write(TextBody body, TextBlock block, TextFlow flow)
    {
        boxes.Write(body, block, flow);
    }
}
