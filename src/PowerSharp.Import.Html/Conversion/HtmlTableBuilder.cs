// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Import.Html;

/// <summary>Makes a table shape of a table of the document (FR-IMP-385, SR-IMP-081).</summary>
/// <remarks>
/// Borders are drawn as with <c>border-collapse: collapse</c>, because the cells of a presentation have no space between them: where several boxes have a border at the same place, the rules of
/// CSS 2.2 section 17.6.2.1 choose one. The look of what the document does not format is that of the default table style of the presentation, or none without
/// <see cref="HtmlImportOptions.InheritTargetFormatting"/>.
/// </remarks>
internal sealed class HtmlTableBuilder
{
    /// <summary>The size of text in a table or a text box without a size of its own.</summary>
    internal const double TextSizePoints = 18;

    private const double HorizontalMargin = 7.2;
    private const double VerticalMargin = 3.6;
    private const double LineHeight = 1.2;
    private const int MinCharacters = 4;
    private const int MaxCharacters = 40;
    private const double MinColumnPoints = 2 * HorizontalMargin;
    private const double MaxBorderPoints = 1584;

    private static readonly LineProperties s_noLine = new(fill: Fill.None);

    private readonly HtmlConversion _conversion;
    private readonly TableGrid _grid;
    private readonly bool _writesAll;
    private readonly InlineFormat _table;
    private readonly CellContent[] _contents;
    private readonly int[,] _owners;
    private readonly double _textSize;
    private readonly double[] _widths;
    private readonly double[] _heights;

    /// <summary>Lays a table out.</summary>
    /// <param name="conversion">The document, for text of the size that tables have.</param>
    /// <param name="block">The table.</param>
    /// <param name="widthPoints">The width of the content area.</param>
    internal HtmlTableBuilder(HtmlConversion conversion, HtmlTableBlock block, double widthPoints)
    {
        _conversion = conversion;
        _grid = block.Grid;
        _writesAll = !conversion.Options.InheritTargetFormatting;
        _textSize = conversion.Options.BaseFontSize?.ToPoints() ?? TextSizePoints;
        _table = conversion.FormatOf(block.Table);
        _contents = ReadContents(out _owners);
        _widths = GetWidths(block.Table, widthPoints);
        _heights = GetHeights();
        foreach (HtmlNode caption in _grid.Captions)
        {
            InlineFormat format = conversion.Derive(_table, caption, conversion.Cascade.Compute(caption, _table.Style), isInline: false);
            if (format.Style.Display != DisplayKind.None)
            {
                Caption.AddRange(BlockBuilder.BuildContent(conversion, caption, format));
            }
        }
    }

    /// <summary>Gets the paragraphs of the caption.</summary>
    internal List<HtmlTextBlock> Caption { get; } = [];

    /// <summary>Gets the height of the table in points, estimated.</summary>
    internal double Height => _heights.Sum();

    /// <summary>Adds the table to a slide.</summary>
    /// <param name="shapes">The shapes of the slide.</param>
    /// <param name="left">The left edge in points.</param>
    /// <param name="top">The top edge in points.</param>
    /// <returns>The table.</returns>
    internal Table AddTo(ShapeCollection shapes, double left, double top)
    {
        Length[] widths = [.. _widths.Select(Length.FromPoints)];
        Length[] heights = [.. _heights.Select(Length.FromPoints)];
        var bounds = new Rect2D(
            Length.FromPoints(left),
            Length.FromPoints(top),
            new Length(widths.Sum(static width => width.Emu)),
            new Length(heights.Sum(static height => height.Emu)));
        bool hasHeader = _grid.Cells.TakeWhile(static cell => cell.Row == 0).All(static cell => cell.Node.IsElement("th"));
        Table table = shapes.AddTable(_grid.RowCount, widths.Length, bounds, new AddTableOptions
        {
            Style = _writesAll ? new NoTableStyle() : null,
            Options = new TableOptions(hasHeader, false, false, false, !_writesAll, false, false),
            ColumnWidths = widths,
            Fit = TableFitMode.None,
        });
        for (int i = 0; i < heights.Length; i++)
        {
            table.Rows[i].Height = heights[i];
        }

        StyleMapper mapper = _conversion.GetShapeMapper();
        for (int i = 0; i < _contents.Length; i++)
        {
            _conversion.Guard.Tick();
            GridCell cell = _grid.Cells[i];
            if (cell.RowSpan * cell.ColumnSpan > 1)
            {
                _ = table.MergeCells(new TableRange(cell.Row, cell.Column, cell.RowSpan, cell.ColumnSpan));
            }

            WriteText(table[cell.Row, cell.Column].EnsureTextBody(), _contents[i].Blocks, mapper);
            WriteFormat(table, cell, _contents[i]);
        }

        return table;
    }

