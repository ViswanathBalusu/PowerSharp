// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Charts;

public sealed partial class ChartData
{
    /// <summary>Removes all values and categories. The series, their names and formats and the ranges stay, so that the chart can be filled again (FR-CHM-262).</summary>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart or an extended chart.</exception>
    public void ClearData()
    {
        ChartDataEditor.Run(Chart, static editor =>
        {
            foreach (ChartGroup group in editor.Chart.PlotArea.GroupList)
            {
                foreach (ChartSeries series in group.SeriesList)
                {
                    foreach (ChartValues values in ChartReferences.GetDimensions(series))
                    {
                        Clear(editor, values);
                    }
                }
            }
        });
    }

    private static void Clear(ChartDataEditor editor, ChartValues values)
    {
        if (values.Formula is not { } formula)
        {
            if (values.Source != ChartValueSource.None)
            {
                values.SetContent(values.IsNumeric ? ChartValueContent.OfNumbers(null, values.FormatCode, 0, new NumericValueStore()) : ChartValueContent.OfTexts(null, 0, []));
            }

            return;
        }

        if (new ChartCacheWriter(editor.Chart, editor.Workbook).TryResolve(formula, out IReadOnlyList<ReferenceBlock>? blocks))
        {
            foreach (ReferenceBlock block in blocks)
            {
                for (int row = block.FirstRow; row <= block.LastRow; row++)
                {
                    for (int column = block.FirstColumn; column <= block.LastColumn; column++)
                    {
                        block.Sheet[row, column].SetValue((string?)null);
                    }
                }
            }
        }

        editor.Touch(values);
    }
}
