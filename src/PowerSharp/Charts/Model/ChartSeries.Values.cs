// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Charts;

public sealed partial class ChartSeries
{
    /// <summary>Sets the name. When it comes from a cell, the cell is changed.</summary>
    /// <param name="name">The name.</param>
    /// <exception cref="ChartWorkbookException">The name comes from a cell, and the chart has no workbook that can be read.</exception>
    /// <exception cref="Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public void SetName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        ChartDataEditor.Run(Chart, editor =>
        {
            if (Name.Formula is not { } formula)
            {
                Name.SetLiteral(name);
                return;
            }

            if (!new ChartCacheWriter(editor.Chart, editor.Workbook).TryResolve(formula, out IReadOnlyList<ReferenceBlock>? blocks))
            {
                throw new InvalidOperationException("The name of the series refers to no cell (" + formula + ").");
            }

            // A name can be put together from several cells.
            bool isFirst = true;
            foreach (ReferenceBlock block in blocks)
            {
                for (int row = block.FirstRow; row <= block.LastRow; row++)
                {
                    for (int column = block.FirstColumn; column <= block.LastColumn; column++)
                    {
                        block.Sheet[row, column].SetValue(isFirst ? name : null);
                        isFirst = false;
                    }
                }
            }

            TouchSame(editor, formula);
        });
    }

    /// <summary>Sets the values: the Y values of scatter and bubble series, the sizes of a treemap or sunburst, and the numbers that color a region map. The range of the series grows or shrinks to their number, which can differ from the number of categories (FR-CHM-252).</summary>
    /// <param name="values">The values; <see langword="null"/> is a blank.</param>
    /// <exception cref="ArgumentException">A value is not finite, or the worksheet has no room for the values.</exception>
    /// <exception cref="InvalidOperationException">The series refers to several ranges, and the number of values is another one than that of the cells.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public void SetValues(IReadOnlyList<double?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        ChartDataEditor.Run(Chart, editor => Write(editor, ChartDataLayout.GetOrCreateMain(this), values));
    }

    internal static void Write(ChartDataEditor editor, ChartValues dimension, IReadOnlyList<double?> values)
    {
        if (values.Any(static value => value is { } number && !double.IsFinite(number)))
        {
            throw new ArgumentException("The values of a chart must be finite.", nameof(values));
        }

        Write(
            editor,
            dimension,
            values,
            ChartDataEditor.SetNumber,
            () => ChartValues.ToNumbers([.. values.Select(static value => value is { } number ? ChartValue.FromNumber(number) : ChartValue.Blank)], dimension.FormatCode ?? "General"));
    }

    private static void Write(ChartDataEditor editor, ChartValues dimension, IReadOnlyList<string?> texts)
    {
        Write(editor, dimension, texts, static (cell, text) => cell.SetValue(text), () => ChartValueContent.OfTexts(null, texts.Count, [.. texts]));
    }

    private static void Write<T>(ChartDataEditor editor, ChartValues dimension, IReadOnlyList<T?> values, Action<Cell, T?> write, Func<ChartValueContent> getLiteral)
    {
        if (dimension.Formula is not { } formula)
        {
            dimension.SetContent(getLiteral());
            return;
        }

        ChartWorkbook workbook = editor.Workbook;
        if (DataBlock.Parse(formula) is { } block && block.Lines(editor.By) == 1)
        {
            block = editor.Resize(block, Math.Max(values.Count, 1));

            // The formulas of the chart do not change in the loop, so neither does the direction.
            PlotBy by = editor.By;
            Worksheet sheet = editor.GetSheet(block);
            for (int index = 0; index < block.Positions(by); index++)
            {
                write(ChartDataEditor.GetCell(sheet, by, block.FirstLine(by), block.First(by) + index), index < values.Count ? values[index] : default);
            }

            editor.Refer(dimension, block);
            return;
        }

        List<Cell> cells = [];
        if (new ChartCacheWriter(editor.Chart, workbook).TryResolve(formula, out IReadOnlyList<ReferenceBlock>? blocks))
        {
            foreach (ReferenceBlock area in blocks)
            {
                for (int row = area.FirstRow; row <= area.LastRow; row++)
                {
                    for (int column = area.FirstColumn; column <= area.LastColumn; column++)
                    {
                        cells.Add(area.Sheet[row, column]);
                    }
                }
            }
        }

        if (cells.Count != values.Count)
        {
            throw new InvalidOperationException("The reference " + formula + " covers " + cells.Count + " cells and cannot take " + values.Count + " values. Set another range with SetReference first.");
        }

        for (int index = 0; index < cells.Count; index++)
        {
            write(cells[index], values[index]);
        }

        editor.Touch(dimension);
    }

    // Two series can have their names from the same cell.
    private static void TouchSame(ChartDataEditor editor, string formula)
    {
        foreach (ChartElement holder in ChartReferences.GetAll(editor.Chart))
        {
            if (string.Equals(ChartReferences.GetFormula(holder), formula, StringComparison.OrdinalIgnoreCase))
            {
                editor.Touch(holder);
            }
        }
    }
}