    /// <summary>Replaces the only paragraph of a new text body.</summary>
    /// <param name="body">The text body.</param>
    /// <param name="blocks">The paragraphs; without any the text body stays empty.</param>
    /// <param name="mapper">Makes the paragraphs.</param>
    internal static void WriteText(TextBody body, IReadOnlyList<HtmlTextBlock> blocks, StyleMapper mapper)
    {
        var starts = new NumberStarts();
        int count = 0;
        foreach (HtmlTextBlock block in blocks)
        {
            _ = body.InsertParagraph(count++, mapper.Map(block, startAt: starts.StartOf(block.Marker)));
        }

        for (int i = body.Paragraphs.Count - 1; count > 0 && i >= count; i--)
        {
            body.RemoveParagraphAt(i);
        }
    }

    // A size in points, or null when it is none or a share of something that has no size.
    private static double? Resolve(CssSize size, double whole)
    {
        return size.Kind switch
        {
            CssSizeKind.Points => size.Value,
            CssSizeKind.Percentage => size.Value * whole,
            _ => null,
        };
    }

    private CellContent[] ReadContents(out int[,] owners)
    {
        var contents = new CellContent[_grid.Cells.Count];
        owners = new int[_grid.RowCount, _grid.Columns.Count];
        for (int row = 0; row < _grid.RowCount; row++)
        {
            for (int column = 0; column < _grid.Columns.Count; column++)
            {
                owners[row, column] = -1;
            }
        }

        HtmlNode? rowNode = null;
        InlineFormat? group = null;
        InlineFormat? rowFormat = null;
        for (int i = 0; i < contents.Length; i++)
        {
            GridCell cell = _grid.Cells[i];
            if (!ReferenceEquals(rowNode, cell.RowNode))
            {
                if (!ReferenceEquals(rowNode?.Parent, cell.RowNode.Parent))
                {
                    group = Derive(_table, cell.RowNode.Parent!);
                }

                rowNode = cell.RowNode;
                rowFormat = Derive(group!, rowNode);
            }

            InlineFormat format = Derive(rowFormat!, cell.Node);
            List<HtmlTextBlock> blocks = BlockBuilder.BuildContent(_conversion, cell.Node, format);
            contents[i] = new CellContent(format, rowFormat!, group!, blocks);
            for (int row = cell.Row; row < cell.Row + cell.RowSpan; row++)
            {
                for (int column = cell.Column; column < cell.Column + cell.ColumnSpan; column++)
                {
                    owners[row, column] = i;
                }
            }
        }

        return contents;

        InlineFormat Derive(InlineFormat parent, HtmlNode node)
        {
            return _conversion.Derive(parent, node, _conversion.Cascade.Compute(node, parent.Style), isInline: false);
        }
    }

