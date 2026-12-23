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

    private readonly ReferenceResolver _resolver = new(workbook, null, new DefinedNameResolver(workbook));
    private readonly NumberFormatContext _format = new(workbook.Options.FormatCulture, workbook.DateSystem, GeneralFormatMode.Cell);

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

    /// <summary>Tells whether a reference covers a cell with a formula.</summary>
    /// <param name="formula">The reference.</param>
    /// <returns>The answer.</returns>
    public bool HasFormulas(string formula)
    {
        if (TryResolve(formula, out IReadOnlyList<ReferenceBlock>? blocks))
        {
            foreach (Cell cell in GetCells(blocks))
            {
                if (cell.Formula is not null)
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
        if (ChartReferences.GetFormula(holder) is not { } formula || !TryResolve(formula, out IReadOnlyList<ReferenceBlock>? blocks))
        {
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
    }

    private static IEnumerable<Cell> GetCells(IReadOnlyList<ReferenceBlock> blocks)
    {
        foreach (ReferenceBlock block in blocks)
        {
            for (int row = block.FirstRow; row <= block.LastRow; row++)
            {
                for (int column = block.FirstColumn; column <= block.LastColumn; column++)
                {
                    yield return block.Sheet[row, column];
                }
            }
        }
    }

    private ChartValueContent Read(ChartValues values, string formula, IReadOnlyList<ReferenceBlock> blocks)
    {
        bool isLabel = values.Dimension is ChartDimension.DataLabelRange or ChartDimension.EntityIds;
        if (values.Dimension is not (ChartDimension.Categories or ChartDimension.XValues) && !isLabel)
        {
            return ReadNumbers(formula, blocks);
        }

        if (values.Dimension == ChartDimension.Categories && blocks is [{ FirstRow: var top, LastRow: var bottom, FirstColumn: var left, LastColumn: var right } block] && bottom > top && right > left)
        {
            return ReadLevels(formula, block);
        }

        // Without any value the kind stays what it was.
        bool hasNumbers = false;
        bool hasOthers = false;
        foreach (Cell cell in GetCells(blocks))
        {
            CellValueKind kind = cell.Value.Kind;
            hasNumbers |= kind == CellValueKind.Number;
            hasOthers |= kind is not (CellValueKind.Number or CellValueKind.Empty);
        }

        return !isLabel && !hasOthers && (hasNumbers || values.IsNumeric) ? ReadNumbers(formula, blocks) : ReadTexts(formula, blocks);
    }

    private ChartValueContent ReadNumbers(string formula, IReadOnlyList<ReferenceBlock> blocks)
    {
        var numbers = new NumericValueStore();
        string? format = null;
        int index = 0;
        foreach (Cell cell in GetCells(blocks))
        {
            string own = cell.NumberFormatCode;
            format ??= own;
            CellValue value = cell.Value;
            if (IsShown(cell))
            {
                if (value.Kind == CellValueKind.Number)
                {
                    _ = numbers.TryAdd(index, value.Number, string.Equals(own, format, StringComparison.Ordinal) ? null : own);
                }
                else if (value is { Kind: CellValueKind.Error, Error: CellError.NA })
                {
                    _ = numbers.TryAddError(index, WorkbookPackageWriter.ErrorLiteral(value));
                }
            }

            index++;
        }

        return ChartValueContent.OfNumbers(formula, format ?? General, index, numbers);
    }

    private ChartValueContent ReadTexts(string formula, IReadOnlyList<ReferenceBlock> blocks)
    {
        List<string?> texts = [];
        foreach (Cell cell in GetCells(blocks))
        {
            texts.Add(IsShown(cell) ? GetText(cell) : null);
        }

        return ChartValueContent.OfTexts(formula, texts.Count, texts.ToArray());
    }

    // The level next to the values is the first one.
    private ChartValueContent ReadLevels(string formula, ReferenceBlock block)
    {
        bool byColumns = chart.Data.PlotBy == PlotBy.Columns;
        int lines = byColumns ? block.LastColumn - block.FirstColumn + 1 : block.LastRow - block.FirstRow + 1;
        int count = byColumns ? block.LastRow - block.FirstRow + 1 : block.LastColumn - block.FirstColumn + 1;
        string?[][] levels = new string?[lines][];
        for (int level = 0; level < lines; level++)
        {
            levels[level] = new string?[count];
            for (int index = 0; index < count; index++)
            {
                Cell cell = byColumns ? block.Sheet[block.FirstRow + index, block.LastColumn - level] : block.Sheet[block.LastRow - level, block.FirstColumn + index];
                levels[level][index] = IsShown(cell) ? GetText(cell) : null;
            }
        }

        return ChartValueContent.OfTexts(formula, count, levels);
    }

    private string? ReadName(IReadOnlyList<ReferenceBlock> blocks)
    {
        string? name = null;
        foreach (Cell cell in GetCells(blocks))
        {
            if (GetText(cell) is { } part)
            {
                name = name is null ? part : name + " " + part;
            }
        }

        return name;
    }

    private string? GetText(Cell cell)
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

    private bool IsShown(Cell cell)
    {
        return !chart.PlotVisibleOnly || !cell.IsHidden;
    }
}
