// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Calculation;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Charts;

/// <summary>Writes the caches of references from the cells (FR-CHM-340, FR-CHM-341, spec 16 section 6.15).</summary>
/// <param name="chart">The chart.</param>
/// <param name="workbook">Its workbook.</param>
internal sealed class ChartCacheWriter(Chart chart, ChartWorkbook workbook)
{
    private const string General = "General";

    // The last categories that were read: every series of most charts refers to the same ones.
    private (string Formula, bool HasNumbers, bool HasOthers)? _kinds;
    private ChartValueContent? _texts;

    private readonly ReferenceResolver _resolver = new(workbook, null, new DefinedNameResolver(workbook));
    private readonly NumberFormatContext _format = new(workbook.Options.FormatCulture, workbook.DateSystem, GeneralFormatMode.Cell);

    /// <summary>Gets or sets a value indicating whether a reference that leads to no cells loses its points, as after another workbook took the place of the old one.</summary>
    public bool ClearsUnresolved { get; init; }

    public System.Threading.CancellationToken Cancellation { get; init; }

    /// <summary>Gets the number of caches written.</summary>
    public int Written { get; private set; }

    /// <summary>Finds the cells of a reference.</summary>
    /// <param name="formula">The reference.</param>
    /// <param name="blocks">The rectangles in their order. Whole rows and columns end with the used cells.</param>
    /// <returns><see langword="false"/> when the text is no reference to cells of the workbook.</returns>
    public bool TryResolve(string formula, [NotNullWhen(true)] out IReadOnlyList<ReferenceBlock>? blocks)
    {
        blocks = null;
        if (!_resolver.TryResolveChartReference(formula, out ReferenceValue? value) || value.Kind != ReferenceValueKind.Blocks || value.Blocks.Count == 0)
        {
            return false;
        }

        var found = new List<ReferenceBlock>(value.Blocks.Count);
        foreach (ReferenceBlock block in value.Blocks)
        {
            found.Add(block.IsWholeHeight || block.IsWholeWidth ? block.ClipToUsedRange() : block);
        }

        blocks = found;
        return true;
    }

    /// <summary>Finds the cells that a reference covers now or can come to cover: whole rows and columns are not cut at the used cells.</summary>
    /// <param name="formula">The reference.</param>
    /// <param name="blocks">The rectangles.</param>
    /// <returns><see langword="false"/> when the text is no reference to cells of the workbook.</returns>
    public bool TryResolveWhole(string formula, [NotNullWhen(true)] out IReadOnlyList<ReferenceBlock>? blocks)
    {
        blocks = _resolver.TryResolveChartReference(formula, out ReferenceValue? value) && value.Kind == ReferenceValueKind.Blocks ? value.Blocks : null;
        return blocks is not null;
    }

