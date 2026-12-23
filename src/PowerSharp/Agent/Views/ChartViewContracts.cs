// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Functions;

namespace PowerSharp.AgentInterface.Views;

/// <summary>What the DeckView and the lint rules say about the workbook of a chart. Taking it reads the workbook; it calculates nothing.</summary>
internal sealed record ChartWorkbookSummary(IReadOnlyList<string> Sheets, int FormulaCount, IReadOnlyList<string> UnsupportedFunctions)
{
    public static ChartWorkbookSummary Of(ChartData data)
    {
        ChartWorkbook workbook = data.GetWorkbook();
        List<string> sheets = [];
        var unsupported = new SortedSet<string>(StringComparer.Ordinal);
        int formulas = 0;
        foreach (Worksheet sheet in workbook.Worksheets)
        {
            sheets.Add(sheet.Name);
            if (sheet.UsedRange is not { } range)
            {
                continue;
            }

            for (int row = range.Start.Row; row <= range.End.Row; row++)
            {
                for (int column = range.Start.Column; column <= range.End.Column; column++)
                {
                    if (sheet[row, column].Formula is not { } formula)
                    {
                        continue;
                    }

                    formulas++;
                    if (!FormulaTokenizer.TryTokenize(formula, null, null, out FormulaToken[]? tokens, out _, out _))
                    {
                        continue;
                    }

                    foreach (FormulaToken token in tokens)
                    {
                        if (token.Kind == FormulaTokenKind.Function && token.Text is { } name
                            && !(FunctionTable.TryFind(name, out FunctionDescriptor function) && FunctionBindings.Default.Get(function.Id) is not null))
                        {
                            _ = unsupported.Add(name.ToUpperInvariant());
                        }
                    }
                }
            }
        }

        return new ChartWorkbookSummary(sheets, formulas, [.. unsupported]);
    }
}
