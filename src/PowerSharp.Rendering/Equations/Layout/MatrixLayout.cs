// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Equations;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>Lays out matrices (chapter 19 section 6.6.5, FR-MTH-191; T19.16.01): columns with their alignment and gap, and rows by <see cref="MathTableRows"/>.</summary>
internal static class MatrixLayout
{
    // The dotted square that stands for an empty cell: it is not drawn but keeps its room.
    private static readonly Rune s_placeholder = new(0x2B1A);

    /// <summary>Lays out a matrix.</summary>
    /// <param name="context">The context.</param>
    /// <param name="matrix">The matrix.</param>
    /// <param name="style">The style it stands in.</param>
    /// <returns>The box.</returns>
    public static MathLayoutBox Layout(MathLayoutContext context, MathMatrix matrix, MathStyleLevel style)
    {
        int rows = matrix.RowCount;
        int columns = matrix.ColumnCount;
        float size = context.SizeOf(matrix, style);
        bool applies = context.Calibration.AppliesSpacingRules;
        MathLayoutBox empty = GetPlaceholder(context, matrix, size);
        var cells = new MathLayoutBox[rows * columns];
        float[] widths = new float[columns];
        float[] ascents = new float[rows];
        float[] descents = new float[rows];
        Array.Fill(widths, applies ? Math.Max(0, matrix.EffectiveMinColumnWidth) / MathTableRows.TwipsPerPoint : 0);
        for (int row = 0; row < rows; row++)
        {
            float ascent = float.NegativeInfinity;
            float descent = float.NegativeInfinity;
            for (int column = 0; column < columns; column++)
            {
                MathArgument argument = matrix[row, column];
                MathLayoutBox cell = argument.Nodes.Count == 0 ? empty : context.Argument(argument, style, context.CellRole);
                cells[(row * columns) + column] = cell;
                widths[column] = Math.Max(widths[column], cell.FullWidth);
                if (cell.Width > 0)
                {
                    ascent = Math.Max(ascent, cell.Ascent);
                    descent = Math.Max(descent, cell.Descent);
                }
            }

            ascents[row] = float.IsNegativeInfinity(ascent) ? 0 : ascent;
            descents[row] = float.IsNegativeInfinity(descent) ? 0 : descent;
        }

        float gap = !applies ? size : matrix.EffectiveColumnGapRule switch
        {
            MathSpacingRule.OneAndHalf => 1.5f * size,
            MathSpacingRule.Double => 2 * size,
            MathSpacingRule.Exactly => Math.Max(0, matrix.EffectiveColumnGap) / MathTableRows.TwipsPerPoint,
            MathSpacingRule.Multiple => Math.Max(0, matrix.EffectiveColumnGap) * size / 2,
            _ => size,
        };
        float[] baselines = MathTableRows.GetBaselines(context, ascents, descents, matrix.EffectiveRowSpacingRule, matrix.EffectiveRowSpacing, size);
        float shift = MathTableRows.GetShift(context, ascents, descents, baselines, matrix.EffectiveBaseJustification, size);
        var builder = new MathBoxBuilder();
        float x = 0;
        for (int column = 0; column < columns; column++)
        {
            MathHorizontalAlignment alignment = !context.Calibration.AppliesColumnAlignment ? MathHorizontalAlignment.Center : matrix.GetColumnAlignment(column);
            for (int row = 0; row < rows; row++)
            {
                MathLayoutBox cell = cells[(row * columns) + column];
                float free = widths[column] - cell.FullWidth;
                float indent = alignment switch
                {
                    MathHorizontalAlignment.Left => 0,
                    MathHorizontalAlignment.Right => free,
                    _ => free / 2,
                };
                builder.Add(cell, x + indent, shift + baselines[row]);
            }

            x += widths[column] + (column < columns - 1 ? gap : 0);
        }

        return builder.Build(x);
    }

    private static MathLayoutBox GetPlaceholder(MathLayoutContext context, MathMatrix matrix, float size)
    {
        if (matrix.EffectiveHidePlaceholders || !context.TryGetGlyph(s_placeholder, out _, out _))
        {
            return MathLayoutBox.Empty;
        }

        MathLayoutBox glyph = context.CharacterBox(s_placeholder, size, null);
        return new MathLayoutBox(glyph.Width, glyph.Ascent, glyph.Descent);
    }
}