    private double[] GetWidths(HtmlNode table, double available)
    {
        int count = _grid.Columns.Count;
        double? declaredTable = Resolve(BlockBuilder.SizeOf(table, _table.Style, CssProperty.Width), available);
        double whole = Math.Min(available, declaredTable ?? available);
        double?[] declared = new double?[count];
        double[] characters = new double[count];
        for (int column = 0; column < count; column++)
        {
            if (_grid.Columns[column] is { } node)
            {
                declared[column] = Resolve(BlockBuilder.SizeOf(node, _conversion.Cascade.Compute(node, _table.Style), CssProperty.Width), whole);
            }
        }

        for (int i = 0; i < _contents.Length; i++)
        {
            GridCell cell = _grid.Cells[i];
            CellContent content = _contents[i];
            double length = (double)LongestLine(content.Blocks) / cell.ColumnSpan;
            for (int column = cell.Column; column < cell.Column + cell.ColumnSpan; column++)
            {
                characters[column] = Math.Max(characters[column], length);
            }

            if (cell.ColumnSpan == 1 && Resolve(BlockBuilder.SizeOf(cell.Node, content.Format.Style, CssProperty.Width), whole) is { } own)
            {
                declared[cell.Column] = Math.Max(declared[cell.Column] ?? 0, own);
            }
        }

        double fixedWidth = declared.Sum(static width => width ?? 0);
        double weights = Enumerable.Range(0, count).Where(column => declared[column] is null).Sum(Weight);
        double rest = weights > 0 ? Math.Max(whole - fixedWidth, whole * weights / (weights + (MaxCharacters * declared.Count(static width => width is not null)))) : 0;
        double[] widths = [.. Enumerable.Range(0, count).Select(column => Math.Max(MinColumnPoints, declared[column] ?? (rest * Weight(column) / weights)))];
        double sum = widths.Sum();
        double target = declaredTable is not null || weights > 0 ? whole : Math.Min(whole, sum);
        return [.. widths.Select(width => Math.Max(1, width * target / sum))];

        double Weight(int column)
        {
            return Math.Clamp(characters[column], MinCharacters, MaxCharacters);
        }
    }

    // In characters.
    private static int LongestLine(List<HtmlTextBlock> blocks)
    {
        int longest = 0;
        foreach (HtmlTextBlock block in blocks)
        {
            int length = 0;
            foreach (char c in block.Text)
            {
                length = c == '\n' ? 0 : length + 1;
                longest = Math.Max(longest, length);
            }
        }

        return longest;
    }

    private double[] GetHeights()
    {
        double[] heights = new double[_grid.RowCount];
        Array.Fill(heights, (_textSize * LineHeight) + (2 * VerticalMargin));
        foreach (bool spans in (ReadOnlySpan<bool>)[false, true])
        {
            for (int i = 0; i < _contents.Length; i++)
            {
                GridCell cell = _grid.Cells[i];
                if (cell.RowSpan > 1 != spans)
                {
                    continue;
                }

                CellContent content = _contents[i];
                double width = _widths.AsSpan(cell.Column, cell.ColumnSpan).ToArray().Sum() - MarginOf(content, BoxSide.Left) - MarginOf(content, BoxSide.Right);
                double height = TextRoom.Estimate(content.Blocks, width, _textSize) + MarginOf(content, BoxSide.Top) + MarginOf(content, BoxSide.Bottom);
                if (content.Format.Style.Height is { Kind: CssSizeKind.Points } own)
                {
                    height = Math.Max(height, own.Value);
                }

                int last = cell.Row + cell.RowSpan - 1;
                for (int row = cell.Row; row < last; row++)
                {
                    height -= heights[row];
                }

                heights[last] = Math.Max(heights[last], height);
            }
        }

        return heights;
    }

    private double MarginOf(CellContent content, BoxSide side)
    {
        return DeclaredMargin(content, side) ?? (side is BoxSide.Left or BoxSide.Right ? HorizontalMargin : VerticalMargin);
    }

    private double? DeclaredMargin(CellContent content, BoxSide side)
    {
        CssProperty property = side switch
        {
            BoxSide.Left => CssProperty.PaddingLeft,
            BoxSide.Right => CssProperty.PaddingRight,
            BoxSide.Top => CssProperty.PaddingTop,
            _ => CssProperty.PaddingBottom,
        };
        return _writesAll || content.Format.Style.IsDeclared(property) ? content.Format.Style.PaddingPoints(side) : null;
    }

