// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Charts;

/// <summary>What the chart operations need beside the public data API; it runs on the same edit pipeline.</summary>
public sealed partial class ChartData
{
    /// <summary>Writes one value of a dimension: into its cell when it refers to cells, and into the chart otherwise. Other points stay as they are.</summary>
    internal static void SetPoint(Chart chart, ChartValues dimension, int index, double? value)
    {
        ChartDataEditor.Run(chart, editor =>
        {
            if (dimension.Formula is not { } formula)
            {
                var values = new ChartValue[dimension.PointCount];
                for (int i = 0; i < values.Length; i++)
                {
                    values[i] = dimension[i];
                }

                values[index] = value is { } number ? ChartValue.FromNumber(number) : ChartValue.Blank;
                dimension.SetContent(ChartValues.ToNumbers(values, dimension.FormatCode ?? "General"));
                return;
            }

            if (DataBlock.Parse(formula) is { } block && block.Lines(editor.By) == 1)
            {
                ChartDataEditor.SetNumber(editor.GetCell(block, block.FirstLine(editor.By), block.First(editor.By) + index), value);
                editor.Refer(dimension, block);
                return;
            }

            List<Cell> cells = [];
            if (new ChartCacheWriter(editor.Chart, editor.Workbook).TryResolve(formula, out IReadOnlyList<ReferenceBlock>? blocks))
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

            if (index >= cells.Count)
            {
                throw new System.InvalidOperationException("The reference " + formula + " has no cell for the point " + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
            }

            ChartDataEditor.SetNumber(cells[index], value);
            editor.Touch(dimension);
        });
    }

    /// <summary>Writes all values of a dimension other than the values of a series, such as the X values or the bubble sizes.</summary>
    internal static void SetDimension(Chart chart, ChartValues dimension, IReadOnlyList<double?> values)
    {
        ChartDataEditor.Run(chart, editor => ChartSeries.Write(editor, dimension, values));
    }

    /// <summary>Changes cells of the workbook and then writes every cache that reads cells.</summary>
    internal static void EditCells(Chart chart, System.Action<ChartWorkbook> edit, bool recalculate = true)
    {
        ChartDataEditor.Run(chart, editor =>
        {
            editor.SkipsRecalculation |= !recalculate;
            ChartWorkbook workbook = editor.Workbook;
            edit(workbook);
            foreach (ChartElement holder in ChartReferences.GetAll(chart))
            {
                if (ChartReferences.GetFormula(holder) is not null)
                {
                    editor.Touch(holder);
                }
            }
        });
    }
}