    /// <summary>Tells whether a reference covers a cell with a formula.</summary>
    /// <param name="formula">The reference.</param>
    /// <returns>The answer.</returns>
    public bool HasFormulas(string formula)
    {
        if (TryResolve(formula, out IReadOnlyList<ReferenceBlock>? blocks))
        {
            foreach (WalkedCell cell in GetCells(blocks))
            {
                if (cell.HasFormula)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Writes the cache of a dimension or a text. One without a reference, or whose reference leads to no cells, stays as it is.</summary>
    /// <param name="holder">The dimension or text.</param>
    public void Write(ChartElement holder)
    {
        if (ChartReferences.GetFormula(holder) is not { } formula)
        {
            return;
        }

        if (!TryResolve(formula, out IReadOnlyList<ReferenceBlock>? blocks))
        {
            if (ClearsUnresolved && holder is ChartValues gone)
            {
                gone.SetContent(gone.IsNumeric ? ChartValueContent.OfNumbers(formula, gone.FormatCode, 0, new NumericValueStore()) : ChartValueContent.OfTexts(formula, 0, []));
            }
            else if (ClearsUnresolved && holder is ChartText lost)
            {
                lost.SetReference(formula, null);
            }

            return;
        }

        long count = 0;
        foreach (ReferenceBlock block in blocks)
        {
            count += block.CellCount;
        }

        ResourceLimits limits = chart.Presentation?.Slides.Limits ?? ResourceLimits.Server;
        if (count > limits.MaxChartDimensionPoints)
        {
            chart.Data.Reporter.ThrowLimitExceeded(LimitIds.MaxChartDimensionPoints, limits.MaxChartDimensionPoints, count);
        }

        if (holder is ChartText text)
        {
            text.SetReference(formula, ReadName(blocks));
        }
        else if (holder is ChartValues values)
        {
            values.SetContent(Read(values, formula, blocks));
        }

        Written++;
    }

    private CellWalk GetCells(IReadOnlyList<ReferenceBlock> blocks)
    {
        return new CellWalk(this, blocks);
    }

    private WalkedCell GetCell(Worksheet sheet, int row, int column)
    {
        _ = sheet.Store.TryGet(row, column, out CellRecord record);
        return new WalkedCell(this, sheet, row, column, record);
    }

    // The first read of a formula without a value calculates it, which can fill other cells too.
    private CellValue Calculate(in WalkedCell cell, in CellRecord record)
    {
        (_kinds, _texts) = (null, null);
        return cell.Sheet.Workbook.Calculation.ReadValue(cell.Sheet, cell.Row, cell.Column, in record);
    }

    private ChartValueContent Read(ChartValues values, string formula, IReadOnlyList<ReferenceBlock> blocks)
    {
        bool isLabel = values.Dimension is ChartDimension.DataLabelRange or ChartDimension.EntityIds;
        bool isColor = values.Dimension == ChartDimension.ColorValues;
        if (values.Dimension is not (ChartDimension.Categories or ChartDimension.XValues) && !isLabel && !isColor)
        {
            return ReadNumbers(values, formula, blocks);
        }

        if (values.Dimension == ChartDimension.Categories && blocks is [{ FirstRow: var top, LastRow: var bottom, FirstColumn: var left, LastColumn: var right } block])
        {
            // The path of a single leaf is one line of cells too.
            bool isPath = values.Parent is ChartSeries { GroupOrNull: { } group } && ChartDataLayout.GetShape(group) is ChartLayoutShape.Hierarchy or ChartLayoutShape.Geography
                && (chart.Data.PlotBy == PlotBy.Columns ? right > left && bottom == top : bottom > top && right == left);
            if (isPath || (bottom > top && right > left))
            {
                return ReadLevels(formula, block);
            }
        }

        // Without any value the kind stays what it was.
        (bool hasNumbers, bool hasOthers) = GetKinds(formula, blocks);

        // A map is colored by numbers as soon as it has one.
        bool isNumeric = isColor ? hasNumbers || (!hasOthers && values.Content.Levels.IsEmpty) : !hasOthers && (hasNumbers || values.IsNumeric);
        return !isLabel && isNumeric ? ReadNumbers(values, formula, blocks) : ReadTexts(formula, blocks);
    }

    // What PowerPoint writes (spec 16 section 6.15): a hidden cell takes no index; a blank has no point; #N/A keeps its token; any other text or error is 0, TRUE is 1.
    private ChartValueContent ReadNumbers(ChartValues values, string formula, IReadOnlyList<ReferenceBlock> blocks)
    {
        var numbers = new NumericValueStore();
        string? format = null;
        int index = 0;
        int cellIndex = 0;
        ChartValueContent before = values.Content;
        foreach (WalkedCell cell in GetCells(blocks))
        {
            string own = cell.NumberFormatCode;
            format ??= own;
            int source = cellIndex++;
            if (!IsShown(cell))
            {
                continue;
            }

            CellValue value = cell.Value;
            string? pointFormat = string.Equals(own, format, StringComparison.Ordinal) ? null : own;
            if (cell.HasFormula && value is { Kind: CellValueKind.Empty } or { Kind: CellValueKind.Error, Error: CellError.Name })
            {
                // A function that is not supported keeps what the chart showed (FR-CHM-313, FR-CHM-340).
                if (before.Numbers is not null && source < before.PointCount && before.Numbers.Get(source) is { Kind: ChartValueKind.Number } kept)
                {
                    _ = numbers.TryAdd(index, kept.Number, pointFormat);
                }
            }
            else if (value.Kind == CellValueKind.Number)
            {
                _ = numbers.TryAdd(index, value.Number, pointFormat);
            }
            else if (value is { Kind: CellValueKind.Error, Error: CellError.NA })
            {
                _ = numbers.TryAddError(index, WorkbookPackageWriter.ErrorLiteral(value));
            }
            else if (value.Kind != CellValueKind.Empty)
            {
                _ = numbers.TryAdd(index, value is { Kind: CellValueKind.Boolean, Boolean: true } ? 1 : 0, pointFormat);
            }

            index++;
        }

        return ChartValueContent.OfNumbers(formula, format ?? General, index, numbers);
    }

    private (bool HasNumbers, bool HasOthers) GetKinds(string formula, IReadOnlyList<ReferenceBlock> blocks)
    {
        if (_kinds is { } known && known.Formula == formula)
        {
            return (known.HasNumbers, known.HasOthers);
        }

        bool hasNumbers = false;
        bool hasOthers = false;
        foreach (WalkedCell cell in GetCells(blocks))
        {
            CellValueKind kind = cell.Value.Kind;
            hasNumbers |= kind == CellValueKind.Number;
            hasOthers |= kind is not (CellValueKind.Number or CellValueKind.Empty);
        }

        _kinds = (formula, hasNumbers, hasOthers);
        return (hasNumbers, hasOthers);
    }

    private ChartValueContent ReadTexts(string formula, IReadOnlyList<ReferenceBlock> blocks)
    {
        if (_texts is { } known && known.Formula == formula)
        {
            return known;
        }

        List<string?> texts = [];
        foreach (WalkedCell cell in GetCells(blocks))
        {
            if (IsShown(cell))
            {
                texts.Add(GetText(cell));
            }
        }

        _texts = ChartValueContent.OfTexts(formula, texts.Count, texts.ToArray());
        return _texts;
    }

    // The level next to the values is the first one.
    private ChartValueContent ReadLevels(string formula, ReferenceBlock block)
    {
        bool byColumns = chart.Data.PlotBy == PlotBy.Columns;
        int lines = byColumns ? block.LastColumn - block.FirstColumn + 1 : block.LastRow - block.FirstRow + 1;
        int first = byColumns ? block.FirstRow : block.FirstColumn;
        int last = byColumns ? block.LastRow : block.LastColumn;
        List<int> positions = [];
        for (int position = first; position <= last; position++)
        {
            if (!chart.PlotVisibleOnly || !(byColumns ? block.Sheet.IsRowHidden(position) : block.Sheet.IsColumnHidden(position)))
            {
                positions.Add(position);
            }
        }

        string?[][] levels = new string?[lines][];
        for (int level = 0; level < lines; level++)
        {
            levels[level] = new string?[positions.Count];
            for (int index = 0; index < positions.Count; index++)
            {
                WalkedCell cell = byColumns ? GetCell(block.Sheet, positions[index], block.LastColumn - level) : GetCell(block.Sheet, block.LastRow - level, positions[index]);
                levels[level][index] = IsShown(cell) ? GetText(cell) : null;
            }
        }

        return ChartValueContent.OfTexts(formula, positions.Count, levels);
    }

    private string? ReadName(IReadOnlyList<ReferenceBlock> blocks)
    {
        string? name = null;
        foreach (WalkedCell cell in GetCells(blocks))
        {
            if (GetText(cell) is { } part)
            {
                name = name is null ? part : name + " " + part;
            }
        }

        return name;
    }

    private string? GetText(in WalkedCell cell)
    {
        CellValue value = cell.Value;
        return value.Kind switch
        {
            CellValueKind.Text => value.Text,
            CellValueKind.Number => NumberFormatter.Format(value.Number, NumberFormatCode.Parse(cell.NumberFormatCode), _format).Text,
            CellValueKind.Boolean => value.Boolean ? "TRUE" : "FALSE",
            CellValueKind.Error => WorkbookPackageWriter.ErrorLiteral(value),
            _ => null,
        };
    }

    private bool IsShown(in WalkedCell cell)
    {
        return !chart.PlotVisibleOnly || !cell.IsHidden;
    }

    /// <summary>A cell with its record, which is looked up once: a chart can have many thousands of cells.</summary>
    private readonly struct WalkedCell(ChartCacheWriter writer, Worksheet sheet, int row, int column, in CellRecord record)
    {
        private readonly CellRecord _record = record;

        public Worksheet Sheet => sheet;

        public int Row => row;

        public int Column => column;

        /// <summary>Gets a value indicating whether <see cref="Cell.Formula"/> of the cell has a text.</summary>
        public bool HasFormula => _record.Formula is not null;

        public string NumberFormatCode => _record.NumberFormat ?? General;

        public CellValue Value => CalculationModes.IsUncachedFormula(_record) ? writer.Calculate(this, _record) : _record.Value;

        public bool IsHidden => sheet.IsRowHidden(row) || sheet.IsColumnHidden(column);
    }

    /// <summary>Goes through the cells of blocks, row by row.</summary>
    private struct CellWalk(ChartCacheWriter writer, IReadOnlyList<ReferenceBlock> blocks)
    {
        private int _next;
        private ReferenceBlock _block;
        private int _row;
        private int _column;
        private int _cells;

        public readonly WalkedCell Current => writer.GetCell(_block.Sheet, _row, _column);

        public readonly CellWalk GetEnumerator()
        {
            return this;
        }

        public bool MoveNext()
        {
            if (_next > 0 && _column < _block.LastColumn)
            {
                _column++;
            }
            else if (_next > 0 && _row < _block.LastRow)
            {
                _row++;
                _column = _block.FirstColumn;
            }
            else
            {
                do
                {
                    if (_next == blocks.Count)
                    {
                        return false;
                    }

                    _block = blocks[_next++];
                }
                while (_block.IsEmpty);

                _row = _block.FirstRow;
                _column = _block.FirstColumn;
            }

            if ((_cells++ & 0xFFF) == 0)
            {
                writer.Cancellation.ThrowIfCancellationRequested();
            }

            return true;
        }
    }
}