    private void WriteFormat(Table table, in GridCell cell, CellContent content)
    {
        ComputedStyle style = content.Format.Style;
        CellFormat format = table[cell.Row, cell.Column].Format;
        format.MarginLeft = Margin(BoxSide.Left);
        format.MarginRight = Margin(BoxSide.Right);
        format.MarginTop = Margin(BoxSide.Top);
        format.MarginBottom = Margin(BoxSide.Bottom);
        if (_writesAll || style.IsDeclared(CssProperty.VerticalAlign))
        {
            format.Anchor = style.VerticalAlign.Kind switch
            {
                VerticalAlignKind.Middle => TextAnchor.Center,
                VerticalAlignKind.Bottom or VerticalAlignKind.TextBottom => TextAnchor.Bottom,
                _ => TextAnchor.Top,
            };
        }

        Fill? fill = FillOf(content);
        int lastRow = cell.Row + cell.RowSpan - 1;
        int lastColumn = cell.Column + cell.ColumnSpan - 1;
        for (int row = cell.Row; row <= lastRow; row++)
        {
            for (int column = cell.Column; column <= lastColumn; column++)
            {
                // The first cell of a merged area has the borders of all of it, the others those at their own sides.
                bool isFirst = row == cell.Row && column == cell.Column;
                CellFormat own = table[row, column].Format;
                own.Fill = fill;
                if (column == cell.Column && EdgeOf(row, column, BoxSide.Left) is { } left)
                {
                    own.BorderLeft = left;
                }

                if ((isFirst || column == lastColumn) && EdgeOf(row, lastColumn, BoxSide.Right) is { } right)
                {
                    own.BorderRight = right;
                }

                if (row == cell.Row && EdgeOf(row, column, BoxSide.Top) is { } top)
                {
                    own.BorderTop = top;
                }

                if ((isFirst || row == lastRow) && EdgeOf(lastRow, column, BoxSide.Bottom) is { } bottom)
                {
                    own.BorderBottom = bottom;
                }
            }
        }

        Length? Margin(BoxSide side)
        {
            return DeclaredMargin(content, side) is { } points ? StyleMapper.LengthOf(points, MaxBorderPoints) : null;
        }
    }

    // What lies behind a cell shows through one without a background.
    private Fill? FillOf(CellContent content)
    {
        foreach (InlineFormat format in (ReadOnlySpan<InlineFormat>)[content.Format, content.Row, content.Group, _table])
        {
            CssColor color = format.Style.BackgroundColor;
            if (color.IsCurrentColor || color.Alpha > 0)
            {
                return Fill.Solid(StyleMapper.ColorOf(color, format.Style.Color));
            }
        }

        return _writesAll ? Fill.None : null;
    }

    // The border at a side of a place of the grid, or null when no box there declares one, so that the style of the table draws it.
    private LineProperties? EdgeOf(int row, int column, BoxSide side)
    {
        (int otherRow, int otherColumn, BoxSide opposite) = side switch
        {
            BoxSide.Left => (row, column - 1, BoxSide.Right),
            BoxSide.Right => (row, column + 1, BoxSide.Left),
            BoxSide.Top => (row - 1, column, BoxSide.Bottom),
            _ => (row + 1, column, BoxSide.Top),
        };

        // The order is that of the standard for borders of the same width and style: the cell, then the row, the group and the table, and of two cells the upper or left one.
        bool isOwnFirst = side is BoxSide.Right or BoxSide.Bottom;
        Border best = default;
        for (int layer = 0; layer < 4; layer++)
        {
            Offer(ref best, isOwnFirst ? BorderOf(layer, row, column, side) : BorderOf(layer, otherRow, otherColumn, opposite));
            Offer(ref best, isOwnFirst ? BorderOf(layer, otherRow, otherColumn, opposite) : BorderOf(layer, row, column, side));
        }

        if (!best.IsDeclared)
        {
            return _writesAll ? s_noLine : null;
        }

        if (best.Side.WidthPoints <= 0)
        {
            return s_noLine;
        }

        (PresetLineDash dash, CompoundLine compound) = best.Side.Style switch
        {
            BorderStyleKind.Dashed => (PresetLineDash.Dash, CompoundLine.Single),
            BorderStyleKind.Dotted => (PresetLineDash.SystemDot, CompoundLine.Single),
            BorderStyleKind.Double => (PresetLineDash.Solid, CompoundLine.Double),
            _ => (PresetLineDash.Solid, CompoundLine.Single),
        };
        ColorSpec color = StyleMapper.ColorOf(best.Side.Color ?? best.Current, best.Current);
        return new LineProperties(StyleMapper.LengthOf(best.Side.WidthPoints, MaxBorderPoints), LineCap.Flat, compound, fill: Fill.Solid(color), dash: LineDash.Preset(dash));
    }

