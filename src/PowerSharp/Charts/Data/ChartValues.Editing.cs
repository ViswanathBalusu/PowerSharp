// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Charts;

public sealed partial class ChartValues
{
    /// <summary>Lets the dimension refer to cells of the workbook and reads its values from them (FR-CHM-066).</summary>
    /// <param name="formula">A cell, a range, a union in parentheses or a defined name, such as <c>Sheet1!$B$2:$B$5</c>.</param>
    /// <exception cref="FormulaSyntaxException"><paramref name="formula"/> is no reference to cells of the workbook.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public void SetReference(string formula)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(formula);
        ChartDataEditor.Run(Chart, editor =>
        {
            SetContent(Content.WithFormula(RequireReference(editor, formula)));
            editor.Touch(this);
        });
    }

    /// <summary>Checks that a text refers to cells of the workbook.</summary>
    /// <param name="editor">The edit.</param>
    /// <param name="formula">The text, which can start with an equals sign.</param>
    /// <returns>The reference as a chart has it.</returns>
    /// <exception cref="FormulaSyntaxException">The text is no reference to cells of the workbook.</exception>
    internal static string RequireReference(ChartDataEditor editor, string formula)
    {
        string text = formula.Trim();
        text = text.StartsWith('=') ? text[1..] : text;
        ChartWorkbook workbook = editor.Workbook;
        _ = FormulaParser.Parse(text, FormulaParseContext.ChartReference, workbook.Options);
        if (!new ChartCacheWriter(editor.Chart, workbook).TryResolve(text, out _))
        {
            FormulaParser.ThrowSyntax(0, "the text refers to no cells of the workbook of the chart", null, null);
        }

        return text;
    }

    /// <summary>Stores values in the chart itself; the dimension has no reference then, and the cells stay as they are (FR-CHM-066).</summary>
    /// <param name="values">The values. All numbers, or for categories, entities and the colors of a map also texts.</param>
    /// <param name="formatCode">The number format, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException">A dimension of numbers gets a text, or a number is not finite.</exception>
    /// <exception cref="Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public void SetLiterals(IReadOnlyList<ChartValue> values, string? formatCode = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        bool hasTexts = false;
        foreach (ChartValue value in values)
        {
            hasTexts |= value.Kind == ChartValueKind.Text;
            if (value.Kind == ChartValueKind.Number && !double.IsFinite(value.Number))
            {
                throw new ArgumentException("The numbers of a chart must be finite.", nameof(values));
            }
        }

        if (hasTexts && Dimension is not (ChartDimension.Categories or ChartDimension.XValues or ChartDimension.DataLabelRange or ChartDimension.EntityIds or ChartDimension.ColorValues))
        {
            throw new ArgumentException("The dimension " + Dimension + " holds numbers.", nameof(values));
        }

        ChartDataEditor.Run(Chart, _ => SetContent(hasTexts ? ToTexts(values) : ToNumbers(values, formatCode)));
    }

    /// <summary>Makes a content of literal numbers.</summary>
    /// <param name="values">The values.</param>
    /// <param name="formatCode">The number format.</param>
    /// <returns>The content.</returns>
    internal static ChartValueContent ToNumbers(IReadOnlyList<ChartValue> values, string? formatCode)
    {
        var numbers = new NumericValueStore(values.Count);
        for (int index = 0; index < values.Count; index++)
        {
            ChartValue value = values[index];
            if (value.Kind == ChartValueKind.Number)
            {
                _ = numbers.TryAdd(index, value.Number, value.FormatCode);
            }
            else if (value.Kind == ChartValueKind.Error)
            {
                _ = numbers.TryAddError(index, value.Text!);
            }
        }

        return ChartValueContent.OfNumbers(null, formatCode, values.Count, numbers);
    }

    private static ChartValueContent ToTexts(IReadOnlyList<ChartValue> values)
    {
        string?[] texts = new string?[values.Count];
        for (int index = 0; index < texts.Length; index++)
        {
            texts[index] = values[index].Kind == ChartValueKind.Blank ? null : values[index].ToString();
        }

        return ChartValueContent.OfTexts(null, texts.Length, texts);
    }
}