    // hidden wins, then the wider border, then the stronger style (CSS 2.2 section 17.6.2.1).
    private static void Offer(ref Border best, Border other)
    {
        if (!other.IsDeclared)
        {
            return;
        }

        if (!best.IsDeclared || Rank(other).CompareTo(Rank(best)) > 0)
        {
            best = other;
        }

        static (bool IsHidden, double Width, int Style) Rank(Border border)
        {
            int style = border.Side.Style switch
            {
                BorderStyleKind.Double => 8,
                BorderStyleKind.Solid => 7,
                BorderStyleKind.Dashed => 6,
                BorderStyleKind.Dotted => 5,
                BorderStyleKind.Ridge => 4,
                BorderStyleKind.Outset => 3,
                BorderStyleKind.Groove => 2,
                BorderStyleKind.Inset => 1,
                _ => 0,
            };
            return (border.Side.Style == BorderStyleKind.Hidden, border.Side.WidthPoints, style);
        }
    }

    // Layer 0 is the cell, 1 its row, 2 its group and 3 the table. A row and a group have borders only at their outside.
    private Border BorderOf(int layer, int row, int column, BoxSide side)
    {
        bool isInside = row >= 0 && column >= 0 && row < _grid.RowCount && column < _grid.Columns.Count;
        if (!isInside || _owners[row, column] < 0)
        {
            return default;
        }

        CellContent content = _contents[_owners[row, column]];
        bool isAtEnd = side switch
        {
            BoxSide.Left => column == 0,
            BoxSide.Right => column == _grid.Columns.Count - 1,
            BoxSide.Top => row == 0 || (layer == 2 && !ReferenceEquals(GroupAt(row - 1, column), content.Group)),
            _ => row == _grid.RowCount - 1 || (layer == 2 && !ReferenceEquals(GroupAt(row + 1, column), content.Group)),
        };
        if (layer > 0 && !isAtEnd && !(layer == 1 && side is BoxSide.Top or BoxSide.Bottom))
        {
            return default;
        }

        ComputedStyle style = (layer switch
        {
            0 => content.Format,
            1 => content.Row,
            2 => content.Group,
            _ => _table,
        }).Style;
        CssProperty property = side switch
        {
            BoxSide.Left => CssProperty.BorderLeftStyle,
            BoxSide.Right => CssProperty.BorderRightStyle,
            BoxSide.Top => CssProperty.BorderTopStyle,
            _ => CssProperty.BorderBottomStyle,
        };
        return style.IsDeclared(property) ? new Border(true, style.Border(side), style.Color) : default;
    }

    private InlineFormat? GroupAt(int row, int column)
    {
        return _owners[row, column] is var owner and >= 0 ? _contents[owner].Group : null;
    }

    private sealed record CellContent(InlineFormat Format, InlineFormat Row, InlineFormat Group, List<HtmlTextBlock> Blocks);

    private readonly record struct Border(bool IsDeclared, BorderSide Side, CssColor Current);
}
